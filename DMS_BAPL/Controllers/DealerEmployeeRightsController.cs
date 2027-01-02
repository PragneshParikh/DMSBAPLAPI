// DMS_BAPL\Controllers\DealerEmployeeRightsController.cs
// 25.12.2026 Employee Rights (Angular /employee-rights): a dealer - or SuperAdmin for any dealer - gives each of the dealer's
// employees (EmployeeMaster, Location Login) the pages and buttons he may use. A dealer can give only what SuperAdmin gave
// the dealer in /role-menu-rights (the "ceiling"); the same ceiling is applied again at login (MenuPermissionResolver).
// An employee without rows here keeps using his location role, as before.
//   GET    api/menu-rights/dealer-employee/locations?dealerCode=
//   GET    api/menu-rights/dealer-employee/employees?dealerCode=&locationCode=
//   GET    api/menu-rights/dealer-employee/{employeeId}          pages the dealer has, with the employee's rights
//   POST   api/menu-rights/dealer-employee/save                   { employeeIds:[..], rights:[{ subMenuId, permission }] }
//   DELETE api/menu-rights/dealer-employee/{employeeId}          remove his own rights (back to the location role)
// Table: dbo.DealerEmployeeMenuRight (docs/04_dealer_employee_rights.sql).
using System.Security.Claims;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.MenuRightsService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/menu-rights/dealer-employee")]
    [ApiController]
    public class DealerEmployeeRightsController : ControllerBase
    {
        private readonly BapldmsvadContext _db;
        private readonly IMenuPermissionResolver _resolver;
        private readonly ILogger<DealerEmployeeRightsController> _log;

        public DealerEmployeeRightsController(BapldmsvadContext db, IMenuPermissionResolver resolver, ILogger<DealerEmployeeRightsController> log)
        {
            _db = db; _resolver = resolver; _log = log;
        }

        public sealed class SaveRequest
        {
            public List<int> EmployeeIds { get; set; } = new();
            public List<MenuRightItem> Rights { get; set; } = new();
        }

        private bool IsSuperAdmin => User.FindAll(ClaimTypes.Role).Any(r => r.Value.Equals("superadmin", StringComparison.OrdinalIgnoreCase));
        private bool IsEmployee => User.FindAll(ClaimTypes.Role).Any(r => r.Value.Equals("employee", StringComparison.OrdinalIgnoreCase));

        /// <summary>the dealer whose employees may be managed: SuperAdmin -> the one asked for; dealer -> his own; others -> none</summary>
        private (string? DealerCode, IActionResult? Error) Scope(string? requested)
        {
            if (User?.Identity?.IsAuthenticated != true)
                return (null, Unauthorized(new { success = false, message = "Session expired. Please log in again." }));
            if (IsSuperAdmin)
                return string.IsNullOrWhiteSpace(requested)
                    ? (null, BadRequest(new { success = false, message = "Please select a dealer." }))
                    : (requested.Trim(), null);
            var own = User.FindFirst("DealerCode")?.Value;
            if (IsEmployee || string.IsNullOrWhiteSpace(own) || own.Contains(','))
                return (null, StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Only SuperAdmin or the dealer can give employee rights." }));
            return (own.Trim(), null);
        }

        [HttpGet("locations")]
        public async Task<IActionResult> Locations([FromQuery] string? dealerCode, CancellationToken ct)
        {
            var (dc, err) = Scope(dealerCode); if (err != null) return err;
            var locs = await _db.LocationMasters.AsNoTracking()
                .Where(l => l.Dealercode == dc)
                .Select(l => new { code = l.Loccode, name = l.Locname })
                .Distinct().OrderBy(l => l.code).ToListAsync(ct);
            var counts = await _db.EmployeeMasters.AsNoTracking().Where(e => e.DealerCode == dc)
                .GroupBy(e => e.LocationCode).Select(g => new { g.Key, n = g.Count() }).ToListAsync(ct);
            return Ok(locs.Select(l => new { l.code, l.name, employees = counts.FirstOrDefault(c => c.Key == l.code)?.n ?? 0 }));
        }

        [HttpGet("employees")]
        public async Task<IActionResult> Employees([FromQuery] string? dealerCode, [FromQuery] string? locationCode, CancellationToken ct)
        {
            var (dc, err) = Scope(dealerCode); if (err != null) return err;
            var q = _db.EmployeeMasters.AsNoTracking().Where(e => e.DealerCode == dc);
            if (!string.IsNullOrWhiteSpace(locationCode)) q = q.Where(e => e.LocationCode == locationCode);
            var list = await q.OrderBy(e => e.EmployeeCode)
                .Select(e => new { e.Id, e.EmployeeCode, e.FirstName, e.LastName, e.LocationCode, e.Designation, e.IsActive, e.LocationLoginId, e.EmailId })
                .ToListAsync(ct);
            var withRights = await OwnEmployeeIdsAsync(list.Select(e => e.Id).ToList(), ct);
            return Ok(list.Select(e => new
            {
                employeeId = e.Id, employeeCode = e.EmployeeCode, name = $"{e.FirstName} {e.LastName}".Trim(),
                locationCode = e.LocationCode, designation = e.Designation, isActive = e.IsActive,
                canLogin = !string.IsNullOrWhiteSpace(e.LocationLoginId) || !string.IsNullOrWhiteSpace(e.EmailId), hasOwnRights = withRights.Contains(e.Id)
            }));
        }

        /// <summary>pages the dealer has (ceiling), grouped by menu, with this employee's current rights</summary>
        [HttpGet("{employeeId:int}")]
        public async Task<IActionResult> Matrix(int employeeId, CancellationToken ct)
        {
            var emp = await _db.EmployeeMasters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId, ct);
            if (emp == null) return NotFound(new { success = false, message = "Employee not found." });
            var (dc, err) = Scope(emp.DealerCode); if (err != null) return err;
            if (!string.Equals(dc, emp.DealerCode, StringComparison.OrdinalIgnoreCase))
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "This employee belongs to another dealer." });

            var ceiling = await _resolver.DealerCeilingAsync(emp.DealerCode, ct);
            var mine = await RowsAsync(employeeId, ct);
            var menus = await _db.MenuMasters.AsNoTracking().ToListAsync(ct);
            // 02.01.2027 one group per top-level menu (Master / Process / ...) like /role-menu-rights: each page followed by its
            // own sub-pages (parentSubMenuId). A folder without a path in between shows as a name prefix ("B2B Job Card › Add").
            var pageIds = menus.Where(m => m.ParentMenuId != null && m.IsActive && !string.IsNullOrWhiteSpace(m.PathName)
                                           && ceiling.GetValueOrDefault(m.Id) > 0).Select(m => m.Id).ToHashSet();
            var kids = menus.Where(m => m.ParentMenuId != null && m.IsActive).ToLookup(m => m.ParentMenuId!.Value);
            var groups = menus.Where(m => m.ParentMenuId == null && m.IsActive)
                .OrderBy(r => r.SerialNo).ThenBy(r => r.MenuName)
                .Select(root =>
                {
                    var list = new List<object>();
                    var seen = new HashSet<int>();
                    void Walk(int parentId, int? parentPage, string prefix, int depth)
                    {
                        if (depth > 8) return;
                        foreach (var p in kids[parentId].OrderBy(k => k.SerialNo).ThenBy(k => k.MenuName))
                        {
                            if (!seen.Add(p.Id)) continue;
                            if (pageIds.Contains(p.Id))
                            {
                                list.Add(new
                                {
                                    subMenuId = p.Id, menuName = prefix + p.MenuName, pathName = p.PathName, moduleName = p.ModuleName,
                                    parentSubMenuId = parentPage,
                                    allowed = ceiling[p.Id] & MenuPermission.Available(p.Id) | MenuPermission.View,
                                    permission = mine.GetValueOrDefault(p.Id) & ceiling[p.Id],
                                    extras = MenuActionCatalog.Pages.TryGetValue(p.Id, out var cp) && cp.Extras != null
                                        ? cp.Extras.Where(x => (ceiling[p.Id] & x.Bit) != 0).Select(x => new { bit = x.Bit, label = x.Label }).ToArray()
                                        : Array.Empty<object>()
                                });
                                Walk(p.Id, p.Id, "", depth + 1);
                            }
                            else Walk(p.Id, parentPage, prefix + p.MenuName + " › ", depth + 1);
                        }
                    }
                    Walk(root.Id, null, "", 0);
                    return new { menuId = root.Id, menuName = root.MenuName, subMenus = list };
                })
                .Where(g => g.subMenus.Count > 0).ToList();
            return Ok(new { employeeId, dealerCode = emp.DealerCode, hasOwnRights = mine.Count > 0, groups });
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveRequest req, CancellationToken ct)
        {
            var ids = (req?.EmployeeIds ?? new()).Where(i => i > 0).Distinct().ToList();
            if (ids.Count == 0) return BadRequest(new { success = false, message = "Select at least one employee." });
            var emps = await _db.EmployeeMasters.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.DealerCode }).ToListAsync(ct);
            if (emps.Count != ids.Count) return NotFound(new { success = false, message = "One or more employees were not found." });
            var dealers = emps.Select(e => e.DealerCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (dealers.Count != 1) return BadRequest(new { success = false, message = "Select employees of one dealer." });
            var (dc, err) = Scope(dealers[0]); if (err != null) return err;
            if (!string.Equals(dc, dealers[0], StringComparison.OrdinalIgnoreCase))
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "These employees belong to another dealer." });

            var ceiling = await _resolver.DealerCeilingAsync(dealers[0], ct);
            var parent = await _db.MenuMasters.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.ParentMenuId ?? m.Id, ct);
            var rows = (req!.Rights ?? new()).Where(r => parent.ContainsKey(r.SubMenuId))
                .GroupBy(r => r.SubMenuId).Select(g => g.Last())
                .Select(r =>
                {
                    var p = r.Permission & ceiling.GetValueOrDefault(r.SubMenuId) & MenuPermission.Available(r.SubMenuId);
                    if (p > 0) p |= MenuPermission.View;
                    return new { r.SubMenuId, MenuId = parent[r.SubMenuId], Permission = p };
                })
                .Where(r => r.Permission > 0).ToList();

            var user = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.Identity?.Name ?? "unknown";
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                foreach (var id in ids)
                {
                    await _db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.DealerEmployeeMenuRight WHERE EmployeeId = {id}", ct);
                    foreach (var r in rows)
                        await _db.Database.ExecuteSqlInterpolatedAsync(
                            $"INSERT INTO dbo.DealerEmployeeMenuRight (EmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate) VALUES ({id}, {r.MenuId}, {r.SubMenuId}, {r.Permission}, {user}, {DateTime.Now})", ct);
                }
                await tx.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                _log.LogError(ex, "Employee rights save failed");
                var msg = ex.GetBaseException().Message.Contains("DealerEmployeeMenuRight")
                    ? "Employee rights table is missing - run docs/04_dealer_employee_rights.sql on the database."
                    : "Employee rights not saved: " + ex.GetBaseException().Message;
                return StatusCode(500, new { success = false, message = msg });
            }
            MenuPermissionResolver.Invalidate();
            return Ok(new { success = true, message = $"Rights saved for {ids.Count} employee(s) - {rows.Count} page(s). They apply at the employee's next page load." });
        }

        [HttpDelete("{employeeId:int}")]
        public async Task<IActionResult> Reset(int employeeId, CancellationToken ct)
        {
            var emp = await _db.EmployeeMasters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId, ct);
            if (emp == null) return NotFound(new { success = false, message = "Employee not found." });
            var (dc, err) = Scope(emp.DealerCode); if (err != null) return err;
            if (!string.Equals(dc, emp.DealerCode, StringComparison.OrdinalIgnoreCase))
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "This employee belongs to another dealer." });
            await _db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.DealerEmployeeMenuRight WHERE EmployeeId = {employeeId}", ct);
            MenuPermissionResolver.Invalidate();
            return Ok(new { success = true, message = "Own rights removed - the employee uses his location role again." });
        }

        private sealed record Row(int SubMenuId, int Permission);
        private sealed record IdRow(int Value);

        private async Task<Dictionary<int, int>> RowsAsync(int employeeId, CancellationToken ct)
        {
            try
            {
                var rows = await _db.Database.SqlQuery<Row>(
                    $"SELECT SubMenuId, Permission FROM dbo.DealerEmployeeMenuRight WHERE EmployeeId = {employeeId}").ToListAsync(ct);
                return rows.GroupBy(r => r.SubMenuId).ToDictionary(g => g.Key, g => g.Aggregate(0, (a, r) => a | r.Permission));
            }
            catch { return new Dictionary<int, int>(); }
        }

        private async Task<HashSet<int>> OwnEmployeeIdsAsync(List<int> ids, CancellationToken ct)
        {
            if (ids.Count == 0) return new HashSet<int>();
            try
            {
                var csv = string.Join(",", ids);
                var found = await _db.Database.SqlQuery<int>(
                    $"SELECT DISTINCT EmployeeId AS Value FROM dbo.DealerEmployeeMenuRight WHERE EmployeeId IN (SELECT CAST(value AS int) FROM STRING_SPLIT({csv}, ','))").ToListAsync(ct);
                return found.ToHashSet();
            }
            catch { return new HashSet<int>(); }
        }
    }
}
