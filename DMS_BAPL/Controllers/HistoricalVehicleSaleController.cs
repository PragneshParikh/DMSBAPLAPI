// DMS_BAPL\Controllers\HistoricalVehicleSaleController.cs
// 30.11.2026 - Historical > Vehicle Sale report on dbo.DMS_VehicleSales (old DMS sale register, read-only).
//   GET api/historical-vehicle-sale/list?fromDate=&toDate=&dealerCode=&search=&pageIndex=&pageSize=
//   GET api/historical-vehicle-sale/{id}                       every column of one sale (row click)
//   GET api/historical-vehicle-sale/export?fromDate=&toDate=&dealerCode=&search=   .xlsx (streamed)
// Dealer scope: Admin / SuperAdmin see every dealer; a dealer / BG employee only its own (mapped) dealers.
using System.Data;
using System.Globalization;
using System.Text;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/historical-vehicle-sale")]
    [ApiController]
    public class HistoricalVehicleSaleController : ControllerBase
    {
        private const string Table = "dbo.DMS_VehicleSales";
        private const int MaxExportRows = 300_000;

        /// <summary>columns of the grid (the detail popup and the Excel have all of them)</summary>
        private static readonly string[] GridColumns =
        {
            "Id", "DealerCode", "DealerName", "InvoiceNo", "InvoiceDate", "Location", "LocCode", "SoldTo", "CusMob",
            "ChassisNo", "MotorNo", "ItemModel", "OEMModel", "ColorCode", "SaleType", "FinancedBy", "NetAmount"
        };

        /// <summary>every table column in table order (RowHash / UniqueKey are technical and left out)</summary>
        private static readonly string[] AllColumns =
        {
            "Id", "DealerName", "DealerCode", "InvoiceNo", "InvoiceDate", "Location", "LocCode", "LocationCity", "CustDOB",
            "Gender", "SoldTo", "AccountType", "PartyEmail", "CusMob", "Address1", "Address2", "City", "State",
            "ExecutiveName", "Pin", "ChassisNo", "MotorNo", "Remarks", "ItemModel", "OEMModel", "ColorCode", "VehicleType",
            "VehicleGroup", "HSNSACCode", "SaleType", "FinancedBy", "FinAmount", "ItemRate", "InsuAmount", "RegnAmount",
            "AcsryAmount", "PreGSTDiscAmount", "DiscTypeName", "PostGSTDisc", "FameII", "StateFameII", "SGSTPer",
            "SGSTAmount", "CGSTPer", "CGSTAmount", "IGSTPer", "IGSTAmount", "NetAmount", "ReferenceNo", "BookingDate",
            "TotalCount", "Battery", "BatteryChemical", "BatteryCapacity", "BatteryMake", "ChargerNo", "ChargerNo2",
            "Converter", "VCU", "ControllerNo", "FameIIRequired", "SegmentName", "InstitutionalName", "SchemeName",
            "CreatedAt", "UpdatedAt"
        };

        private readonly BapldmsvadContext _context;
        private readonly ILogger<HistoricalVehicleSaleController> _logger;

        public HistoricalVehicleSaleController(BapldmsvadContext context, ILogger<HistoricalVehicleSaleController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private SqlConnection NewConnection() => new(_context.Database.GetConnectionString());

        private static string Col(string c) => $"[{c}]";

        /// <summary>30.11.2026 - header sorting: only these columns (never raw request text in ORDER BY)</summary>
        private static string OrderBy(string? sortBy, string? sortDir)
        {
            var col = GridColumns.FirstOrDefault(c => c != "Id" && string.Equals(c, (sortBy ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "InvoiceDate";
            var dir = string.Equals((sortDir ?? "").Trim(), "asc", StringComparison.OrdinalIgnoreCase) ? "ASC" : "DESC";
            return $"[{col}] {dir}, [Id] {dir}";
        }

        /// <summary>WHERE from the filters. Dealer codes come from the token scope, never straight from the request.</summary>
        //private (string Where, List<SqlParameter> Ps)? BuildFilter(DateTime? fromDate, DateTime? toDate, string? dealerCode, string? search)
        //{
        //    var requested = (dealerCode ?? "").Trim();
        //    if (requested.Equals("undefined", StringComparison.OrdinalIgnoreCase) || requested.Equals("null", StringComparison.OrdinalIgnoreCase))
        //        requested = "";

        //    var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
        //    var scoped = GetUserInfoFromToken.ScopeDealerCode(HttpContext, requested);
        //    var codes = GetUserInfoFromToken.SplitCodes(scoped);
        //    if (!isAdmin && codes.Count == 0) return null;   // not admin and no dealer in the token

        //    var where = new List<string>();
        //    var ps = new List<SqlParameter>();
        //    if (fromDate.HasValue)
        //    {
        //        where.Add("[InvoiceDate] >= @from");
        //        ps.Add(new SqlParameter("@from", SqlDbType.Date) { Value = fromDate.Value.Date });
        //    }
        //    if (toDate.HasValue)
        //    {
        //        where.Add("[InvoiceDate] < @toExcl");
        //        ps.Add(new SqlParameter("@toExcl", SqlDbType.Date) { Value = toDate.Value.Date.AddDays(1) });
        //    }
        //    if (codes.Count > 0)
        //    {
        //        var names = new List<string>();
        //        for (var i = 0; i < codes.Count; i++)
        //        {
        //            names.Add($"@d{i}");
        //            ps.Add(new SqlParameter($"@d{i}", SqlDbType.NVarChar, 50) { Value = codes[i] });
        //        }
        //        where.Add($"[DealerCode] IN ({string.Join(", ", names)})");
        //    }
        //    var q = (search ?? "").Trim();
        //    if (q.Length > 0)
        //    {
        //        where.Add("([InvoiceNo] LIKE @q OR [ChassisNo] LIKE @q OR [MotorNo] LIKE @q OR [SoldTo] LIKE @q OR CAST([CusMob] AS NVARCHAR(30)) LIKE @q)");
        //        ps.Add(new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = $"%{q}%" });
        //    }
        //    return (where.Count == 0 ? "" : "WHERE " + string.Join(" AND ", where), ps);
        //}


        private (string Where, List<SqlParameter> Ps)? BuildFilter( DateTime? fromDate, DateTime? toDate, string? dealerCode,string? search, bool requireLatest = false)
        {
            var requested = (dealerCode ?? "").Trim();
            if (requested.Equals("undefined", StringComparison.OrdinalIgnoreCase) || requested.Equals("null", StringComparison.OrdinalIgnoreCase))
                requested = "";

            var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            var scoped = GetUserInfoFromToken.ScopeDealerCode(HttpContext, requested);
            var codes = GetUserInfoFromToken.SplitCodes(scoped);
            if (!isAdmin && codes.Count == 0) return null;

            var where = new List<string>();
            var ps = new List<SqlParameter>();

            where.Add("ISNULL([IsDeleted], 0) = 0");

            if (requireLatest)
                where.Add("[rn] = 1");

            if (fromDate.HasValue)
            {
                where.Add("[InvoiceDate] >= @from");
                ps.Add(new SqlParameter("@from", SqlDbType.Date) { Value = fromDate.Value.Date });
            }
            if (toDate.HasValue)
            {
                where.Add("[InvoiceDate] < @toExcl");
                ps.Add(new SqlParameter("@toExcl", SqlDbType.Date) { Value = toDate.Value.Date.AddDays(1) });
            }
            if (codes.Count > 0)
            {
                var names = new List<string>();
                for (var i = 0; i < codes.Count; i++)
                {
                    names.Add($"@d{i}");
                    ps.Add(new SqlParameter($"@d{i}", SqlDbType.NVarChar, 50) { Value = codes[i] });
                }
                where.Add($"[DealerCode] IN ({string.Join(", ", names)})");
            }
            var q = (search ?? "").Trim();
            if (q.Length > 0)
            {
                where.Add("([InvoiceNo] LIKE @q OR [ChassisNo] LIKE @q OR [MotorNo] LIKE @q OR [SoldTo] LIKE @q OR CAST([CusMob] AS NVARCHAR(30)) LIKE @q)");
                ps.Add(new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = $"%{q}%" });
            }

            return (where.Count == 0 ? "" : "WHERE " + string.Join(" AND ", where), ps);
        }

        private static SqlParameter[] Clone(List<SqlParameter> ps) =>
            ps.Select(p => new SqlParameter(p.ParameterName, p.SqlDbType, p.Size) { Value = p.Value }).ToArray();

        private static object? Json(object v) => v is DBNull ? null : v;

        // ───────────────────────────────────────────────────────────── list
        [HttpGet("list")]
        public async Task<IActionResult> List([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerCode, [FromQuery] string? search,
            [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 100,
            [FromQuery] string? sortBy = null, [FromQuery] string? sortDir = null, CancellationToken ct = default)
        {
            try
            {
                //var f = BuildFilter(fromDate, toDate, dealerCode, search);
                //if (f == null) return StatusCode(StatusCodes.Status403Forbidden, new { message = "Dealer code is required." });
                //var (where, ps) = f.Value;
                //pageIndex = Math.Max(1, pageIndex);
                //pageSize = Math.Clamp(pageSize, 10, 500);

                //await using var con = NewConnection();
                //await con.OpenAsync(ct);

                //long total = 0; decimal netTotal = 0;
                //await using (var cnt = new SqlCommand($"SELECT COUNT_BIG(*), ISNULL(SUM(CAST([NetAmount] AS DECIMAL(18,2))), 0) FROM {Table} {where};", con) { CommandTimeout = 120 })
                //{
                //    cnt.Parameters.AddRange(Clone(ps));
                //    await using var rd = await cnt.ExecuteReaderAsync(ct);
                //    if (await rd.ReadAsync(ct)) { total = rd.GetInt64(0); netTotal = rd.GetDecimal(1); }
                //}

                //var rows = new List<Dictionary<string, object?>>();
                //var sql = $"SELECT {string.Join(", ", GridColumns.Select(Col))} FROM {Table} {where} " +
                //          $"ORDER BY {OrderBy(sortBy, sortDir)} OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;";
                //await using (var cmd = new SqlCommand(sql, con) { CommandTimeout = 120 })
                //{
                //    cmd.Parameters.AddRange(Clone(ps));
                //    cmd.Parameters.Add(new SqlParameter("@skip", SqlDbType.Int) { Value = (pageIndex - 1) * pageSize });
                //    cmd.Parameters.Add(new SqlParameter("@take", SqlDbType.Int) { Value = pageSize });
                //    await using var rd = await cmd.ExecuteReaderAsync(ct);
                //    while (await rd.ReadAsync(ct))
                //    {
                //        var row = new Dictionary<string, object?>();
                //        for (var i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = Json(rd.GetValue(i));
                //        rows.Add(row);
                //    }
                //}

                var f = BuildFilter(fromDate, toDate, dealerCode, search, requireLatest: true);
                if (f == null) return StatusCode(StatusCodes.Status403Forbidden, new { message = "Dealer code is required." });
                var (where, ps) = f.Value;
                pageIndex = Math.Max(1, pageIndex);
                pageSize = Math.Clamp(pageSize, 10, 500);

                var cteColumns = GridColumns
                 .Union(new[] { "InvoiceDate", "DealerCode", "InvoiceNo", "ChassisNo", "MotorNo", "SoldTo", "CusMob", "UpdatedAt", "NetAmount", "IsDeleted" }, StringComparer.OrdinalIgnoreCase)
                 .ToArray();
                var cte = BuildRankedCte(cteColumns);

                await using var con = NewConnection();
                await con.OpenAsync(ct);

                long total = 0; decimal netTotal = 0;
                var cntSql = $"{cte} SELECT COUNT_BIG(*), ISNULL(SUM(CAST([NetAmount] AS DECIMAL(18,2))), 0) FROM Ranked {where};";
                await using (var cnt = new SqlCommand(cntSql, con) { CommandTimeout = 120 })
                {
                    cnt.Parameters.AddRange(Clone(ps));
                    await using var rd = await cnt.ExecuteReaderAsync(ct);
                    if (await rd.ReadAsync(ct)) { total = rd.GetInt64(0); netTotal = rd.GetDecimal(1); }
                }

                var rows = new List<Dictionary<string, object?>>();
                var sql = $"{cte} SELECT {string.Join(", ", GridColumns.Select(Col))} FROM Ranked {where} " +
                          $"ORDER BY {OrderBy(sortBy, sortDir)} OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;";
                await using (var cmd = new SqlCommand(sql, con) { CommandTimeout = 120 })
                {
                    cmd.Parameters.AddRange(Clone(ps));
                    cmd.Parameters.Add(new SqlParameter("@skip", SqlDbType.Int) { Value = (pageIndex - 1) * pageSize });
                    cmd.Parameters.Add(new SqlParameter("@take", SqlDbType.Int) { Value = pageSize });
                    await using var rd = await cmd.ExecuteReaderAsync(ct);
                    while (await rd.ReadAsync(ct))
                    {
                        var row = new Dictionary<string, object?>();
                        for (var i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = Json(rd.GetValue(i));
                        rows.Add(row);
                    }
                }

                return Ok(new { totalRecords = total, totalNetAmount = netTotal, pageIndex, pageSize, data = rows });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Historical vehicle sale list failed");
                return StatusCode(500, new { message = ex.GetBaseException().Message });
            }
        }

        // ───────────────────────────────────────────────────────────── one sale (row click)
        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id, CancellationToken ct = default)
        {
            try
            {
                await using var con = NewConnection();
                await con.OpenAsync(ct);
                // await using var cmd = new SqlCommand($"SELECT {string.Join(", ", AllColumns.Select(Col))} FROM {Table} WHERE [Id] = @id;", con) { CommandTimeout = 60 };
                await using var cmd = new SqlCommand($"SELECT {string.Join(", ", AllColumns.Select(Col))} FROM {Table} WHERE [Id] = @id AND ISNULL([IsDeleted], 0) = 0;", con) { CommandTimeout = 60 };
                cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.BigInt) { Value = id });
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                if (!await rd.ReadAsync(ct)) return NotFound(new { message = "Sale not found." });

                var row = new Dictionary<string, object?>();
                for (var i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = Json(rd.GetValue(i));

                // same dealer scope as the list
                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowed = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    var dealer = row["DealerCode"]?.ToString() ?? "";
                    if (!allowed.Contains(dealer, StringComparer.OrdinalIgnoreCase))
                        return StatusCode(StatusCodes.Status403Forbidden, new { message = "This sale belongs to another dealer." });
                }
                return Ok(row);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Historical vehicle sale {Id} failed", id);
                return StatusCode(500, new { message = ex.GetBaseException().Message });
            }
        }

        // ───────────────────────────────────────────────────────────── Excel (streamed, all columns)
        [HttpGet("export")]
        public async Task<IActionResult> Export([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerCode, [FromQuery] string? search,
            [FromQuery] string? sortBy = null, [FromQuery] string? sortDir = null, CancellationToken ct = default)
        {
            try
            {
                //var f = BuildFilter(fromDate, toDate, dealerCode, search);
                //if (f == null) return StatusCode(StatusCodes.Status403Forbidden, new { message = "Dealer code is required." });
                //var (where, ps) = f.Value;

                //await using var con = NewConnection();
                //await con.OpenAsync(ct);
                //long count;
                //await using (var cnt = new SqlCommand($"SELECT COUNT_BIG(*) FROM {Table} {where};", con) { CommandTimeout = 120 })
                //{
                //    cnt.Parameters.AddRange(Clone(ps));
                //    count = (long)(await cnt.ExecuteScalarAsync(ct) ?? 0L);
                //}
                //if (count == 0) return BadRequest(new { message = "No records for this filter." });
                //if (count > MaxExportRows)
                //    return BadRequest(new { message = $"{count:N0} records match - the Excel export allows up to {MaxExportRows:N0}. Choose a dealer or a shorter date range." });

                //var path = Path.Combine(Path.GetTempPath(), $"hvs_{Guid.NewGuid():N}.xlsx");
                //await using (var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
                //await using (var cmd = new SqlCommand($"SELECT {string.Join(", ", AllColumns.Select(Col))} FROM {Table} {where} ORDER BY {OrderBy(sortBy, sortDir)};", con) { CommandTimeout = 600 })
                //{
                //    cmd.Parameters.AddRange(Clone(ps));
                //    await using var rd = await cmd.ExecuteReaderAsync(ct);
                //    await WriteXlsxAsync(rd, file, "Vehicle Sales", ct);
                //}

                var f = BuildFilter(fromDate, toDate, dealerCode, search, requireLatest: true);
                if (f == null) return StatusCode(StatusCodes.Status403Forbidden, new { message = "Dealer code is required." });
                var (where, ps) = f.Value;

                var cte = BuildRankedCte(AllColumns);

                await using var con = NewConnection();
                await con.OpenAsync(ct);

                long count;
                var cntSql = $"{cte} SELECT COUNT_BIG(*) FROM Ranked {where};";
                await using (var cnt = new SqlCommand(cntSql, con) { CommandTimeout = 120 })
                {
                    cnt.Parameters.AddRange(Clone(ps));
                    count = (long)(await cnt.ExecuteScalarAsync(ct) ?? 0L);
                }
                if (count == 0) return BadRequest(new { message = "No records for this filter." });
                if (count > MaxExportRows)
                    return BadRequest(new { message = $"{count:N0} records match - the Excel export allows up to {MaxExportRows:N0}. Choose a dealer or a shorter date range." });

                var path = Path.Combine(Path.GetTempPath(), $"hvs_{Guid.NewGuid():N}.xlsx");
                await using (var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
                await using (var cmd = new SqlCommand($"{cte} SELECT {string.Join(", ", AllColumns.Select(Col))} FROM Ranked {where} ORDER BY {OrderBy(sortBy, sortDir)};", con) { CommandTimeout = 600 })
                {
                    cmd.Parameters.AddRange(Clone(ps));
                    await using var rd = await cmd.ExecuteReaderAsync(ct);
                    await WriteXlsxAsync(rd, file, "Vehicle Sales", ct);
                }

                var dealerPart = string.IsNullOrWhiteSpace(dealerCode) ? "All"
                    : GetUserInfoFromToken.SplitCodes(dealerCode).Count > 3 ? $"{GetUserInfoFromToken.SplitCodes(dealerCode).Count}Dealers" : dealerCode.Replace(",", "_");
                var name = $"Historical_Vehicle_Sale_{dealerPart}_{DateTime.Now:yyyyMMdd}.xlsx";
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose);
                return File(stream, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Historical vehicle sale export failed");
                return StatusCode(500, new { message = ex.GetBaseException().Message });
            }
        }

        /// <summary>sheet XML written directly (fast for 100k+ rows); real numbers and dates, header row frozen</summary>
        private static async Task WriteXlsxAsync(SqlDataReader rd, Stream output, string sheetName, CancellationToken ct)
        {
            var inv = CultureInfo.InvariantCulture;
            using var doc = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook);
            var wbPart = doc.AddWorkbookPart();
            var stylesPart = wbPart.AddNewPart<WorkbookStylesPart>();
            stylesPart.Stylesheet = new Stylesheet(
                new NumberingFormats(new NumberingFormat { NumberFormatId = 164U, FormatCode = "dd.mm.yyyy" },
                                     new NumberingFormat { NumberFormatId = 165U, FormatCode = "dd.mm.yyyy hh:mm" }) { Count = 2U },
                new Fonts(new Font(), new Font(new Bold())) { Count = 2U },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
                          new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2U },
                new Borders(new Border()) { Count = 1U },
                new CellFormats(
                    new CellFormat(),                                                                    // 0 default
                    new CellFormat { FontId = 1U, ApplyFont = true },                                    // 1 header
                    new CellFormat { NumberFormatId = 164U, ApplyNumberFormat = true },                  // 2 date
                    new CellFormat { NumberFormatId = 165U, ApplyNumberFormat = true }) { Count = 4U }); // 3 date-time
            stylesPart.Stylesheet.Save();
            var wsPart = wbPart.AddNewPart<WorksheetPart>();

            await using (var part = wsPart.GetStream(FileMode.Create, FileAccess.Write))
            using (var x = System.Xml.XmlWriter.Create(part, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
            {
                const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                x.WriteStartDocument(true);
                x.WriteStartElement("worksheet", ns);
                x.WriteStartElement("sheetViews", ns); x.WriteStartElement("sheetView", ns); x.WriteAttributeString("workbookViewId", "0");
                x.WriteStartElement("pane", ns);
                x.WriteAttributeString("ySplit", "1"); x.WriteAttributeString("topLeftCell", "A2");
                x.WriteAttributeString("activePane", "bottomLeft"); x.WriteAttributeString("state", "frozen");
                x.WriteEndElement(); x.WriteEndElement(); x.WriteEndElement();
                x.WriteStartElement("sheetData", ns);

                void Text(string s, uint style)
                {
                    x.WriteStartElement("c", ns);
                    x.WriteAttributeString("t", "inlineStr");
                    if (style != 0) x.WriteAttributeString("s", style.ToString(inv));
                    x.WriteStartElement("is", ns); x.WriteStartElement("t", ns);
                    if (s.Length > 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]))) x.WriteAttributeString("xml", "space", null, "preserve");
                    x.WriteString(CleanXml(s));
                    x.WriteEndElement(); x.WriteEndElement(); x.WriteEndElement();
                }
                void Num(string v, uint style)
                {
                    x.WriteStartElement("c", ns);
                    if (style != 0) x.WriteAttributeString("s", style.ToString(inv));
                    x.WriteElementString("v", ns, v);
                    x.WriteEndElement();
                }

                x.WriteStartElement("row", ns);
                for (var i = 0; i < rd.FieldCount; i++) Text(rd.GetName(i), 1);
                x.WriteEndElement();

                var values = new object[rd.FieldCount];
                while (await rd.ReadAsync(ct))
                {
                    rd.GetValues(values);
                    x.WriteStartElement("row", ns);
                    foreach (var v in values)
                    {
                        switch (v)
                        {
                            case DBNull: x.WriteStartElement("c", ns); x.WriteEndElement(); break;
                            case DateTime d: Num(d.ToOADate().ToString(inv), d.TimeOfDay == TimeSpan.Zero ? 2U : 3U); break;
                            case DateTimeOffset dto: Num(dto.DateTime.ToOADate().ToString(inv), 3U); break;
                            case decimal m: Num(m.ToString(inv), 0); break;
                            case double db: Num(db.ToString("R", inv), 0); break;
                            case float fl: Num(fl.ToString("R", inv), 0); break;
                            case int n: Num(n.ToString(inv), 0); break;
                            case long l: Num(l.ToString(inv), 0); break;
                            case short sh: Num(sh.ToString(inv), 0); break;
                            case byte b: Num(b.ToString(inv), 0); break;
                            case bool bo: Text(bo ? "YES" : "NO", 0); break;
                            default: Text(Convert.ToString(v, inv) ?? "", 0); break;
                        }
                    }
                    x.WriteEndElement();
                }
                x.WriteEndElement(); // sheetData
                x.WriteEndElement(); // worksheet
                x.WriteEndDocument();
            }

            wbPart.Workbook = new Workbook(new Sheets(new Sheet { Id = wbPart.GetIdOfPart(wsPart), SheetId = 1U, Name = sheetName }));
            wbPart.Workbook.Save();
        }

        /// <summary>drop characters XML 1.0 does not allow (seen in imported text)</summary>
        private static string CleanXml(string s)
        {
            if (s.All(c => c == '\t' || c == '\n' || c == '\r' || c >= ' ')) return s;
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) if (c == '\t' || c == '\n' || c == '\r' || c >= ' ') sb.Append(c);
            return sb.ToString();
        }

        private static string BuildRankedCte(IEnumerable<string> columns)
        {
            var cols = string.Join(", ", columns.Select(Col));
            return $@"
                WITH Ranked AS (
                    SELECT {cols},
                           ROW_NUMBER() OVER (
                               PARTITION BY CASE
                                   WHEN [ChassisNo] IS NULL OR LTRIM(RTRIM([ChassisNo])) = ''
                                       THEN CONCAT('__ID__', CAST([Id] AS NVARCHAR(30)))
                                   ELSE UPPER(LTRIM(RTRIM([ChassisNo])))
                               END
                               ORDER BY [InvoiceDate] DESC, [UpdatedAt] DESC, [Id] DESC
                           ) AS [rn]
                    FROM {Table}
                )";
        }



        [HttpPost("sync")]
        public async Task<IActionResult> Sync([FromBody] VehicleSaleSyncRequest req, CancellationToken ct = default)
        {
            var syncAction = (req.Action ?? string.Empty).Trim().ToUpperInvariant();
            var dealerCode = (req.DealerCode ?? string.Empty).Trim();
            var invoiceNo = (req.InvoiceNo ?? string.Empty).Trim();

            if (syncAction != "INSERT" && syncAction != "UPDATE" && syncAction != "DELETE")
                return BadRequest(new { message = "Action must be INSERT, UPDATE, or DELETE." });

            if (string.IsNullOrWhiteSpace(dealerCode) || string.IsNullOrWhiteSpace(invoiceNo))
                return BadRequest(new { message = "DealerCode and InvoiceNo are required." });

            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized();
            if (!GetUserInfoFromToken.GetUserGroup(HttpContext) &&
                !GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext)
                    .Contains(dealerCode, StringComparer.OrdinalIgnoreCase))
                return Forbid();

            try
            {
                await using var con = NewConnection();
                await con.OpenAsync(ct);

                // 1) DELETE -> Soft delete only (IsDeleted = 1, DeletedOn = now)
                if (syncAction == "DELETE")
                {
                    const string delSql = $@"
                UPDATE {Table}
                SET [IsDeleted] = 1,
                    [DeletedOn] = SYSUTCDATETIME(),
                    [UpdatedAt] = SYSUTCDATETIME()
                WHERE [DealerCode] = @DealerCode
                  AND [InvoiceNo]  = @InvoiceNo
                  AND (@ChassisNo IS NULL OR @ChassisNo = '' OR [ChassisNo] = @ChassisNo);";

                    await using var cmd = new SqlCommand(delSql, con) { CommandTimeout = 60 };
                    cmd.Parameters.Add(new SqlParameter("@DealerCode", SqlDbType.NVarChar, 50) { Value = dealerCode });
                    cmd.Parameters.Add(new SqlParameter("@InvoiceNo", SqlDbType.NVarChar, 50) { Value = invoiceNo });
                    cmd.Parameters.Add(new SqlParameter("@ChassisNo", SqlDbType.NVarChar, 100) { Value = (object?)req.ChassisNo?.Trim() ?? DBNull.Value });

                    var affected = await cmd.ExecuteNonQueryAsync(ct);
                    if (affected == 0)
                        return NotFound(new { action = syncAction, dealerCode, invoiceNo, message = "Record not found to mark as deleted." });

                    return Ok(new { action = syncAction, dealerCode, invoiceNo, isDeleted = true, affectedRows = affected });
                }

                // Check existing record by (DealerCode, InvoiceNo)
                long? existingId = null;
                const string findSql = $@"
            SELECT TOP 1 [Id]
            FROM {Table}
            WHERE [DealerCode] = @DealerCode
              AND [InvoiceNo]  = @InvoiceNo
            ORDER BY [Id] DESC;";

                await using (var findCmd = new SqlCommand(findSql, con) { CommandTimeout = 60 })
                {
                    findCmd.Parameters.Add(new SqlParameter("@DealerCode", SqlDbType.NVarChar, 50) { Value = dealerCode });
                    findCmd.Parameters.Add(new SqlParameter("@InvoiceNo", SqlDbType.NVarChar, 50) { Value = invoiceNo });
                    var obj = await findCmd.ExecuteScalarAsync(ct);
                    if (obj != null && obj != DBNull.Value) existingId = Convert.ToInt64(obj);
                }

                // 2) INSERT -> Only if not already existing
                //if (syncAction == "INSERT")

                if (syncAction == "INSERT")
                {
                    if (!req.InvoiceDate.HasValue)
                        return BadRequest(new { action = syncAction, dealerCode, invoiceNo, message = "InvoiceDate is required for INSERT." });
                    if (existingId.HasValue)
                        return Conflict(new { action = syncAction, dealerCode, invoiceNo, id = existingId.Value, message = "Invoice already exists. Use UPDATE." });

                    const string insSql = $@"
                INSERT INTO {Table}
                (
                    [DealerCode], [DealerName], [InvoiceNo], [InvoiceDate], [Location], [LocCode],
                    [SoldTo], [CusMob], [ChassisNo], [MotorNo], [ItemModel], [OEMModel],
                    [ColorCode], [SaleType], [FinancedBy], [NetAmount], [Remarks],
                    [IsDeleted], [DeletedOn], [CreatedAt], [UpdatedAt]
                )
                OUTPUT INSERTED.[Id]
                VALUES
                (
                    @DealerCode, @DealerName, @InvoiceNo, @InvoiceDate, @Location, @LocCode,
                    @SoldTo, @CusMob, @ChassisNo, @MotorNo, @ItemModel, @OEMModel,
                    @ColorCode, @SaleType, @FinancedBy, @NetAmount, @Remarks,
                    0, NULL, SYSUTCDATETIME(), SYSUTCDATETIME()
                );";

                    await using var insCmd = new SqlCommand(insSql, con) { CommandTimeout = 60 };
                    AddSyncParams(insCmd, req, dealerCode, invoiceNo);
                    var newId = Convert.ToInt64(await insCmd.ExecuteScalarAsync(ct));

                    return Ok(new { action = syncAction, id = newId, dealerCode, invoiceNo, isDeleted = false });
                }

                // 3) UPDATE -> Update existing record (and restore IsDeleted = 0 if re-activated)
                if (!existingId.HasValue)
                    return NotFound(new { action = syncAction, dealerCode, invoiceNo, message = "Invoice not found. Use INSERT." });

                const string updSql = $@"
            UPDATE {Table}
            SET [DealerName] = COALESCE(@DealerName, [DealerName]),
                [InvoiceDate] = COALESCE(@InvoiceDate, [InvoiceDate]),
                [Location] = COALESCE(@Location, [Location]),
                [LocCode] = COALESCE(@LocCode, [LocCode]),
                [SoldTo] = COALESCE(@SoldTo, [SoldTo]),
                [CusMob] = COALESCE(@CusMob, [CusMob]),
                [ChassisNo] = COALESCE(@ChassisNo, [ChassisNo]),
                [MotorNo] = COALESCE(@MotorNo, [MotorNo]),
                [ItemModel] = COALESCE(@ItemModel, [ItemModel]),
                [OEMModel] = COALESCE(@OEMModel, [OEMModel]),
                [ColorCode] = COALESCE(@ColorCode, [ColorCode]),
                [SaleType] = COALESCE(@SaleType, [SaleType]),
                [FinancedBy] = COALESCE(@FinancedBy, [FinancedBy]),
                [NetAmount] = COALESCE(@NetAmount, [NetAmount]),
                [Remarks] = COALESCE(@Remarks, [Remarks]),
                [IsDeleted] = 0,
                [DeletedOn] = NULL,
                [UpdatedAt] = SYSUTCDATETIME()
            WHERE [Id] = @Id;";

                await using var updCmd = new SqlCommand(updSql, con) { CommandTimeout = 60 };
                AddSyncParams(updCmd, req, dealerCode, invoiceNo);
                updCmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.BigInt) { Value = existingId.Value });
                var rows = await updCmd.ExecuteNonQueryAsync(ct);

                return Ok(new { action = syncAction, id = existingId.Value, dealerCode, invoiceNo, isDeleted = false, affectedRows = rows });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Historical vehicle sale sync failed");
                return StatusCode(500, new { message = ex.GetBaseException().Message });
            }
        }

        private static void AddSyncParams(SqlCommand cmd, VehicleSaleSyncRequest req, string dealerCode, string invoiceNo)
        {
            cmd.Parameters.Add(new SqlParameter("@DealerCode", SqlDbType.NVarChar, 50) { Value = dealerCode });
            cmd.Parameters.Add(new SqlParameter("@DealerName", SqlDbType.NVarChar, 200) { Value = (object?)req.DealerName?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@InvoiceNo", SqlDbType.NVarChar, 50) { Value = invoiceNo });
            cmd.Parameters.Add(new SqlParameter("@InvoiceDate", SqlDbType.DateTime2) { Value = (object?)req.InvoiceDate ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@Location", SqlDbType.NVarChar, 200) { Value = (object?)req.Location?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@LocCode", SqlDbType.NVarChar, 50) { Value = (object?)req.LocCode?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@SoldTo", SqlDbType.NVarChar, 200) { Value = (object?)req.SoldTo?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@CusMob", SqlDbType.NVarChar, 50) { Value = (object?)req.CusMob?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@ChassisNo", SqlDbType.NVarChar, 100) { Value = (object?)req.ChassisNo?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@MotorNo", SqlDbType.NVarChar, 100) { Value = (object?)req.MotorNo?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@ItemModel", SqlDbType.NVarChar, 150) { Value = (object?)req.ItemModel?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@OEMModel", SqlDbType.NVarChar, 150) { Value = (object?)req.OEMModel?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@ColorCode", SqlDbType.NVarChar, 100) { Value = (object?)req.ColorCode?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@SaleType", SqlDbType.NVarChar, 100) { Value = (object?)req.SaleType?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@FinancedBy", SqlDbType.NVarChar, 150) { Value = (object?)req.FinancedBy?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@NetAmount", SqlDbType.Decimal) { Value = (object?)req.NetAmount ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@Remarks", SqlDbType.NVarChar, 500) { Value = (object?)req.Remarks?.Trim() ?? DBNull.Value });
        }






    }



}
