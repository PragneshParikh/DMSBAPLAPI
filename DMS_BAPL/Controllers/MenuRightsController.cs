using DMS_BAPL_Data.Services.MenuRightsService;
using DMS_BAPL_Api.Security;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/menu-rights")]
    [ApiController]
    public class MenuRightsController : ControllerBase
    {
        private readonly IMenuRightsService _service;
        private readonly IMenuPermissionResolver _resolver;

        public MenuRightsController(IMenuRightsService service, IMenuPermissionResolver resolver)
        {
            _service = service;
            _resolver = resolver;
        }

        /// <summary>25.12.2026 only SuperAdmin may change anybody's rights</summary>
        private IActionResult? AdminOnly()
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized(new { success = false, message = "Session expired. Please log in again." });
            // 25.12.2026 only SuperAdmin gives or removes access
            if (!(User?.FindAll(System.Security.Claims.ClaimTypes.Role).Any(r => r.Value.Equals("superadmin", StringComparison.OrdinalIgnoreCase)) ?? false))
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Only SuperAdmin can change menu rights." });
            return null;
        }

        /// <summary>
        /// 25.12.2026 GET api/menu-rights/action-catalog - every action bit, and per page (SubMenuId) the actions it really has.
        /// Role Menu Rights shows only these; pages not listed offer View / Add / Edit / Delete / Print / Export.
        /// </summary>
        [HttpGet("action-catalog")]
        public async Task<IActionResult> ActionCatalog()
        {
            await ScreenMap.EnsureAsync(HttpContext.RequestServices, HttpContext.RequestAborted);
            var pages = MenuActionCatalog.Pages.Select(p => new
            {
                subMenuId = p.Key, path = p.Value.Path, mask = p.Value.Mask | MenuPermission.View | p.Value.ExtraMask,
                // 25.12.2026 page-specific buttons with their own right
                extras = (p.Value.Extras ?? Array.Empty<MenuExtraAction>()).Select(e => new { bit = e.Bit, label = e.Label })
            }).ToList();
            // 29.12.2026 a sub-screen offers the same actions / page buttons as its page
            foreach (var s in ScreenMap.Screens)
                if (MenuActionCatalog.Pages.TryGetValue(s.ParentId, out var pp))
                    pages.Add(new
                    {
                        subMenuId = s.Id, path = s.Path, mask = pp.Mask | MenuPermission.View | pp.ExtraMask,
                        extras = (pp.Extras ?? Array.Empty<MenuExtraAction>()).Select(e => new { bit = e.Bit, label = e.Label })
                    });
            return Ok(new
            {
                actions = MenuPermission.Actions.Select(a => new { bit = a.Bit, key = a.Key, label = a.Label }),
                defaultMask = MenuPermission.Legacy | MenuPermission.Export,
                pages,
                // 29.12.2026 sub-screens with their own rights row: the app matches them to its routes by page + path
                screens = ScreenMap.Screens.Select(s => new { subMenuId = s.Id, parentId = s.ParentId, path = s.Path })
            });
        }

        /// <summary>25.12.2026 GET api/menu-rights/my - the logged-in user's effective rights (what the server filter checks)</summary>
        [HttpGet("my")]
        public async Task<IActionResult> MyRights(CancellationToken ct)
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized(new { success = false, message = "Session expired. Please log in again." });
            var rights = await _resolver.GetAsync(User, ct);
            return Ok(new
            {
                fullAccess = rights == null,
                rights = (rights ?? new Dictionary<int, int>()).Select(r => new { subMenuId = r.Key, permission = r.Value })
            });
        }

        [HttpGet("dealers")]
        public async Task<IActionResult> GetDealers()
        {
            try
            {
                var result = await _service.GetDealers();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Role-wise Menu Rights: full MenuMaster tree with this role's permissions.</summary>
        [HttpGet("role/{roleId}")]
        public async Task<IActionResult> GetRoleMenuRights(string roleId)
        {
            try
            {
                if (User?.Identity?.IsAuthenticated != true)
                    return Unauthorized(new { success = false, message = "Session expired. Please log in again." });

                if (string.IsNullOrWhiteSpace(roleId))
                    return BadRequest(new { success = false, message = "RoleId is required." });

                var result = await _service.GetMenuRightsForRole(roleId);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Role-wise Menu Rights: save permissions for a role (0 = no access).</summary>
        [HttpPost("role/save")]
        public async Task<IActionResult> SaveRoleMenuRights([FromBody] SaveRoleMenuRightsRequest request)
        {
            try
            {
                var denied = AdminOnly(); if (denied != null) return denied;

                if (request == null || string.IsNullOrWhiteSpace(request.RoleId))
                    return BadRequest(new { success = false, message = "RoleId is required." });

                if (await _service.IsGenericEmployeeRole(request.RoleId))
                    return BadRequest(new { success = false, message = "Dealer employee access is managed separately. Assign rights to BG employees individually." });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                await _service.SaveRoleMenuRights(request, userId);
                MenuPermissionResolver.Invalidate();   // 25.12.2026 new rights apply at once

                var granted = request.Rights?.Count(r => r.Permission > 0) ?? 0;
                return Ok(new { success = true, message = $"Menu rights saved successfully ({granted} page(s) assigned)." });
            }
            catch (Exception ex)
            {
                // EF wraps the SQL error - return the real reason, not "see the inner exception".
                return StatusCode(500, new { success = false, message = "Menu rights not saved: " + ex.GetBaseException().Message });
            }
        }

        [HttpGet("{dealerCode}")]
        public async Task<IActionResult> GetMenuRights(string dealerCode)
        {
            try
            {
                var result = await _service.GetMenuRightsForDealer(dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpPost("save")]
        public async Task<IActionResult> SaveMenuRights([FromBody] SaveMenuRightsRequest request)
        {
            try
            {
                var denied = AdminOnly(); if (denied != null) return denied;
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                var roleId = await _service.SaveMenuRights(request, userId);
                MenuPermissionResolver.Invalidate();

                if (roleId == null)
                    return BadRequest(new { success = false, message = "This dealer has no role assigned. Assign a role first via Dealer Role Assignment Master." });

                return Ok(new { success = true, message = "Menu rights saved successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
    }
}