// DMS_BAPL\Controllers\B2BDocsController.cs
// 19.12.2026 B2B Repair Bills and Material Transfers (JobCardScanner database), read-only, for the
// /b2b-repair-bill-list and /b2b-material-transfer pages (same layout as the B2C lists).
//
//   GET api/b2b-docs/repair-bills?fromDate&toDate&dealerCode&search&status&pageIndex&pageSize
//   GET api/b2b-docs/repair-bills/{id}/items
//   GET api/b2b-docs/repair-bills/export?...          header + line items, one row per item (Excel built in the browser)
//   GET api/b2b-docs/material-transfers?fromDate&toDate&dealerCode&search&status&pageIndex&pageSize
//   GET api/b2b-docs/material-transfers/{id}/items
//   GET api/b2b-docs/material-transfers/export?...
//
// Same rules as the B2B Job Card Dashboard: Repair Bill = RepairBillDocs not deleted, by BillDate;
// Material Transfer = MaterialTransferDocs, by TransferDate, Cancelled left out unless status=Cancelled is asked.
// Dealer scope: Admin / SuperAdmin all dealers (or the ones asked for); dealer / BG employee only their own.
using System.Data;
using System.Data.Common;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/b2b-docs")]
    [ApiController]
    public class B2BDocsController : ControllerBase
    {
        private const int ExportLimit = 50000;
        private readonly IServiceProvider _services;
        private readonly ILogger<B2BDocsController> _logger;

        public B2BDocsController(IServiceProvider services, ILogger<B2BDocsController> logger)
        {
            _services = services;
            _logger = logger;
        }

        private const string DealerFilter = @"(@dealers IS NULL OR EXISTS (SELECT 1 FROM STRING_SPLIT(@dealers, ',') s
            WHERE LTRIM(RTRIM(s.value)) <> '' AND (LTRIM(RTRIM(s.value)) = d.BaplDmsDealerCode OR LTRIM(RTRIM(s.value)) = d.Code)))";

        // ── repair bills ─────────────────────────────────────────────────────
        private const string RbFrom = @"
FROM dbo.RepairBillDocs b
LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
LEFT JOIN dbo.JobCards j ON j.Id = b.JobCardId";

        private static string RbWhere(string? status) => $@"
WHERE ISNULL(b.IsDeleted, 0) = 0
  AND (@from IS NULL OR b.BillDate >= @from) AND (@to IS NULL OR b.BillDate < DATEADD(day, 1, @to))
  AND {DealerFilter}
  AND (@search IS NULL OR b.BillNumber LIKE @search OR j.JobCardNumber LIKE @search OR b.PartyName LIKE @search
       OR b.RegNo LIKE @search OR b.ChassisNo LIKE @search)
  {(string.IsNullOrWhiteSpace(status) ? "" : "AND ISNULL(NULLIF(LTRIM(RTRIM(b.Status)), ''), 'Draft') = @status")}";

        private const string RbColumns = @"
CONVERT(nvarchar(50), b.Id) AS Id, b.BillNumber, b.BillDate, b.CreatedAt, j.JobCardNumber, b.PartyName, b.RegNo, b.ChassisNo,
b.Location, b.BillType, b.IssueType, ISNULL(NULLIF(LTRIM(RTRIM(b.Status)), ''), 'Draft') AS Status,
b.TaxableAmount, ISNULL(b.CgstAmount, 0) + ISNULL(b.SgstAmount, 0) + ISNULL(b.IgstAmount, 0) AS TaxAmount,
b.TotalDiscount, b.TotalAmount, b.AmountReceived, b.Remarks, ISNULL(d.BaplDmsDealerCode, d.Code) AS DealerCode, d.Name AS DealerName";

        [HttpGet("repair-bills")]
        public Task<IActionResult> RepairBills([FromQuery] DocFilter f, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(f);
            var where = RbWhere(f.Status);
            var total = Convert.ToInt32(await Scalar(conn, $"SELECT COUNT(*) {RbFrom} {where};", p, ct));
            var sum = (await Rows(conn, $"SELECT SUM(b.TotalAmount) AS TotalAmount, SUM(b.TaxableAmount) AS Taxable {RbFrom} {where};", p, ct)).FirstOrDefault();
            var (skip, take) = Page(f);
            var rows = await Rows(conn, $@"SELECT {RbColumns},
  (SELECT COUNT(*) FROM dbo.RepairBillDocItems i WHERE i.RepairBillDocId = b.Id) AS ItemCount
{RbFrom} {where}
ORDER BY b.BillDate DESC, b.CreatedAt DESC
OFFSET {skip} ROWS FETCH NEXT {take} ROWS ONLY;", p, ct);
            return Ok(new
            {
                data = rows,
                totalRecords = total,
                totalAmount = Dec(sum?["totalAmount"]),
                totalTaxable = Dec(sum?["taxable"])
            });
        }, "B2B repair bill list");

        [HttpGet("repair-bills/{id}/items")]
        public Task<IActionResult> RepairBillItems(string id, [FromQuery] string? dealerCode, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(new DocFilter { DealerCode = dealerCode });
            p["@id"] = id;
            var rows = await Rows(conn, $@"
SELECT i.ItemType, i.ItemCode, i.ItemDescription, i.HsnCode, i.IssueType, i.Qty, i.Rate, i.DiscountType, i.DiscountValue,
       i.TaxableAmount, ISNULL(i.CgstAmount, 0) + ISNULL(i.SgstAmount, 0) + ISNULL(i.IgstAmount, 0) AS TaxAmount, i.TotalAmount
FROM dbo.RepairBillDocItems i
JOIN dbo.RepairBillDocs b ON b.Id = i.RepairBillDocId
LEFT JOIN dbo.Dealers d ON d.Id = b.DealerId
WHERE i.RepairBillDocId = @id AND {DealerFilter}
ORDER BY CASE WHEN i.ItemType = 'Labour' THEN 1 ELSE 0 END, i.ItemCode;", p, ct);
            return Ok(rows);
        }, "B2B repair bill items");

        [HttpGet("repair-bills/export")]
        public Task<IActionResult> RepairBillExport([FromQuery] DocFilter f, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(f);
            var rows = await Rows(conn, $@"SELECT TOP ({ExportLimit}) {RbColumns},
  i.ItemType, i.ItemCode, i.ItemDescription, i.HsnCode, i.IssueType AS ItemIssueType, i.Qty, i.Rate,
  i.DiscountType, i.DiscountValue, i.TaxableAmount AS ItemTaxable,
  ISNULL(i.CgstAmount, 0) + ISNULL(i.SgstAmount, 0) + ISNULL(i.IgstAmount, 0) AS ItemTax, i.TotalAmount AS ItemTotal
{RbFrom}
LEFT JOIN dbo.RepairBillDocItems i ON i.RepairBillDocId = b.Id
{RbWhere(f.Status)}
ORDER BY b.BillDate DESC, b.BillNumber, CASE WHEN i.ItemType = 'Labour' THEN 1 ELSE 0 END, i.ItemCode;", p, ct);
            return Ok(new { rows = rows, limited = rows.Count >= ExportLimit });
        }, "B2B repair bill export");

        // ── material transfers ───────────────────────────────────────────────
        private const string MtFrom = @"
FROM dbo.MaterialTransferDocs m
LEFT JOIN dbo.Dealers d ON d.Id = m.DealerId
LEFT JOIN dbo.JobCards j ON j.Id = m.JobCardId";

        private static string MtWhere(string? status) => $@"
WHERE (@from IS NULL OR m.TransferDate >= @from) AND (@to IS NULL OR m.TransferDate < DATEADD(day, 1, @to))
  AND {DealerFilter}
  AND (@search IS NULL OR m.TransferNumber LIKE @search OR j.JobCardNumber LIKE @search OR m.PartyName LIKE @search)
  {(string.IsNullOrWhiteSpace(status)
        ? "AND ISNULL(m.Status, '') <> 'Cancelled'"
        : "AND ISNULL(NULLIF(LTRIM(RTRIM(m.Status)), ''), 'Draft') = @status")}";

        private const string MtColumns = @"
CONVERT(nvarchar(50), m.Id) AS Id, m.TransferNumber, m.TransferDate, m.CreatedAt, j.JobCardNumber, m.PartyName, m.Location,
m.TransferType, m.IssueType, ISNULL(NULLIF(LTRIM(RTRIM(m.Status)), ''), 'Draft') AS Status, m.TotalAmount, m.Remarks,
CASE WHEN EXISTS (SELECT 1 FROM dbo.RepairBillDocs r WHERE r.JobCardId = m.JobCardId AND ISNULL(r.IsDeleted, 0) = 0)
     THEN 'Billed' ELSE 'RB Pending' END AS BillState,
ISNULL(d.BaplDmsDealerCode, d.Code) AS DealerCode, d.Name AS DealerName";

        [HttpGet("material-transfers")]
        public Task<IActionResult> MaterialTransfers([FromQuery] DocFilter f, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(f);
            var where = MtWhere(f.Status);
            var total = Convert.ToInt32(await Scalar(conn, $"SELECT COUNT(*) {MtFrom} {where};", p, ct));
            var sum = await Scalar(conn, $"SELECT SUM(m.TotalAmount) {MtFrom} {where};", p, ct);
            var (skip, take) = Page(f);
            var rows = await Rows(conn, $@"SELECT {MtColumns},
  (SELECT COUNT(*) FROM dbo.MaterialTransferDocItems i WHERE i.MaterialTransferDocId = m.Id) AS ItemCount
{MtFrom} {where}
ORDER BY m.TransferDate DESC, m.CreatedAt DESC
OFFSET {skip} ROWS FETCH NEXT {take} ROWS ONLY;", p, ct);
            return Ok(new { data = rows, totalRecords = total, totalAmount = Dec(sum) });
        }, "B2B material transfer list");

        [HttpGet("material-transfers/{id}/items")]
        public Task<IActionResult> MaterialTransferItems(string id, [FromQuery] string? dealerCode, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(new DocFilter { DealerCode = dealerCode });
            p["@id"] = id;
            var rows = await Rows(conn, $@"
SELECT i.ItemType, i.ItemCode, i.ItemDescription, i.HsnCode, i.IssueType, i.Qty, i.Mrp, i.Rate, i.DiscountType, i.DiscountValue,
       i.Amount, i.RackNo, i.Bin, i.SerialNo
FROM dbo.MaterialTransferDocItems i
JOIN dbo.MaterialTransferDocs m ON m.Id = i.MaterialTransferDocId
LEFT JOIN dbo.Dealers d ON d.Id = m.DealerId
WHERE i.MaterialTransferDocId = @id AND {DealerFilter}
ORDER BY i.ItemCode;", p, ct);
            return Ok(rows);
        }, "B2B material transfer items");

        [HttpGet("material-transfers/export")]
        public Task<IActionResult> MaterialTransferExport([FromQuery] DocFilter f, CancellationToken ct) => Run(async (conn) =>
        {
            var p = Params(f);
            var rows = await Rows(conn, $@"SELECT TOP ({ExportLimit}) {MtColumns},
  i.ItemType, i.ItemCode, i.ItemDescription, i.HsnCode, i.IssueType AS ItemIssueType, i.Qty, i.Mrp, i.Rate,
  i.DiscountType, i.DiscountValue, i.Amount AS ItemAmount, i.RackNo, i.Bin, i.SerialNo
{MtFrom}
LEFT JOIN dbo.MaterialTransferDocItems i ON i.MaterialTransferDocId = m.Id
{MtWhere(f.Status)}
ORDER BY m.TransferDate DESC, m.TransferNumber, i.ItemCode;", p, ct);
            return Ok(new { rows = rows, limited = rows.Count >= ExportLimit });
        }, "B2B material transfer export");

        /// <summary>status values found in the table, for the Status filter</summary>
        [HttpGet("{kind}/statuses")]
        public Task<IActionResult> Statuses(string kind, CancellationToken ct) => Run(async (conn) =>
        {
            var table = kind switch { "repair-bills" => "dbo.RepairBillDocs", "material-transfers" => "dbo.MaterialTransferDocs", _ => null };
            if (table == null) return NotFound(new { message = "Unknown list." });
            var rows = await Rows(conn, $"SELECT DISTINCT ISNULL(NULLIF(LTRIM(RTRIM(Status)), ''), 'Draft') AS Status FROM {table} ORDER BY 1;",
                new Dictionary<string, object?>(), ct);
            return Ok(rows.Select(r => Convert.ToString(r["status"])).Where(s => !string.IsNullOrEmpty(s)));
        }, "B2B status list");

        // ── helpers ──────────────────────────────────────────────────────────
        public sealed class DocFilter
        {
            public DateTime? FromDate { get; set; }
            public DateTime? ToDate { get; set; }
            /// <summary>Admin only: one dealer code, or a comma list</summary>
            public string? DealerCode { get; set; }
            /// <summary>bill / transfer no, job card no, party, reg no, chassis no</summary>
            public string? Search { get; set; }
            /// <summary>exact status (Billed, Draft, Cancelled, ...); empty = all (material transfers: all but Cancelled)</summary>
            public string? Status { get; set; }
            public int PageIndex { get; set; } = 1;
            public int PageSize { get; set; } = 10;
        }

        private Dictionary<string, object?> Params(DocFilter f)
        {
            string? dealers;
            if (GetUserInfoFromToken.GetUserGroup(HttpContext))
            {
                var asked = GetUserInfoFromToken.SplitCodes(f.DealerCode);
                dealers = asked.Count > 0 ? string.Join(",", asked) : null;
            }
            else
            {
                // dealer / BG employee: never wider than their own dealers; "" = no dealer = nothing
                dealers = string.Join(",", GetUserInfoFromToken.SplitCodes(GetUserInfoFromToken.ScopeDealerCode(HttpContext, f.DealerCode)));
                if (dealers.Length == 0) dealers = "-";
            }
            var search = (f.Search ?? "").Trim();
            return new Dictionary<string, object?>
            {
                ["@from"] = f.FromDate?.Date,
                ["@to"] = f.ToDate?.Date,
                ["@dealers"] = dealers,
                ["@search"] = search.Length == 0 ? null : "%" + search.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%",
                ["@status"] = string.IsNullOrWhiteSpace(f.Status) ? null : f.Status.Trim()
            };
        }

        private static (int Skip, int Take) Page(DocFilter f)
        {
            var size = Math.Clamp(f.PageSize <= 0 ? 10 : f.PageSize, 1, 500);
            var index = Math.Max(1, f.PageIndex);
            return ((index - 1) * size, size);
        }

        private static void Bind(DbCommand cmd, Dictionary<string, object?> p)
        {
            foreach (var (name, value) in p)
            {
                var prm = cmd.CreateParameter();
                prm.ParameterName = name;
                prm.Value = value ?? DBNull.Value;
                prm.DbType = value switch
                {
                    DateTime => DbType.Date,
                    _ => DbType.String
                };
                if (value == null && (name == "@from" || name == "@to")) prm.DbType = DbType.Date;
                cmd.Parameters.Add(prm);
            }
        }

        private static async Task<object?> Scalar(DbConnection conn, string sql, Dictionary<string, object?> p, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.CommandTimeout = 120;
            Bind(cmd, p);
            var v = await cmd.ExecuteScalarAsync(ct);
            return v == DBNull.Value ? null : v;
        }

        /// <summary>rows as camelCase column name -> value (sent to the browser as JSON)</summary>
        private static async Task<List<Dictionary<string, object?>>> Rows(DbConnection conn, string sql, Dictionary<string, object?> p, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.CommandTimeout = 180;
            Bind(cmd, p);
            var list = new List<Dictionary<string, object?>>();
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            var names = Enumerable.Range(0, rd.FieldCount)
                .Select(i => { var n = rd.GetName(i); return n.Length == 0 ? $"col{i}" : char.ToLowerInvariant(n[0]) + n[1..]; })
                .ToArray();
            while (await rd.ReadAsync(ct))
            {
                var row = new Dictionary<string, object?>(rd.FieldCount);
                for (var i = 0; i < rd.FieldCount; i++) row[names[i]] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                list.Add(row);
            }
            return list;
        }

        private static decimal Dec(object? v) => v == null || v == DBNull.Value ? 0 : Math.Round(Convert.ToDecimal(v), 2);

        private async Task<IActionResult> Run(Func<DbConnection, Task<IActionResult>> work, string what)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true) return Unauthorized(new { message = "User not authorized" });
                var jcs = _services.GetService<JobCardScannerDbContext>();
                if (jcs == null) return StatusCode(503, new { message = "JobCardScanner database is not configured on the API server." });
                var conn = jcs.Database.GetDbConnection();
                var opened = false;
                if (conn.State != ConnectionState.Open) { await conn.OpenAsync(HttpContext.RequestAborted); opened = true; }
                try { return await work(conn); }
                finally { if (opened) await conn.CloseAsync(); }
            }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{What} failed", what);
                return StatusCode(500, new { message = $"{what} failed: " + ex.GetBaseException().Message });
            }
        }
    }
}
