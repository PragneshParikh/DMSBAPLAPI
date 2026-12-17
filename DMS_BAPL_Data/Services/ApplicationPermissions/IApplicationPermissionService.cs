namespace DMS_BAPL_Data.Services.ApplicationPermissions;

public interface IApplicationPermissionService
{
    Task<ApplicationPermissionDto> CreateAsync(
        string userId,
        string displayName,
        string? locationRoleId,
        CreateApplicationPermissionRequest request,
        CancellationToken cancellationToken);
    Task<ApplicationPermissionDto?> GetByIdAsync(
        Guid requestId,
        string userId,
        bool isSuperAdmin,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ApplicationPermissionDto>> GetMyRequestsAsync(
        string userId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ApplicationPermissionOption>> GetOptionsAsync(
        string userId,
        string? locationRoleId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ApplicationPermissionDto>> GetInboxAsync(
        string userId,
        bool isSuperAdmin,
        CancellationToken cancellationToken);
    Task<ApplicationPermissionDto?> DecideAsync(
        Guid requestId,
        string userId,
        string displayName,
        bool isSuperAdmin,
        DecideApplicationPermissionRequest request,
        CancellationToken cancellationToken);
}
