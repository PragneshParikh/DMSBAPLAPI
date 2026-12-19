// DMS_BAPL\Controllers\DashboardJobCardController.cs
// 19.12.2026 - data for the two Job Card dashboards under Dashboard > Job Card Dashboard:
//
//   GET api/dashboard-jobcard/b2c?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd&dealerCode=A,B   (BAPL DMS database)
//   GET api/dashboard-jobcard/b2b?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd&dealerCode=A,B   (JobCardScanner database)
//
// Both return the same shape (JcDashboard) so one Angular page draws either.
//
// B2C (DMS): JobCardHeader / MaterialTransfer / RepairBillHeader + RepairBillDetail
//   job card date = JobinDate (CreatedDate when empty); Closed = live repair bill "Billed"
//   MT value = Quantity x ItemRate; MT date = CreatedDate; RB date = CreatedDate; RB value = TotalNetAmount
// B2B (JobCardScanner): JobCards / MaterialTransferDocs (+Items) / RepairBillDocs (+Items), linked by JobCardId
//   job card date = CreatedAt (UTC -> IST day); Closed = Status Closed (ClosedAt for the daily trend)
//   MT = not Cancelled, date = TransferDate; RB = not deleted, date = BillDate, value = TotalAmount
// Dealer scope: Admin / SuperAdmin all dealers (or the ones asked for); dealer / BG employee only their own.
using System.Data;
using System.Data.Common;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/dashboard-jobcard")]
    [ApiController]
    public class DashboardJobCardController : ControllerBase
    {
        private static readonly TimeSpan Ist = TimeSpan.FromMinutes(330);
        private static readonly Dictionary<int, string> IssueTypeNames = new() { [1] = "Paid", [2] = "U/W", [3] = "FSC", [4] = "Goodwill", [5] = "FOC" };

        private readonly BapldmsvadContext _context;
        private readonly IServiceProvider _services;
        private readonly ILogger<DashboardJobCardController> _logger;

        public DashboardJobCardController(BapldmsvadContext context, IServiceProvider services, ILogger<DashboardJobCardController> logger)
        {
            _context = context;
            _services = services;
            _logger = logger;
        }

        // ── response shape ───────────────────────────────────────────────────
        public sealed class LabelValue { public string Label { get; set; } = ""; public int Count { get; set; } public decimal Value { get; set; } }
        public sealed class DayRow { public string Date { get; set; } = ""; public int Opened { get; set; } public int Closed { get; set; } public int Mt { get; set; } public int RbBills { get; set; } public decimal RbValue { get; set; } }
        public sealed class BillRow { public string BillNo { get; set; } = ""; public string? Date { get; set; } public string? Party { get; set; } public string? JobCard { get; set; } public string? BillType { get; set; } public string? Status { get; set; } public decimal Amount { get; set; } public string? DealerCode { get; set; } }
        public sealed class JcDashboard
        {
            public string Type { get; set; } = "";
            public string FromDate { get; set; } = "";
            public string ToDate { get; set; } = "";
            public int JobCards { get; set; }
            public int Open { get; set; }
            public int Closed { get; set; }
            /// <summary>job cards (in the range) with a Material Transfer and no Repair Bill yet</summary>
            public int MtPending { get; set; }
            public int MtDocs { get; set; }
            public int MtJobCards { get; set; }
            public decimal MtValue { get; set; }
            public int RbBills { get; set; }
            public int RbBilled { get; set; }
            public decimal RbValue { get; set; }
            public decimal RbTaxable { get; set; }
            public decimal PartsValue { get; set; }
            public decimal LabourValue { get; set; }
            public List<LabelValue> MtByIssueType { get; set; } = new();
            public List<LabelValue> RbByBillType { get; set; } = new();
            public List<LabelValue> RbByStatus { get; set; } = new();
            /// <summary>B2C: job cards by Service Head; B2B: repair bills by party (customer)</summary>
            public List<LabelValue> TopGroups { get; set; } = new();
            public string TopGroupsTitle { get; set; } = "";
            public List<DayRow> Daily { get; set; } = new();
            public List<BillRow> RecentBills { get; set; } = new();
        }

        private List<string>? DealerScope(string? requested)
        {
            if (GetUserInfoFromToken.GetUserGroup(HttpContext))
            {
                var asked = GetUserInfoFromToken.SplitCodes(requested);
                return asked.Count > 0 ? asked : null;
            }
            return GetUserInfoFromToken.SplitCodes(GetUserInfoFromToken.ScopeDealerCode(HttpContext, requested));
        }

        private static (DateTime From, DateTime To) Range(DateTime? fromDate, DateTime? toDate)
        {
            var today = DateTime.Today;
            var from = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date;
            var to = (toDate ?? today).Date;
            return to < from ? (to, from) : (from, to);
        }

        private static List<DayRow> Days(DateTime from, DateTime to)
        {
            var list = new List<DayRow>();
            // one row per day for ranges up to ~3 months, else one per month (Date = yyyy-MM)
            var monthly = (to - from).TotalDays > 92;
            for (var d = monthly ? new DateTime(from.Year, from.Month, 1) : from; d <= to; d = monthly ? d.AddMonths(1) : d.AddDays(1))
                list.Add(new DayRow { Date = monthly ? d.ToString("yyyy-MM") : d.ToString("yyyy-MM-dd") });
            return list;
        }
        private static DayRow? DayOf(List<DayRow> days, DateTime d)
        {
            var monthly = days.Count > 0 && days[0].Date.Length == 7;
            var key = monthly ? d.ToString("yyyy-MM") : d.ToString("yyyy-MM-dd");
            return days.FirstOrDefault(x => x.Date == key);
        }

        // ═════════════════════════════════════════════════════════════════════ B2C
        [HttpGet("b2c")]
        public async Task<IActionResult> B2c([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, [FromQuery] string? dealerCode, CancellationToken ct = default)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });
                var (from, to) = Range(fromDate, toDate);
                var dealers = DealerScope(dealerCode);
                var r = new JcDashboard { Type = "b2c", FromDate = from.ToString("yyyy-MM-dd"), ToDate = to.ToString("yyyy-MM-dd"), Daily = Days(from, to), TopGroupsTitle = "Job Cards by Service Head" };
                if (dealers is { Count: 0 }) return Ok(r);

                var f = DateOnly.FromDateTime(from); var t = DateOnly.FromDateTime(to); var toExcl = to.AddDays(1);

                // ── job cards
                var jobs = _context.JobCardHeaders.AsNoTracking().Where(j => j.IsDelete != true)
                    .Where(j => j.JobinDate != null ? j.JobinDate >= f && j.JobinDate <= t : j.CreatedDate >= from && j.CreatedDate < toExcl);
                if (dealers != null) jobs = jobs.Where(j => j.DealerCode != null && dealers.Contains(j.DealerCode));

                var jobRows = await jobs.Select(j => new
                {
                    Day = j.JobinDate != null ? j.JobinDate.Value.ToDateTime(TimeOnly.MinValue) : j.CreatedDate,
                    Head = j.ServiceheadNavigation != null ? j.ServiceheadNavigation.ServiceHeadName : null,
                    Closed = _context.RepairBillHeaders.Any(b => b.JobId == j.Id && b.IsDelete != true && b.RepairbillStatus == "Billed"),
                    HasRb = _context.RepairBillHeaders.Any(b => b.JobId == j.Id && b.IsDelete != true),
                    HasMt = j.IsMaterialTransfer == true || _context.MaterialTransfers.Any(m => m.JobId == j.Id && !m.IsDelete)
                }).ToListAsync(ct);

                r.JobCards = jobRows.Count;
                r.Closed = jobRows.Count(x => x.Closed);
                r.Open = r.JobCards - r.Closed;
                r.MtPending = jobRows.Count(x => x.HasMt && !x.HasRb);
                foreach (var j in jobRows) { var d = DayOf(r.Daily, j.Day); if (d != null) d.Opened++; }
                r.TopGroups = jobRows.GroupBy(x => string.IsNullOrWhiteSpace(x.Head) ? "Not set" : x.Head!.Trim())
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count).Take(8).ToList();

                // ── material transfers (B2C = linked to a DMS job card)
                var mt = _context.MaterialTransfers.AsNoTracking()
                    .Where(m => !m.IsDelete && m.JobId != null && m.CreatedDate >= from && m.CreatedDate < toExcl);
                if (dealers != null) mt = mt.Where(m => m.DealerCode != null && dealers.Contains(m.DealerCode));
                var mtRows = await mt.Select(m => new { m.JobId, m.MaterialIssueNumber, m.MaterialPrefix, m.IssueType, m.Quantity, m.ItemRate, m.CreatedDate }).ToListAsync(ct);
                r.MtDocs = mtRows.Select(m => $"{m.JobId}|{m.MaterialPrefix}|{m.MaterialIssueNumber}").Distinct().Count();
                r.MtJobCards = mtRows.Select(m => m.JobId).Distinct().Count();
                r.MtValue = Math.Round(mtRows.Sum(m => m.Quantity * m.ItemRate), 2);
                r.MtByIssueType = mtRows.GroupBy(m => IssueTypeNames.TryGetValue(m.IssueType, out var n) ? n : "Other")
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Sum(x => x.Quantity), Value = Math.Round(g.Sum(x => x.Quantity * x.ItemRate), 2) })
                    .OrderByDescending(x => x.Value).ToList();
                foreach (var g in mtRows.GroupBy(m => m.CreatedDate.Date)) { var d = DayOf(r.Daily, g.Key); if (d != null) d.Mt += g.Select(x => x.JobId).Distinct().Count(); }

                // ── repair bills (B2C = linked to a DMS job card)
                var rb = _context.RepairBillHeaders.AsNoTracking()
                    .Where(b => b.IsDelete != true && b.JobId != null && b.CreatedDate >= from && b.CreatedDate < toExcl);
                if (dealers != null) rb = rb.Where(b => b.DealerCode != null && dealers.Contains(b.DealerCode));
                var rbRows = await rb.Select(b => new
                {
                    b.Id, b.Prefix, b.BillNo, b.BillType, b.RepairbillStatus, b.CreatedDate, b.DealerCode,
                    Net = b.TotalNetAmount ?? 0, Taxable = b.TotalTaxableAmount ?? 0,
                    Party = b.CustomerLedger != null ? b.CustomerLedger.LedgerName : null,
                    JobNo = b.Job != null ? (b.Job.Jobprefix ?? "") + (b.Job.JobNo != null ? b.Job.JobNo.ToString() : "") : null
                }).ToListAsync(ct);
                r.RbBills = rbRows.Count;
                r.RbBilled = rbRows.Count(b => b.RepairbillStatus == "Billed");
                r.RbValue = Math.Round(rbRows.Sum(b => b.Net), 2);
                r.RbTaxable = Math.Round(rbRows.Sum(b => b.Taxable), 2);
                r.RbByBillType = rbRows.GroupBy(b => string.IsNullOrWhiteSpace(b.BillType) ? "Not set" : b.BillType.Trim())
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Count(), Value = Math.Round(g.Sum(x => x.Net), 2) }).OrderByDescending(x => x.Value).ToList();
                r.RbByStatus = rbRows.GroupBy(b => string.IsNullOrWhiteSpace(b.RepairbillStatus) ? "Draft" : b.RepairbillStatus!.Trim())
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Count(), Value = Math.Round(g.Sum(x => x.Net), 2) }).OrderByDescending(x => x.Count).ToList();
                foreach (var b in rbRows)
                {
                    if (b.CreatedDate == null) continue;
                    var d = DayOf(r.Daily, b.CreatedDate.Value);
                    if (d == null) continue;
                    d.RbBills++; d.RbValue += b.Net;
                    if (b.RepairbillStatus == "Billed") d.Closed++;
                }
                r.RecentBills = rbRows.OrderByDescending(b => b.CreatedDate).Take(10).Select(b => new BillRow
                {
                    BillNo = $"{b.Prefix}{b.BillNo}", Date = b.CreatedDate?.ToString("yyyy-MM-dd"), Party = b.Party, JobCard = b.JobNo,
                    BillType = b.BillType, Status = b.RepairbillStatus, Amount = b.Net, DealerCode = b.DealerCode
                }).ToList();

                // parts / labour value of those bills
                var ids = rbRows.Select(b => b.Id).ToList();
                if (ids.Count > 0)
                {
                    var split = await _context.RepairBillDetails.AsNoTracking()
                        .Where(x => x.RepairBillId != null && ids.Contains(x.RepairBillId.Value))
                        .GroupBy(x => 1)
                        .Select(g => new { Parts = g.Sum(x => x.PartNetAmount ?? 0), Labour = g.Sum(x => x.LabourNetAmount ?? 0) })
                        .FirstOrDefaultAsync(ct);
                    r.PartsValue = Math.Round(split?.Parts ?? 0, 2);
                    r.LabourValue = Math.Round(split?.Labour ?? 0, 2);
                }
                return Ok(r);
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-jobcard b2c failed");
                return StatusCode(500, new { message = "B2C job card dashboard failed: " + ex.GetBaseException().Message });
            }
        }

        // ═════════════════════════════════════════════════════════════════════ B2C drill-down
        /// <summary>
        /// 19.12.2026 ids of the B2C job cards behind a dashboard count, so /job-card and /material-transfer show
        /// exactly those rows: status = all | open | closed | mtPending (same rules as the cards above).
        /// </summary>
        [HttpGet("b2c-ids")]
        public async Task<IActionResult> B2cIds([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, [FromQuery] string? status,
            [FromQuery] string? dealerCode, CancellationToken ct = default)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });
                var (from, to) = Range(fromDate, toDate);
                var dealers = DealerScope(dealerCode);
                if (dealers is { Count: 0 }) return Ok(new { ids = Array.Empty<int>() });
                var f = DateOnly.FromDateTime(from); var t = DateOnly.FromDateTime(to); var toExcl = to.AddDays(1);

                var jobs = _context.JobCardHeaders.AsNoTracking().Where(j => j.IsDelete != true)
                    .Where(j => j.JobinDate != null ? j.JobinDate >= f && j.JobinDate <= t : j.CreatedDate >= from && j.CreatedDate < toExcl);
                if (dealers != null) jobs = jobs.Where(j => j.DealerCode != null && dealers.Contains(j.DealerCode));

                var rows = jobs.Select(j => new
                {
                    j.Id,
                    Closed = _context.RepairBillHeaders.Any(b => b.JobId == j.Id && b.IsDelete != true && b.RepairbillStatus == "Billed"),
                    HasRb = _context.RepairBillHeaders.Any(b => b.JobId == j.Id && b.IsDelete != true),
                    HasMt = j.IsMaterialTransfer == true || _context.MaterialTransfers.Any(m => m.JobId == j.Id && !m.IsDelete)
                });
                rows = (status ?? "").Trim().ToLowerInvariant() switch
                {
                    "open" => rows.Where(x => !x.Closed),
                    "closed" => rows.Where(x => x.Closed),
                    "mtpending" => rows.Where(x => x.HasMt && !x.HasRb),
                    _ => rows
                };
                var ids = await rows.Select(x => x.Id).ToListAsync(ct);
                return Ok(new { ids });
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-jobcard b2c-ids failed");
                return StatusCode(500, new { message = "Could not load the job cards for this count: " + ex.GetBaseException().Message });
            }
        }

        // ═════════════════════════════════════════════════════════════════════ B2B
        [HttpGet("b2b")]
        public async Task<IActionResult> B2b([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, [FromQuery] string? dealerCode, CancellationToken ct = default)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });
                var (from, to) = Range(fromDate, toDate);
                var dealers = DealerScope(dealerCode);
                var r = new JcDashboard { Type = "b2b", FromDate = from.ToString("yyyy-MM-dd"), ToDate = to.ToString("yyyy-MM-dd"), Daily = Days(from, to), TopGroupsTitle = "Repair Bills by Customer" };
                if (dealers is { Count: 0 }) return Ok(r);

                var jcs = _services.GetService<JobCardScannerDbContext>();
                if (jcs == null) return StatusCode(503, new { message = "JobCardScanner database is not configured on the API server." });

                var fromUtc = from - Ist; var toUtc = to.AddDays(1) - Ist;
                var dealerCsv = dealers == null ? null : string.Join(",", dealers);
                const string DealerFilter = @"(@dealers IS NULL OR EXISTS (SELECT 1 FROM STRING_SPLIT(@dealers, ',') s
                    WHERE LTRIM(RTRIM(s.value)) <> '' AND (LTRIM(RTRIM(s.value)) = d.BaplDmsDealerCode OR LTRIM(RTRIM(s.value)) = d.Code)))";

                var conn = jcs.Database.GetDbConnection();
                var opened = false;
                if (conn.State != ConnectionState.Open) { await conn.OpenAsync(ct); opened = true; }
                try
                {
                    async Task<List<object?[]>> Q(string sql)
                    {
                        await using var cmd = conn.CreateCommand();
                        cmd.CommandText = sql;
                        cmd.CommandTimeout = 120;
                        Add(cmd, "@fromUtc", fromUtc, DbType.DateTime2);
                        Add(cmd, "@toUtc", toUtc, DbType.DateTime2);
                        Add(cmd, "@from", from, DbType.Date);
                        Add(cmd, "@to", to, DbType.Date);
                        Add(cmd, "@dealers", dealerCsv, DbType.String);
                        var list = new List<object?[]>();
                        await using var rd = await cmd.ExecuteReaderAsync(ct);
                        while (await rd.ReadAsync(ct))
                        {
                            var row = new object?[rd.FieldCount];
                            for (var i = 0; i < rd.FieldCount; i++) row[i] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                            list.Add(row);
                        }
                        return list;
                    }
                    static int I(object? v) => v == null ? 0 : Convert.ToInt32(v);
                    static decimal M(object? v) => v == null ? 0 : Math.Round(Convert.ToDecimal(v), 2);
                    static string? S(object? v) => v == null ? null : Convert.ToString(v);

                    // ── job cards (status counts + opened per created day)
                    foreach (var x in await Q($@"
SELECT j.Status, j.CreatedAt, j.ClosedAt,
       CASE WHEN EXISTS (SELECT 1 FROM dbo.MaterialTransferDocs m WHERE m.JobCardId = j.Id AND ISNULL(m.Status,'') <> 'Cancelled')
             AND NOT EXISTS (SELECT 1 FROM dbo.RepairBillDocs b WHERE b.JobCardId = j.Id AND ISNULL(b.IsDeleted,0) = 0) THEN 1 ELSE 0 END
FROM dbo.JobCards j LEFT JOIN dbo.Dealers d ON d.Id = j.DealerId
WHERE j.CreatedAt >= @fromUtc AND j.CreatedAt < @toUtc AND {DealerFilter};"))
                    {
                        // Status is stored as the enum name (JcsJobCardStatus) or its number
                        var st = S(x[0]) ?? "";
                        var closed = st.Equals("Closed", StringComparison.OrdinalIgnoreCase) || st == ((int)JcsJobCardStatus.Closed).ToString();
                        var cancelled = st.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) || st == ((int)JcsJobCardStatus.Cancelled).ToString();
                        r.JobCards++;
                        if (closed) r.Closed++; else if (!cancelled) r.Open++;
                        if (I(x[3]) == 1) r.MtPending++;
                        var day = DayOf(r.Daily, Convert.ToDateTime(x[1]) + Ist); if (day != null) day.Opened++;
                        if (closed && x[2] != null) { var cd = DayOf(r.Daily, Convert.ToDateTime(x[2]) + Ist); if (cd != null) cd.Closed++; }
                    }

                    // ── material transfers
                    var mtTot = (await Q($@"
SELECT COUNT(*), COUNT(DISTINCT m.JobCardId), SUM(m.TotalAmount)
FROM dbo.MaterialTransferDocs m LEFT JOIN dbo.Dealers d ON d.Id = m.DealerId
WHERE m.TransferDate >= @from AND m.TransferDate < DATEADD(day, 1, @to) AND ISNULL(m.Status,'') <> 'Cancelled' AND {DealerFilter};")).FirstOrDefault();
                    r.MtDocs = I(mtTot?[0]); r.MtJobCards = I(mtTot?[1]); r.MtValue = M(mtTot?[2]);
                    r.MtByIssueType = (await Q($@"
SELECT ISNULL(NULLIF(LTRIM(RTRIM(i.IssueType)),''), 'Paid'), SUM(i.Qty), SUM(i.Amount)
FROM dbo.MaterialTransferDocItems i
JOIN dbo.MaterialTransferDocs m ON m.Id = i.MaterialTransferDocId
LEFT JOIN dbo.Dealers d ON d.Id = m.DealerId
WHERE m.TransferDate >= @from AND m.TransferDate < DATEADD(day, 1, @to) AND ISNULL(m.Status,'') <> 'Cancelled' AND {DealerFilter}
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM(i.IssueType)),''), 'Paid');"))
                        .Select(x => new LabelValue { Label = S(x[0]) ?? "Paid", Count = I(x[1]), Value = M(x[2]) }).OrderByDescending(x => x.Value).ToList();
                    foreach (var x in await Q($@"
SELECT m.TransferDate, COUNT(DISTINCT m.JobCardId)
FROM dbo.MaterialTransferDocs m LEFT JOIN dbo.Dealers d ON d.Id = m.DealerId
WHERE m.TransferDate >= @from AND m.TransferDate < DATEADD(day, 1, @to) AND ISNULL(m.Status,'') <> 'Cancelled' AND {DealerFilter}
GROUP BY m.TransferDate;"))
                    { if (x[0] == null) continue; var day = DayOf(r.Daily, Convert.ToDateTime(x[0])); if (day != null) day.Mt += I(x[1]); }

                    // ── repair bills
                    const string RbWhere = "b.BillDate >= @from AND b.BillDate < DATEADD(day, 1, @to) AND ISNULL(b.IsDeleted,0) = 0";
                    var rbTot = (await Q($@"
SELECT COUNT(*), SUM(CASE WHEN b.Status = 'Billed' THEN 1 ELSE 0 END), SUM(b.TotalAmount), SUM(b.TaxableAmount)
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter};")).FirstOrDefault();
                    r.RbBills = I(rbTot?[0]); r.RbBilled = I(rbTot?[1]); r.RbValue = M(rbTot?[2]); r.RbTaxable = M(rbTot?[3]);
                    r.RbByBillType = (await Q($@"
SELECT ISNULL(NULLIF(LTRIM(RTRIM(b.BillType)),''), 'Not set'), COUNT(*), SUM(b.TotalAmount)
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter}
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM(b.BillType)),''), 'Not set');"))
                        .Select(x => new LabelValue { Label = S(x[0]) ?? "Not set", Count = I(x[1]), Value = M(x[2]) }).OrderByDescending(x => x.Value).ToList();
                    r.RbByStatus = (await Q($@"
SELECT ISNULL(NULLIF(LTRIM(RTRIM(b.Status)),''), 'Draft'), COUNT(*), SUM(b.TotalAmount)
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter}
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM(b.Status)),''), 'Draft');"))
                        .Select(x => new LabelValue { Label = S(x[0]) ?? "Draft", Count = I(x[1]), Value = M(x[2]) }).OrderByDescending(x => x.Count).ToList();
                    var split = (await Q($@"
SELECT SUM(CASE WHEN i.ItemType = 'Labour' THEN 0 ELSE i.TotalAmount END), SUM(CASE WHEN i.ItemType = 'Labour' THEN i.TotalAmount ELSE 0 END)
FROM dbo.RepairBillDocItems i
JOIN dbo.RepairBillDocs b ON b.Id = i.RepairBillDocId
LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter};")).FirstOrDefault();
                    r.PartsValue = M(split?[0]); r.LabourValue = M(split?[1]);
                    foreach (var x in await Q($@"
SELECT b.BillDate, COUNT(*), SUM(b.TotalAmount)
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter}
GROUP BY b.BillDate;"))
                    { if (x[0] == null) continue; var day = DayOf(r.Daily, Convert.ToDateTime(x[0])); if (day != null) { day.RbBills += I(x[1]); day.RbValue += M(x[2]); } }
                    r.TopGroups = (await Q($@"
SELECT TOP 8 ISNULL(NULLIF(LTRIM(RTRIM(b.PartyName)),''), 'Not set'), COUNT(*), SUM(b.TotalAmount)
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter}
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM(b.PartyName)),''), 'Not set')
ORDER BY SUM(b.TotalAmount) DESC;"))
                        .Select(x => new LabelValue { Label = S(x[0]) ?? "Not set", Count = I(x[1]), Value = M(x[2]) }).ToList();
                    r.RecentBills = (await Q($@"
SELECT TOP 10 b.BillNumber, b.BillDate, b.PartyName, j.JobCardNumber, b.BillType, b.Status, b.TotalAmount, ISNULL(d.BaplDmsDealerCode, d.Code)
FROM dbo.RepairBillDocs b
LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
LEFT JOIN dbo.JobCards j ON j.Id = b.JobCardId
WHERE {RbWhere} AND {DealerFilter}
ORDER BY b.CreatedAt DESC;"))
                        .Select(x => new BillRow
                        {
                            BillNo = S(x[0]) ?? "", Date = x[1] == null ? null : Convert.ToDateTime(x[1]).ToString("yyyy-MM-dd"),
                            Party = S(x[2]), JobCard = S(x[3]), BillType = S(x[4]), Status = S(x[5]), Amount = M(x[6]), DealerCode = S(x[7])
                        }).ToList();
                }
                finally
                {
                    if (opened) await conn.CloseAsync();
                }
                return Ok(r);
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-jobcard b2b failed");
                return StatusCode(500, new { message = "B2B job card dashboard failed: " + ex.GetBaseException().Message });
            }
        }

        private static void Add(DbCommand cmd, string name, object? value, DbType type)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name; p.DbType = type; p.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
    }
}
