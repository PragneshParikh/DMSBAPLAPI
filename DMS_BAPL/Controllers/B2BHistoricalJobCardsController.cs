using System.Globalization;
using System.Text;
using DMS_BAPL_Data.Helpers;
using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMSBAPLAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class B2BHistoricalJobCardsController : ControllerBase
{
    private readonly BapldmsvadContext _context;
    private readonly IDealerDataScope _dealerDataScope;

    public B2BHistoricalJobCardsController(
        BapldmsvadContext context,
        IDealerDataScope dealerDataScope)
    {
        _context = context;
        _dealerDataScope = dealerDataScope;
    }

    private IQueryable<B2BHistoricalJobCard> BuildQuery(
        string? dealerCode,
        string? status,
        string? searchText,
        DateTime? fromDate,
        DateTime? toDate)
    {
        var query = _context.B2BHistoricalJobCards.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(dealerCode))
        {
            var dc = dealerCode.Trim();
            query = query.Where(x =>
                x.BaplServiceLocationCode != null && x.BaplServiceLocationCode.Trim() == dc);
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status.Trim(), "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLower();
            query = query.Where(x =>
                x.JobCardNumber.ToLower().Contains(term) ||
                (x.BaplManualJobNo != null && x.BaplManualJobNo.ToLower().Contains(term)) ||
                (x.BaplServiceLocation != null && x.BaplServiceLocation.ToLower().Contains(term)) ||
                (x.BaplTechnicianName != null && x.BaplTechnicianName.ToLower().Contains(term)) ||
                (x.AssignedTechnicianName != null && x.AssignedTechnicianName.ToLower().Contains(term)));
        }

        if (fromDate.HasValue)
            query = query.Where(x => x.CreatedAt >= fromDate.Value.Date);

        if (toDate.HasValue)
            query = query.Where(x => x.CreatedAt < toDate.Value.Date.AddDays(1));

        return query;
    }

    [HttpGet("GetList")]
    public async Task<IActionResult> GetList(
        [FromQuery] string? dealerCode = null,
        [FromQuery] string? status = null,
        [FromQuery] string? searchText = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 25)
    {
        try
        {
            pageIndex = pageIndex < 1 ? 1 : pageIndex;
            pageSize = pageSize is < 1 or > 200 ? 25 : pageSize;

            var query = BuildQuery(dealerCode, status, searchText, fromDate, toDate);
            var totalRecords = await query.CountAsync();

            var data = await query
                .OrderByDescending(x => x.CreatedAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new
                {
                    x.Id,
                    x.JobCardNumber,
                    JobNo = !string.IsNullOrWhiteSpace(x.BaplManualJobNo)
                        ? x.BaplManualJobNo
                        : (x.BaplJobNo.HasValue ? x.BaplJobNo.Value.ToString() : string.Empty),
                    DealerCode = x.BaplServiceLocationCode ?? string.Empty,
                    DealerName = x.BaplServiceLocation ?? string.Empty,
                    x.Status,
                    x.ServiceType,
                    x.Source,
                    x.Priority,
                    x.OdometerAtCheckIn,
                    x.ExpectedDeliveryAt,
                    x.ActualDeliveryAt,
                    x.ClosedAt,
                    x.CreatedAt,
                    x.UpdatedAt,
                    x.BaplJobType,
                    x.BaplServiceLocation,
                    x.BaplSupervisorName,
                    x.BaplTechnicianName,
                    x.AssignedTechnicianName,
                    x.BaplServiceHeadName,
                    x.BaplServiceLocationCode,
                    x.BaplJobNo,
                    x.BaplCouponNo,
                    x.CreatedFrom
                })
                .ToListAsync();

            return Ok(new { totalRecords, data });
        }
        catch (Exception ex)
        {
            var detail = ex.InnerException?.Message ?? ex.Message;
            return StatusCode(500, new { message = $"GetList error: {detail}" });
        }
    }

    [HttpGet("ExportExcel")]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] string? dealerCode = null,
        [FromQuery] string? status = null,
        [FromQuery] string? searchText = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null)
    {
        try
        {
            var list = await BuildQuery(dealerCode, status, searchText, fromDate, toDate)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync();

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("B2BHistoricalJobCards");

            var headers = new[]
            {
                "#", "Id", "JobCardNumber", "Location Code", "Location",
                "Status", "ServiceType", "JobType", "Supervisor", "Technician",
                "ServiceHead", "OdometerAtCheckIn", "CreatedAt", "ClosedAt", "CreatedFrom"
            };

            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = headers[c];
                ws.Cell(1, c + 1).Style.Font.Bold = true;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                int row = i + 2;
                ws.Cell(row, 1).Value = i + 1;
                ws.Cell(row, 2).Value = r.Id.ToString();
                ws.Cell(row, 3).Value = r.JobCardNumber;
                ws.Cell(row, 4).Value = r.BaplServiceLocationCode ?? string.Empty;
                ws.Cell(row, 5).Value = r.BaplServiceLocation ?? string.Empty;
                ws.Cell(row, 6).Value = r.Status;
                ws.Cell(row, 7).Value = r.ServiceType;
                ws.Cell(row, 8).Value = r.BaplJobType ?? string.Empty;
                ws.Cell(row, 9).Value = r.BaplSupervisorName ?? string.Empty;
                ws.Cell(row, 10).Value = r.BaplTechnicianName ?? r.AssignedTechnicianName ?? string.Empty;
                ws.Cell(row, 11).Value = r.BaplServiceHeadName ?? string.Empty;
                ws.Cell(row, 12).Value = r.OdometerAtCheckIn;
                ws.Cell(row, 13).Value = r.CreatedAt.ToString("yyyy-MM-dd HH:mm");
                ws.Cell(row, 14).Value = r.ClosedAt?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty;
                ws.Cell(row, 15).Value = r.CreatedFrom;
            }

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"B2BHistoricalJobCards_{DateTime.Now:yyyy-MM-dd}.xlsx"
            );
        }
        catch (Exception ex)
        {
            var detail = ex.InnerException?.Message ?? ex.Message;
            return StatusCode(500, new { message = $"ExportExcel error: {detail}" });
        }
    }

    [HttpPost("ImportExcel")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(268_435_456)]
    public async Task<IActionResult> ImportExcel(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please select a valid Excel or CSV file." });

        try
        {
            var batch = new List<B2BHistoricalJobCard>(500);
            int totalImported = 0;
            int skippedNoId = 0;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

            _context.Database.SetCommandTimeout(300);
            await using var tx = await _context.Database.BeginTransactionAsync();

            async Task FlushBatchAsync()
            {
                if (batch.Count == 0) return;

                var ids = batch.Select(x => x.Id).Where(id => id != Guid.Empty).Distinct().ToList();
                if (ids.Count > 0)
                {
                    await _context.B2BHistoricalJobCards
                        .Where(x => ids.Contains(x.Id))
                        .ExecuteDeleteAsync();
                }

                await _context.B2BHistoricalJobCards.AddRangeAsync(batch);
                await _context.SaveChangesAsync();
                _context.ChangeTracker.Clear();
                totalImported += batch.Count;
                batch.Clear();
            }

            Guid ParseGuid(string? raw) => Guid.TryParse(raw?.Trim(), out var g) ? g : Guid.Empty;
            Guid? ParseNullableGuid(string? raw) => Guid.TryParse(raw?.Trim(), out var g) ? g : null;
            int? ParseInt(string? raw) => int.TryParse(raw?.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
            double ParseDouble(string? raw) => double.TryParse(raw?.Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0d;
            string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

            DateTime? ParseDateTime(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.Contains('#')) return null;
                raw = raw.Trim();
                return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                    ? dt
                    : (DateTime.TryParse(raw, out var fb) ? fb : null);
            }

            B2BHistoricalJobCard? MapRow(Func<string, string?> getByHeader)
            {
                var id = ParseGuid(getByHeader("Id"));
                if (id == Guid.Empty)
                {
                    skippedNoId++;
                    return null;
                }

                var createdAt = ParseDateTime(getByHeader("CreatedAt")) ?? DateTime.UtcNow;
                var updatedAt = ParseDateTime(getByHeader("UpdatedAt")) ?? createdAt;

                return new B2BHistoricalJobCard
                {
                    Id = id,
                    JobCardNumber = NullIfEmpty(getByHeader("JobCardNumber")) ?? string.Empty,
                    DealerId = ParseGuid(getByHeader("DealerId")),
                    VehicleId = ParseGuid(getByHeader("VehicleId")),
                    CustomerId = ParseGuid(getByHeader("CustomerId")),
                    Status = NullIfEmpty(getByHeader("Status")) ?? "Unknown",
                    ServiceType = NullIfEmpty(getByHeader("ServiceType")) ?? "Unknown",
                    Source = NullIfEmpty(getByHeader("Source")) ?? "Unknown",
                    Priority = NullIfEmpty(getByHeader("Priority")) ?? "Normal",
                    CurrentStageId = ParseNullableGuid(getByHeader("CurrentStageId")),
                    ServiceAdvisorId = ParseNullableGuid(getByHeader("ServiceAdvisorId")),
                    AssignedTechnicianId = ParseNullableGuid(getByHeader("AssignedTechnicianId")),
                    OdometerAtCheckIn = ParseDouble(getByHeader("OdometerAtCheckIn")),
                    BatteryLevelAtCheckIn = ParseInt(getByHeader("BatteryLevelAtCheckIn")),
                    ExpectedDeliveryAt = ParseDateTime(getByHeader("ExpectedDeliveryAt")),
                    ActualDeliveryAt = ParseDateTime(getByHeader("ActualDeliveryAt")),
                    ClosedAt = ParseDateTime(getByHeader("ClosedAt")),
                    TrackingToken = NullIfEmpty(getByHeader("TrackingToken")) ?? string.Empty,
                    CustomerConsentNotes = NullIfEmpty(getByHeader("CustomerConsentNotes")),
                    CheckInSignatureUrl = NullIfEmpty(getByHeader("CheckInSignatureUrl")),
                    ErpJobCardId = NullIfEmpty(getByHeader("ErpJobCardId")),
                    CreatedAt = createdAt,
                    UpdatedAt = updatedAt,
                    CreatedById = ParseNullableGuid(getByHeader("CreatedById")),
                    BaplJobType = NullIfEmpty(getByHeader("BaplJobType")),
                    BaplServiceLocation = NullIfEmpty(getByHeader("BaplServiceLocation")),
                    BaplSupervisorName = NullIfEmpty(getByHeader("BaplSupervisorName")),
                    BaplTechnicianName = NullIfEmpty(getByHeader("BaplTechnicianName")),
                    BaplManualJobNo = NullIfEmpty(getByHeader("BaplManualJobNo")),
                    BaplJobTypeId = ParseInt(getByHeader("BaplJobTypeId")),
                    BaplServiceHeadId = ParseInt(getByHeader("BaplServiceHeadId")),
                    BaplServiceHeadName = NullIfEmpty(getByHeader("BaplServiceHeadName")),
                    BaplServiceTypeId = ParseInt(getByHeader("BaplServiceTypeId")),
                    BaplServiceTypeName = NullIfEmpty(getByHeader("BaplServiceTypeName")),
                    BaplServiceLocationCode = NullIfEmpty(getByHeader("BaplServiceLocationCode")),
                    BaplJobCardHeaderId = ParseInt(getByHeader("BaplJobCardHeaderId")),
                    BaplSyncStatus = NullIfEmpty(getByHeader("BaplSyncStatus")),
                    BaplSyncError = NullIfEmpty(getByHeader("BaplSyncError")),
                    BaplJobSourceId = ParseInt(getByHeader("BaplJobSourceId")),
                    BaplJobSourceName = NullIfEmpty(getByHeader("BaplJobSourceName")),
                    AssignedTechnicianName = NullIfEmpty(getByHeader("AssignedTechnicianName")),
                    BaplJobNo = ParseInt(getByHeader("BaplJobNo")),
                    BaplCouponNo = NullIfEmpty(getByHeader("BaplCouponNo")),
                    CreatedFrom = NullIfEmpty(getByHeader("CreatedFrom")) ?? "Portal"
                };
            }

            if (ext == ".csv")
            {
                using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                bool isFirst = true;
                List<string>? cols;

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
                        if (_dealerDataScope.IsRestricted &&
                            !_dealerDataScope.DealerCodes.Contains(
                                rec.BaplServiceLocationCode ?? string.Empty,
                                StringComparer.OrdinalIgnoreCase))
                        {
                            return Forbid();
                        }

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

                using var workbook = new XLWorkbook(stream);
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
                        return cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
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
                        if (_dealerDataScope.IsRestricted &&
                            !_dealerDataScope.DealerCodes.Contains(
                                rec.BaplServiceLocationCode ?? string.Empty,
                                StringComparer.OrdinalIgnoreCase))
                        {
                            return Forbid();
                        }

                        batch.Add(rec);
                        if (batch.Count >= 500)
                            await FlushBatchAsync();
                    }
                }
                await FlushBatchAsync();
            }

            await tx.CommitAsync();
            return Ok(new
            {
                message = $"{totalImported} records imported successfully. (Skipped: {skippedNoId})",
                totalImported,
                skippedNoId
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"Import failed: {ex.InnerException?.Message ?? ex.Message}" });
        }
    }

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
}