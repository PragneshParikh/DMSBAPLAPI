using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.Repositories.DealerManagerRepo;
using DMS_BAPL_Data.Services.MenuMasterService;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.MenuRightsService;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/menu")]
    [ApiController]
    public class MenuController : ControllerBase
    {
        private readonly IMenuService _menuService;
        private readonly ILogger<MenuController> _logger;

        // NEW — needed for GetMyAccess below. Same repo DealerManagerController
        // already uses for the identical roleId -> granted-forms lookup.
        private readonly IDealerManagerRepo _dealerManagerRepo;

        private readonly IMenuPermissionResolver _resolver;
        private readonly BapldmsvadContext _db;

        public MenuController(IMenuService menuService, ILogger<MenuController> logger, IDealerManagerRepo dealerManagerRepo,
                              IMenuPermissionResolver resolver, BapldmsvadContext db)
        {
            _menuService = menuService;
            _logger = logger;
            _dealerManagerRepo = dealerManagerRepo;
            _resolver = resolver;
            _db = db;
        }

        /// <summary>
        /// Retrieves all menu items available in the system for the authenticated user.
        /// </summary>
        /// <returns>A list of <see cref="MenuMasterViewModel"/> objects representing the menu items.</returns>
        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<MenuMasterViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IEnumerable<MenuMasterViewModel>>> GetMenuItems()
        {
            try
            {
                // GetUserIdFromToken() falls back to a hard-coded "CUS0345A" when the
                // JWT is missing/expired/invalid. That dummy user has no roles, so the
                // sidebar silently showed only the "MENU" title. Fail loudly instead.
                if (User?.Identity?.IsAuthenticated != true)
                {
                    _logger.LogWarning("GET api/menu: request has no valid JWT (missing, expired or failed validation). AuthHeaderPresent={HasHeader}",
                        Request.Headers.ContainsKey("Authorization"));
                    return Unauthorized(new { success = false, message = "Session expired or invalid token. Please log in again." });
                }

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                var menuItems = await _menuService.GetMenuItems();
                return Ok(menuItems);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while fetching menu items");
                throw;
            }
        }

        /// <summary>
        /// NEW — this is the endpoint MenuService.getMyAccess() on the Angular
        /// side has been calling all along (GET {apiUrl}/menu/my-access). It
        /// was 404ing not because of a route mismatch (this controller/route
        /// already existed) but because this specific action never existed on
        /// it. Mirrors DealerManagerController.GetMyAccess(): reads the
        /// "LocationRoleId" claim a Location Login JWT carries, and resolves
        /// that role's granted forms via GetMenuAccessByRoleIdAsync.
        /// </summary>
        /// <summary>sidebar groups from the employee's own rights; null when he has none (location role applies)</summary>
        private async Task<List<object>?> OwnEmployeeGroupsAsync()
        {
            // location login or own login account of a dealer's employee - null when he has no own rights
            var rights = await _resolver.DealerEmployeeRightsAsync(User);
            if (rights == null) return null;
            var menus = await _db.MenuMasters.AsNoTracking().OrderBy(m => m.SerialNo).ToListAsync();
            return menus.Where(m => m.ParentMenuId == null)
                .Select(top => new
                {
                    TopMenuId = top.Id,
                    TopMenuName = top.MenuName,
                    Items = menus.Where(s => s.ParentMenuId == top.Id && (rights.GetValueOrDefault(s.Id) & 1) == 1)
                        .Select(s => new { SubMenuId = s.Id, MenuName = s.MenuName, PathName = s.PathName, ModuleName = s.ModuleName, IsGranted = true })
                        .ToList()
                })
                .Where(g => g.Items.Count > 0)
                .Cast<object>().ToList();
        }

        [HttpGet("my-access")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetMyAccess()
        {
            try
            {
                // 25.12.2026 an employee with his own rights (given by the dealer on /employee-rights): exactly those pages
                var own = await OwnEmployeeGroupsAsync();
                if (own != null) return Ok(new { roleId = (string?)null, groups = own });

                var roleId = User.FindFirst("LocationRoleId")?.Value;

                if (string.IsNullOrWhiteSpace(roleId))
                    return Ok(new { groups = Array.Empty<object>() }); // no location role assigned — empty sidebar, not an error

                var full = await _dealerManagerRepo.GetMenuAccessByRoleIdAsync(roleId, module: null, area: null);

                if (full == null)
                    return Ok(new { groups = Array.Empty<object>() });

                var grantedOnly = full.Groups.Select(g => new
                {
                    g.TopMenuId,
                    g.TopMenuName,
                    Items = g.Items.Where(i => i.IsGranted).ToList()
                }).Where(g => g.Items.Count > 0).ToList();

                return Ok(new { roleId, groups = grantedOnly });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching location menu access");
                return StatusCode(500, "An error occurred while fetching your access.");
            }
        }
    }
}