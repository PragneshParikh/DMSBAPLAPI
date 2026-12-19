// DMS_BAPL\Controllers\DashboardSalesController.cs
// 02.12.2026 - Overview dashboard sales charts, each for two sources:
//   source=current    -> DMS sale bills (VehicleSaleBillHeader / VehicleSaleBillDetails, not deleted; 1 detail row = 1 vehicle)
//   source=historical -> old DMS sale register (dbo.DMS_VehicleSales; 1 row = 1 vehicle)
//   GET api/dashboard-sales/monthly?source=&year=           units per month Jan-Dec for year and year-1
//   GET api/dashboard-sales/by-model?source=&fromDate=&toDate=&top=
//   GET api/dashboard-sales/top-dealers?source=&fromDate=&toDate=&top=
//   GET api/dashboard-sales/vehicle-type?source=&fromDate=&toDate=     current: B2B / B2C units; historical: Sale Type split
//   GET api/dashboard-sales/historical-count?fromDate=&toDate=
// Dealer scope: Admin / SuperAdmin all dealers; a dealer / BG employee only its own (mapped) dealers (from the token).
using System.Data;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/dashboard-sales")]
    [ApiController]
    public class DashboardSalesController : ControllerBase
    {
        private const string HistTable = "dbo.DMS_VehicleSales";

        private readonly BapldmsvadContext _context;
        private readonly ILogger<DashboardSalesController> _logger;

        public DashboardSalesController(BapldmsvadContext context, ILogger<DashboardSalesController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private static bool IsHistorical(string? source) => string.Equals(source?.Trim(), "historical", StringComparison.OrdinalIgnoreCase);

        /// <summary>null = admin (all dealers); empty list = no dealer in the token (nothing allowed)</summary>
        private List<string>? DealerScope(string? requested = null)
        {
            if (GetUserInfoFromToken.GetUserGroup(HttpContext))
            {
                var asked = GetUserInfoFromToken.SplitCodes(requested);
                return asked.Count > 0 ? asked : null;
            }
            return GetUserInfoFromToken.SplitCodes(GetUserInfoFromToken.ScopeDealerCode(HttpContext, requested));
        }

        /// <summary>sale bills in the range (not deleted), limited to the dealers in scope</summary>
        private IQueryable<VehicleSaleBillHeader> CurrentHeaders(List<string>? dealers, DateTime from, DateTime toExcl)
        {
            var q = _context.VehicleSaleBillHeaders.AsNoTracking()
                .Where(h => h.IsDeleted == false && h.SaleDate >= from && h.SaleDate < toExcl);
            if (dealers != null) q = q.Where(h => dealers.Contains(h.DealerCode));
            return q;
        }

        // ── raw SQL helpers for DMS_VehicleSales ─────────────────────────────
        private SqlConnection NewConnection() => new(_context.Database.GetConnectionString());

        private static (string Where, List<SqlParameter> Ps) HistWhere(List<string>? dealers, DateTime from, DateTime toExcl)
        {
            var where = new List<string> { "[InvoiceDate] >= @from", "[InvoiceDate] < @toExcl" };
            var ps = new List<SqlParameter>
            {
                new("@from", SqlDbType.Date) { Value = from.Date },
                new("@toExcl", SqlDbType.Date) { Value = toExcl.Date }
            };
            if (dealers != null)
            {
                if (dealers.Count == 0) where.Add("1 = 0");
                var names = new List<string>();
                for (var i = 0; i < dealers.Count; i++)
                {
                    names.Add($"@d{i}");
                    ps.Add(new SqlParameter($"@d{i}", SqlDbType.NVarChar, 50) { Value = dealers[i] });
                }
                if (names.Count > 0) where.Add($"[DealerCode] IN ({string.Join(", ", names)})");
            }
            return ("WHERE " + string.Join(" AND ", where), ps);
        }

        private async Task<List<object?[]>> HistQuery(string sql, List<SqlParameter> ps, CancellationToken ct)
        {
            await using var con = NewConnection();
            await con.OpenAsync(ct);
            await using var cmd = new SqlCommand(sql, con) { CommandTimeout = 120 };
            cmd.Parameters.AddRange(ps.ToArray());
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            var rows = new List<object?[]>();
            while (await rd.ReadAsync(ct))
            {
                var v = new object?[rd.FieldCount];
                for (var i = 0; i < rd.FieldCount; i++) v[i] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                rows.Add(v);
            }
            return rows;
        }

        private static (DateTime From, DateTime ToExcl) Range(DateTime? fromDate, DateTime? toDate)
        {
            var to = (toDate ?? DateTime.Today).Date;
            var from = (fromDate ?? new DateTime(to.Year, to.Month, 1)).Date;
            if (from > to) (from, to) = (to, from);
            return (from, to.AddDays(1));
        }

        private IActionResult Fail(Exception ex, string what)
        {
            _logger.LogError(ex, "Dashboard {What} failed", what);
            return StatusCode(500, new { message = ex.GetBaseException().Message });
        }

        // ─────────────────────────────────────────────────────────── monthly (this year vs last year)
        [HttpGet("monthly")]
        public async Task<IActionResult> Monthly([FromQuery] string? source, [FromQuery] int? year, [FromQuery] bool fy = false, CancellationToken ct = default)
        {
            try
            {
                // 19.12.2026 fy=true: year = financial-year start (FY y-(y+1) = 01.04.y - 31.03.y+1); months run Apr..Mar
                var y = year is >= 2000 and <= 2100 ? year.Value : DateTime.Today.Year;
                var dealers = DealerScope();
                var from = fy ? new DateTime(y - 1, 4, 1) : new DateTime(y - 1, 1, 1);
                var toExcl = fy ? new DateTime(y + 1, 4, 1) : new DateTime(y + 1, 1, 1);
                var counts = new Dictionary<(int Y, int M), int>();

                if (IsHistorical(source))
                {
                    var (where, ps) = HistWhere(dealers, from, toExcl);
                    var rows = await HistQuery($"SELECT YEAR([InvoiceDate]), MONTH([InvoiceDate]), COUNT(*) FROM {HistTable} {where} GROUP BY YEAR([InvoiceDate]), MONTH([InvoiceDate]);", ps, ct);
                    foreach (var r in rows) counts[(Convert.ToInt32(r[0]), Convert.ToInt32(r[1]))] = Convert.ToInt32(r[2]);
                }
                else if (dealers == null || dealers.Count > 0)
                {
                    var rows = await (from d in _context.VehicleSaleBillDetails.AsNoTracking()
                                      join h in CurrentHeaders(dealers, @from, toExcl) on d.VehicleSaleBillId equals h.Id
                                      select h)
                        .GroupBy(h => new { h.SaleDate.Year, h.SaleDate.Month })
                        .Select(g => new { g.Key.Year, g.Key.Month, Units = g.Count() })
                        .ToListAsync(ct);
                    foreach (var r in rows) counts[(r.Year, r.Month)] = r.Units;
                }

                int[] Months(int yy) => Enumerable.Range(1, 12).Select(m => counts.TryGetValue((yy, m), out var c) ? c : 0).ToArray();
                // FY: Apr..Dec of the start year, then Jan..Mar of the next year
                int[] FyMonths(int start) => Enumerable.Range(0, 12).Select(i =>
                {
                    var cy = i < 9 ? start : start + 1;
                    var cm = i < 9 ? i + 4 : i - 8;
                    return counts.TryGetValue((cy, cm), out var c) ? c : 0;
                }).ToArray();
                return Ok(new
                {
                    source = IsHistorical(source) ? "historical" : "current",
                    fy,
                    year = y, months = fy ? FyMonths(y) : Months(y),
                    previousYear = y - 1, previousMonths = fy ? FyMonths(y - 1) : Months(y - 1)
                });
            }
            catch (Exception ex) { return Fail(ex, "monthly"); }
        }

        // ─────────────────────────────────────────────────────────── units by model
        [HttpGet("by-model")]
        public async Task<IActionResult> ByModel([FromQuery] string? source, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate,
            [FromQuery] int top = 8, CancellationToken ct = default)
        {
            try
            {
                top = Math.Clamp(top, 3, 20);
                var (from, toExcl) = Range(fromDate, toDate);
                var dealers = DealerScope();
                List<object> list;

                if (IsHistorical(source))
                {
                    var (where, ps) = HistWhere(dealers, from, toExcl);
                    var rows = await HistQuery(
                        $"SELECT TOP ({top}) ISNULL(NULLIF(LTRIM(RTRIM([OEMModel])), ''), ISNULL([ItemModel], 'Unknown')) AS Model, COUNT(*) AS Units " +
                        $"FROM {HistTable} {where} GROUP BY ISNULL(NULLIF(LTRIM(RTRIM([OEMModel])), ''), ISNULL([ItemModel], 'Unknown')) ORDER BY COUNT(*) DESC;", ps, ct);
                    list = rows.Select(r => (object)new { model = r[0]?.ToString() ?? "Unknown", units = Convert.ToInt32(r[1]) }).ToList();
                }
                else if (dealers == null || dealers.Count > 0)
                {
                    // OEM model name from Item Master (same naming as the historical register), else the bill's model name
                    var rows = await (from d in _context.VehicleSaleBillDetails.AsNoTracking()
                                      join h in CurrentHeaders(dealers, @from, toExcl) on d.VehicleSaleBillId equals h.Id
                                      join im in _context.ItemMasters.AsNoTracking() on d.ItemCode equals im.Itemcode into imj
                                      from im in imj.DefaultIfEmpty()
                                      group d by (im != null && im.Oemmodelname != null && im.Oemmodelname != "" ? im.Oemmodelname : (d.ModelName ?? "Unknown")) into g
                                      orderby g.Count() descending
                                      select new { model = g.Key, units = g.Count() })
                                     .Take(top).ToListAsync(ct);
                    list = rows.Cast<object>().ToList();
                }
                else list = new List<object>();

                return Ok(list);
            }
            catch (Exception ex) { return Fail(ex, "by-model"); }
        }

        // ─────────────────────────────────────────────────────────── top dealers
        [HttpGet("top-dealers")]
        public async Task<IActionResult> TopDealers([FromQuery] string? source, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate,
            [FromQuery] int top = 8, CancellationToken ct = default)
        {
            try
            {
                top = Math.Clamp(top, 3, 25);
                var (from, toExcl) = Range(fromDate, toDate);
                var dealers = DealerScope();
                List<object> list;

                if (IsHistorical(source))
                {
                    var (where, ps) = HistWhere(dealers, from, toExcl);
                    var rows = await HistQuery(
                        $"SELECT TOP ({top}) [DealerCode], MAX([DealerName]), MAX([LocationCity]), COUNT(*), ISNULL(SUM(CAST([NetAmount] AS DECIMAL(18,2))), 0) " +
                        $"FROM {HistTable} {where} GROUP BY [DealerCode] ORDER BY COUNT(*) DESC;", ps, ct);
                    list = rows.Select(r => (object)new
                    {
                        dealerCode = r[0]?.ToString(), dealerName = r[1]?.ToString(), dealerCity = r[2]?.ToString(),
                        units = Convert.ToInt32(r[3]), amount = Convert.ToDecimal(r[4])
                    }).ToList();
                }
                else if (dealers == null || dealers.Count > 0)
                {
                    var rows = await (from d in _context.VehicleSaleBillDetails.AsNoTracking()
                                      join h in CurrentHeaders(dealers, @from, toExcl) on d.VehicleSaleBillId equals h.Id
                                      select new { h.DealerCode, d.FinalAmount })
                        .GroupBy(x => x.DealerCode)
                        .Select(g => new { DealerCode = g.Key, Units = g.Count(), Amount = g.Sum(x => (decimal?)x.FinalAmount) ?? 0 })
                        .OrderByDescending(x => x.Units)
                        .Take(top)
                        .ToListAsync(ct);
                    var codes = rows.Select(r => r.DealerCode).ToList();
                    var names = await _context.DealerMasters.AsNoTracking()
                        .Where(d => codes.Contains(d.Dealercode))
                        .Select(d => new { d.Dealercode, d.Compname, d.City })
                        .ToListAsync(ct);
                    list = rows.Select(r =>
                    {
                        var dm = names.FirstOrDefault(n => string.Equals(n.Dealercode, r.DealerCode, StringComparison.OrdinalIgnoreCase));
                        return (object)new { dealerCode = r.DealerCode, dealerName = dm?.Compname ?? r.DealerCode, dealerCity = dm?.City, units = r.Units, amount = r.Amount };
                    }).ToList();
                }
                else list = new List<object>();

                return Ok(list);
            }
            catch (Exception ex) { return Fail(ex, "top-dealers"); }
        }

        // ─────────────────────────────────────────────────────────── B2B / B2C
        // current:    VehicleSaleBillHeader.CustomerType (B2B / B2C), else BillType 1 = B2B
        // historical: the register has no B2B/B2C column - a sale with a Segment or Institutional name is counted as B2B
        [HttpGet("vehicle-type")]
        public async Task<IActionResult> VehicleType([FromQuery] string? source, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, CancellationToken ct = default)
        {
            try
            {
                var (from, toExcl) = Range(fromDate, toDate);
                var dealers = DealerScope();
                int b2b = 0, b2c = 0;
                var groups = new List<object>();

                if (IsHistorical(source))
                {
                    // 03.12.2026 historical sales carry no B2B / B2C - show their Sale Type split (Cash / Credit / ...) instead
                    var (where, ps) = HistWhere(dealers, from, toExcl);
                    var rows = await HistQuery(
                        "SELECT ISNULL(NULLIF(NULLIF(LTRIM(RTRIM([SaleType])), ''), 'NULL'), 'Not specified') AS T, COUNT(*) " +
                        $"FROM {HistTable} {where} GROUP BY ISNULL(NULLIF(NULLIF(LTRIM(RTRIM([SaleType])), ''), 'NULL'), 'Not specified') ORDER BY COUNT(*) DESC;", ps, ct);
                    foreach (var r in rows)
                        groups.Add(new { label = Convert.ToString(r[0]) ?? "Not specified", units = Convert.ToInt32(r[1] ?? 0) });
                }
                else if (dealers == null || dealers.Count > 0)
                {
                    var rows = await (from d in _context.VehicleSaleBillDetails.AsNoTracking()
                                      join h in CurrentHeaders(dealers, @from, toExcl) on d.VehicleSaleBillId equals h.Id
                                      select h)
                        .GroupBy(h => (h.CustomerType != null && h.CustomerType.Contains("B2B")) || ((h.CustomerType == null || h.CustomerType == "") && h.BillType == 1))
                        .Select(g => new { IsB2b = g.Key, Units = g.Count() })
                        .ToListAsync(ct);
                    b2b = rows.Where(r => r.IsB2b).Sum(r => r.Units);
                    b2c = rows.Where(r => !r.IsB2b).Sum(r => r.Units);
                    groups.Add(new { label = "B2B", units = b2b });
                    groups.Add(new { label = "B2C", units = b2c });
                }

                return Ok(new { source = IsHistorical(source) ? "historical" : "current", b2b, b2c, groups });
            }
            catch (Exception ex) { return Fail(ex, "vehicle-type"); }
        }

        // ─────────────────────────────────────────────────────────── historical units in the range (KPI popup)
        [HttpGet("historical-count")]
        public async Task<IActionResult> HistoricalCount([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, CancellationToken ct = default)
        {
            try
            {
                var (from, toExcl) = Range(fromDate, toDate);
                var (where, ps) = HistWhere(DealerScope(), from, toExcl);
                var rows = await HistQuery($"SELECT COUNT(*) FROM {HistTable} {where};", ps, ct);
                return Ok(new { units = rows.Count > 0 ? Convert.ToInt32(rows[0][0]) : 0 });
            }
            catch (Exception ex) { return Fail(ex, "historical-count"); }
        }
    }
}
