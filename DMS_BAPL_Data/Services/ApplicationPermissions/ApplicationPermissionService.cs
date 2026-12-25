using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.SupportTickets;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Data.Services.ApplicationPermissions;

public sealed class ApplicationPermissionService(
    BapldmsvadContext dmsDb,
    BAPLdbIdentityContext identityDb,
    UserManager<ApplicationUser> userManager) : IApplicationPermissionService
{
    public async Task<ApplicationPermissionDto> CreateAsync(
        string userId,
        string displayName,
        string? locationRoleId,
        CreateApplicationPermissionRequest request,
        CancellationToken cancellationToken)
    {
        var identityUser = await identityDb.Users.AsNoTracking()
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken)
            ?? throw new InvalidOperationException("User was not found.");
        var emails = new[] { identityUser.Email, identityUser.UserName }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
        var employee = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(item => item.IsActive &&
                ((item.EmailId != null && emails.Contains(item.EmailId.Trim().ToUpper())) ||
                 (item.Email != null && emails.Contains(item.Email.Trim().ToUpper()))))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("An active employee identity is required.");

        var menu = await dmsDb.MenuMasters.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == request.SubMenuId, cancellationToken)
            ?? throw new InvalidOperationException("The requested page or action was not found.");
        if (!menu.ParentMenuId.HasValue || string.IsNullOrWhiteSpace(menu.PathName))
            throw new InvalidOperationException("Select a valid application page.");
        var now = DateTimeOffset.UtcNow;

        var approver = await FindNextApproverAsync(employee, cancellationToken);
        if (approver is null)
            throw new InvalidOperationException("No active reporting manager or SuperAdmin is available to approve this request.");
        var entity = new ApplicationPermissionRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            RequestedByUserId = userId,
            RequestedByDisplayName = displayName,
            LocationRoleId = locationRoleId,
            MenuId = menu.ParentMenuId.Value,
            SubMenuId = menu.Id,
            RequestedPermission = request.Permission & 31,
            PageName = menu.MenuName.Trim(),
            Reason = request.Reason.Trim(),
            Status = "Pending",
            CurrentApproverUserId = approver.Value.Id,
            CurrentLevel = approver.Value.Level,
            CreatedAt = now,
            UpdatedAt = now
        };
        identityDb.ApplicationPermissionRequests.Add(entity);
        identityDb.ApplicationPermissionHistory.Add(new ApplicationPermissionHistory
        {
            RequestId = entity.Id,
            EventType = "Submitted",
            ToValue = approver.Value.DisplayName,
            Note = entity.Reason,
            ChangedByUserId = userId,
            ChangedByDisplayName = displayName,
            CreatedAt = now
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    public async Task<ApplicationPermissionDto?> GetByIdAsync(
        Guid requestId,
        string userId,
        bool isSuperAdmin,
        CancellationToken cancellationToken)
    {
        var request = await identityDb.ApplicationPermissionRequests.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return null;
        if (isSuperAdmin || request.RequestedByUserId == userId ||
            request.CurrentApproverUserId == userId)
            return Map(request);
        return null;
    }

    public async Task<IReadOnlyList<ApplicationPermissionOption>> GetOptionsAsync(
        string userId,
        string? locationRoleId,
        CancellationToken cancellationToken)
    {
        var employee = await FindEmployeeAsync(userId, cancellationToken);
        if (employee is null || !employee.IsActive)
            throw new InvalidOperationException("An active employee identity is required.");

        var currentPermissions = await GetEffectivePermissionsAsync(
            employee.Id,
            userId,
            locationRoleId,
            cancellationToken);
        var menus = await dmsDb.MenuMasters.AsNoTracking()
            .Where(item => item.ParentMenuId.HasValue &&
                           item.PathName != null &&
                           item.PathName.Trim() != string.Empty)
            .OrderBy(item => item.MenuName)
            .Select(item => new
            {
                item.Id,
                item.ParentMenuId,
                item.MenuName,
                item.PathName
            })
            .ToArrayAsync(cancellationToken);
        var parentIds = menus.Select(item => item.ParentMenuId!.Value).Distinct().ToArray();
        var parents = await dmsDb.MenuMasters.AsNoTracking()
            .Where(item => parentIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.MenuName, cancellationToken);

        return menus.Select(item => new ApplicationPermissionOption(
                item.ParentMenuId!.Value,
                item.Id,
                parents.GetValueOrDefault(item.ParentMenuId.Value, string.Empty),
                item.MenuName,
                item.PathName,
                currentPermissions.GetValueOrDefault(item.Id)))
            .ToArray();
    }

    public async Task<IReadOnlyList<ApplicationPermissionDto>> GetMyRequestsAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var employee = await FindEmployeeAsync(userId, cancellationToken);
        var query = identityDb.ApplicationPermissionRequests.AsNoTracking()
            .Where(item => item.RequestedByUserId == userId ||
                           (employee != null && item.EmployeeId == employee.Id));
        return (await query.OrderByDescending(item => item.CreatedAt).ToArrayAsync(cancellationToken))
            .Select(Map).ToArray();
    }

    public async Task<IReadOnlyList<ApplicationPermissionDto>> GetInboxAsync(
        string userId,
        bool isSuperAdmin,
        CancellationToken cancellationToken)
    {
        var query = identityDb.ApplicationPermissionRequests.AsNoTracking()
            .Where(item => item.Status == "Pending");
        if (!isSuperAdmin)
            query = query.Where(item => item.CurrentApproverUserId == userId);
        return (await query.OrderByDescending(item => item.CreatedAt).ToArrayAsync(cancellationToken))
            .Select(Map).ToArray();
    }

    public async Task<ApplicationPermissionDto?> DecideAsync(
        Guid requestId,
        string userId,
        string displayName,
        bool isSuperAdmin,
        DecideApplicationPermissionRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await identityDb.ApplicationPermissionRequests
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (entity is null)
            return null;
        if (entity.Status != "Pending")
            throw new InvalidOperationException("This permission request is no longer pending.");
        if (!isSuperAdmin &&
            !string.Equals(entity.CurrentApproverUserId, userId, StringComparison.Ordinal))
            throw new InvalidOperationException("Only the current approver can decide this request.");

        var approved = request.Decision.Equals("Approved", StringComparison.OrdinalIgnoreCase);
        var rejected = request.Decision.Equals("Rejected", StringComparison.OrdinalIgnoreCase);
        if (!approved && !rejected)
            throw new InvalidOperationException("Decision must be Approved or Rejected.");

        var now = DateTimeOffset.UtcNow;
        var historyEventType = approved ? "Approved" : "Rejected";
        string? historyToValue = null;
        if (approved)
        {
            var employee = await dmsDb.BgEmployeeMasters.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == entity.EmployeeId, cancellationToken);
            if (employee is null || !employee.IsActive)
                throw new InvalidOperationException("The requesting employee is no longer active.");

            var next = await FindNextApproverAsync(employee, cancellationToken, entity.CurrentLevel);
            if (next is not null)
            {
                entity.CurrentApproverUserId = next.Value.Id;
                entity.CurrentLevel = next.Value.Level;
                entity.ResponseNote = request.Note?.Trim();
                historyEventType = "Forwarded";
                historyToValue = next.Value.DisplayName;
            }
            else
            {
                entity.Status = "Approved";
                entity.DecidedByUserId = userId;
                entity.ResponseNote = request.Note?.Trim();
                entity.UpdatedAt = now;
                await CompleteApprovalAsync(
                    entity,
                    userId,
                    displayName,
                    cancellationToken);
                identityDb.Entry(entity).State = EntityState.Detached;
                return Map(entity);
            }
        }
        else
        {
            entity.Status = "Rejected";
            entity.DecidedByUserId = userId;
            entity.ResponseNote = request.Note?.Trim();
        }
        entity.UpdatedAt = now;
        identityDb.ApplicationPermissionHistory.Add(new ApplicationPermissionHistory
        {
            RequestId = entity.Id,
            EventType = historyEventType,
            FromValue = "Pending",
            ToValue = historyToValue ?? entity.Status,
            Note = entity.ResponseNote,
            ChangedByUserId = userId,
            ChangedByDisplayName = displayName,
            CreatedAt = now
        });
        entity.UpdatedAt = now;
        await identityDb.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    private async Task CompleteApprovalAsync(
        ApplicationPermissionRequest request,
        string userId,
        string displayName,
        CancellationToken cancellationToken)
    {
        await identityDb.Database.ExecuteSqlInterpolatedAsync(
            $@"SET XACT_ABORT ON;
               BEGIN TRANSACTION;

               IF NOT EXISTS
               (
                   SELECT 1 FROM dbo.BgEmployeeMenuRight
                   WHERE BgEmployeeId = {request.EmployeeId} AND Permission > 0
               )
               BEGIN
                   DELETE FROM dbo.BgEmployeeMenuRight
                   WHERE BgEmployeeId = {request.EmployeeId};

                   INSERT INTO dbo.BgEmployeeMenuRight
                       (BgEmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
                   SELECT {request.EmployeeId},
                          rights.MenuId,
                          rights.SubMenuId,
                          MAX(rights.Permission & 1) |
                          MAX(rights.Permission & 2) |
                          MAX(rights.Permission & 4) |
                          MAX(rights.Permission & 8) |
                          MAX(rights.Permission & 16),
                          {userId},
                          GETDATE()
                   FROM dbo.RoleWiseMenuRights rights
                   INNER JOIN dbo.AspNetRoles role
                       ON role.Id = rights.RoleId
                   WHERE EXISTS
                   (
                       SELECT 1
                       FROM dbo.BgEmployeeRoleMappings employeeRole
                       WHERE employeeRole.BgEmployeeId = {request.EmployeeId}
                         AND role.NormalizedName = UPPER(LTRIM(RTRIM(employeeRole.RoleName)))
                   )
                   OR EXISTS
                   (
                       SELECT 1
                       FROM dbo.AspNetUserRoles userRole
                       WHERE userRole.UserId = {request.RequestedByUserId}
                         AND userRole.RoleId = role.Id
                         AND
                         (
                             NOT EXISTS
                             (
                                 SELECT 1
                                 FROM dbo.BgEmployeeRoleMappings mappedRole
                                 INNER JOIN dbo.AspNetRoles mappedIdentityRole
                                     ON mappedIdentityRole.NormalizedName =
                                        UPPER(LTRIM(RTRIM(mappedRole.RoleName)))
                                 WHERE mappedRole.BgEmployeeId = {request.EmployeeId}
                             )
                             OR role.NormalizedName <> N'EMPLOYEE'
                         )
                   )
                   OR role.Id = {request.LocationRoleId}
                   GROUP BY rights.MenuId, rights.SubMenuId;
               END;

               IF EXISTS
               (
                   SELECT 1 FROM dbo.BgEmployeeMenuRight
                   WHERE BgEmployeeId = {request.EmployeeId} AND SubMenuId = {request.SubMenuId}
               )
                   UPDATE dbo.BgEmployeeMenuRight
                   SET Permission = Permission | {request.RequestedPermission},
                       CreatedBy = {userId},
                       CreatedDate = GETDATE()
                   WHERE BgEmployeeId = {request.EmployeeId} AND SubMenuId = {request.SubMenuId};
               ELSE
                   INSERT INTO dbo.BgEmployeeMenuRight
                       (BgEmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
                   VALUES ({request.EmployeeId}, {request.MenuId}, {request.SubMenuId},
                           {request.RequestedPermission}, {userId}, GETDATE());

               UPDATE dbo.ApplicationPermissionRequests
               SET Status = N'Approved',
                   DecidedByUserId = {userId},
                   ResponseNote = {request.ResponseNote},
                   UpdatedAt = {request.UpdatedAt}
               WHERE Id = {request.Id} AND Status = N'Pending';
               IF @@ROWCOUNT <> 1
                   THROW 51000, 'Permission request is no longer pending.', 1;

               INSERT INTO dbo.ApplicationPermissionHistory
                   (RequestId, EventType, FromValue, ToValue, Note,
                    ChangedByUserId, ChangedByDisplayName, CreatedAt)
               VALUES
                   ({request.Id}, N'Approved', N'Pending', N'Approved',
                    {request.ResponseNote}, {userId}, {displayName}, {request.UpdatedAt});

               COMMIT TRANSACTION;",
            cancellationToken);
    }

    private async Task<BgEmployeeMaster?> FindEmployeeAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await identityDb.Users.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
            return null;
        var emails = new[] { user.Email, user.UserName }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
        return await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(item =>
                (item.EmailId != null && emails.Contains(item.EmailId.Trim().ToUpper())) ||
                (item.Email != null && emails.Contains(item.Email.Trim().ToUpper())))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<(string Id, string DisplayName, int Level)?> FindNextApproverAsync(
        BgEmployeeMaster employee,
        CancellationToken cancellationToken,
        int afterLevel = -1)
    {
        if (afterLevel == int.MaxValue)
            return null;
        if (!employee.Department.HasValue)
            return await FindSuperAdminAsync(cancellationToken);

        var employeeRows = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(item => item.Department == employee.Department)
            .Select(item => new
            {
                item.Id,
                item.FirstName,
                item.LastName,
                item.ReportingTo,
                item.EmployeeCode,
                item.TsmCode,
                item.EmailId,
                item.Email,
                item.DesignationId,
                item.IsActive
            })
            .ToListAsync(cancellationToken);
        var designationIds = employeeRows.Select(item => item.DesignationId).Distinct().ToArray();
        var designations = await dmsDb.DesignationMasters.AsNoTracking()
            .Where(item => item.IsActive &&
                           designationIds.Contains(item.DesignationId) &&
                           (item.ApplicableTo == "BGEmployee" || item.ApplicableTo == "Both"))
            .ToDictionaryAsync(item => item.DesignationId, item => item.DesignationName, cancellationToken);
        var departmentName = await dmsDb.DepartmentMasters.AsNoTracking()
            .Where(item => item.DepartmentId == employee.Department)
            .Select(item => item.DepartmentName)
            .FirstOrDefaultAsync(cancellationToken);
        var normalizedDepartment = NormalizeDepartment(departmentName);
        var employees = employeeRows
            .Where(item => designations.ContainsKey(item.DesignationId))
            .Select(item => new PermissionHierarchyEmployee(
                item.Id,
                item.FirstName,
                item.LastName,
                item.ReportingTo,
                item.EmployeeCode,
                item.TsmCode,
                item.EmailId,
                item.Email,
                item.DesignationId,
                item.IsActive,
                SupportTicketCatalog.GetHierarchyOrder(
                    normalizedDepartment,
                    designations[item.DesignationId])))
            .Where(item => item.HierarchyOrder >= 0)
            .ToArray();
        var byId = employees.ToDictionary(item => item.Id);
        var current = byId.GetValueOrDefault(employee.Id);
        if (current is null)
            return await FindSuperAdminAsync(cancellationToken);

        var visited = new HashSet<int> { current.Id };
        var position = 0;
        for (var depth = 0; depth < 12; depth++)
        {
            var actingManagerId = await GetActiveActingManagerIdAsync(current.Id, cancellationToken);
            var manager = actingManagerId.HasValue
                ? employees.FirstOrDefault(item =>
                    item.Id == actingManagerId.Value &&
                    item.IsActive &&
                    item.HierarchyOrder >= current.HierarchyOrder)
                : null;
            manager ??= ResolveReportingEmployee(current.ReportingTo, byId, employees);
            if (manager is null ||
                manager.HierarchyOrder < current.HierarchyOrder ||
                !visited.Add(manager.Id))
                break;

            position++;
            if (manager.IsActive && position > afterLevel)
            {
                var email = new[] { manager.EmailId, manager.Email }
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                if (!string.IsNullOrWhiteSpace(email))
                {
                    var normalizedEmail = email.Trim().ToUpperInvariant();
                    var identity = await identityDb.Users.AsNoTracking()
                        .FirstOrDefaultAsync(item =>
                            item.NormalizedEmail == normalizedEmail ||
                            item.NormalizedUserName == normalizedEmail,
                            cancellationToken);
                    if (identity is not null)
                    {
                        return (identity.Id,
                            $"{manager.FirstName} {manager.LastName}".Trim(),
                            position);
                    }
                }
            }

            current = manager;
        }

        return afterLevel < 0
            ? await FindSuperAdminAsync(cancellationToken)
            : null;
    }

    private async Task<int?> GetActiveActingManagerIdAsync(
        int employeeId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var actingManager = await dmsDb.Database
            .SqlQuery<ApplicationPermissionActingManagerSqlRow>(
                $@"SELECT TOP (1) DelegateEmployeeId
                   FROM dbo.BgEmployeeActingManager
                   WHERE EmployeeId = {employeeId}
                     AND EffectiveFrom <= {now}
                     AND (EffectiveUntil IS NULL OR EffectiveUntil >= {now})")
            .FirstOrDefaultAsync(cancellationToken);
        return actingManager?.DelegateEmployeeId;
    }

    private static PermissionHierarchyEmployee? ResolveReportingEmployee(
        string? reportingTo,
        IReadOnlyDictionary<int, PermissionHierarchyEmployee> byId,
        IReadOnlyList<PermissionHierarchyEmployee> employees)
    {
        if (string.IsNullOrWhiteSpace(reportingTo))
            return null;
        if (int.TryParse(reportingTo.Trim(), out var id) && byId.TryGetValue(id, out var byEmployeeId))
            return byEmployeeId;
        return employees.FirstOrDefault(item =>
            string.Equals(item.EmployeeCode, reportingTo.Trim(), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.TsmCode, reportingTo.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private async Task<Dictionary<int, int>> GetEffectivePermissionsAsync(
        int employeeId,
        string userId,
        string? locationRoleId,
        CancellationToken cancellationToken)
    {
        var ownRights = await dmsDb.Database
            .SqlQuery<ApplicationPermissionRightSqlRow>(
                $@"SELECT MenuId, SubMenuId, Permission
                   FROM dbo.BgEmployeeMenuRight
                   WHERE BgEmployeeId = {employeeId} AND Permission > 0")
            .ToListAsync(cancellationToken);
        if (ownRights.Count > 0)
            return MergePermissions(ownRights);

        var mappedRoleNames = await dmsDb.BgEmployeeRoleMappings.AsNoTracking()
            .Where(item => item.BgEmployeeId == employeeId)
            .Select(item => item.RoleName)
            .ToArrayAsync(cancellationToken);
        var normalizedMappedRoleNames = mappedRoleNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var mappedRoleIds = normalizedMappedRoleNames.Length == 0
            ? []
            : await dmsDb.AspNetRoles.AsNoTracking()
                .Where(role => role.NormalizedName != null &&
                               normalizedMappedRoleNames.Contains(role.NormalizedName))
                .Select(role => role.Id)
                .ToArrayAsync(cancellationToken);
        var identityRoleIds = await identityDb.UserRoles.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => item.RoleId)
            .ToArrayAsync(cancellationToken);
        var roleIds = mappedRoleIds.Length == 0
            ? identityRoleIds.AsEnumerable()
            : identityRoleIds
                .Except(await dmsDb.AspNetRoles.AsNoTracking()
                    .Where(role => role.NormalizedName == "EMPLOYEE")
                    .Select(role => role.Id)
                    .ToArrayAsync(cancellationToken))
                .Concat(mappedRoleIds);
        var effectiveRoleIds = roleIds
            .Concat(string.IsNullOrWhiteSpace(locationRoleId) ? [] : [locationRoleId])
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (effectiveRoleIds.Length == 0)
            return [];

        var roleRights = await dmsDb.RoleWiseMenuRights.AsNoTracking()
            .Where(item => effectiveRoleIds.Contains(item.RoleId))
            .Select(item => new ApplicationPermissionRightSqlRow(
                item.MenuId,
                item.SubMenuId,
                item.Permission))
            .ToArrayAsync(cancellationToken);
        return MergePermissions(roleRights);
    }

    private static Dictionary<int, int> MergePermissions(
        IEnumerable<ApplicationPermissionRightSqlRow> rows) =>
        rows.GroupBy(item => item.SubMenuId)
            .ToDictionary(
                group => group.Key,
                group => group.Aggregate(0, (permission, item) => permission | item.Permission));

    private async Task<(string Id, string DisplayName, int Level)?> FindSuperAdminAsync(
        CancellationToken cancellationToken)
    {
        foreach (var admin in await userManager.GetUsersInRoleAsync("SuperAdmin"))
        {
            if (!string.IsNullOrWhiteSpace(admin.Id))
                return (admin.Id,
                    admin.UserName ?? admin.Email ?? admin.Id,
                    int.MaxValue);
        }
        return null;
    }

    private static string NormalizeDepartment(string? departmentName)
        => SupportTicketCatalog.NormalizeDepartment(departmentName);

    private static ApplicationPermissionDto Map(ApplicationPermissionRequest item) =>
        new(
            item.Id,
            item.EmployeeId,
            item.RequestedByDisplayName,
            item.MenuId,
            item.SubMenuId,
            item.RequestedPermission,
            item.PageName,
            item.Reason,
            item.Status,
            item.CurrentApproverUserId,
            item.CurrentLevel,
            item.ResponseNote,
            item.CreatedAt,
            item.UpdatedAt);

    private sealed record PermissionHierarchyEmployee(
        int Id,
        string FirstName,
        string LastName,
        string? ReportingTo,
        string? EmployeeCode,
        string? TsmCode,
        string? EmailId,
        string? Email,
        int DesignationId,
        bool IsActive,
        int HierarchyOrder);
}

public sealed record ApplicationPermissionActingManagerSqlRow(int DelegateEmployeeId);

public sealed record ApplicationPermissionRightSqlRow(int MenuId, int SubMenuId, int Permission);
