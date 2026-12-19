// DMS_BAPL\Controllers\DashboardWorkshopController.cs
// 19.12.2026 - job-card figures for the Workshop dashboards (Overview in the WorkShop tab, /workshop-analytics).
//
//   GET api/dashboard-workshop/summary?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd&dealerCode=A,B
//
// Sources and definitions (same rules the job card pages use):
//   Historical : dbo.DMS_ZeroHoursJobData (/historical-zero-hours-job-data), JobDate in the range
//   B2C        : JobCardHeader (/job-card), not deleted; date = JobinDate (CreatedDate when JobinDate is empty)
//                Closed = a live repair bill with RepairbillStatus "Billed"; Open = every other job card
//   B2B        : JobCardScanner JobCards (/b2bjobcards); date = CreatedAt (IST day)
//                Closed = Status Closed; Open = not Closed and not Cancelled
//   MT pending : job card created in the range that has a Material Transfer and no live repair bill yet
// Dealer scope: Admin / SuperAdmin all dealers (or the ones asked for); dealer / BG employee only their own.
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/dashboard-workshop")]
    [ApiController]
    public class DashboardWorkshopController : ControllerBase
    {
        private static readonly TimeSpan Ist = TimeSpan.FromMinutes(330);

        private readonly BapldmsvadContext _context;
        private readonly IServiceProvider _services;
        private readonly ILogger<DashboardWorkshopController> _logger;

        public DashboardWorkshopController(BapldmsvadContext context, IServiceProvider services, ILogger<DashboardWorkshopController> logger)
        {
            _context = context;
            _services = services;
            _logger = logger;
        }

        /// <summary>null = admin (all dealers); empty list = nothing allowed</summary>
        private List<string>? DealerScope(string? requested)
        {
            if (GetUserInfoFromToken.GetUserGroup(HttpContext))
            {
                var asked = GetUserInfoFromToken.SplitCodes(requested);
                return asked.Count > 0 ? asked : null;
            }
            return GetUserInfoFromToken.SplitCodes(GetUserInfoFromToken.ScopeDealerCode(HttpContext, requested));
        }

        public sealed class JcCounts
        {
            public int Total { get; set; }
            public int Open { get; set; }
            public int Closed { get; set; }
            public int MtPending { get; set; }
        }

        [HttpGet("summary")]
        public async Task<IActionResult> Summary([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, [FromQuery] string? dealerCode,
            CancellationToken ct = default)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });

                var today = DateTime.Today;
                var from = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date;
                var to = (toDate ?? today).Date;
                if (to < from) (from, to) = (to, from);
                var dealers = DealerScope(dealerCode);
                var monthFrom = new DateTime(today.Year, today.Month, 1);

                var (historical, historicalB2b) = await HistoricalCount(dealers, from, to, ct);
                var b2c = await B2cCounts(dealers, from, to, ct);
                var b2cMonth = (await B2cCounts(dealers, monthFrom, today, ct)).Total;

                JcCounts? b2b = null;
                int? b2bMonth = null;
                string? b2bError = null;
                try
                {
                    b2b = await B2bCounts(dealers, from, to, ct);
                    b2bMonth = (await B2bCounts(dealers, monthFrom, today, ct))?.Total;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "dashboard-workshop: B2B job cards (JobCardScanner) not available");
                    b2bError = "B2B job cards could not be loaded: " + ex.GetBaseException().Message;
                }

                return Ok(new
                {
                    fromDate = from.ToString("yyyy-MM-dd"),
                    toDate = to.ToString("yyyy-MM-dd"),
                    historical,
                    // 19.12.2026 historical split: Job Category containing "B2B" = B2B, everything else = B2C
                    historicalB2b,
                    historicalB2c = historical - historicalB2b,
                    b2c,
                    b2b,
                    b2bError,
                    currentMonth = new { b2c = b2cMonth, b2b = b2bMonth },
                    total = b2c.Total + (b2b?.Total ?? 0),
                    open = b2c.Open + (b2b?.Open ?? 0),
                    closed = b2c.Closed + (b2b?.Closed ?? 0),
                    mtPending = b2c.MtPending + (b2b?.MtPending ?? 0)
                });
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-workshop summary failed");
                return StatusCode(500, new { message = "Workshop dashboard failed: " + ex.GetBaseException().Message });
            }
        }

        // ─────────────────────────────────────────────────────────── monthly (financial year Apr..Mar)
        /// <summary>
        /// GET api/dashboard-workshop/monthly?fy=2026&amp;source=all|current|historical&amp;dealerCode=
        /// Job cards per month of FY fy (Apr fy - Mar fy+1) and of the FY before.
        /// source: all = historical + B2C + B2B (default), current = B2C + B2B, historical = Zero Hours Job Data.
        /// </summary>
        [HttpGet("monthly")]
        public async Task<IActionResult> Monthly([FromQuery] int? fy, [FromQuery] string? source, [FromQuery] string? dealerCode,
            CancellationToken ct = default)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });
                var today = DateTime.Today;
                var y = fy is >= 2000 and <= 2100 ? fy.Value : (today.Month >= 4 ? today.Year : today.Year - 1);
                var src = (source ?? "all").Trim().ToLowerInvariant();
                var dealers = DealerScope(dealerCode);
                var from = new DateTime(y - 1, 4, 1);
                var to = new DateTime(y + 1, 3, 31);
                var counts = new Dictionary<(int Y, int M), int>();
                void Add(int yy, int mm, int n) { counts[(yy, mm)] = (counts.TryGetValue((yy, mm), out var c) ? c : 0) + n; }
                string? b2bError = null;

                if (dealers is not { Count: 0 })
                {
                    if (src is "all" or "historical")
                    {
                        var f = DateOnly.FromDateTime(from); var t = DateOnly.FromDateTime(to);
                        var hq = _context.DmsZeroHoursJobData.AsNoTracking().Where(x => x.JobDate >= f && x.JobDate <= t);
                        if (dealers != null) hq = hq.Where(x => x.DealerCode != null && dealers.Contains(x.DealerCode));
                        foreach (var r in await hq.GroupBy(x => new { x.JobDate!.Value.Year, x.JobDate!.Value.Month })
                                     .Select(g => new { g.Key.Year, g.Key.Month, N = g.Count() }).ToListAsync(ct))
                            Add(r.Year, r.Month, r.N);
                    }
                    if (src is "all" or "current")
                    {
                        var f = DateOnly.FromDateTime(from); var t = DateOnly.FromDateTime(to);
                        var jq = _context.JobCardHeaders.AsNoTracking().Where(j => j.IsDelete != true);
                        if (dealers != null) jq = jq.Where(j => j.DealerCode != null && dealers.Contains(j.DealerCode));
                        foreach (var r in await jq.Where(j => j.JobinDate != null && j.JobinDate >= f && j.JobinDate <= t)
                                     .GroupBy(j => new { j.JobinDate!.Value.Year, j.JobinDate!.Value.Month })
                                     .Select(g => new { g.Key.Year, g.Key.Month, N = g.Count() }).ToListAsync(ct))
                            Add(r.Year, r.Month, r.N);
                        var toExcl = to.AddDays(1);
                        foreach (var r in await jq.Where(j => j.JobinDate == null && j.CreatedDate >= from && j.CreatedDate < toExcl)
                                     .GroupBy(j => new { j.CreatedDate.Year, j.CreatedDate.Month })
                                     .Select(g => new { g.Key.Year, g.Key.Month, N = g.Count() }).ToListAsync(ct))
                            Add(r.Year, r.Month, r.N);

                        try
                        {
                            var jcs = _services.GetService<JobCardScannerDbContext>();
                            if (jcs != null)
                            {
                                var fromUtc = from - Ist; var toUtc = toExcl - Ist;
                                var bq = jcs.JobCards.AsNoTracking().Where(j => j.CreatedAt >= fromUtc && j.CreatedAt < toUtc);
                                if (dealers != null)
                                    bq = bq.Where(j => j.Dealer != null &&
                                        ((j.Dealer.BaplDmsDealerCode != null && dealers.Contains(j.Dealer.BaplDmsDealerCode)) || dealers.Contains(j.Dealer.Code)));
                                foreach (var d in await bq.Select(j => j.CreatedAt).ToListAsync(ct))
                                {
                                    var ist = d + Ist;
                                    Add(ist.Year, ist.Month, 1);
                                }
                            }
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            _logger.LogWarning(ex, "dashboard-workshop monthly: B2B job cards not available");
                            b2bError = "B2B job cards could not be loaded: " + ex.GetBaseException().Message;
                        }
                    }
                }

                int[] FyMonths(int start) => Enumerable.Range(0, 12).Select(i =>
                {
                    var cy = i < 9 ? start : start + 1;
                    var cm = i < 9 ? i + 4 : i - 8;
                    return counts.TryGetValue((cy, cm), out var c) ? c : 0;
                }).ToArray();

                return Ok(new { source = src, fy = true, year = y, months = FyMonths(y), previousYear = y - 1, previousMonths = FyMonths(y - 1), b2bError });
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "dashboard-workshop monthly failed");
                return StatusCode(500, new { message = "Workshop monthly failed: " + ex.GetBaseException().Message });
            }
        }

        // ── historical (DMS_ZeroHoursJobData) ────────────────────────────────
        private async Task<(int Total, int B2b)> HistoricalCount(List<string>? dealers, DateTime from, DateTime to, CancellationToken ct)
        {
            if (dealers is { Count: 0 }) return (0, 0);
            var f = DateOnly.FromDateTime(from);
            var t = DateOnly.FromDateTime(to);
            var q = _context.DmsZeroHoursJobData.AsNoTracking().Where(x => x.JobDate >= f && x.JobDate <= t);
            if (dealers != null) q = q.Where(x => x.DealerCode != null && dealers.Contains(x.DealerCode));
            var rows = await q.GroupBy(x => x.JobCategory != null && x.JobCategory.Contains("B2B"))
                .Select(g => new { IsB2b = g.Key, N = g.Count() })
                .ToListAsync(ct);
            return (rows.Sum(r => r.N), rows.Where(r => r.IsB2b).Sum(r => r.N));
        }

        // ── B2C (JobCardHeader) ──────────────────────────────────────────────
        private async Task<JcCounts> B2cCounts(List<string>? dealers, DateTime from, DateTime to, CancellationToken ct)
        {
            if (dealers is { Count: 0 }) return new JcCounts();
            var f = DateOnly.FromDateTime(from);
            var t = DateOnly.FromDateTime(to);
            var toExcl = to.AddDays(1);

            var jobs = _context.JobCardHeaders.AsNoTracking()
                .Where(j => j.IsDelete != true)
                .Where(j => j.JobinDate != null
                    ? j.JobinDate >= f && j.JobinDate <= t
                    : j.CreatedDate >= from && j.CreatedDate < toExcl);
            if (dealers != null) jobs = jobs.Where(j => j.DealerCode != null && dealers.Contains(j.DealerCode));

            var rows = await jobs
                .Select(j => new
                {
                    Closed = _context.RepairBillHeaders.Any(r => r.JobId == j.Id && r.IsDelete != true && r.RepairbillStatus == "Billed"),
                    HasRb = _context.RepairBillHeaders.Any(r => r.JobId == j.Id && r.IsDelete != true),
                    HasMt = j.IsMaterialTransfer == true || _context.MaterialTransfers.Any(m => m.JobId == j.Id && !m.IsDelete)
                })
                .GroupBy(x => new { x.Closed, MtPending = x.HasMt && !x.HasRb })
                .Select(g => new { g.Key.Closed, g.Key.MtPending, N = g.Count() })
                .ToListAsync(ct);

            return new JcCounts
            {
                Total = rows.Sum(r => r.N),
                Closed = rows.Where(r => r.Closed).Sum(r => r.N),
                Open = rows.Where(r => !r.Closed).Sum(r => r.N),
                MtPending = rows.Where(r => r.MtPending).Sum(r => r.N)
            };
        }

        /// <summary>B2B job cards (CreatedAt in [fromUtc, toUtc)) with a Material Transfer and no Repair Bill - JobCardScanner DB</summary>
        private static async Task<int> B2bMtPendingAsync(JobCardScannerDbContext jcs, List<string>? dealers, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
        {
            var sql = @"
SELECT COUNT(*)
FROM dbo.JobCards j
LEFT JOIN dbo.Dealers d ON d.Id = j.DealerId
WHERE j.CreatedAt >= @from AND j.CreatedAt < @to
  AND (@dealers IS NULL OR EXISTS (SELECT 1 FROM STRING_SPLIT(@dealers, ',') s
                                   WHERE LTRIM(RTRIM(s.value)) <> ''
                                     AND (LTRIM(RTRIM(s.value)) = d.BaplDmsDealerCode OR LTRIM(RTRIM(s.value)) = d.Code)))
  AND EXISTS (SELECT 1 FROM dbo.MaterialTransferDocs m
              WHERE m.JobCardId = j.Id AND ISNULL(m.Status, '') <> 'Cancelled')
  AND NOT EXISTS (SELECT 1 FROM dbo.RepairBillDocs r
                  WHERE r.JobCardId = j.Id AND ISNULL(r.IsDeleted, 0) = 0);";
            var conn = jcs.Database.GetDbConnection();
            var opened = false;
            if (conn.State != System.Data.ConnectionState.Open) { await conn.OpenAsync(ct); opened = true; }
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                cmd.CommandTimeout = 120;
                void P(string name, object? value, System.Data.DbType type)
                {
                    var p = cmd.CreateParameter();
                    p.ParameterName = name; p.DbType = type; p.Value = value ?? DBNull.Value;
                    cmd.Parameters.Add(p);
                }
                P("@from", fromUtc, System.Data.DbType.DateTime2);
                P("@to", toUtc, System.Data.DbType.DateTime2);
                P("@dealers", dealers == null ? null : string.Join(",", dealers), System.Data.DbType.String);
                var result = await cmd.ExecuteScalarAsync(ct);
                return result == null || result == DBNull.Value ? 0 : Convert.ToInt32(result);
            }
            finally
            {
                if (opened) await conn.CloseAsync();
            }
        }

        // ── B2B (JobCardScanner) ─────────────────────────────────────────────
        private async Task<JcCounts?> B2bCounts(List<string>? dealers, DateTime from, DateTime to, CancellationToken ct)
        {
            if (dealers is { Count: 0 }) return new JcCounts();
            var jcs = _services.GetService<JobCardScannerDbContext>();
            if (jcs == null) return null;

            // dates are IST calendar days; JobCards.CreatedAt is UTC
            var fromUtc = from.Date - Ist;
            var toUtc = to.Date.AddDays(1) - Ist;
            var q = jcs.JobCards.AsNoTracking().Where(j => j.CreatedAt >= fromUtc && j.CreatedAt < toUtc);
            if (dealers != null)
                q = q.Where(j => j.Dealer != null &&
                    ((j.Dealer.BaplDmsDealerCode != null && dealers.Contains(j.Dealer.BaplDmsDealerCode)) || dealers.Contains(j.Dealer.Code)));

            var list = await q.Select(j => new { j.Id, j.Status }).ToListAsync(ct);
            var counts = new JcCounts
            {
                Total = list.Count,
                Closed = list.Count(x => x.Status == JcsJobCardStatus.Closed),
                Open = list.Count(x => x.Status != JcsJobCardStatus.Closed && x.Status != JcsJobCardStatus.Cancelled)
            };
            if (list.Count == 0) return counts;

            // 19.12.2026 B2B Material Transfer / Repair Bill live in the JobCardScanner database
            // (dbo.MaterialTransferDocs / dbo.RepairBillDocs, linked by JobCardId): job card in the range that has
            // a Material Transfer (not cancelled) and no repair bill yet (not deleted)
            counts.MtPending = await B2bMtPendingAsync(jcs, dealers, fromUtc, toUtc, ct);
            return counts;
        }
    }
}
