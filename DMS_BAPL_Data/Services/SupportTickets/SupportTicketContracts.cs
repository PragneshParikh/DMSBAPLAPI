using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Data.Services.SupportTickets;

/// <summary>Summary information for a dealer or location displayed in ticket lookups.</summary>
public sealed record SupportTicketDealerDto(
    string DealerCode,
    string DealerName,
    string ContactName,
    string Mobile,
    string Email);

/// <summary>A dealer available in the authenticated user's ticket filter.</summary>
public sealed record SupportTicketDealerOptionDto(string DealerCode, string DealerName);

/// <summary>A dealer location that may be selected for a support ticket.</summary>
public sealed record SupportTicketLocationDto(
    string LocationCode,
    string LocationName,
    string LocationType,
    string City,
    string ContactName,
    string Mobile);

/// <summary>A support ticket category and its selectable dependent subcategories.</summary>
public sealed record SupportTicketCategoryDto(
    string Name,
    IReadOnlyList<SupportTicketSubcategoryDto> Subcategories,
    IReadOnlyList<string> Teams);

/// <summary>A category subcategory and the support team responsible for it.</summary>
public sealed record SupportTicketSubcategoryDto(string Name, string TeamName);

/// <summary>A category and its active state for the administrative category master.</summary>
public sealed record SupportTicketCategoryMasterDto(
    int Id,
    string Name,
    bool IsActive,
    IReadOnlyList<SupportTicketSubcategoryMasterDto> Subcategories);

/// <summary>Payload for creating a support ticket category.</summary>
public sealed record CreateSupportTicketCategoryRequest
{
    [Required, StringLength(40)]
    public required string Name { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Payload for updating a support ticket category.</summary>
public sealed record UpdateSupportTicketCategoryRequest
{
    [Required, StringLength(40)]
    public required string Name { get; init; }

    public bool IsActive { get; init; }
}

/// <summary>Payload for creating a support ticket subcategory.</summary>
public sealed record CreateSupportTicketSubcategoryRequest
{
    [Required, StringLength(120)]
    public required string Name { get; init; }

    [Required, StringLength(120)]
    public required string TeamName { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>Payload for updating a support ticket subcategory.</summary>
public sealed record UpdateSupportTicketSubcategoryRequest
{
    [Required, StringLength(120)]
    public required string Name { get; init; }

    [Required, StringLength(120)]
    public required string TeamName { get; init; }

    public bool IsActive { get; init; }
}

/// <summary>A category subcategory and its active state for administrative configuration.</summary>
public sealed record SupportTicketSubcategoryMasterDto(
    int Id,
    string Name,
    string TeamName,
    bool IsActive);

/// <summary>A SuperAdmin or mapped ZSM, RSM, or TSM eligible to own a support ticket.</summary>
public sealed record SupportTicketAssigneeDto(
    string UserId,
    string DisplayName,
    string? PhoneNumber,
    string RoleName,
    int HierarchyOrder = int.MaxValue);

/// <summary>Ticket department, resolved zones, and the dealer's mapped reporting chain.</summary>
public sealed record SupportTicketAssignmentOptionsDto(
    string DepartmentName,
    IReadOnlyList<string> ZoneNames,
    IReadOnlyList<SupportTicketAssigneeDto> Users,
    bool HasHierarchyMapping);

/// <summary>Vehicle and part data saved with a Dealer Challan request.</summary>
public sealed record DealerChallanSnapshotDto(
    string DealerCode,
    string DealerName,
    string ChassisNo,
    string? RegistrationNo,
    string? EngineNo,
    DateTimeOffset? SaleDate,
    string? ModelName,
    string? ColorName,
    IReadOnlyList<DealerChallanBatteryDto> Batteries,
    IReadOnlyList<DealerChallanComponentDto> Motors,
    IReadOnlyList<DealerChallanComponentDto> Chargers,
    IReadOnlyList<DealerChallanComponentDto> Controllers,
    IReadOnlyList<DealerChallanComponentDto> Converters,
    DateTimeOffset? InsuranceDate,
    string? PolicyNo,
    DateTimeOffset? PolicyExpiryDate,
    string? InsuranceCompany,
    int PartGroupId,
    string PartGroupName,
    string PartCode,
    string PartDescription);

/// <summary>Battery information captured when the Dealer Challan request is created.</summary>
public sealed record DealerChallanBatteryDto(
    int? Position,
    string? SerialNumber,
    string? Make,
    string? Capacity,
    string? ChemicalType);

/// <summary>Vehicle component information captured when the Dealer Challan request is created.</summary>
public sealed record DealerChallanComponentDto(int? Position, string? ComponentNumber);

/// <summary>Payload for submitting a Dealer Challan request.</summary>
public sealed record CreateDealerChallanRequest
{
    [Required, StringLength(100)]
    public required string DealerCode { get; init; }

    [Required, StringLength(100)]
    public required string ChassisNo { get; init; }

    [Range(1, int.MaxValue)]
    public required int PartGroupId { get; init; }

    [Required, StringLength(100)]
    public required string PartCode { get; init; }

    [StringLength(2000)]
    public string? Remarks { get; init; }
}

/// <summary>A chassis number available for a selected dealer.</summary>
public sealed record DealerChallanChassisDto(string ChassisNo);

/// <summary>A part code available for a Dealer Challan request.</summary>
public sealed record DealerChallanPartOptionDto(int PartGroupId, string PartCode, string? Description);

/// <summary>Vehicle information available for a selected dealer and chassis.</summary>
public sealed record DealerChallanVehicleDto(
    string ChassisNo,
    string? RegistrationNo,
    string? EngineNo,
    DateTimeOffset? SaleDate,
    string? ModelName,
    string? ColorName,
    IReadOnlyList<DealerChallanBatteryDto> Batteries,
    IReadOnlyList<DealerChallanComponentDto> Motors,
    IReadOnlyList<DealerChallanComponentDto> Chargers,
    IReadOnlyList<DealerChallanComponentDto> Controllers,
    IReadOnlyList<DealerChallanComponentDto> Converters,
    DateTimeOffset? InsuranceDate,
    string? PolicyNo,
    DateTimeOffset? PolicyExpiryDate,
    string? InsuranceCompany);

/// <summary>Payload for adding an employee remark, escalation question, support question, or reply.</summary>
public sealed record CreateSupportTicketActivityRequest
{
    [Required, RegularExpression("^(EmployeeRemark|AskSuperior|SupportQuestion|TicketReply)$")]
    public required string ActivityType { get; init; }

    [Required, StringLength(2000)]
    public required string Message { get; init; }

    [MaxLength(10)]
    public IReadOnlyList<string> RecipientUserIds { get; init; } = Array.Empty<string>();
}

/// <summary>All server-owned values required to render the ticket creation form.</summary>
public sealed record SupportTicketLookupsDto(
    SupportTicketDealerDto? Dealer,
    IReadOnlyList<SupportTicketLocationDto> Locations,
    IReadOnlyList<SupportTicketCategoryDto> Categories,
    IReadOnlyList<string> Priorities,
    IReadOnlyList<string> Statuses,
    bool IsSupportAgent,
    bool CanAskZsm);

/// <summary>Attachment metadata and its ticket-scoped download URL.</summary>
public sealed record SupportTicketAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    string DownloadUrl);

/// <summary>One event in the ticket status and assignment audit trail.</summary>
public sealed record SupportTicketHistoryDto(
    string EventType,
    string? FromValue,
    string? ToValue,
    string? Note,
    string ChangedByDisplayName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<SupportTicketAttachmentDto> Attachments);

public sealed record UpdateSupportTicketDetailsRequest
{
    [Required, StringLength(150)]
    public required string ContactPersonName { get; init; }

    [Required, StringLength(50)]
    public required string ContactPersonMobile { get; init; }

    [StringLength(250000)]
    public string Remarks { get; init; } = string.Empty;
}

/// <summary>Optional approval request and its current approver for a ticket.</summary>
public sealed record SupportTicketApprovalDto(
    Guid Id,
    string RequestedByDisplayName,
    string CurrentApproverUserId,
    int CurrentLevel,
    string Reason,
    string Status,
    string? ResponseNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Support staff details resolved from the current identity and employee records.</summary>
public sealed record SupportTicketAssigneeDetailsDto(
    string UserId,
    string DisplayName,
    string? PhoneNumber,
    string RoleName);

/// <summary>A ticket visible to the authenticated caller.</summary>
public sealed record SupportTicketDto(
    Guid Id,
    string TicketNumber,
    string DealerCode,
    string DealerName,
    string DealerContactName,
    string DealerPhone,
    string DealerEmail,
    string ContactPersonName,
    string ContactPersonMobile,
    string? LocationCode,
    string? LocationName,
    string Category,
    string Subcategory,
    string TeamName,
    string Priority,
    string Remarks,
    string Status,
    SupportTicketAssigneeDetailsDto? AssignedUser,
    IReadOnlyList<SupportTicketAttachmentDto> Attachments,
    IReadOnlyList<SupportTicketHistoryDto> History,
    SupportTicketApprovalDto? Approval,
    bool HasUnreadUpdates,
    int UnreadActivityCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DealerChallanSnapshotDto? DealerChallan = null);

/// <summary>Paginated ticket queue or dealer ticket list.</summary>
public sealed record SupportTicketPageDto(
    IReadOnlyList<SupportTicketDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

/// <summary>A ticket update visible to the authenticated user.</summary>
public sealed record SupportTicketNotificationItemDto(
    Guid TicketId,
    string TicketNumber,
    string DealerName,
    string Category,
    string Subcategory,
    string TeamName,
    string Status,
    DateTimeOffset UpdatedAt,
    int UnreadActivityCount,
    string? LatestUpdate);

/// <summary>Request to start a non-blocking approval chain for a ticket.</summary>
public sealed record RequestSupportTicketApprovalRequest
{
    [Required, StringLength(2000)]
    public required string Reason { get; init; }
}

/// <summary>Decision submitted by the current approver in an approval chain.</summary>
public sealed record DecideSupportTicketApprovalRequest
{
    [Required, RegularExpression("^(Approved|Rejected)$")]
    public required string Decision { get; init; }

    [StringLength(2000)]
    public string? Note { get; init; }

    [StringLength(450)]
    public string? AssignedUserId { get; init; }
}

/// <summary>Unread ticket count for the authenticated administrator's notification bell.</summary>
public sealed record SupportTicketUnreadCountDto(int Count);

/// <summary>Result of sending ticket notifications to configured email recipients.</summary>
public sealed record SupportTicketNotificationDto(
    string Status,
    int SentCount,
    int FailedCount,
    string? Message);

/// <summary>Result returned after a dealer creates a support ticket.</summary>
public sealed record CreateSupportTicketResponse(
    SupportTicketDto Ticket,
    SupportTicketNotificationDto Notification);

/// <summary>Result returned after an admin assigns a ticket to an eligible support user.</summary>
public sealed record UpdateSupportTicketResponse(
    SupportTicketDto Ticket,
    SupportTicketNotificationDto Notification);

/// <summary>Payload for assigning a ticket to an eligible support user, or clearing assignment.</summary>
public sealed record AssignSupportTicketRequest(string? UserId);

/// <summary>Payload for an authorized ticket status transition.</summary>
public sealed record UpdateSupportTicketStatusRequest(string Status, string? Note);

/// <summary>Dealer explanation for requesting that a completed ticket be reopened.</summary>
public sealed record ReopenSupportTicketRequest(string Reason);

/// <summary>Optional note provided when a dealer closes a support ticket.</summary>
public sealed record CloseSupportTicketRequest(string? Note);

/// <summary>Payload for an admin-managed support team and email recipient route.</summary>
public sealed record UpdateSupportTicketRouteRequest(
    string Category,
    string TeamName,
    IReadOnlyList<string> RecipientEmails);

/// <summary>A configured support email route for a ticket category and team.</summary>
public sealed record SupportTicketEmailRouteDto(
    string Category,
    string TeamName,
    IReadOnlyList<string> RecipientEmails);

/// <summary>Configured routes for all support ticket categories.</summary>
public sealed record SupportTicketEmailRoutingDto(
    IReadOnlyList<SupportTicketEmailRouteDto> Routes);
