using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Data.Services.ApplicationPermissions;

/// <summary>Payload submitted by an employee requesting access to a page or action.</summary>
public sealed record CreateApplicationPermissionRequest
{
    [Required] public required int SubMenuId { get; init; }
    [Range(1, 31)] public required int Permission { get; init; }
    [StringLength(200)] public string? PageName { get; init; }
    [Required, StringLength(2000)] public required string Reason { get; init; }
}

/// <summary>Decision submitted by the assigned approver.</summary>
public sealed record DecideApplicationPermissionRequest
{
    [Required, RegularExpression("^(Approved|Rejected)$")]
    public required string Decision { get; init; }
    [StringLength(2000)] public string? Note { get; init; }
}

/// <summary>Audited application permission request.</summary>
public sealed record ApplicationPermissionDto(
    Guid Id,
    int EmployeeId,
    string RequestedByDisplayName,
    int MenuId,
    int SubMenuId,
    int RequestedPermission,
    string PageName,
    string Reason,
    string Status,
    string? CurrentApproverUserId,
    int CurrentLevel,
    string? ResponseNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Page and existing permission details available to an employee requesting access.</summary>
public sealed record ApplicationPermissionOption(
    int MenuId,
    int SubMenuId,
    string MenuName,
    string PageName,
    string? PathName,
    int CurrentPermission);
