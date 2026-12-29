using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Data.Repositories.MenuRightsRepo;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/menu-rights/designation")]
    [ApiController]
    public sealed class DesignationMenuRightsController : ControllerBase
    {
        private readonly BapldmsvadContext _context;
        private readonly IMenuRightsRepo _rightsRepo;
        private readonly ILogger<DesignationMenuRightsController> _logger;

        public DesignationMenuRightsController(
            BapldmsvadContext context,
            IMenuRightsRepo rightsRepo,
            ILogger<DesignationMenuRightsController> logger)
        {
            _context = context;
            _rightsRepo = rightsRepo;
            _logger = logger;
        }

        public sealed class SaveDesignationMenuRightsRequest
        {
            public int DesignationId { get; set; }
            public List<MenuRightItem> Rights { get; set; } = new();
        }

        private IActionResult? Guard()
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized(new { success = false, message = "Session expired. Please log in again." });
            if (!(User?.FindAll(System.Security.Claims.ClaimTypes.Role).Any(r =>
                    r.Value.Equals("superadmin", StringComparison.OrdinalIgnoreCase)) ?? false))
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { success = false, message = "Only SuperAdmin can change designation rights." });
            return null;
        }

        private static int Clean(int subMenuId, int permission)
        {
            var cleaned = permission & MenuPermission.Available(subMenuId);
            return cleaned > 0 ? cleaned | MenuPermission.View : 0;
        }

        [HttpGet("list")]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            var denied = Guard();
            if (denied != null) return denied;

            var designationQuery =
                from designation in _context.DesignationMasters.AsNoTracking()
                join department in _context.DepartmentMasters.AsNoTracking()
                    on designation.DepartmentId equals department.DepartmentId into departmentRows
                from department in departmentRows.DefaultIfEmpty()
                where designation.IsActive &&
                    (designation.ApplicableTo == "BGEmployee" || designation.ApplicableTo == "Both")
                orderby designation.DesignationName
                select new
                {
                    designationId = designation.DesignationId,
                    designationName = designation.DesignationName,
                    departmentId = designation.DepartmentId,
                    departmentName = department != null ? department.DepartmentName : null,
                    isActive = designation.IsActive
                };
            var designations = await designationQuery.ToListAsync(cancellationToken);

            return Ok(designations);
        }

        [HttpGet("{designationId:int}")]
        public async Task<IActionResult> Get(
            int designationId,
            [FromQuery] string? roleId,
            CancellationToken cancellationToken)
        {
            var denied = Guard();
            if (denied != null) return denied;

            try
            {
                var tree = await _rightsRepo.GetMenuTreeWithRightsAsync(roleId);
                var own = await BgEmployeeAccess.GetDesignationRightsAsync(_context, designationId, cancellationToken);
                var hasOwn = own != null && own.Count > 0;

                if (hasOwn)
                {
                    var lookup = own!.GroupBy(r => r.SubMenuId)
                        .ToDictionary(x => x.Key, x => x.Aggregate(0, (a, r) => a | r.Permission));
                    foreach (var sub in tree.SelectMany(t => t.SubMenus))
                        sub.Permission = lookup.TryGetValue(sub.SubMenuId, out var permission) ? permission : 0;
                }

                return Ok(new
                {
                    designationId,
                    hasOwnRights = hasOwn,
                    tableReady = own != null,
                    groups = tree
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Designation rights {DesignationId} failed", designationId);
                return StatusCode(500, new { success = false, message = ex.GetBaseException().Message });
            }
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveDesignationMenuRightsRequest request)
        {
            var denied = Guard();
            if (denied != null) return denied;
            if (request == null || request.DesignationId <= 0)
                return BadRequest(new { success = false, message = "Select a designation." });

            var exists = await _context.DesignationMasters.AsNoTracking()
                .AnyAsync(d => d.DesignationId == request.DesignationId &&
                    (d.ApplicableTo == "BGEmployee" || d.ApplicableTo == "Both"));
            if (!exists)
                return NotFound(new { success = false, message = "BG employee designation not found." });

            var parentLookup = await _context.MenuMasters.AsNoTracking()
                .Select(m => new { m.Id, m.ParentMenuId })
                .ToDictionaryAsync(m => m.Id, m => m.ParentMenuId ?? m.Id);

            var rows = (request.Rights ?? new List<MenuRightItem>())
                .Where(r => parentLookup.ContainsKey(r.SubMenuId))
                .GroupBy(r => r.SubMenuId)
                .Select(x => x.Last())
                .Select(r => new
                {
                    r.SubMenuId,
                    MenuId = parentLookup[r.SubMenuId],
                    Permission = Clean(r.SubMenuId, r.Permission)
                })
                .Where(r => r.Permission > 0)
                .ToList();

            var user = GetUserInfoFromToken.GetUserIdFromToken(HttpContext) ?? "admin";
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM dbo.BgDesignationMenuRight WHERE DesignationId = {request.DesignationId}");
                foreach (var row in rows)
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO dbo.BgDesignationMenuRight (DesignationId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate) VALUES ({request.DesignationId}, {row.MenuId}, {row.SubMenuId}, {row.Permission}, {user}, {DateTime.Now})");
                }
                await transaction.CommitAsync();
                DMS_BAPL_Data.Services.MenuRightsService.MenuPermissionResolver.Invalidate();
                return Ok(new { success = true, message = $"Designation rights saved ({rows.Count} page(s))." });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Designation rights {DesignationId} failed", request.DesignationId);
                var message = ex.GetBaseException().Message;
                if (message.Contains("BgDesignationMenuRight", StringComparison.OrdinalIgnoreCase))
                    message = "Table BgDesignationMenuRight is missing. Run DBScripts/BgDesignationMenuRight.sql.";
                return StatusCode(500, new { success = false, message = "Designation rights not saved: " + message });
            }
        }

        [HttpDelete("{designationId:int}")]
        public async Task<IActionResult> Reset(int designationId)
        {
            var denied = Guard();
            if (denied != null) return denied;
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM dbo.BgDesignationMenuRight WHERE DesignationId = {designationId}");
                DMS_BAPL_Data.Services.MenuRightsService.MenuPermissionResolver.Invalidate();
                return Ok(new { success = true, message = "Designation now uses the role rights." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.GetBaseException().Message });
            }
        }
    }
}
