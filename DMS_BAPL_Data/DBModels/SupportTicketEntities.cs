namespace DMS_BAPL_Data.DBModels;

public sealed class SupportTicket
{
    public Guid Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string DealerCode { get; set; } = string.Empty;
    public string DealerName { get; set; } = string.Empty;
    public string DealerContactName { get; set; } = string.Empty;
    public string DealerPhone { get; set; } = string.Empty;
    public string DealerEmail { get; set; } = string.Empty;
    public string ContactPersonName { get; set; } = string.Empty;
    public string ContactPersonMobile { get; set; } = string.Empty;
    public string? LocationCode { get; set; }
    public string? LocationName { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Subcategory { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Remarks { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string CreatedByUserId { get; set; } = string.Empty;
    public string? AssignedSuperAdminUserId { get; set; }
    public string? EmailThreadProvider { get; set; }
    public string? EmailThreadRootId { get; set; }
    public string? EmailThreadLatestId { get; set; }
    public string? EmailThreadConversationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class SupportTicketAttachment
{
    public Guid Id { get; set; }
    public Guid TicketId { get; set; }
    public long? ActivityHistoryId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SupportTicketHistory
{
    public long Id { get; set; }
    public Guid TicketId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string? FromValue { get; set; }
    public string? ToValue { get; set; }
    public string? Note { get; set; }
    public string ChangedByUserId { get; set; } = string.Empty;
    public string ChangedByDisplayName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SupportTicketReadState
{
    public Guid TicketId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateTimeOffset LastReadAt { get; set; }
}

public sealed class SupportTicketApprovalRequest
{
    public Guid Id { get; set; }
    public Guid TicketId { get; set; }
    public string RequestedByUserId { get; set; } = string.Empty;
    public string RequestedByDisplayName { get; set; } = string.Empty;
    public string CurrentApproverUserId { get; set; } = string.Empty;
    public int CurrentLevel { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string? ResponseNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class SupportTicketDealerChallanDetail
{
    public Guid TicketId { get; set; }
    public string SnapshotJson { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SupportTicketDealerChallanAccess
{
    public Guid TicketId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SupportTicketNumberSequence
{
    public string DealerCode { get; set; } = string.Empty;
    public long NextNumber { get; set; }
}

public sealed class SupportTicketEmailRoute
{
    public Guid Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public string EmailAddress { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedByUserId { get; set; } = string.Empty;
}

public sealed class SupportTicketCategoryMaster
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public ICollection<SupportTicketSubcategoryMaster> Subcategories { get; set; } = [];
}

public sealed class SupportTicketSubcategoryMaster
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public SupportTicketCategoryMaster? Category { get; set; }
}

public sealed class EmployeeActingManager
{
    public int EmployeeId { get; set; }
    public int DelegateEmployeeId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
    public string CreatedByUserId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public string? UpdatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class ApplicationPermissionRequest
{
    public Guid Id { get; set; }
    public int EmployeeId { get; set; }
    public string RequestedByUserId { get; set; } = string.Empty;
    public string RequestedByDisplayName { get; set; } = string.Empty;
    public string? LocationRoleId { get; set; }
    public int MenuId { get; set; }
    public int SubMenuId { get; set; }
    public int RequestedPermission { get; set; }
    public string PageName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string? CurrentApproverUserId { get; set; }
    public int CurrentLevel { get; set; }
    public string? ResponseNote { get; set; }
    public string? DecidedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ApplicationPermissionHistory
{
    public long Id { get; set; }
    public Guid RequestId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string? FromValue { get; set; }
    public string? ToValue { get; set; }
    public string? Note { get; set; }
    public string ChangedByUserId { get; set; } = string.Empty;
    public string ChangedByDisplayName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
