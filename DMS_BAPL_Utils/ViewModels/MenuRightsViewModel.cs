using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Utils.ViewModels
{
    // A parent menu group with its clickable sub-menus, each carrying the
    // dealer's currently saved permission bitmask (0 if never granted).
    public class MenuGroupViewModel
    {
        public int MenuId { get; set; }
        public string MenuName { get; set; } = null!;
        public string? ModuleName { get; set; }
        public int? SerialNo { get; set; }
        public bool IsActive { get; set; } = true;   // 02.01.2027
        public List<SubMenuRightViewModel> SubMenus { get; set; } = new();
    }

    public class SubMenuRightViewModel
    {
        public int SubMenuId { get; set; }
        public string MenuName { get; set; } = null!;
        public string? PathName { get; set; }
        public string? ModuleName { get; set; }   // child's own module (ShowRoom/WorkShop/Account)
        public int? SerialNo { get; set; }
        public int Permission { get; set; }   // bitmask — 0 if not granted
        /// <summary>19.12.2026 set on a sub-page (3rd level): the page it sits under, e.g. Job Card Dashboard</summary>
        public int? ParentSubMenuId { get; set; }
        /// <summary>02.01.2027 false = hidden from the sidebar for everyone</summary>
        public bool IsActive { get; set; } = true;
    }

    // Role-wise Menu Rights screen (Angular: /role-menu-rights)
    public class SaveRoleMenuRightsRequest
    {
        public string RoleId { get; set; } = null!;
        public List<MenuRightItem> Rights { get; set; } = new();
    }

    

    public class SaveMenuRightsRequest
    {
        public string DealerCode { get; set; } = null!;
        public List<MenuRightItem> Rights { get; set; } = new();
    }

    public class MenuRightItem
    {
        public int MenuId { get; set; }
        public int SubMenuId { get; set; }
        public int Permission { get; set; }   // bitmask
    }
}