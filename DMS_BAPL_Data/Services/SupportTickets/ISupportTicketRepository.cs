using DMS_BAPL_Data.DBModels;

namespace DMS_BAPL_Data.Services.SupportTickets;

public interface ISupportTicketRepository
{
    Task<DealerMaster?> GetDealerAsync(string dealerCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetDealerChallanDealersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetDealerChallanChassisAsync(
        string dealerCode,
        string? search,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<DealerChallanPartOptionDto>> SearchDealerChallanPartsAsync(
        string search,
        CancellationToken cancellationToken);
    Task<SupportTicketWorkflowItem?> GetDealerChallanItemAsync(
        int groupId,
        string itemCode,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketWorkflowEmployee>> GetWorkflowEmployeesAsync(CancellationToken cancellationToken);
    Task<SupportTicketDealerOptionDto?> GetDealerChallanDealerAsync(
        string dealerCode,
        CancellationToken cancellationToken);
    Task<bool> HasDealerChallanAccessAsync(
        Guid ticketId,
        string userId,
        CancellationToken cancellationToken);
    Task<bool> HasAnyDealerChallanAccessAsync(string userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LocationMaster>> GetLocationsAsync(string dealerCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketCategoryMaster>> GetCategoriesAsync(
        bool activeOnly,
        CancellationToken cancellationToken);
    Task<SupportTicketCategoryMaster?> GetCategoryByIdAsync(int id, CancellationToken cancellationToken);
    Task<SupportTicketSubcategoryMaster?> GetSubcategoryByIdAsync(int id, CancellationToken cancellationToken);
    Task<bool> CategoryNameExistsAsync(string name, int? excludingId, CancellationToken cancellationToken);
    Task<bool> SubcategoryNameExistsAsync(
        int categoryId,
        string name,
        int? excludingId,
        CancellationToken cancellationToken);
    Task AddCategoryAsync(SupportTicketCategoryMaster category, CancellationToken cancellationToken);
    Task UpdateCategoryAsync(
        SupportTicketCategoryMaster category,
        string previousName,
        CancellationToken cancellationToken);
    Task AddSubcategoryAsync(SupportTicketSubcategoryMaster subcategory, CancellationToken cancellationToken);
    Task UpdateSubcategoryAsync(SupportTicketSubcategoryMaster subcategory, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketAssignableUser>> GetAssignableUsersAsync(CancellationToken cancellationToken);
    Task<string?> GetAdminDepartmentScopeAsync(string userId, CancellationToken cancellationToken);
    Task<SupportTicketAssignmentOptionsData> GetAssignmentOptionsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken);
    Task<SupportTicketAssignmentOptionsData> GetDealerChallanAssignmentOptionsAsync(
        SupportTicket ticket,
        string managerUserId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetHierarchyCcEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketAssignableUser>> GetTicketHierarchyRecipientsAsync(
        SupportTicket ticket,
        string actorUserId,
        bool includeAllLevels,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetTicketDealerOptionsAsync(
        string userId,
        bool isAdmin,
        string? adminDepartmentScope,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetHierarchyPrimaryEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetSupportAdminEmailsAsync(
        string teamName,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetVpEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken);
    Task<bool> IsAssignableUserAsync(string userId, CancellationToken cancellationToken);
    Task<SupportTicket> CreateAsync(
        SupportTicket ticket,
        IReadOnlyList<SupportTicketAttachment> attachments,
        string creatorDisplayName,
        CancellationToken cancellationToken);
    Task<SupportTicket> CreateDealerChallanAsync(
        SupportTicket ticket,
        SupportTicketDealerChallanDetail detail,
        SupportTicketApprovalRequest approval,
        IReadOnlyList<string> participantUserIds,
        string creatorDisplayName,
        CancellationToken cancellationToken);
    Task<(IReadOnlyList<SupportTicketViewData> Tickets, int TotalCount)> GetPageAsync(
        bool isAdmin,
        string? adminDepartmentScope,
        string? dealerCode,
        string? filterDealerCode,
        string? status,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search,
        string? subcategory,
        string userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<SupportTicketViewData?> GetTicketAsync(
        Guid ticketId,
        string userId,
        CancellationToken cancellationToken);
    Task<SupportTicketViewData?> GetScopedTicketAsync(
        Guid ticketId,
        string userId,
        bool isAdmin,
        string? adminDepartmentScope,
        string? dealerCode,
        CancellationToken cancellationToken);
    Task<SupportTicketApprovalRequest?> GetPendingApprovalAsync(
        Guid ticketId,
        CancellationToken cancellationToken);
    Task AddApprovalRequestAsync(
        SupportTicket ticket,
        SupportTicketApprovalRequest request,
        SupportTicketHistory history,
        CancellationToken cancellationToken);
    Task UpdateApprovalRequestAsync(
        SupportTicket ticket,
        SupportTicketApprovalRequest request,
        SupportTicketHistory history,
        IReadOnlyList<SupportTicketHistory>? additionalHistory,
        IReadOnlyList<string>? accessUserIds,
        CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(
        string userId,
        string? adminDepartmentScope,
        CancellationToken cancellationToken);
    Task<SupportTicketAttachment?> GetAttachmentAsync(Guid ticketId, Guid attachmentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketHistory>> GetHistoryAsync(Guid ticketId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketAttachment>> GetAttachmentsAsync(Guid ticketId, CancellationToken cancellationToken);
    Task UpdateAsync(
        SupportTicket ticket,
        IReadOnlyList<SupportTicketHistory> history,
        CancellationToken cancellationToken);
    Task AddDealerChallanAccessAsync(
        Guid ticketId,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken);
    Task AddActivityAsync(
        SupportTicket ticket,
        SupportTicketHistory history,
        IReadOnlyList<SupportTicketAttachment> attachments,
        CancellationToken cancellationToken);
    Task UpdateEmailThreadAsync(SupportTicket ticket, CancellationToken cancellationToken);
    Task MarkReadAsync(Guid ticketId, string userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicketEmailRoute>> GetRoutesAsync(CancellationToken cancellationToken);
    Task ReplaceRouteAsync(
        string category,
        string teamName,
        IReadOnlyList<string> emails,
        string updatedByUserId,
        CancellationToken cancellationToken);
    Task NormalizeOpenTicketAssignmentsAsync(CancellationToken cancellationToken);
}

public sealed record SupportTicketViewData(
    SupportTicket Ticket,
    SupportTicketAssignableUser? AssignedUser,
    IReadOnlyList<SupportTicketAttachment> Attachments,
    IReadOnlyList<SupportTicketHistory> History,
    SupportTicketApprovalRequest? Approval,
    bool HasUnreadUpdates,
    int UnreadActivityCount,
    SupportTicketHistory? LatestActivity = null,
    string? DealerChallanSnapshotJson = null);

public sealed record SupportTicketWorkflowItem(
    int GroupId,
    string GroupName,
    string ItemCode,
    string ItemDescription);

public sealed record SupportTicketWorkflowEmployee(
    int EmployeeId,
    string? EmployeeCode,
    string? TsmCode,
    string? ReportingTo,
    string DepartmentName,
    string DesignationName,
    string DisplayName,
    string? UserId,
    string? Email,
    string? PhoneNumber,
    string? AreaOfficeId = null,
    string? DealerCode = null);

public sealed record SupportTicketAssignableUser(
    ApplicationUser User,
    string DisplayName,
    string? PhoneNumber,
    string RoleName,
    string? Email,
    int HierarchyOrder = int.MaxValue);

public sealed record SupportTicketAssignmentOptionsData(
    string DepartmentName,
    IReadOnlyList<string> ZoneNames,
    IReadOnlyList<SupportTicketAssignableUser> Users,
    bool HasHierarchyMapping);
