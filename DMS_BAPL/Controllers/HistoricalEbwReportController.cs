using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMSBAPLAPI.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/historical-ebw-report")]
    public class HistoricalEbwReportController : ControllerBase
    {
        private readonly BapldmsvadContext _context;
        public HistoricalEbwReportController(BapldmsvadContext context) => _context = context;

        private static readonly string[] Headers =
        {
            "Invoice No", "Invoice Date", "Dealer Name", "Dealer Location", "Model Name", "Chasis No",
            "Item Code", "Item Description", "Serial No", "RBill No", "RBill Date", "Party Name", "Party State"
        };

        private bool IsSuperAdmin()
        {
            var roles = User.FindAll(ClaimTypes.Role)
                .Concat(User.FindAll("role"))
                .Select(c => c.Value?.Trim())
                .Where(v => !string.IsNullOrEmpty(v));

            return roles.Any(r =>
                string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase));
        }

        private string? GetUserDealerCode()
        {
            return User.FindFirst("DealerCode")?.Value?.Trim()
                ?? User.FindFirst("dealerCode")?.Value?.Trim();
        }

        private string GetCurrentUserName()
        {
            return User.FindFirst(ClaimTypes.Name)?.Value
                ?? User.FindFirst("UserName")?.Value
                ?? User.FindFirst(ClaimTypes.Email)?.Value
                ?? "System";
        }

        private async Task<Dictionary<string, string>> BuildDealerLookupAsync()
        {
            var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var dealers = await _context.DealerMasters.AsNoTracking()
                .Select(d => new { d.Compname, d.Dealercode })
                .ToListAsync();

            foreach (var d in dealers)
            {
                var name = d.Compname?.Trim();
                var code = d.Dealercode?.Trim();
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(code))
                    lookup.TryAdd(name, code);
            }
            return lookup;
        }

        [HttpPost("import")]
        public async Task<IActionResult> Import(IFormFile file)
        {
            if (!IsSuperAdmin()) return Forbid();
            if (file == null || file.Length == 0)
                return BadRequest(new { message = "Please select a file." });
            try
            {
                var rows = await ReadRowsAsync(file);
                if (rows.Count == 0 || !Headers.All(rows[0].ContainsKey))
                    return BadRequest(new { message = "Invalid format: columns are missing or the file is empty." });

                var dealers = await BuildDealerLookupAsync();
                var existing = (await _context.DmsExtendedWarrantyReports.ToListAsync())
                    .ToDictionary(x => $"{x.InvoiceNo}|{x.SerialNo}|{x.ChasisNo}", StringComparer.OrdinalIgnoreCase);
                var user = GetCurrentUserName();
                int inserted = 0, updated = 0, skipped = 0, noDealer = 0;

                foreach (var r in rows)
                {
                    string? V(string h) => string.IsNullOrWhiteSpace(r[h]) ? null : r[h].Trim();
                    var serial = V("Serial No");
                    var chasis = V("Chasis No");
                    var invoice = V("Invoice No");
                    if (invoice == null || serial == null || chasis == null) { skipped++; continue; }

                    var key = $"{invoice}|{serial}|{chasis}";
                    if (!existing.TryGetValue(key, out var e))
                    {
                        e = new DmsExtendedWarrantyReport
                        { InvoiceNo = invoice, SerialNo = serial, ChasisNo = chasis, CreatedDate = DateTime.Now, CreatedBy = user };
                        _context.DmsExtendedWarrantyReports.Add(e);
                        existing[key] = e;
                        inserted++;
                    }
                    else updated++;

                    e.InvoiceDate = ToDate(V("Invoice Date"));
                    e.DealerName = V("Dealer Name");
                    e.DealerCode = e.DealerName != null && dealers.TryGetValue(e.DealerName, out var code) ? code : null;
                    if (e.DealerCode == null) noDealer++;
                    e.DealerLocation = V("Dealer Location");
                    e.ModelName = V("Model Name");
                    e.ItemCode = V("Item Code");
                    e.ItemDescription = V("Item Description");
                    e.RBillNo = V("RBill No");
                    e.RBillDate = ToDate(V("RBill Date"));
                    e.PartyName = V("Party Name");
                    e.PartyState = V("Party State");
                }

                await _context.SaveChangesAsync();
                return Ok(new { message = $"Import successful. Inserted: {inserted}, Updated: {updated}, Skipped: {skipped}, Dealer code not found: {noDealer}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.GetBaseException().Message });
            }
        }

        private static async Task<List<Dictionary<string, string>>> ReadRowsAsync(IFormFile file)
        {
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            var table = new List<string[]>();

            if (bytes.Length > 2 && bytes[0] == 'P' && bytes[1] == 'K')
            {
                ms.Position = 0;
                using var wb = new XLWorkbook(ms);
                var ws = wb.Worksheets.First();
                var last = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
                foreach (var row in ws.RowsUsed())
                    table.Add(Enumerable.Range(1, last).Select(i =>
                    {
                        var c = row.Cell(i);
                        return c.DataType == XLDataType.DateTime
                            ? c.GetDateTime().ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)
                            : c.GetFormattedString();
                    }).ToArray());
            }
            else
            {
                ms.Position = 0;
                using var reader = new StreamReader(ms);
                string? line;
                while ((line = await reader.ReadLineAsync()) != null)
                    if (line.Trim().Length > 0) table.Add(line.Split('\t'));
            }

            if (table.Count < 2) return new();
            var head = table[0].Select(h => h.Trim()).ToArray();
            return table.Skip(1).Select(cells =>
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < head.Length; i++) d[head[i]] = i < cells.Length ? cells[i] : "";
                return d;
            }).ToList();
        }

        private static DateOnly? ToDate(string? s) =>
            DateOnly.TryParseExact(s, new[] { "dd-MM-yyyy", "d-M-yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

        private IQueryable<DmsExtendedWarrantyReport>? Filtered(string? dealerCode, DateOnly? from, DateOnly? to, string? search)
        {
            if (!IsSuperAdmin())
            {
                dealerCode = GetUserDealerCode();
                if (string.IsNullOrWhiteSpace(dealerCode)) return null;
            }
            var q = _context.DmsExtendedWarrantyReports.AsNoTracking();
            q = q.Where(x => x.RBillNo != null && x.RBillNo != "");   

            if (!string.IsNullOrWhiteSpace(dealerCode)) q = q.Where(x => x.DealerCode == dealerCode);
            if (from != null) q = q.Where(x => x.InvoiceDate >= from);
            if (to != null) q = q.Where(x => x.InvoiceDate <= to);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                q = q.Where(x => x.InvoiceNo.Contains(s) || x.ChasisNo.Contains(s) || x.SerialNo.Contains(s)
                              || x.PartyName!.Contains(s) || x.DealerName!.Contains(s));
            }
            return q.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.Id);
        }

        [HttpGet("list")]
        public async Task<IActionResult> List(string? dealerCode, DateOnly? fromDate, DateOnly? toDate,
            string? search, int pageIndex = 1, int pageSize = 25)
        {
            var q = Filtered(dealerCode, fromDate, toDate, search);
            if (q == null) return Unauthorized();
            pageSize = Math.Clamp(pageSize, 1, 500);
            var totalRecords = await q.CountAsync();
            var data = await q.Skip((Math.Max(1, pageIndex) - 1) * pageSize).Take(pageSize).ToListAsync();
            return Ok(new { data, totalRecords });
        }

        [HttpGet("export")]
        public async Task<IActionResult> Export(string? dealerCode, DateOnly? fromDate, DateOnly? toDate, string? search)
        {
            var q = Filtered(dealerCode, fromDate, toDate, search);
            if (q == null) return Unauthorized();
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("EBW Report");
            for (var i = 0; i < Headers.Length; i++) ws.Cell(1, i + 1).Value = Headers[i];
            var n = 2;
            foreach (var x in await q.ToListAsync())
            {
                string?[] v =
                {
                    x.InvoiceNo, x.InvoiceDate?.ToString("dd-MM-yyyy"), x.DealerName, x.DealerLocation, x.ModelName,
                    x.ChasisNo, x.ItemCode, x.ItemDescription, x.SerialNo, x.RBillNo,
                    x.RBillDate?.ToString("dd-MM-yyyy"), x.PartyName, x.PartyState
                };
                for (var i = 0; i < v.Length; i++) ws.Cell(n, i + 1).Value = v[i] ?? "";
                n++;
            }
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Historical_EBW_Report.xlsx");
        }
    }
}