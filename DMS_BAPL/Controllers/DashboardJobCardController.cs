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
        public sealed class DayRow { public string Date { get; set; } = ""; public int Opened { get; set; } public int Closed { get; set; } public int Mt { get; set; } public int RbBills { get; set; } public decimal RbValue { get; set; } public int CbBills { get; set; } public decimal CbValue { get; set; } }
        public sealed class ComplaintCombo { public string JobType { get; set; } = ""; public string ServiceHead { get; set; } = ""; public string ServiceType { get; set; } = ""; public string Location { get; set; } = ""; public int Count { get; set; } }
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
            /// <summary>24.12.2026 repair bills still at proforma (B2C status "Performa created"), and the status text the list filters on</summary>
            public int RbProforma { get; set; }
            public decimal RbProformaValue { get; set; }
            public string ProformaStatus { get; set; } = "Performa created";
            /// <summary>24.12.2026 B2B: some proforma bills of B2B job cards are DMS repair bills (/repair-bill-list), not JobCardScanner ones</summary>
            public bool ProformaInDms { get; set; }
            /// <summary>24.12.2026 B2B split of the Proforma count: JobCardScanner repair bills / DMS repair bills (job cards)</summary>
            public int RbProformaJcs { get; set; }
            public int RbProformaDms { get; set; }
            /// <summary>24.12.2026 counter bills (/counter-bill) of the same dealers and dates</summary>
            public int CbBills { get; set; }
            public decimal CbValue { get; set; }
            /// <summary>24.12.2026 complaints written on the job cards of the period, by Job Type / Service Head / Service Type / Service Location</summary>
            public int Complaints { get; set; }
            public List<LabelValue> ComplaintsByJobType { get; set; } = new();
            public List<LabelValue> ComplaintsByServiceHead { get; set; } = new();
            public List<LabelValue> ComplaintsByServiceType { get; set; } = new();
            public List<LabelValue> ComplaintsByLocation { get; set; } = new();
            /// <summary>24.12.2026 complaints per Job Type > Service Head > Service Type > Service Location combination (as chosen on the job card)</summary>
            public List<ComplaintCombo> ComplaintCombos { get; set; } = new();
            /// <summary>24.12.2026 job cards created in the period, by Service Head (all heads, most first; Value = closed)</summary>
            public List<LabelValue> JobCardsByServiceHead { get; set; } = new();
            /// <summary>24.12.2026 B2C: job cards by Service Type (shown on the B2C dashboard instead of Service Head)</summary>
            public List<LabelValue> JobCardsByServiceType { get; set; } = new();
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
                    SType = j.ServicetypeNavigation != null ? j.ServicetypeNavigation.ServiceTypeName : null,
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
                // 24.12.2026 job cards by Service Head (Value = closed job cards of that head)
                r.JobCardsByServiceHead = jobRows.GroupBy(x => string.IsNullOrWhiteSpace(x.Head) ? "Not set" : x.Head!.Trim())
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Count(), Value = g.Count(x => x.Closed) })
                    .OrderByDescending(x => x.Count).ToList();
                // 24.12.2026 job cards by Service Type (Value = closed job cards of that type)
                r.JobCardsByServiceType = jobRows.GroupBy(x => string.IsNullOrWhiteSpace(x.SType) ? "Not set" : x.SType!.Trim())
                    .Select(g => new LabelValue { Label = g.Key, Count = g.Count(), Value = g.Count(x => x.Closed) })
                    .OrderByDescending(x => x.Count).ToList();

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
                    b.Id, b.JobId, b.Prefix, b.BillNo, b.BillType, b.RepairbillStatus, b.CreatedDate, b.DealerCode,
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

                // 24.12.2026 proforma = job cards whose repair bill is at "Performa created" (count of job cards, not bills)
                var proforma = rbRows.Where(b => string.Equals((b.RepairbillStatus ?? "").Trim(), "Performa created", StringComparison.OrdinalIgnoreCase)).ToList();
                r.RbProforma = proforma.Select(b => b.JobId).Distinct().Count();
                r.RbProformaValue = Math.Round(proforma.Sum(b => b.Net), 2);

                await CounterBillsAsync(r, dealers, from, to, ct);

                // 24.12.2026 complaints of the period's job cards
                var compRows = await _context.JobCardComplaints.AsNoTracking()
                    .Where(c => jobs.Select(j => j.Id).Contains(c.JobCardHeaderId))
                    .Select(c => new
                    {
                        JobType = c.JobCardHeader.JobtypeNavigation != null ? c.JobCardHeader.JobtypeNavigation.JobTypeName : null,
                        Head = c.JobCardHeader.ServiceheadNavigation != null ? c.JobCardHeader.ServiceheadNavigation.ServiceHeadName : null,
                        SType = c.JobCardHeader.ServicetypeNavigation != null ? c.JobCardHeader.ServicetypeNavigation.ServiceTypeName : null,
                        Loc = c.JobCardHeader.Serviceloc
                    }).ToListAsync(ct);
                var locCodes = compRows.Select(x => x.Loc).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
                var locNames = locCodes.Count == 0 ? new Dictionary<string, string>()
                    : (await _context.LocationMasters.AsNoTracking().Where(l => locCodes.Contains(l.Loccode))
                        .Select(l => new { l.Loccode, l.Locname }).ToListAsync(ct))
                      .GroupBy(l => l.Loccode).ToDictionary(g => g.Key, g => g.First().Locname);
                FillComplaints(r, compRows.Select(x => (x.JobType, x.Head, x.SType,
                    x.Loc != null && locNames.TryGetValue(x.Loc, out var ln) ? ln : x.Loc, 1)));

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
            [FromQuery] string? dealerCode, [FromQuery] string? serviceType = null, CancellationToken ct = default)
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
                // 24.12.2026 dashboard "Job Cards by Service Type" ("Not set" = no service type)
                if (!string.IsNullOrWhiteSpace(serviceType))
                {
                    var stName = serviceType.Trim();
                    jobs = stName.Equals("Not set", StringComparison.OrdinalIgnoreCase)
                        ? jobs.Where(j => j.ServicetypeNavigation == null || j.ServicetypeNavigation.ServiceTypeName == null || j.ServicetypeNavigation.ServiceTypeName.Trim() == "")
                        : jobs.Where(j => j.ServicetypeNavigation != null && j.ServicetypeNavigation.ServiceTypeName != null && j.ServicetypeNavigation.ServiceTypeName.Trim() == stName);
                }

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

                var proformaJobs = new HashSet<string>();   // 24.12.2026 job cards with a proforma bill (JobCardScanner + DMS)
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
                    // 24.12.2026 proforma bills (status containing "proforma" / "performa")
                    // counted per job card; DMS repair bills of B2B job cards (B2BJobCardId) are added after this block
                    var pf = await Q($@"
SELECT UPPER(CONVERT(nvarchar(50), b.JobCardId)), ISNULL(NULLIF(LTRIM(RTRIM(b.Status)),''), 'Draft'), b.TotalAmount
FROM dbo.RepairBillDocs b LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE {RbWhere} AND {DealerFilter} AND (b.Status LIKE '%proforma%' OR b.Status LIKE '%performa%')
  -- 24.12.2026 only job cards NOT billed yet: a job card whose proforma was later billed is not counted
  AND NOT EXISTS (SELECT 1 FROM dbo.RepairBillDocs b2
                  WHERE b2.JobCardId = b.JobCardId AND ISNULL(b2.IsDeleted,0) = 0 AND b2.Status = 'Billed');");
                    foreach (var x in pf) { var id = S(x[0]); if (id != null) proformaJobs.Add(id); }
                    r.RbProformaJcs = proformaJobs.Count;
                    r.RbProformaValue = pf.Sum(x => M(x[2]));
                    if (pf.Count > 0) r.ProformaStatus = S(pf[0][1]) ?? r.ProformaStatus;

                    // 24.12.2026 B2B job cards by Service Head (Value = closed job cards of that head)
                    r.JobCardsByServiceHead = (await Q($@"
SELECT ISNULL(NULLIF(LTRIM(RTRIM(j.BaplServiceHeadName)),''), 'Not set'), COUNT(*),
       SUM(CASE WHEN j.Status = 'Closed' OR j.Status = '{(int)JcsJobCardStatus.Closed}' THEN 1 ELSE 0 END)
FROM dbo.JobCards j LEFT JOIN dbo.Dealers d ON d.Id = j.DealerId
WHERE j.CreatedAt >= @fromUtc AND j.CreatedAt < @toUtc AND {DealerFilter}
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM(j.BaplServiceHeadName)),''), 'Not set');"))
                        .Select(x => new LabelValue { Label = S(x[0]) ?? "Not set", Count = I(x[1]), Value = I(x[2]) })
                        .OrderByDescending(x => x.Count).ToList();

                    // 24.12.2026 complaints of the period's B2B job cards
                    FillComplaints(r, (await Q($@"
SELECT j.BaplJobType, j.BaplServiceHeadName, j.BaplServiceTypeName, j.BaplServiceLocation, COUNT(*)
FROM dbo.JobCardComplaints c
JOIN dbo.JobCards j ON j.Id = c.JobCardId
LEFT JOIN dbo.Dealers d ON d.Id = j.DealerId
WHERE j.CreatedAt >= @fromUtc AND j.CreatedAt < @toUtc AND {DealerFilter}
GROUP BY j.BaplJobType, j.BaplServiceHeadName, j.BaplServiceTypeName, j.BaplServiceLocation;"))
                        .Select(x => (S(x[0]), S(x[1]), S(x[2]), S(x[3]), I(x[4]))));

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
                // 24.12.2026 counter bills are DMS documents (no B2B / B2C split): same figures as the B2C dashboard
                await CounterBillsAsync(r, dealers, from, to, ct);

                // 24.12.2026 proforma bills of B2B job cards made in the DMS repair bill screen (RepairBillHeaders.B2BJobCardId)
                var toExclDms = to.AddDays(1);
                var dmsPf = _context.RepairBillHeaders.AsNoTracking()
                    .Where(b => b.IsDelete != true && b.B2BJobCardId != null && b.RepairbillStatus == "Performa created"
                             && b.CreatedDate >= from && b.CreatedDate < toExclDms
                             // 24.12.2026 not billed yet
                             && !_context.RepairBillHeaders.Any(b2 => b2.IsDelete != true && b2.B2BJobCardId == b.B2BJobCardId && b2.RepairbillStatus == "Billed"));
                if (dealers != null) dmsPf = dmsPf.Where(b => b.DealerCode != null && dealers.Contains(b.DealerCode));
                var dmsPfRows = await dmsPf.Select(b => new { b.B2BJobCardId, Net = b.TotalNetAmount ?? 0 }).ToListAsync(ct);
                r.RbProformaDms = dmsPfRows.Select(x => x.B2BJobCardId).Distinct().Count();
                foreach (var x in dmsPfRows) proformaJobs.Add(x.B2BJobCardId!.Value.ToString().ToUpperInvariant());
                if (dmsPfRows.Count > 0)
                {
                    r.ProformaInDms = true;
                    if (r.RbProformaJcs == 0) r.ProformaStatus = "Performa created";
                    r.RbProformaValue += Math.Round(dmsPfRows.Sum(x => x.Net), 2);
                }
                r.RbProforma = proformaJobs.Count;
                return Ok(r);
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-jobcard b2b failed");
                return StatusCode(500, new { message = "B2B job card dashboard failed: " + ex.GetBaseException().Message });
            }
        }

        /// <summary>24.12.2026 counter bills (/counter-bill): not deleted, by bill date, same dealers</summary>
        private async Task CounterBillsAsync(JcDashboard r, List<string>? dealers, DateTime from, DateTime to, CancellationToken ct)
        {
            var toExcl = to.AddDays(1);
            var q = _context.CounterBillHeaders.AsNoTracking().Where(c => !c.IsDeleted && c.BillDate >= from && c.BillDate < toExcl);
            if (dealers != null) q = q.Where(c => c.DealerCode != null && dealers.Contains(c.DealerCode));
            var rows = await q.Select(c => new { c.BillDate, c.BillAmount }).ToListAsync(ct);
            r.CbBills = rows.Count;
            r.CbValue = Math.Round(rows.Sum(x => x.BillAmount), 2);
            foreach (var g in rows.GroupBy(x => x.BillDate.Date))
            {
                var d = DayOf(r.Daily, g.Key);
                if (d == null) continue;
                d.CbBills += g.Count();
                d.CbValue += Math.Round(g.Sum(x => x.BillAmount), 2);
            }
        }

        /// <summary>24.12.2026 complaints grouped four ways (top 10 each)</summary>
        private static void FillComplaints(JcDashboard r, IEnumerable<(string? JobType, string? Head, string? SType, string? Loc, int N)> rows)
        {
            var list = rows.ToList();
            static string K(string? v) => string.IsNullOrWhiteSpace(v) ? "Not set" : v.Trim();
            List<LabelValue> By(Func<(string? JobType, string? Head, string? SType, string? Loc, int N), string?> key) =>
                list.GroupBy(x => K(key(x))).Select(g => new LabelValue { Label = g.Key, Count = g.Sum(x => x.N) })
                    .OrderByDescending(x => x.Count).Take(10).ToList();
            r.Complaints = list.Sum(x => x.N);
            r.ComplaintsByJobType = By(x => x.JobType);
            r.ComplaintsByServiceHead = By(x => x.Head);
            r.ComplaintsByServiceType = By(x => x.SType);
            r.ComplaintsByLocation = By(x => x.Loc);
            r.ComplaintCombos = list
                .GroupBy(x => (J: K(x.JobType), H: K(x.Head), S: K(x.SType), L: K(x.Loc)))
                .Select(g => new ComplaintCombo { JobType = g.Key.J, ServiceHead = g.Key.H, ServiceType = g.Key.S, Location = g.Key.L, Count = g.Sum(x => x.N) })
                .OrderByDescending(x => x.Count).ThenBy(x => x.JobType).ThenBy(x => x.ServiceHead).Take(15).ToList();
        }

        private static void Add(DbCommand cmd, string name, object? value, DbType type)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name; p.DbType = type; p.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
    }
}
