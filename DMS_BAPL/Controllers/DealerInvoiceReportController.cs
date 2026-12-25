using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMSBAPLAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DealerInvoiceReportController : ControllerBase
    {
        private readonly BapldmsvadContext _context;

        public DealerInvoiceReportController(BapldmsvadContext context)
        {
            _context = context;
        }

        private IQueryable<DmsDealerInvoiceReport> BuildQuery(
              string? dealerCode,
              string? locationCode,
              string? reportType,
              string? searchText,
              DateTime? fromDate,
              DateTime? toDate)
        {
            var query = _context.DmsDealerInvoiceReports.AsNoTracking().AsQueryable();

            var rt = reportType?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(rt))
            {
                if (string.Equals(rt, "Job Bill", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(x => x.JobNumber != null && x.JobNumber.Trim() != "");
                else if (string.Equals(rt, "Counter Bill", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(x => x.JobNumber == null || x.JobNumber.Trim() == "");
            }

            var hasSearchText = !string.IsNullOrWhiteSpace(searchText);
            if (hasSearchText)
            {
                var st = searchText!.Trim().ToLower();
                if (string.Equals(rt, "Job Bill", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(x => x.ChassisNo != null && x.ChassisNo.ToLower().Contains(st));
                }
                else if (string.Equals(rt, "Counter Bill", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(x => x.Item != null && x.Item.ToLower().Contains(st));
                }
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(dealerCode))
                {
                    var dc = dealerCode.Trim();
                    query = query.Where(x => x.DealerCode != null && x.DealerCode.Trim() == dc);
                }

                if (!string.IsNullOrWhiteSpace(locationCode))
                {
                    var lc = locationCode.Trim();
                    query = query.Where(x => x.LocationCode != null && x.LocationCode.Trim() == lc);
                }

                if (fromDate.HasValue)
                    query = query.Where(x => x.Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(x => x.Date < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
        private async Task<Dictionary<string, string>> GetDealerNameMapAsync(IEnumerable<string?> dealerCodes)
        {
            var codes = dealerCodes
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (codes.Count == 0)
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var dealers = await _context.DealerMasters
                .AsNoTracking()
                .Where(d => d.Dealercode != null && codes.Contains(d.Dealercode.Trim()))
                .Select(d => new
                {
                    Code = d.Dealercode!.Trim(),
                    Name = d.Compname ?? string.Empty
                })
                .ToListAsync();

            return dealers
                .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
        }

        [HttpGet("GetList")]
        public async Task<IActionResult> GetList(
             string? dealerCode,
             string? locationCode,
             string? reportType,
             string? searchText,
             DateTime? fromDate,
             DateTime? toDate,
             int pageIndex = 1,
             int pageSize = 25)
        {
            try
            {
                if (pageIndex < 1) pageIndex = 1;
                if (pageSize < 1) pageSize = 25;

                var query = BuildQuery(dealerCode, locationCode, reportType, searchText, fromDate, toDate);
                var totalRecords = await query.CountAsync();

                var rawData = await query
                    .OrderBy(x => x.Id)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                var dealerNameMap = await GetDealerNameMapAsync(rawData.Select(x => x.DealerCode));

                var data = rawData.Select(r => new
                {
                    r.Id,
                    r.DealerCode,
                    DealerName = !string.IsNullOrWhiteSpace(r.DealerCode) && dealerNameMap.TryGetValue(r.DealerCode.Trim(), out var dn)
                        ? dn
                        : string.Empty,
                    r.DealerState,
                    r.Date,
                    r.BillNo,
                    r.Type,
                    r.PartyName,
                    r.JobNumber,
                    r.JobDate,
                    r.JobType,
                    r.ServiceHead,
                    r.ServiceType,
                    r.JobSource,
                    r.InsuranceParty,
                    r.ModelName,
                    r.BrandClassification,
                    r.ChassisNo,
                    r.OdoReading,
                    r.RegNo,
                    r.VehicleType,
                    r.Location,
                    r.LocationCode,
                    LocCode = r.LocationCode,
                    r.Item,
                    ItemDesc = r.Description,
                    r.Description,
                    r.ItemType,
                    r.ItemGroup,
                    r.IssueType,
                    r.Qty,
                    r.Rate,
                    r.TxblTotal,
                    r.CgstPercent,
                    r.CgstAmt,
                    r.SgstPercent,
                    r.SgstAmt,
                    r.IgstPercent,
                    r.IgstAmt,
                    r.Discount,
                    r.Total
                }).ToList();

                return Ok(new { totalRecords, data });
            }
            catch (Exception ex)
            {
                var detail = ex.InnerException?.Message ?? ex.Message;
                return StatusCode(500, new { message = $"GetList error: {detail}" });
            }
        }
        //private static async Task<List<string>?> ReadCsvRecordAsync(StreamReader sr)
        //{
        //    var fields = new List<string>();
        //    var field = new StringBuilder();
        //    bool inQuotes = false;
        //    bool anyRead = false;
        //    var buf = new char[1];

        //    while (await sr.ReadAsync(buf, 0, 1) > 0)
        //    {
        //        anyRead = true;
        //        char c = buf[0];

        //        if (c == '"')
        //        {
        //            if (inQuotes && sr.Peek() == '"')
        //            {
        //                await sr.ReadAsync(buf, 0, 1);
        //                field.Append('"');
        //            }
        //            else
        //            {
        //                inQuotes = !inQuotes;
        //            }
        //        }
        //        else if (c == ',' && !inQuotes)
        //        {
        //            fields.Add(field.ToString());
        //            field.Clear();
        //        }
        //        else if ((c == '\n' || c == '\r') && !inQuotes)
        //        {
        //            if (c == '\r' && sr.Peek() == '\n')
        //                await sr.ReadAsync(buf, 0, 1);

        //            if (fields.Count == 0 && field.Length == 0)
        //            {
        //                field.Clear();
        //                continue;
        //            }

        //            fields.Add(field.ToString());
        //            return fields;
        //        }
        //        else
        //        {
        //            field.Append(c);
        //        }
        //    }

        //    if (!anyRead && fields.Count == 0 && field.Length == 0)
        //        return null;

        //    fields.Add(field.ToString());
        //    return fields;
        //}

        private static List<string>? ReadCsvRecord(StreamReader sr)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            bool anyRead = false;
            int ch;

            while ((ch = sr.Read()) != -1)
            {
                anyRead = true;
                char c = (char)ch;

                if (c == '"')
                {
                    if (inQuotes && sr.Peek() == '"') { sr.Read(); field.Append('"'); }
                    else inQuotes = !inQuotes;
                }
                else if (c == ',' && !inQuotes)
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else if ((c == '\n' || c == '\r') && !inQuotes)
                {
                    if (c == '\r' && sr.Peek() == '\n') sr.Read();
                    if (fields.Count == 0 && field.Length == 0) continue;
                    fields.Add(field.ToString());
                    return fields;
                }
                else field.Append(c);
            }

            if (!anyRead && fields.Count == 0 && field.Length == 0) return null;
            fields.Add(field.ToString());
            return fields;
        }

        [HttpPost("ImportExcel")]
        [RequestSizeLimit(268_435_456)]
        public async Task<IActionResult> ImportExcel(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { message = "Please select a valid Excel or CSV file." });

            try
            {
                var batch = new List<DmsDealerInvoiceReport>(500);
                int totalImported = 0;
                var user = User?.Identity?.Name ?? "System";
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

                //async Task FlushBatchAsync()
                //{
                //    if (batch.Count == 0) return;
                //    await _context.DmsDealerInvoiceReports.AddRangeAsync(batch);
                //    await _context.SaveChangesAsync();
                //    _context.ChangeTracker.Clear();
                //    totalImported += batch.Count;
                //    batch.Clear();
                //}

                var replaced = new HashSet<(string?, string?, string?, string?, DateTime?)>();
                _context.Database.SetCommandTimeout(300);
                await using var tx = await _context.Database.BeginTransactionAsync();

                async Task FlushBatchAsync()
                {
                    if (batch.Count == 0) return;

                    //var keys = batch
                    //    .Select(x => (x.DealerCode, x.LocationCode, x.BillNo, x.Type, x.Date))
                    //    .Distinct();

                    //foreach (var k in keys)
                    //{
                    //    if (!replaced.Add(k)) continue;
                    //    var (dc, loc, bill, type, date) = k;

                    //    await _context.DmsDealerInvoiceReports
                    //        .Where(x => x.DealerCode == dc && x.LocationCode == loc &&
                    //                    x.BillNo == bill && x.Type == type && x.Date == date)
                    //        .ExecuteDeleteAsync();
                    //}

                    var groups = batch.GroupBy(x => (x.DealerCode, x.LocationCode, x.Type, x.Date));

                    foreach (var g in groups)
                    {
                        var (dc, loc, type, date) = g.Key;

                        var bills = g.Select(x => x.BillNo).Distinct()
                                     .Where(b => replaced.Add((dc, loc, b, type, date)))
                                     .ToList();
                        if (bills.Count == 0) continue;

                        await _context.DmsDealerInvoiceReports
                            .Where(x => x.DealerCode == dc && x.LocationCode == loc &&
                                        x.Type == type && x.Date == date &&
                                        bills.Contains(x.BillNo))
                            .ExecuteDeleteAsync();
                    }

                    await _context.DmsDealerInvoiceReports.AddRangeAsync(batch);
                    await _context.SaveChangesAsync();
                    _context.ChangeTracker.Clear();
                    totalImported += batch.Count;
                    batch.Clear();
                }

                decimal? ParseDec(string? raw)
                {
                    if (string.IsNullOrWhiteSpace(raw)) return null;
                    var s = raw.Replace(",", "").Trim();
                    return decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
                }

                DateTime? ParseDate(string? raw)
                {
                    if (string.IsNullOrWhiteSpace(raw)) return null;
                    raw = raw.Trim();
                    if (raw.Contains('#')) return null;
                    if (DateTime.TryParseExact(raw, new[] { "dd-MM-yyyy", "dd/MM/yyyy", "M/d/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "dd-MMM-yyyy" },
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        return dt.Date;
                    return DateTime.TryParse(raw, out var fb) ? fb.Date : null;
                }

                string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

                DmsDealerInvoiceReport? MapRow(Func<string, string?> getByHeader)
                {
                    var dc = NullIfEmpty(getByHeader("Dealer Code"));
                    var billNo = NullIfEmpty(getByHeader("Bill_No"));
                    if (dc == null && billNo == null) return null;

                    return new DmsDealerInvoiceReport
                    {
                        DealerCode = dc,
                        DealerState = NullIfEmpty(getByHeader("Dealer State")),
                        Date = ParseDate(getByHeader("Date")),
                        BillNo = billNo,
                        Type = NullIfEmpty(getByHeader("Type")),
                        PartyName = NullIfEmpty(getByHeader("Party Name")),
                        JobNumber = NullIfEmpty(getByHeader("Job Number")),
                        JobDate = ParseDate(getByHeader("Job Date")),
                        JobType = NullIfEmpty(getByHeader("JOB Type")),
                        ServiceHead = NullIfEmpty(getByHeader("Service Head")),
                        ServiceType = NullIfEmpty(getByHeader("Service Type")),
                        JobSource = NullIfEmpty(getByHeader("Job Source")),
                        InsuranceParty = NullIfEmpty(getByHeader("Insurance Party")),
                        ModelName = NullIfEmpty(getByHeader("Model Name")),
                        BrandClassification = NullIfEmpty(getByHeader("Brand Classification")),
                        ChassisNo = NullIfEmpty(getByHeader("Chassis No")),
                        OdoReading = ParseDec(getByHeader("ODO Reading")),
                        RegNo = NullIfEmpty(getByHeader("Reg. No.")),
                        VehicleType = NullIfEmpty(getByHeader("Vehicle Type")),
                        Location = NullIfEmpty(getByHeader("Location")),
                        LocationCode = NullIfEmpty(getByHeader("Location Code") ?? getByHeader("Loc Code")),
                        Item = NullIfEmpty(getByHeader("Item")),
                        Description = NullIfEmpty(getByHeader("Description") ?? getByHeader("Item Desc")),
                        ItemType = NullIfEmpty(getByHeader("Item Type")),
                        ItemGroup = NullIfEmpty(getByHeader("Item Group")),
                        IssueType = NullIfEmpty(getByHeader("Issue Type")),
                        Qty = ParseDec(getByHeader("Qty")),
                        Rate = ParseDec(getByHeader("Rate")),
                        TxblTotal = ParseDec(getByHeader("TxblTotal")),
                        CgstPercent = ParseDec(getByHeader("CGST%")),
                        CgstAmt = ParseDec(getByHeader("CGST Amt")),
                        SgstPercent = ParseDec(getByHeader("SGST%")),
                        SgstAmt = ParseDec(getByHeader("SGST Amt")),
                        IgstPercent = ParseDec(getByHeader("IGST%")),
                        IgstAmt = ParseDec(getByHeader("IGST Amt")),
                        Discount = ParseDec(getByHeader("Discount")),
                        Total = ParseDec(getByHeader("Total")),
                        CreatedBy = user,
                        CreatedDate = DateTime.Now
                    };
                }

                if (ext == ".csv")
                {
                    using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                    var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    bool isFirst = true;
                    List<string>? cols;

                    //while ((cols = await ReadCsvRecordAsync(reader)) != null)
                    while ((cols = ReadCsvRecord(reader)) != null)
                    {
                        if (isFirst)
                        {
                            isFirst = false;
                            for (int i = 0; i < cols.Count; i++)
                            {
                                var h = cols[i].Trim().TrimStart('\uFEFF');
                                if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
                                    headerMap[h] = i;
                            }
                            continue;
                        }

                        var rec = MapRow(colName =>
                            headerMap.TryGetValue(colName, out int idx) && idx < cols.Count ? cols[idx] : null);
                        if (rec != null)
                        {
                            batch.Add(rec);
                            if (batch.Count >= 500)
                                await FlushBatchAsync();
                        }
                    }

                    await FlushBatchAsync();
                }
                else
                {
                    using var stream = new MemoryStream();
                    await file.CopyToAsync(stream);
                    stream.Position = 0;

                    XLWorkbook workbook;
                    try
                    {
                        workbook = new XLWorkbook(stream);
                    }
                    catch (Exception ex)
                    {
                        return BadRequest(new { message = $"Unable to read Excel file. Export as CSV UTF-8 and upload. ({ex.Message})" });
                    }

                    using (workbook)
                    {
                        var ws = workbook.Worksheets.FirstOrDefault();
                        var range = ws?.RangeUsed();
                        if (range == null)
                            return BadRequest(new { message = "Excel sheet is empty." });

                        var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (var cell in range.FirstRow().Cells())
                        {
                            var h = cell.GetString().Trim();
                            if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
                                headerMap[h] = cell.Address.ColumnNumber;
                        }

                        string? GetCellVal(IXLRangeRow row, string colName)
                        {
                            if (!headerMap.TryGetValue(colName, out int idx)) return null;
                            var cell = row.Cell(idx);
                            if (cell.DataType == XLDataType.Error) return null;
                            if (cell.DataType == XLDataType.DateTime)
                                return cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            if (cell.DataType == XLDataType.Number)
                                return cell.GetDouble().ToString(CultureInfo.InvariantCulture);
                            try { return cell.GetFormattedString().Trim(); }
                            catch { return cell.Value.ToString()?.Trim(); }
                        }

                        foreach (var row in range.RowsUsed().Skip(1))
                        {
                            var rec = MapRow(colName => GetCellVal(row, colName));
                            if (rec != null)
                            {
                                batch.Add(rec);
                                if (batch.Count >= 500)
                                    await FlushBatchAsync();
                            }
                        }

                        await FlushBatchAsync();
                    }
                }
                await tx.CommitAsync();

                return Ok(new { message = $"{totalImported} records imported successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"Import failed: {ex.InnerException?.Message ?? ex.Message}" });
            }
        }

        [HttpGet("ExportExcel")]
        public async Task<IActionResult> ExportExcel(
      string? dealerCode,
      string? locationCode,
      string? reportType,
      string? searchText,
      DateTime? fromDate,
      DateTime? toDate)
        {
            try
            {
                var list = await BuildQuery(dealerCode, locationCode, reportType, searchText, fromDate, toDate)
                    .OrderBy(x => x.Id)
                    .ToListAsync();

                var dealerNameMap = await GetDealerNameMapAsync(list.Select(x => x.DealerCode));
                bool isCounter = string.Equals(reportType?.Trim(), "Counter Bill", StringComparison.OrdinalIgnoreCase);

                var columns = new List<(string Header, Func<DmsDealerInvoiceReport, int, object> ValueSelector)>();

                if (isCounter)
                {
                    columns.AddRange(new (string, Func<DmsDealerInvoiceReport, int, object>)[]
                    {
                ("Dealer Code", (r, _) => r.DealerCode ?? string.Empty),
                ("Dealer Name", (r, _) => !string.IsNullOrWhiteSpace(r.DealerCode) && dealerNameMap.TryGetValue(r.DealerCode.Trim(), out var dn) ? dn : string.Empty),
                ("Dealer State", (r, _) => r.DealerState ?? string.Empty),
                ("Location", (r, _) => r.Location ?? string.Empty),
                ("Loc Code", (r, _) => r.LocationCode ?? string.Empty),
                ("Date", (r, _) => r.Date?.ToString("dd-MM-yyyy") ?? string.Empty),
                ("Bill_No", (r, _) => r.BillNo ?? string.Empty),
                ("Type", (r, _) => r.Type ?? string.Empty),
                ("Party Name", (r, _) => r.PartyName ?? string.Empty),
                ("Item", (r, _) => r.Item ?? string.Empty),
                ("Item Desc", (r, _) => r.Description ?? string.Empty),
                ("Item Type", (r, _) => r.ItemType ?? string.Empty),
                ("Qty", (r, _) => r.Qty ?? 0m),
                ("Rate", (r, _) => r.Rate ?? 0m),
                ("TxblTotal", (r, _) => r.TxblTotal ?? 0m),
                ("CGST%", (r, _) => r.CgstPercent ?? 0m),
                ("CGST Amt", (r, _) => r.CgstAmt ?? 0m),
                ("SGST%", (r, _) => r.SgstPercent ?? 0m),
                ("SGST Amt", (r, _) => r.SgstAmt ?? 0m),
                ("IGST%", (r, _) => r.IgstPercent ?? 0m),
                ("IGST Amt", (r, _) => r.IgstAmt ?? 0m),
                ("Discount", (r, _) => r.Discount ?? 0m),
                ("Total", (r, _) => r.Total ?? 0m)
                    });
                }
                else
                {
                    columns.AddRange(new (string, Func<DmsDealerInvoiceReport, int, object>)[]
                    {
                ("#", (_, i) => i + 1),
                ("Dealer Code", (r, _) => r.DealerCode ?? string.Empty),
                ("Dealer State", (r, _) => r.DealerState ?? string.Empty),
                ("Date", (r, _) => r.Date?.ToString("dd-MM-yyyy") ?? string.Empty),
                ("Bill_No", (r, _) => r.BillNo ?? string.Empty),
                ("Type", (r, _) => r.Type ?? string.Empty),
                ("Party Name", (r, _) => r.PartyName ?? string.Empty),
                ("Job Number", (r, _) => r.JobNumber ?? string.Empty),
                ("Job Date", (r, _) => r.JobDate?.ToString("dd-MM-yyyy") ?? string.Empty),
                ("JOB Type", (r, _) => r.JobType ?? string.Empty),
                ("Service Head", (r, _) => r.ServiceHead ?? string.Empty),
                ("Service Type", (r, _) => r.ServiceType ?? string.Empty),
                ("Job Source", (r, _) => r.JobSource ?? string.Empty),
                ("Insurance Party", (r, _) => r.InsuranceParty ?? string.Empty),
                ("Model Name", (r, _) => r.ModelName ?? string.Empty),
                ("Brand Classification", (r, _) => r.BrandClassification ?? string.Empty),
                ("Chassis No", (r, _) => r.ChassisNo ?? string.Empty),
                ("ODO Reading", (r, _) => r.OdoReading ?? 0m),
                ("Reg. No.", (r, _) => r.RegNo ?? string.Empty),
                ("Vehicle Type", (r, _) => r.VehicleType ?? string.Empty),
                ("Location", (r, _) => r.Location ?? string.Empty),
                ("Location Code", (r, _) => r.LocationCode ?? string.Empty),
                ("Item", (r, _) => r.Item ?? string.Empty),
                ("Description", (r, _) => r.Description ?? string.Empty),
                ("Item Type", (r, _) => r.ItemType ?? string.Empty),
                ("Item Group", (r, _) => r.ItemGroup ?? string.Empty),
                ("Issue Type", (r, _) => r.IssueType ?? string.Empty),
                ("Qty", (r, _) => r.Qty ?? 0m),
                ("Rate", (r, _) => r.Rate ?? 0m),
                ("TxblTotal", (r, _) => r.TxblTotal ?? 0m),
                ("CGST%", (r, _) => r.CgstPercent ?? 0m),
                ("CGST Amt", (r, _) => r.CgstAmt ?? 0m),
                ("SGST%", (r, _) => r.SgstPercent ?? 0m),
                ("SGST Amt", (r, _) => r.SgstAmt ?? 0m),
                ("IGST%", (r, _) => r.IgstPercent ?? 0m),
                ("IGST Amt", (r, _) => r.IgstAmt ?? 0m),
                ("Discount", (r, _) => r.Discount ?? 0m),
                ("Total", (r, _) => r.Total ?? 0m)
                    });
                }

                using var workbook = new XLWorkbook();
                var ws = workbook.Worksheets.Add(isCounter ? "CounterBillReport" : "DealerInvoiceReport");

                for (int c = 0; c < columns.Count; c++)
                {
                    ws.Cell(1, c + 1).Value = columns[c].Header;
                    ws.Cell(1, c + 1).Style.Font.Bold = true;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    var r = list[i];
                    int rowIdx = i + 2;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        var val = columns[c].ValueSelector(r, i);
                        if (val is int iv)
                            ws.Cell(rowIdx, c + 1).Value = iv;
                        else if (val is decimal dv)
                            ws.Cell(rowIdx, c + 1).Value = dv;
                        else
                            ws.Cell(rowIdx, c + 1).Value = val?.ToString() ?? string.Empty;
                    }
                }

                ws.Columns().AdjustToContents();

                using var stream = new MemoryStream();
                workbook.SaveAs(stream);
                var prefix = isCounter ? "CounterBillReport" : "DealerInvoiceReport";
                return File(
                    stream.ToArray(),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"{prefix}_{DateTime.Now:yyyy-MM-dd}.xlsx"
                );
            }
            catch (Exception ex)
            {
                var detail = ex.InnerException?.Message ?? ex.Message;
                return StatusCode(500, new { message = $"ExportExcel error: {detail}" });
            }
        }
    }
}