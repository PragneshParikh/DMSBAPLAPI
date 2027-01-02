using System;
using System.Collections.Generic;

namespace DMS_BAPL_Data.DBModels;

public partial class MenuMaster
{
    public int Id { get; set; }

    public string MenuName { get; set; } = null!;

    public int? ParentMenuId { get; set; }

    public string? PathName { get; set; }

    public int? SerialNo { get; set; }

    public string? ModuleName { get; set; }

    /// <summary>29.12.2026 sub-screen of the page in ParentMenuId (add / edit / detail / print page): own rights row in
    /// Role Menu Rights, never shown in the sidebar. Column added by docs/08_screen_rights.sql.</summary>
    public bool IsScreen { get; set; }

    /// <summary>02.01.2027 inactive = not shown in the sidebar for anyone (SuperAdmin too); rights are kept.
    /// Column added by docs/14_menu_active.sql. Set in Role Menu Rights (Active switch).</summary>
    public bool IsActive { get; set; } = true;

    public string CreatedBy { get; set; } = null!;

    public DateTime CreatedDate { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTime? UpdatedDate { get; set; }

    public virtual ICollection<RoleWiseMenuRight> RoleWiseMenuRights { get; set; } = new List<RoleWiseMenuRight>();
}
