using System.Globalization;
using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMSBAPLAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FreeServiceClaimReportController : ControllerBase
    {
        private readonly BapldmsvadContext _context;

        public FreeServiceClaimReportController(BapldmsvadContext context)
        {
            _context = context;
        }

        //[HttpPost("ImportExcel")]
        //public async Task<IActionResult> ImportExcel(IFormFile file)
        //{
        //    if (file == null || file.Length == 0)
        //        return BadRequest(new { message = "Please select a valid Excel file." });

        //    var records = new List<DmsFreeServiceClaimReport>();
        //    var user = User?.Identity?.Name ?? "System";

        //    using var stream = new MemoryStream();
        //    await file.CopyToAsync(stream);
        //    using var workbook = new XLWorkbook(stream);

        //    var ws = workbook.Worksheets.Contains("FreeServiceClaimReport")
        //        ? workbook.Worksheet("FreeServiceClaimReport")
        //        : workbook.Worksheet(1);

        //    var range = ws.RangeUsed();
        //    if (range == null)
        //        return BadRequest(new { message = "Excel sheet is empty." });

        //    var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        //    var headerRow = range.FirstRow();
        //    foreach (var cell in headerRow.Cells())
        //    {
        //        var h = cell.GetString().Trim();
        //        if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
        //            headerMap[h] = cell.Address.ColumnNumber;
        //    }

        //    string GetStr(IXLRangeRow row, string colName) =>
        //        headerMap.TryGetValue(colName, out int idx) ? row.Cell(idx).GetString().Trim() : string.Empty;

        //    string? GetNullableStr(IXLRangeRow row, string colName)
        //    {
        //        var val = GetStr(row, colName);
        //        return string.IsNullOrWhiteSpace(val) ? null : val;
        //    }

        //    DateTime? GetDate(IXLRangeRow row, string colName)
        //    {
        //        if (!headerMap.TryGetValue(colName, out int idx)) return null;
        //        var cell = row.Cell(idx);
        //        if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;

        //        var raw = cell.GetString().Trim();
        //        if (string.IsNullOrWhiteSpace(raw)) return null;

        //        if (DateTime.TryParseExact(raw, new[] { "dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
        //            CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        //            return dt.Date;

        //        return DateTime.TryParse(raw, out var fallback) ? fallback.Date : null;
        //    }

        //    int? GetInt(IXLRangeRow row, string colName)
        //    {
        //        var raw = GetStr(row, colName);
        //        return int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //    }

        //    long? GetLong(IXLRangeRow row, string colName)
        //    {
        //        var raw = GetStr(row, colName);
        //        return long.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //    }

        //    decimal? GetDecimal(IXLRangeRow row, string colName)
        //    {
        //        var raw = GetStr(row, colName);
        //        return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //    }

        //    foreach (var row in range.RowsUsed().Skip(1))
        //    {
        //        var dealerCode = GetNullableStr(row, "Dealer Code");
        //        var claimNo = GetNullableStr(row, "Claim No.");
        //        var chassisNo = GetNullableStr(row, "Chasis Number");

        //        if (dealerCode == null && claimNo == null && chassisNo == null)
        //            continue;

        //        records.Add(new DmsFreeServiceClaimReport
        //        {
        //            CompanyName = GetNullableStr(row, "Company Name"),
        //            DealerCode = dealerCode,
        //            ClaimNo = claimNo,
        //            ClaimDate = GetDate(row, "Claim Date"),
        //            InvoiceNo = GetNullableStr(row, "Invoive No"),
        //            InvoiceDate = GetDate(row, "Invoice Date"),
        //            SupplierName = GetNullableStr(row, "Supplier Name"),
        //            Location = GetNullableStr(row, "Location"),
        //            LocCode = GetNullableStr(row, "LOC Code"),
        //            JobNo = GetInt(row, "Job No"),
        //            JobDate = GetDate(row, "Job Date"),
        //            PartyName = GetNullableStr(row, "Party Name"),
        //            Mobile = GetLong(row, "Mobile"),
        //            RegNo = GetNullableStr(row, "Reg. No"),
        //            ChassisNumber = chassisNo,
        //            MotorNo = GetNullableStr(row, "Motor No"),
        //            Kms = GetInt(row, "KMS"),
        //            CopnNo = GetNullableStr(row, "Copn No"),
        //            Model = GetNullableStr(row, "Model"),
        //            JobHead = GetNullableStr(row, "Job Head"),
        //            JobType = GetNullableStr(row, "Job Type"),
        //            Supervisor = GetNullableStr(row, "Supervisor"),
        //            Technician = GetNullableStr(row, "Technician"),
        //            SaleDate = GetDate(row, "Sale Date"),
        //            DayAfterSaleDate = GetInt(row, "Day After Sale Date"),
        //            ClaimRate = GetDecimal(row, "Claim Rate"),
        //            GstPercent = GetInt(row, "GST %"),
        //            GstAmount = GetDecimal(row, "GST Amount"),
        //            Remarks = GetNullableStr(row, "Remarks"),
        //            CreatedBy = user,
        //            CreatedDate = DateTime.Now
        //        });
        //    }

        //    if (records.Count > 0)
        //    {
        //        await _context.DmsFreeServiceClaimReports.AddRangeAsync(records);
        //        await _context.SaveChangesAsync();
        //    }

        //    return Ok(new { message = $"{records.Count} records imported successfully." });
        //}


        //Comment latest code 11-12-2026
        //[HttpPost("ImportExcel")]
        //public async Task<IActionResult> ImportExcel(IFormFile file)
        //{
        //    if (file == null || file.Length == 0)
        //        return BadRequest(new { message = "Please select a valid Excel file." });

        //    try
        //    {
        //        var records = new List<DmsFreeServiceClaimReport>();
        //        var user = User?.Identity?.Name ?? "System";

        //        using var stream = new MemoryStream();
        //        await file.CopyToAsync(stream);
        //        stream.Position = 0;

        //        using var workbook = new XLWorkbook(stream);
        //        var ws = workbook.Worksheets.Contains("FreeServiceClaimReport")
        //            ? workbook.Worksheet("FreeServiceClaimReport")
        //            : workbook.Worksheet(1);

        //        var range = ws.RangeUsed();
        //        if (range == null)
        //            return BadRequest(new { message = "Excel sheet is empty." });

        //        var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        //        foreach (var cell in range.FirstRow().Cells())
        //        {
        //            var h = cell.GetString().Trim();
        //            if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
        //                headerMap[h] = cell.Address.ColumnNumber;
        //        }

        //        string GetStr(IXLRangeRow row, string colName) =>
        //            headerMap.TryGetValue(colName, out int idx) ? row.Cell(idx).GetString().Trim() : string.Empty;

        //        string? GetNullableStr(IXLRangeRow row, string colName)
        //        {
        //            var val = GetStr(row, colName);
        //            return string.IsNullOrWhiteSpace(val) ? null : val;
        //        }

        //        DateTime? GetDate(IXLRangeRow row, string colName)
        //        {
        //            if (!headerMap.TryGetValue(colName, out int idx)) return null;
        //            var cell = row.Cell(idx);
        //            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;

        //            var raw = cell.GetString().Trim();
        //            if (string.IsNullOrWhiteSpace(raw)) return null;

        //            if (DateTime.TryParseExact(raw, new[] { "dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
        //                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        //                return dt.Date;

        //            return DateTime.TryParse(raw, out var fallback) ? fallback.Date : null;
        //        }

        //        int? GetInt(IXLRangeRow row, string colName)
        //        {
        //            var raw = GetStr(row, colName);
        //            return int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //        }

        //        long? GetLong(IXLRangeRow row, string colName)
        //        {
        //            var raw = GetStr(row, colName);
        //            return long.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //        }

        //        decimal? GetDecimal(IXLRangeRow row, string colName)
        //        {
        //            var raw = GetStr(row, colName);
        //            return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        //        }

        //        foreach (var row in range.RowsUsed().Skip(1))
        //        {
        //            var dealerCode = GetNullableStr(row, "Dealer Code");
        //            var claimNo = GetNullableStr(row, "Claim No.");
        //            var chassisNo = GetNullableStr(row, "Chasis Number");

        //            if (dealerCode == null && claimNo == null && chassisNo == null)
        //                continue;

        //            records.Add(new DmsFreeServiceClaimReport
        //            {
        //                CompanyName = GetNullableStr(row, "Company Name"),
        //                DealerCode = dealerCode,
        //                ClaimNo = claimNo,
        //                ClaimDate = GetDate(row, "Claim Date"),
        //                InvoiceNo = GetNullableStr(row, "Invoive No"),
        //                InvoiceDate = GetDate(row, "Invoice Date"),
        //                SupplierName = GetNullableStr(row, "Supplier Name"),
        //                Location = GetNullableStr(row, "Location"),
        //                LocCode = GetNullableStr(row, "LOC Code"),
        //                JobNo = GetInt(row, "Job No"),
        //                JobDate = GetDate(row, "Job Date"),
        //                PartyName = GetNullableStr(row, "Party Name"),
        //                Mobile = GetLong(row, "Mobile"),
        //                RegNo = GetNullableStr(row, "Reg. No"),
        //                ChassisNumber = chassisNo,
        //                MotorNo = GetNullableStr(row, "Motor No"),
        //                Kms = GetInt(row, "KMS"),
        //                CopnNo = GetNullableStr(row, "Copn No"),
        //                Model = GetNullableStr(row, "Model"),
        //                JobHead = GetNullableStr(row, "Job Head"),
        //                JobType = GetNullableStr(row, "Job Type"),
        //                Supervisor = GetNullableStr(row, "Supervisor"),
        //                Technician = GetNullableStr(row, "Technician"),
        //                SaleDate = GetDate(row, "Sale Date"),
        //                DayAfterSaleDate = GetInt(row, "Day After Sale Date"),
        //                ClaimRate = GetDecimal(row, "Claim Rate"),
        //                GstPercent = GetInt(row, "GST %"),
        //                GstAmount = GetDecimal(row, "GST Amount"),
        //                Remarks = GetNullableStr(row, "Remarks"),
        //                CreatedBy = user,
        //                CreatedDate = DateTime.Now
        //            });
        //        }

        //        const int batchSize = 500;
        //        for (int i = 0; i < records.Count; i += batchSize)
        //        {
        //            var batch = records.Skip(i).Take(batchSize).ToList();
        //            await _context.DmsFreeServiceClaimReports.AddRangeAsync(batch);
        //            await _context.SaveChangesAsync();
        //            _context.ChangeTracker.Clear();
        //        }

        //        return Ok(new { message = $"{records.Count} records imported successfully." });
        //    }
        //    catch (Exception ex)
        //    {
        //        var detail = ex.InnerException?.Message ?? ex.Message;
        //        return StatusCode(500, new { message = $"Import failed: {detail}" });
        //    }
        //}


        [HttpPost("ImportExcel")]
        public async Task<IActionResult> ImportExcel(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { message = "Please select a valid Excel file." });

            try
            {
                var records = new List<DmsFreeServiceClaimReport>();
                var user = User?.Identity?.Name ?? "System";

                using var stream = new MemoryStream();
                await file.CopyToAsync(stream);
                stream.Position = 0;

                using var workbook = new XLWorkbook(stream);
                var ws = workbook.Worksheets.Contains("FreeServiceClaimReport")
                    ? workbook.Worksheet("FreeServiceClaimReport")
                    : workbook.Worksheet(1);

                var range = ws.RangeUsed();
                if (range == null)
                    return BadRequest(new { message = "Excel sheet is empty." });

                var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var cell in range.FirstRow().Cells())
                {
                    var h = cell.GetString().Trim();
                    if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
                        headerMap[h] = cell.Address.ColumnNumber;
                }

                var missing = new[] { "Dealer Code", "Job No", "Job Date", "Chasis Number" }
                    .Where(h => !headerMap.ContainsKey(h)).ToList();
                if (missing.Count > 0)
                    return BadRequest(new { message = $"Columns missing: {string.Join(", ", missing)}" });

                string GetStr(IXLRangeRow row, string col) =>
                    headerMap.TryGetValue(col, out int idx) ? row.Cell(idx).GetString().Trim() : string.Empty;

                string? Str(IXLRangeRow row, string col)
                {
                    var v = GetStr(row, col);
                    return string.IsNullOrWhiteSpace(v) ? null : v;
                }

                DateTime? Date(IXLRangeRow row, string col)
                {
                    if (!headerMap.TryGetValue(col, out int idx)) return null;
                    var cell = row.Cell(idx);
                    if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;

                    var raw = cell.GetString().Trim();
                    if (string.IsNullOrWhiteSpace(raw)) return null;

                    if (DateTime.TryParseExact(raw, new[] { "dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        return dt.Date;

                    return DateTime.TryParse(raw, out var fb) ? fb.Date : null;
                }

                int? Int(IXLRangeRow row, string col) =>
                    int.TryParse(GetStr(row, col), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

                long? Long(IXLRangeRow row, string col) =>
                    long.TryParse(GetStr(row, col), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

                decimal? Dec(IXLRangeRow row, string col) =>
                    decimal.TryParse(GetStr(row, col), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

                foreach (var row in range.RowsUsed().Skip(1))
                {
                    var dealerCode = Str(row, "Dealer Code");
                    var claimNo = Str(row, "Claim No.");
                    var chassisNo = Str(row, "Chasis Number");

                    if (dealerCode == null && claimNo == null && chassisNo == null)
                        continue;

                    records.Add(new DmsFreeServiceClaimReport
                    {
                        CompanyName = Str(row, "Company Name"),
                        DealerCode = dealerCode,
                        ClaimNo = claimNo,
                        ClaimDate = Date(row, "Claim Date"),
                        InvoiceNo = Str(row, "Invoive No"),
                        InvoiceDate = Date(row, "Invoice Date"),
                        SupplierName = Str(row, "Supplier Name"),
                        Location = Str(row, "Location"),
                        LocCode = Str(row, "LOC Code"),
                        JobNo = Int(row, "Job No"),
                        JobDate = Date(row, "Job Date"),
                        PartyName = Str(row, "Party Name"),
                        Mobile = Long(row, "Mobile"),
                        RegNo = Str(row, "Reg. No"),
                        ChassisNumber = chassisNo,
                        MotorNo = Str(row, "Motor No"),
                        Kms = Int(row, "KMS"),
                        CopnNo = Str(row, "Copn No"),
                        Model = Str(row, "Model"),
                        JobHead = Str(row, "Job Head"),
                        JobType = Str(row, "Job Type"),
                        Supervisor = Str(row, "Supervisor"),
                        Technician = Str(row, "Technician"),
                        SaleDate = Date(row, "Sale Date"),
                        DayAfterSaleDate = Int(row, "Day After Sale Date"),
                        ClaimRate = Dec(row, "Claim Rate"),
                        GstPercent = Int(row, "GST %"),
                        GstAmount = Dec(row, "GST Amount"),
                        Remarks = Str(row, "Remarks"),
                        CreatedBy = user,
                        CreatedDate = DateTime.Now
                    });
                }

                records = records
                    .GroupBy(x => (x.DealerCode, x.JobNo, x.JobDate, x.ChassisNumber))
                    .Select(g => g.Last())
                    .ToList();

                _context.Database.SetCommandTimeout(300);
                await using var tx = await _context.Database.BeginTransactionAsync();

                foreach (var batch in records.Chunk(500))
                {
                    // aadhich aslela record kadha
                    foreach (var r in batch)
                    {
                        await _context.DmsFreeServiceClaimReports
                            .Where(x => x.DealerCode == r.DealerCode && x.JobNo == r.JobNo &&
                                        x.JobDate == r.JobDate && x.ChassisNumber == r.ChassisNumber)
                            .ExecuteDeleteAsync();
                    }

                    await _context.DmsFreeServiceClaimReports.AddRangeAsync(batch);
                    await _context.SaveChangesAsync();
                    _context.ChangeTracker.Clear();
                }

                await tx.CommitAsync();

                return Ok(new { message = $"{records.Count} records imported successfully." });
            }
            catch (Exception ex)
            {
                var detail = ex.InnerException?.Message ?? ex.Message;
                return StatusCode(500, new { message = $"Import failed: {detail}" });
            }
        }

        [HttpGet("GetList")]
        public async Task<IActionResult> GetList(
         string? dealerCode,
         string? claimNo,
         string? chassisNumber,
         DateTime? fromDate,
         DateTime? toDate,
         int pageNumber = 1,
         int pageSize = 25)
        {
            var query = BuildFilteredQuery(dealerCode, claimNo, chassisNumber, fromDate, toDate);

            var totalCount = await query.CountAsync();
            var data = await query
                .OrderBy(x => x.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return Ok(new { totalCount, data });
        }

        private IQueryable<DmsFreeServiceClaimReport> BuildFilteredQuery(
            string? dealerCode,
            string? claimNo,
            string? chassisNumber,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = _context.DmsFreeServiceClaimReports.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(dealerCode))
            {
                var dc = dealerCode.Trim();
                query = query.Where(x => x.DealerCode != null && x.DealerCode.Trim() == dc);
            }

            if (!string.IsNullOrWhiteSpace(claimNo))
                query = query.Where(x => x.ClaimNo != null && x.ClaimNo.Contains(claimNo.Trim()));

            if (!string.IsNullOrWhiteSpace(chassisNumber))
                query = query.Where(x => x.ChassisNumber != null && x.ChassisNumber.Contains(chassisNumber.Trim()));

            if (fromDate.HasValue)
                query = query.Where(x => x.ClaimDate >= fromDate.Value.Date);

            if (toDate.HasValue)
                query = query.Where(x => x.ClaimDate <= toDate.Value.Date);

            return query;
        }

        [HttpGet("ExportExcel")]
        public async Task<IActionResult> ExportExcel(
        string? dealerCode,
        string? claimNo,
        string? chassisNumber,
        string? search,
        DateTime? fromDate,
        DateTime? toDate)
        {
            var query = _context.DmsFreeServiceClaimReports.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(dealerCode))
            {
                var dc = dealerCode.Trim();
                query = query.Where(x => x.DealerCode != null && x.DealerCode.Trim() == dc);
            }

            if (!string.IsNullOrWhiteSpace(claimNo))
                query = query.Where(x => x.ClaimNo != null && x.ClaimNo.Contains(claimNo.Trim()));

            if (!string.IsNullOrWhiteSpace(chassisNumber))
                query = query.Where(x => x.ChassisNumber != null && x.ChassisNumber.Contains(chassisNumber.Trim()));

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                query = query.Where(x =>
                    (x.ClaimNo != null && x.ClaimNo.Contains(s)) ||
                    (x.ChassisNumber != null && x.ChassisNumber.Contains(s)) ||
                    (x.PartyName != null && x.PartyName.Contains(s)) ||
                    (x.Model != null && x.Model.Contains(s)) ||
                    (x.DealerCode != null && x.DealerCode.Contains(s)));
            }

            if (fromDate.HasValue)
                query = query.Where(x => x.ClaimDate >= fromDate.Value.Date);

            if (toDate.HasValue)
                query = query.Where(x => x.ClaimDate <= toDate.Value.Date);

            var list = await query.OrderBy(x => x.Id).ToListAsync();

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("FreeServiceClaimReport");

            string[] headers =
            [
                "Company Name", "Dealer Code", "Claim No.", "Claim Date", "Invoive No", "Invoice Date",
        "Supplier Name", "Location", "LOC Code", "Job No", "Job Date", "Party Name", "Mobile",
        "Reg. No", "Chasis Number", "Motor No", "KMS", "Copn No", "Model", "Job Head", "Job Type",
        "Supervisor", "Technician", "Sale Date", "Day After Sale Date", "Claim Rate", "GST %",
        "GST Amount", "Remarks"
            ];

            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = headers[c];
                ws.Cell(1, c + 1).Style.Font.Bold = true;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                int rowIdx = i + 2;
                ws.Cell(rowIdx, 1).Value = r.CompanyName ?? string.Empty;
                ws.Cell(rowIdx, 2).Value = r.DealerCode ?? string.Empty;
                ws.Cell(rowIdx, 3).Value = r.ClaimNo ?? string.Empty;
                ws.Cell(rowIdx, 4).Value = r.ClaimDate?.ToString("dd-MM-yyyy") ?? string.Empty;
                ws.Cell(rowIdx, 5).Value = r.InvoiceNo ?? string.Empty;
                ws.Cell(rowIdx, 6).Value = r.InvoiceDate?.ToString("dd-MM-yyyy") ?? string.Empty;
                ws.Cell(rowIdx, 7).Value = r.SupplierName ?? string.Empty;
                ws.Cell(rowIdx, 8).Value = r.Location ?? string.Empty;
                ws.Cell(rowIdx, 9).Value = r.LocCode ?? string.Empty;
                ws.Cell(rowIdx, 10).Value = r.JobNo?.ToString() ?? string.Empty;
                ws.Cell(rowIdx, 11).Value = r.JobDate?.ToString("dd-MM-yyyy") ?? string.Empty;
                ws.Cell(rowIdx, 12).Value = r.PartyName ?? string.Empty;
                ws.Cell(rowIdx, 13).Value = r.Mobile?.ToString() ?? string.Empty;
                ws.Cell(rowIdx, 14).Value = r.RegNo ?? string.Empty;
                ws.Cell(rowIdx, 15).Value = r.ChassisNumber ?? string.Empty;
                ws.Cell(rowIdx, 16).Value = r.MotorNo ?? string.Empty;
                ws.Cell(rowIdx, 17).Value = r.Kms?.ToString() ?? string.Empty;
                ws.Cell(rowIdx, 18).Value = r.CopnNo ?? string.Empty;
                ws.Cell(rowIdx, 19).Value = r.Model ?? string.Empty;
                ws.Cell(rowIdx, 20).Value = r.JobHead ?? string.Empty;
                ws.Cell(rowIdx, 21).Value = r.JobType ?? string.Empty;
                ws.Cell(rowIdx, 22).Value = r.Supervisor ?? string.Empty;
                ws.Cell(rowIdx, 23).Value = r.Technician ?? string.Empty;
                ws.Cell(rowIdx, 24).Value = r.SaleDate?.ToString("dd-MM-yyyy") ?? string.Empty;
                ws.Cell(rowIdx, 25).Value = r.DayAfterSaleDate?.ToString() ?? string.Empty;
                ws.Cell(rowIdx, 26).Value = r.ClaimRate ?? 0m;
                ws.Cell(rowIdx, 27).Value = r.GstPercent ?? 0;
                ws.Cell(rowIdx, 28).Value = r.GstAmount ?? 0m;
                ws.Cell(rowIdx, 29).Value = r.Remarks ?? string.Empty;
            }

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"FreeServiceClaimReport_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }


    }
}