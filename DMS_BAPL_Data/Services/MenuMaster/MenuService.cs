using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Data.Repositories.MenuMasterRepo;
using DMS_BAPL_Data.Repositories.RoleRepo;
using DMS_BAPL_Data.Repositories.RoleWiseMenuRightRepo;
using DMS_BAPL_Data.Services.MenuRightsService;
using DMS_BAPL_Utils.Helpers;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.MenuMasterService
{
    public class MenuService : IMenuService
    {
        private readonly IMenuRepo _menuRepo;
        private readonly IRoleRepo _roleRepo;
        private readonly BAPLdbIdentityContext _context;
        private readonly IRoleWiseMenuRightRepo _roleWiseMenuRightRepo;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<MenuService> _logger;
        private readonly BapldmsvadContext _dmsContext;
        private readonly IMenuPermissionResolver _permissions;

        public MenuService(IMenuRepo menuRepo, IRoleRepo roleRepo, IHttpContextAccessor httpContextAccessor, IRoleWiseMenuRightRepo roleWiseMenuRightRepo, BAPLdbIdentityContext context, ILogger<MenuService> logger, BapldmsvadContext dmsContext, IMenuPermissionResolver permissions)
        {
            _permissions = permissions;
            _logger = logger;
            _dmsContext = dmsContext;
            _menuRepo = menuRepo;
            _roleRepo = roleRepo;
            _roleWiseMenuRightRepo = roleWiseMenuRightRepo;
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        //public async Task<List<MenuMasterViewModel>> GetMenuItems()
        //{
        //    try
        //    {
        //        var userId = GetUserInfoFromToken.GetUserIdFromToken(_httpContextAccessor.HttpContext);

        //        var menus = await _menuRepo.GetMenuItems();

        //        var userRoles = await _context.Set<IdentityUserRole<string>>()
        //            .Where(x => x.UserId == userId)
        //            .ToListAsync();

        //        var roleId = userRoles.Select(x => x.RoleId).FirstOrDefault();

        //        var roleRights = await _roleWiseMenuRightRepo.GetMenuRightByRoleId(roleId);

        //        var allowedSubMenuIds = roleRights
        //            .Where(x => x.Permission > 0)
        //            .Select(x => x.SubMenuId)
        //            .ToHashSet();

        //        var parentMenus = menus
        //            .Where(x => x.ParentMenuId == null)
        //            .OrderBy(x => x.MenuName)
        //            .ThenBy(x => x.SerialNo)
        //            .Select(menu =>
        //            {
        //                var children = menus
        //                .Where(x => x.ParentMenuId == menu.Id
        //                && roleRights.Any(r => r.SubMenuId == x.Id && r.Permission > 0))
        //                .OrderBy(x => x.SerialNo)
        //                .Select(child => new MenuMasterViewModel
        //                {
        //                    id = child.Id,
        //                    label = child.MenuName,
        //                    link = child.PathName,
        //                    parentId = child.ParentMenuId,
        //                    module = child.ModuleName
        //                })
        //                .ToList();

        //                var hasChildren = children.Any();

        //                var hasAccess = roleRights
        //                .Any(r => r.SubMenuId == menu.Id && r.Permission > 0);

        //                if (hasChildren)
        //                {
        //                    return new MenuMasterViewModel
        //                    {
        //                        id = menu.Id,
        //                        label = menu.MenuName,
        //                        icon = "ri-dashboard-2-line",
        //                        isCollapsed = true,
        //                        subItems = children
        //                    };
        //                }

        //                if (hasAccess)
        //                {
        //                    return new MenuMasterViewModel
        //                    {
        //                        id = menu.Id,
        //                        label = menu.MenuName,
        //                        link = menu.PathName,
        //                        icon = "ri-dashboard-2-line"
        //                    };
        //                }

        //                return null;
        //            })
        //            .Where(x => x != null)
        //            .ToList();

        //        var result = new List<MenuMasterViewModel>
        //        {
        //            new MenuMasterViewModel
        //            {
        //                id = 1000,
        //                label = "MENU",
        //                isTitle = true
        //            }
        //        };

        //        result.AddRange(parentMenus);

        //        return result;
        //    }
        //    catch (Exception)
        //    {
        //        throw;
        //    }
        //}
        public async Task<List<MenuMasterViewModel>> GetMenuItems()
        {
            try
            {
                var userId = GetUserInfoFromToken.GetUserIdFromToken(_httpContextAccessor.HttpContext);

                // 29.12.2026 sub-screens (IsScreen) have rights but are never sidebar links
                // 02.01.2027 inactive menus (Role Menu Rights > Active off) are hidden for everyone, SuperAdmin too;
                // an inactive group hides all its pages
                var menus = (await _menuRepo.GetMenuItems()).Where(m => !m.IsScreen && m.IsActive).ToList();


                var roleIds = new List<string>();

                var locationRoleId = _httpContextAccessor.HttpContext?.User?.FindFirst("LocationRoleId")?.Value;
                if (!string.IsNullOrWhiteSpace(locationRoleId))
                {
                    roleIds.Add(locationRoleId);
                }

                var userRoles = await _context.Set<IdentityUserRole<string>>()
                    .Where(x => x.UserId == userId)
                    .ToListAsync();
                roleIds.AddRange(userRoles.Select(x => x.RoleId));

                // 27.11.2026 - BG employees: the roles ticked in BG Employee Master (Service / Sales ...) decide the
                // menus. The generic "Employee" login role is dropped then - otherwise pages removed from
                // "Service" in Role Menu Rights still showed because "Employee" had them. Employee-wise rights
                // (BgEmployeeMenuRight) override both.
                var identityUser = await _context.Users.AsNoTracking()
                    .Where(user => user.Id == userId)
                    .Select(user => new { user.Email, user.UserName })
                    .FirstOrDefaultAsync();
                var bgEmp = await BgEmployeeAccess.ResolveAsync(
                    _dmsContext, new[] { identityUser?.Email, identityUser?.UserName });
                if (bgEmp != null && bgEmp.MappedRoleIds.Count > 0)
                {
                    var employeeRoleIds = await _context.Roles
                        .Where(r => r.NormalizedName == "EMPLOYEE")
                        .Select(r => r.Id)
                        .ToListAsync();
                    roleIds = roleIds.Where(id => !employeeRoleIds.Contains(id)).ToList();
                    roleIds.AddRange(bgEmp.MappedRoleIds);
                }
                roleIds = roleIds.Distinct().ToList();

                var roleRights = new List<RoleWiseMenuRight>();
                if (bgEmp?.HasOwnRights == true)
                {
                    roleRights = BgEmployeeAccess.AsRoleRights(bgEmp.OwnRights!);
                }
                else if (bgEmp?.HasDesignationRights == true)
                {
                    roleRights = BgEmployeeAccess.AsRoleRights(bgEmp.DesignationRights!);
                }
                else
                {
                    foreach (var rid in roleIds)
                    {
                        var rights = await _roleWiseMenuRightRepo.GetMenuRightByRoleId(rid);
                        roleRights.AddRange(rights);
                    }
                }

                var allowedSubMenuIds = roleRights
                    .Where(x => x.Permission > 0)
                    .Select(x => x.SubMenuId)
                    .ToHashSet();

                // SuperAdmin / Admin see every menu regardless of RoleWiseMenuRights.
                // Checked from the validated JWT role claims AND from AspNetRoles
                // (by role id) so it works whichever the login flow populated.
                var adminRoleNames = new[] { "SUPERADMIN", "ADMIN" };
                var tokenRoles = _httpContextAccessor.HttpContext?.User?
                    .FindAll(System.Security.Claims.ClaimTypes.Role)
                    .Select(c => (c.Value ?? string.Empty).ToUpperInvariant())
                    .ToList() ?? new List<string>();
                var dbRoleNames = roleIds.Count == 0
                    ? new List<string>()
                    : await _context.Roles
                        .Where(r => roleIds.Contains(r.Id))
                        .Select(r => r.NormalizedName ?? r.Name ?? string.Empty)
                        .ToListAsync();
                var isAdmin = tokenRoles.Any(r => adminRoleNames.Contains(r))
                           || dbRoleNames.Any(r => adminRoleNames.Contains(r.ToUpperInvariant()));

                if (isAdmin)
                {
                    allowedSubMenuIds = menus.Select(m => m.Id).ToHashSet();
                }
                else if (_httpContextAccessor.HttpContext?.User is { } principal)
                {
                    // 25.12.2026 a dealer's employee with rights given on /employee-rights sees exactly those pages
                    // (never more than the dealer has) - his location role no longer adds menus
                    var own = await _permissions.DealerEmployeeRightsAsync(principal);
                    if (own != null)
                        allowedSubMenuIds = own.Where(r => (r.Value & MenuPermission.View) == MenuPermission.View).Select(r => r.Key).ToHashSet();
                }

                if (allowedSubMenuIds.Count == 0)
                {
                    _logger.LogWarning("GetMenuItems: no menu rights for UserId={UserId}. RolesFound={RoleCount} [{RoleIds}], RightsRows={RightsCount}",
                        userId, roleIds.Count, string.Join(",", roleIds), roleRights.Count);
                }

                MenuMasterViewModel? BuildMenu(MenuMaster menu)
                {
                    var children = menus
                        .Where(x => x.ParentMenuId == menu.Id)
                        .OrderBy(x => x.SerialNo)
                        .Select(BuildMenu)
                        .Where(x => x != null)
                        .Cast<MenuMasterViewModel>()
                        .ToList();

                    if (children.Count > 0)
                    {
                        return new MenuMasterViewModel
                        {
                            id = menu.Id,
                            label = menu.MenuName,
                            icon = "ri-dashboard-2-line",
                            // 19.12.2026 a page holding sub-pages (3rd level) keeps its parent and module,
                            // so the sidebar shows it only under its own module (ShowRoom / WorkShop / Account)
                            parentId = menu.ParentMenuId,
                            module = menu.ParentMenuId == null ? null : menu.ModuleName,
                            isCollapsed = true,
                            subItems = children
                        };
                    }

                    if (!allowedSubMenuIds.Contains(menu.Id))
                        return null;

                    // 19.12.2026 a page without a path is a group only - never show it as a link
                    if (menu.ParentMenuId != null && string.IsNullOrWhiteSpace(menu.PathName))
                        return null;

                    return new MenuMasterViewModel
                    {
                        id = menu.Id,
                        label = menu.MenuName,
                        link = menu.PathName ?? string.Empty,
                        parentId = menu.ParentMenuId,
                        module = menu.ModuleName ?? string.Empty
                    };
                }

                var parentMenus = menus
                    .Where(x => x.ParentMenuId == null)
                    .OrderBy(x => x.MenuName)
                    .ThenBy(x => x.SerialNo)
                    .Select(menu => BuildMenu(menu))
                    .Where(x => x != null)
                    .Cast<MenuMasterViewModel>()
                    .ToList();

                var result = new List<MenuMasterViewModel>
        {
            new MenuMasterViewModel
            {
                id = 1000,
                label = "MENU",
                isTitle = true
            }
        };

                result.AddRange(parentMenus);

                return result;
            }
            catch (Exception)
            {
                throw;
            }
        }

    }
}