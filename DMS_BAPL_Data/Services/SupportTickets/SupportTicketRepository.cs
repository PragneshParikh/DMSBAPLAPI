using System.Globalization;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.ZoneMasterService;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DMS_BAPL_Data.Services.SupportTickets;

public sealed record ActingManagerSqlRow(int DelegateEmployeeId);

public sealed class SupportTicketRepository(
    BAPLdbIdentityContext identityDb,
    BapldmsvadContext dmsDb,
    UserManager<ApplicationUser> userManager,
    IZoneMasterService zoneMasterService,
    ILogger<SupportTicketRepository> logger) : ISupportTicketRepository
{
    private const string UnresolvedDepartmentScope = "__UNRESOLVED_DEPARTMENT_SCOPE__";

    public async Task<DealerMaster?> GetDealerAsync(string dealerCode, CancellationToken cancellationToken) =>
        await dmsDb.DealerMasters.AsNoTracking()
            .FirstOrDefaultAsync(
                d => d.Dealercode == dealerCode && d.IsActive,
                cancellationToken);

    public async Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetDealerChallanDealersAsync(
        CancellationToken cancellationToken) =>
        await dmsDb.DealerMasters.AsNoTracking()
            .Where(dealer => dealer.IsActive)
            .OrderBy(dealer => dealer.Compname)
            .Select(dealer => new SupportTicketDealerOptionDto(dealer.Dealercode, dealer.Compname))
            .ToArrayAsync(cancellationToken);

    public async Task<SupportTicketDealerOptionDto?> GetDealerChallanDealerAsync(
        string dealerCode,
        CancellationToken cancellationToken)
    {
        var dealer = await dmsDb.DealerMasters.AsNoTracking()
            .Where(item => item.Dealercode == dealerCode && item.IsActive)
            .Select(item => new SupportTicketDealerOptionDto(item.Dealercode, item.Compname))
            .FirstOrDefaultAsync(cancellationToken);
        return dealer;
    }

    public async Task<IReadOnlyList<string>> GetDealerChallanChassisAsync(
        string dealerCode,
        string? search,
        CancellationToken cancellationToken)
    {
        var query = dmsDb.ChassisDetails.AsNoTracking()
            .Where(chassis => chassis.DealerId == dealerCode);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim();
            query = query.Where(chassis => chassis.ChassisNo.Contains(searchTerm));
        }

        return await query
            .Select(chassis => chassis.ChassisNo)
            .Distinct()
            .OrderBy(chassisNo => chassisNo)
            .Take(100)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DealerChallanPartOptionDto>> SearchDealerChallanPartsAsync(
        string search,
        CancellationToken cancellationToken)
    {
        var searchTerm = search.Trim();
        var matches =
            from item in dmsDb.ItemMasters.AsNoTracking()
            join itemGroup in dmsDb.GroupMasters.AsNoTracking() on item.Grpidno equals itemGroup.Id
            where item.Status &&
                  (item.Itemcode.Contains(searchTerm) ||
                   (item.Itemdesc != null && item.Itemdesc.Contains(searchTerm)))
            select item;

        return await matches
            .OrderBy(item => item.Itemcode)
            .ThenBy(item => item.Grpidno)
            .Take(50)
            .Select(item => new DealerChallanPartOptionDto(item.Grpidno, item.Itemcode, item.Itemdesc))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<SupportTicketWorkflowItem?> GetDealerChallanItemAsync(
        int groupId,
        string itemCode,
        CancellationToken cancellationToken) =>
        await (
            from item in dmsDb.ItemMasters.AsNoTracking()
            join itemGroup in dmsDb.GroupMasters.AsNoTracking() on item.Grpidno equals itemGroup.Id
            where item.Grpidno == groupId &&
                  item.Itemcode == itemCode &&
                  item.Status
            select new SupportTicketWorkflowItem(
                item.Grpidno,
                itemGroup.GroupName ?? string.Empty,
                item.Itemcode,
                item.Itemdesc))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SupportTicketWorkflowEmployee>> GetWorkflowEmployeesAsync(
        CancellationToken cancellationToken)
    {
        var employees = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Include(employee => employee.DepartmentNavigation)
            .Include(employee => employee.DesignationNavigation)
            .Where(employee => employee.IsActive && employee.DateOfExit == null)
            .ToListAsync(cancellationToken);
        var emailKeys = employees
            .SelectMany(employee => new[] { employee.EmailId, employee.Email })
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => NormalizeEmail(email!))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (emailKeys.Length == 0)
        {
            return employees.Select(employee => new SupportTicketWorkflowEmployee(
                employee.Id,
                employee.EmployeeCode,
                employee.TsmCode,
                employee.ReportingTo,
                employee.DepartmentNavigation?.DepartmentName ?? string.Empty,
                employee.DesignationNavigation?.DesignationName ?? string.Empty,
                $"{employee.FirstName} {employee.LastName}".Trim(),
                null,
                employee.EmailId ?? employee.Email,
                employee.Mobile,
                employee.AreaOfficeId,
                employee.DealerCode)).ToArray();
        }

        var identityUsers = await userManager.Users.AsNoTracking()
            .Where(user =>
                (user.Email != null && emailKeys.Contains(user.Email.Trim().ToUpper())) ||
                (user.UserName != null && emailKeys.Contains(user.UserName.Trim().ToUpper())))
            .ToListAsync(cancellationToken);
        var userByEmail = new Dictionary<string, ApplicationUser>(StringComparer.Ordinal);
        foreach (var user in identityUsers)
        {
            foreach (var email in new[] { user.Email, user.UserName })
            {
                if (!string.IsNullOrWhiteSpace(email))
                    userByEmail.TryAdd(NormalizeEmail(email), user);
            }
        }

        return employees.Select(employee =>
        {
            var user = new[] { employee.EmailId, employee.Email }
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => userByEmail.GetValueOrDefault(NormalizeEmail(email!)))
                .FirstOrDefault(candidate => candidate is not null);
            return new SupportTicketWorkflowEmployee(
                employee.Id,
                employee.EmployeeCode,
                employee.TsmCode,
                employee.ReportingTo,
                employee.DepartmentNavigation?.DepartmentName ?? string.Empty,
                employee.DesignationNavigation?.DesignationName ?? string.Empty,
                $"{employee.FirstName} {employee.LastName}".Trim(),
                user?.Id,
                user?.Email ?? employee.EmailId ?? employee.Email,
                user?.PhoneNumber ?? employee.Mobile,
                employee.AreaOfficeId,
                employee.DealerCode);
        }).ToArray();
    }

    public Task<bool> HasDealerChallanAccessAsync(
        Guid ticketId,
        string userId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketDealerChallanAccess.AsNoTracking()
            .AnyAsync(access => access.TicketId == ticketId && access.UserId == userId, cancellationToken);

    public Task<bool> HasAnyDealerChallanAccessAsync(
        string userId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketDealerChallanAccess.AsNoTracking()
            .AnyAsync(access => access.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<SupportTicketCategoryMaster>> GetCategoriesAsync(
        bool activeOnly,
        CancellationToken cancellationToken)
    {
        var query = identityDb.SupportTicketCategories.AsNoTracking().AsQueryable();
        if (activeOnly)
            query = query.Where(category => category.IsActive);

        return await query
            .Include(category => category.Subcategories.Where(subcategory =>
                !activeOnly || subcategory.IsActive))
            .OrderBy(category => category.Name)
            .ToArrayAsync(cancellationToken);
    }

    public Task<SupportTicketCategoryMaster?> GetCategoryByIdAsync(
        int id,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketCategories
            .FirstOrDefaultAsync(category => category.Id == id, cancellationToken);

    public Task<SupportTicketSubcategoryMaster?> GetSubcategoryByIdAsync(
        int id,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketSubcategories
            .FirstOrDefaultAsync(subcategory => subcategory.Id == id, cancellationToken);

    public Task<bool> CategoryNameExistsAsync(
        string name,
        int? excludingId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketCategories.AsNoTracking()
            .AnyAsync(category =>
                category.Name == name && (!excludingId.HasValue || category.Id != excludingId.Value),
                cancellationToken);

    public Task<bool> SubcategoryNameExistsAsync(
        int categoryId,
        string name,
        int? excludingId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketSubcategories.AsNoTracking()
            .AnyAsync(subcategory =>
                subcategory.CategoryId == categoryId &&
                subcategory.Name == name &&
                (!excludingId.HasValue || subcategory.Id != excludingId.Value),
                cancellationToken);

    public async Task AddCategoryAsync(
        SupportTicketCategoryMaster category,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTicketCategories.Add(category);
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateCategoryAsync(
        SupportTicketCategoryMaster category,
        string previousName,
        CancellationToken cancellationToken)
    {
        if (!previousName.Equals(category.Name, StringComparison.OrdinalIgnoreCase))
        {
            var oldRoutes = await identityDb.SupportTicketEmailRoutes.AsNoTracking()
                .Where(route => route.Category == previousName && route.IsActive)
                .ToArrayAsync(cancellationToken);
            var existingRoutes = await identityDb.SupportTicketEmailRoutes.AsNoTracking()
                .Where(route => route.Category == category.Name && route.IsActive)
                .Select(route => new { route.TeamName, route.EmailAddress })
                .ToArrayAsync(cancellationToken);
            var existingKeys = existingRoutes
                .Select(route => $"{route.TeamName}\u001f{route.EmailAddress}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var updatedAt = DateTimeOffset.UtcNow;
            identityDb.SupportTicketEmailRoutes.AddRange(oldRoutes
                .Where(route => existingKeys.Add($"{route.TeamName}\u001f{route.EmailAddress}"))
                .Select(route => new SupportTicketEmailRoute
                {
                    Id = Guid.NewGuid(),
                    Category = category.Name,
                    TeamName = route.TeamName,
                    EmailAddress = route.EmailAddress,
                    IsActive = true,
                    UpdatedAt = updatedAt,
                    UpdatedByUserId = route.UpdatedByUserId
                }));
        }

        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task AddSubcategoryAsync(
        SupportTicketSubcategoryMaster subcategory,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTicketSubcategories.Add(subcategory);
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateSubcategoryAsync(
        SupportTicketSubcategoryMaster subcategory,
        CancellationToken cancellationToken)
    {
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LocationMaster>> GetLocationsAsync(
        string dealerCode,
        CancellationToken cancellationToken)
    {
        var normalizedDealerCode = dealerCode.Trim();
        var locations = await dmsDb.LocationMasters.AsNoTracking()
            .Where(location =>
                location.Dealercode == normalizedDealerCode &&
                (location.Active == null || location.Active == "Y") &&
                (location.Locareaidno == 1 || location.Locareaidno == 2))
            .OrderBy(l => l.Locname)
            .ToListAsync(cancellationToken);
        return locations
            .Where(location => string.Equals(
                location.Dealercode.Trim(),
                normalizedDealerCode,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    public Task<IReadOnlyList<SupportTicketAssignableUser>> GetAssignableUsersAsync(
        CancellationToken cancellationToken) =>
        LoadAssignableUsersAsync(null, cancellationToken);

    public async Task<bool> IsAssignableUserAsync(string userId, CancellationToken cancellationToken) =>
        (await LoadAssignableUsersAsync([userId], cancellationToken))
            .Any(candidate => candidate.User.Id == userId);

    public async Task<string?> GetAdminDepartmentScopeAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var identityUser = await identityDb.Users.AsNoTracking()
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken);
        if (identityUser is not null &&
            await userManager.IsInRoleAsync(identityUser, "SuperAdmin"))
        {
            return null;
        }

        var emails = new[] { identityUser?.Email, identityUser?.UserName }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => NormalizeEmail(email!))
            .ToHashSet(StringComparer.Ordinal);
        if (emails.Count == 0)
            return null;

        var employees = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(employee =>
                (employee.EmailId != null && emails.Contains(employee.EmailId.Trim().ToUpper())) ||
                (employee.Email != null && emails.Contains(employee.Email.Trim().ToUpper())))
            .Select(employee => new
            {
                employee.IsActive,
                employee.Department,
                employee.DesignationId
            })
            .ToListAsync(cancellationToken);
        if (employees.Count == 0)
            return null;

        var departmentIds = employees.Where(employee => employee.Department.HasValue)
            .Select(employee => employee.Department!.Value)
            .Distinct()
            .ToArray();
        var designationIds = employees.Select(employee => employee.DesignationId)
            .Distinct()
            .ToArray();
        var departments = await dmsDb.DepartmentMasters.AsNoTracking()
            .Where(department => departmentIds.Contains(department.DepartmentId))
            .ToDictionaryAsync(department => department.DepartmentId, cancellationToken);
        var designations = await dmsDb.DesignationMasters.AsNoTracking()
            .Where(designation => designationIds.Contains(designation.DesignationId) &&
                                  (designation.ApplicableTo == "BGEmployee" ||
                                   designation.ApplicableTo == "Both"))
            .ToDictionaryAsync(designation => designation.DesignationId, cancellationToken);

        var departmentScopes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var employee in employees)
        {
            if (!employee.IsActive ||
                !employee.Department.HasValue ||
                !departments.TryGetValue(employee.Department.Value, out var department) ||
                !department.IsActive ||
                !designations.TryGetValue(employee.DesignationId, out var designation) ||
                !designation.IsActive ||
                designation.DepartmentId != employee.Department.Value)
            {
                departmentScopes.Add(UnresolvedDepartmentScope);
                continue;
            }

            var normalizedDepartment = NormalizeDepartment(department.DepartmentName);
            departmentScopes.Add(SupportTicketCatalog.Teams.Contains(
                normalizedDepartment, StringComparer.Ordinal)
                ? normalizedDepartment
                : UnresolvedDepartmentScope);
        }

        return departmentScopes.Count == 1
            ? departmentScopes.Single()
            : UnresolvedDepartmentScope;
    }

    public async Task<SupportTicketAssignmentOptionsData> GetAssignmentOptionsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken)
    {
        var departmentName = NormalizeDepartment(ticket.TeamName);
        var zoneNames = await zoneMasterService.GetZonesByDealerCodeAsync(ticket.DealerCode);
        var hierarchyEmployees = await GetTicketHierarchyEmployeesAsync(ticket, cancellationToken);
        var superAdmins = new List<SupportTicketAssignableUser>();
        foreach (var user in await userManager.GetUsersInRoleAsync("SuperAdmin"))
        {
            superAdmins.Add(new SupportTicketAssignableUser(
                user,
                user.UserName ?? user.Email ?? user.Id,
                user.PhoneNumber,
                "SuperAdmin",
                user.Email));
        }

        var employeeUsers = await MapEmployeesToIdentityUsersAsync(hierarchyEmployees, cancellationToken);
        var orderedUsers = employeeUsers
            .OrderBy(user => user.HierarchyOrder)
            .ThenBy(user => user.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Concat(superAdmins.OrderBy(user => user.DisplayName, StringComparer.OrdinalIgnoreCase))
            .GroupBy(user => user.User.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();

        return new SupportTicketAssignmentOptionsData(
            departmentName,
            zoneNames,
            orderedUsers,
            hierarchyEmployees.Count > 0);
    }

    public async Task<SupportTicketAssignmentOptionsData> GetDealerChallanAssignmentOptionsAsync(
        SupportTicket ticket,
        string managerUserId,
        CancellationToken cancellationToken)
    {
        var employees = await GetWorkflowEmployeesAsync(cancellationToken);
        var manager = employees.FirstOrDefault(employee =>
            employee.UserId == managerUserId);
        var managerReports = manager is null
            ? Array.Empty<SupportTicketWorkflowEmployee>()
            : employees.Where(employee =>
                    SupportTicketCatalog.NormalizeDepartment(employee.DepartmentName) == "SERVICES" &&
                    ResolveWorkflowReportingId(employee.ReportingTo, employees) == manager.EmployeeId &&
                    employee.UserId is not null)
                .ToArray();
        var fallbackSeniorEngineers = new List<(SupportTicketWorkflowEmployee Employee, int Depth)>();
        if (manager is not null)
        {
            var reportsByManager = employees
                .Where(employee => SupportTicketCatalog.NormalizeDepartment(employee.DepartmentName) == "SERVICES")
                .GroupBy(employee => ResolveWorkflowReportingId(employee.ReportingTo, employees))
                .Where(group => group.Key.HasValue)
                .ToDictionary(group => group.Key!.Value, group => group.ToArray());
            var pendingManagers = new Queue<(int EmployeeId, int Depth)>();
            var visited = new HashSet<int> { manager.EmployeeId };
            pendingManagers.Enqueue((manager.EmployeeId, 0));
            while (pendingManagers.TryDequeue(out var current))
            {
                if (!reportsByManager.TryGetValue(current.EmployeeId, out var reports))
                    continue;
                foreach (var report in reports)
                {
                    if (!visited.Add(report.EmployeeId))
                        continue;
                    var depth = current.Depth + 1;
                    if (report.UserId is not null &&
                        SupportTicketCatalog.GetHierarchyOrder(report.DepartmentName, report.DesignationName) == 1)
                        fallbackSeniorEngineers.Add((report, depth));
                    pendingManagers.Enqueue((report.EmployeeId, depth));
                }
            }
        }

        var eligibleEmployees = managerReports
            .Concat(fallbackSeniorEngineers
                .OrderBy(report => report.Depth)
                .ThenBy(report => report.Employee.EmployeeId)
                .Take(1)
                .Select(report => report.Employee))
            .DistinctBy(employee => employee.EmployeeId)
            .ToArray();
        var usersById = await userManager.Users.AsNoTracking()
            .Where(user => eligibleEmployees.Select(employee => employee.UserId!)
                .Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        var eligible = eligibleEmployees
            .Where(employee => usersById.ContainsKey(employee.UserId!))
            .Select(employee =>
            {
                var user = usersById[employee.UserId!];
                return new SupportTicketAssignableUser(
                    user,
                    string.IsNullOrWhiteSpace(employee.DisplayName)
                        ? user.UserName ?? user.Email ?? user.Id
                        : employee.DisplayName,
                    user.PhoneNumber ?? employee.PhoneNumber,
                    employee.DesignationName,
                    user.Email ?? employee.Email,
                    SupportTicketCatalog.GetHierarchyOrder(employee.DepartmentName, employee.DesignationName));
            })
            .ToList();

        foreach (var user in await userManager.GetUsersInRoleAsync("SuperAdmin"))
        {
            eligible.Add(new SupportTicketAssignableUser(
                user,
                user.UserName ?? user.Email ?? user.Id,
                user.PhoneNumber,
                "SuperAdmin",
                user.Email));
        }

        var orderedUsers = eligible
            .OrderBy(user => user.RoleName.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(user => user.DisplayName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(user => user.User.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        return new SupportTicketAssignmentOptionsData(
            "SERVICES",
            Array.Empty<string>(),
            orderedUsers,
            managerReports.Length > 0);
    }

    private static int? ResolveWorkflowReportingId(
        string? reportingTo,
        IReadOnlyList<SupportTicketWorkflowEmployee> employees)
    {
        if (string.IsNullOrWhiteSpace(reportingTo))
            return null;
        var value = reportingTo.Trim();
        if (int.TryParse(value, out var employeeId))
            return employeeId;
        return employees.FirstOrDefault(employee =>
            string.Equals(employee.EmployeeCode, value, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(employee.TsmCode, value, StringComparison.OrdinalIgnoreCase))?.EmployeeId;
    }

    public async Task<IReadOnlyList<string>> GetHierarchyCcEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken) =>
        (await GetTicketHierarchyEmployeesAsync(ticket, cancellationToken))
            .Where(employee => employee.IsActive)
            .SelectMany(GetHierarchyEmployeeEmails)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public async Task<IReadOnlyList<SupportTicketAssignableUser>> GetTicketHierarchyRecipientsAsync(
        SupportTicket ticket,
        string actorUserId,
        bool includeAllLevels,
        CancellationToken cancellationToken)
    {
        var employees = await GetTicketHierarchyEmployeesAsync(ticket, cancellationToken);
        var users = await MapEmployeesToIdentityUsersAsync(employees, cancellationToken);
        var vpOrder = SupportTicketCatalog.GetHierarchyOrder(ticket.TeamName, "VP");
        if (includeAllLevels)
            return users
                .Where(user => user.HierarchyOrder <= vpOrder)
                .OrderBy(user => user.HierarchyOrder)
                .ToArray();

        var actor = users.FirstOrDefault(user =>
            user.User.Id.Equals(actorUserId, StringComparison.Ordinal));
        if (actor is null)
            return Array.Empty<SupportTicketAssignableUser>();

        return users
            .Where(user => user.HierarchyOrder > actor.HierarchyOrder &&
                           user.HierarchyOrder <= vpOrder)
            .OrderBy(user => user.HierarchyOrder)
            .ToArray();
    }

    public async Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetTicketDealerOptionsAsync(
        string userId,
        bool isAdmin,
        string? adminDepartmentScope,
        CancellationToken cancellationToken)
    {
        if (isAdmin)
        {
            var ticketQuery = identityDb.SupportTickets.AsNoTracking().AsQueryable();
            if (adminDepartmentScope is not null)
                ticketQuery = ticketQuery.Where(ticket => ticket.TeamName == adminDepartmentScope);

            var dealers = await ticketQuery
                .Select(ticket => new { ticket.DealerCode, ticket.DealerName })
                .Distinct()
                .OrderBy(dealer => dealer.DealerName)
                .ThenBy(dealer => dealer.DealerCode)
                .ToArrayAsync(cancellationToken);
            return dealers
                .Select(dealer => new SupportTicketDealerOptionDto(dealer.DealerCode, dealer.DealerName))
                .ToArray();
        }

        var dealerCodes = await GetManagedDealerCodesForUserAsync(userId, cancellationToken);
        if (dealerCodes.Length == 0)
            return Array.Empty<SupportTicketDealerOptionDto>();

        return await dmsDb.DealerMasters.AsNoTracking()
            .Where(dealer => dealer.IsActive && dealerCodes.Contains(dealer.Dealercode))
            .OrderBy(dealer => dealer.Compname)
            .ThenBy(dealer => dealer.Dealercode)
            .Select(dealer => new SupportTicketDealerOptionDto(dealer.Dealercode, dealer.Compname))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetHierarchyPrimaryEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken)
    {
        var employees = await GetTicketHierarchyEmployeesAsync(ticket, cancellationToken);
        var employeesWithEmail = employees
            .Where(employee => employee.IsActive)
            .Select(employee => new { Employee = employee, Emails = GetHierarchyEmployeeEmails(employee).ToArray() })
            .Where(item => item.Emails.Length > 0)
            .ToArray();
        if (employeesWithEmail.Length == 0)
            return Array.Empty<string>();

        var firstAvailableLevel = employeesWithEmail.Min(item => item.Employee.HierarchyOrder);
        return employeesWithEmail
            .Where(item => item.Employee.HierarchyOrder == firstAvailableLevel)
            .SelectMany(item => item.Emails)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<string>> GetSupportAdminEmailsAsync(
        string teamName,
        CancellationToken cancellationToken)
    {
        var superAdmins = await userManager.GetUsersInRoleAsync("SuperAdmin");
        var admins = await userManager.GetUsersInRoleAsync("Admin");
        var team = NormalizeDepartment(teamName);
        var eligibleAdmins = new List<ApplicationUser>();
        foreach (var user in superAdmins.Concat(admins))
        {
            var departmentScope = await GetAdminDepartmentScopeAsync(user.Id, cancellationToken);
            if (departmentScope is null ||
                string.Equals(departmentScope, team, StringComparison.Ordinal))
                eligibleAdmins.Add(user);
        }

        return eligibleAdmins
            .Select(user => user.Email)
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private async Task<IReadOnlyList<HierarchyEmployee>> GetTicketHierarchyEmployeesAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken)
    {
        var departmentName = NormalizeDepartment(ticket.TeamName);
        var departments = await dmsDb.DepartmentMasters.AsNoTracking()
            .Where(item => item.IsActive && item.DepartmentName != null)
            .Select(item => new { item.DepartmentId, item.DepartmentName })
            .ToListAsync(cancellationToken);
        var matchingDepartmentId = departments
            .Where(item => NormalizeDepartment(item.DepartmentName) == departmentName)
            .Select(item => (int?)item.DepartmentId)
            .FirstOrDefault();
        if (!matchingDepartmentId.HasValue)
            return Array.Empty<HierarchyEmployee>();

        var employees = await LoadHierarchyEmployeesAsync(matchingDepartmentId, null, cancellationToken);
        var mappedCommandos = employees
            .Where(employee =>
                (employee.HierarchyOrder == 0 ||
                 (departmentName == "SALES" && employee.HierarchyOrder == 1)) &&
                ParseDealerCodes(employee.DealerCode).Contains(
                    ticket.DealerCode.Trim(), StringComparer.OrdinalIgnoreCase))
            .ToArray();
        var activeCommandos = mappedCommandos.Where(employee => employee.IsActive).ToArray();
        var candidateOwners = activeCommandos.Length > 0 ? activeCommandos : mappedCommandos;
        var lowestOwnerLevel = candidateOwners.Length > 0
            ? candidateOwners.Min(employee => employee.HierarchyOrder)
            : int.MaxValue;
        var commandos = candidateOwners
            .Where(employee => employee.HierarchyOrder == lowestOwnerLevel)
            .ToArray();
        if (commandos.Length != 1 ||
            (activeCommandos.Length == 0 && mappedCommandos.Length != 1))
        {
            if (mappedCommandos.Length > 1)
                logger.LogWarning(
                    "Ticket dealer {DealerCode} has multiple active or ambiguous Commando/Engineer mappings for {TeamName}; automatic hierarchy routing was withheld.",
                    ticket.DealerCode,
                    departmentName);
            return Array.Empty<HierarchyEmployee>();
        }

        var byId = employees.ToDictionary(employee => employee.Id);
        var chain = new List<HierarchyEmployee> { commandos[0] };
        var visited = new HashSet<int> { commandos[0].Id };
        var current = commandos[0];
        var vpOrder = SupportTicketCatalog.GetHierarchyOrder(departmentName, "VP");
        for (var depth = 0; depth < 6; depth++)
        {
            if (current.HierarchyOrder >= vpOrder)
                break;

            var delegateId = await GetActiveActingManagerIdAsync(current.Id, cancellationToken);
            var actingManager = delegateId.HasValue
                ? employees.FirstOrDefault(employee =>
                    employee.Id == delegateId.Value &&
                    employee.IsActive &&
                    employee.DepartmentId == matchingDepartmentId.Value &&
                    employee.HierarchyOrder >= current.HierarchyOrder)
                : null;
            var manager = actingManager ??
                ResolveReportingEmployee(current.ReportingTo, byId, employees);
            if (manager is null ||
                manager.DepartmentId != matchingDepartmentId.Value ||
                !visited.Add(manager.Id))
                break;
            if (!manager.IsActive)
            {
                current = manager;
                continue;
            }
            if (manager.HierarchyOrder < current.HierarchyOrder)
                break;
            chain.Add(manager);
            current = manager;
        }

        return chain;
    }

    private static HierarchyEmployee? ResolveReportingEmployee(
        string? reportingTo,
        IReadOnlyDictionary<int, HierarchyEmployee> byId,
        IReadOnlyList<HierarchyEmployee> employees)
    {
        if (string.IsNullOrWhiteSpace(reportingTo))
            return null;
        if (int.TryParse(reportingTo.Trim(), out var employeeId) && byId.TryGetValue(employeeId, out var byEmployeeId))
            return byEmployeeId;

        return employees.FirstOrDefault(employee =>
            string.Equals(employee.EmployeeCode, reportingTo.Trim(), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(employee.TsmCode, reportingTo.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string[] ParseDealerCodes(string? dealerCodes) =>
        (dealerCodes ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(code => code.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static IEnumerable<string> GetHierarchyEmployeeEmails(HierarchyEmployee employee) =>
        new[] { employee.EmailId, employee.Email }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim())
            .Where(IsValidEmail);

    private static bool IsValidEmail(string email) =>
        System.Net.Mail.MailAddress.TryCreate(email, out var address) &&
        address.Address.Equals(email, StringComparison.OrdinalIgnoreCase);

    private async Task<int?> GetActiveActingManagerIdAsync(
        int employeeId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var row = await dmsDb.Database
            .SqlQuery<ActingManagerSqlRow>(
                $@"SELECT TOP (1) DelegateEmployeeId
                   FROM dbo.BgEmployeeActingManager
                   WHERE EmployeeId = {employeeId}
                     AND EffectiveFrom <= {now}
                     AND (EffectiveUntil IS NULL OR EffectiveUntil >= {now})")
            .FirstOrDefaultAsync(cancellationToken);
        return row?.DelegateEmployeeId;
    }

    public async Task<IReadOnlyList<string>> GetVpEmailsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken)
    {
        var departmentName = NormalizeDepartment(ticket.TeamName);

        var departmentIds = await dmsDb.DepartmentMasters.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => new { item.DepartmentId, item.DepartmentName })
            .ToListAsync(cancellationToken);
        var departmentId = departmentIds
            .Where(item => NormalizeDepartment(item.DepartmentName) == departmentName)
            .Select(item => (int?)item.DepartmentId)
            .FirstOrDefault();
        if (!departmentId.HasValue)
            return Array.Empty<string>();

        var vpDesignationIds = await dmsDb.DesignationMasters.AsNoTracking()
            .Where(item => item.IsActive &&
                           item.DepartmentId == departmentId.Value &&
                           (item.ApplicableTo == "BGEmployee" || item.ApplicableTo == "Both") &&
                           item.DesignationName.Trim().ToUpper() == "VP")
            .Select(item => item.DesignationId)
            .ToArrayAsync(cancellationToken);
        if (vpDesignationIds.Length == 0)
            return Array.Empty<string>();

        var vpEmployees = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(employee => employee.IsActive &&
                               employee.Department == departmentId.Value &&
                               vpDesignationIds.Contains(employee.DesignationId))
            .Select(employee => new { employee.EmailId, employee.Email })
            .ToListAsync(cancellationToken);

        return vpEmployees
            .SelectMany(employee => new[] { employee.EmailId, employee.Email })
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim())
            .Distinct()
            .ToArray();
    }

    public async Task<SupportTicket> CreateAsync(
        SupportTicket ticket,
        IReadOnlyList<SupportTicketAttachment> attachments,
        string creatorDisplayName,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);

        var sequence = await identityDb.SupportTicketNumberSequences
            .SingleOrDefaultAsync(x => x.DealerCode == ticket.DealerCode, cancellationToken);
        if (sequence is null)
        {
            sequence = new SupportTicketNumberSequence { DealerCode = ticket.DealerCode, NextNumber = 1 };
            identityDb.SupportTicketNumberSequences.Add(sequence);
        }
        else
        {
            sequence.NextNumber++;
        }

        var yearSuffix = ticket.CreatedAt.ToString("yy", CultureInfo.InvariantCulture);
        ticket.TicketNumber = $"BG/{ticket.DealerCode}/{yearSuffix}/{sequence.NextNumber}";
        identityDb.SupportTickets.Add(ticket);
        if (attachments.Count != 0)
            identityDb.SupportTicketAttachments.AddRange(attachments);

        identityDb.SupportTicketHistory.Add(new SupportTicketHistory
        {
            TicketId = ticket.Id,
            EventType = "Created",
            ToValue = ticket.AssignedSuperAdminUserId is null ? ticket.Status : "Open",
            ChangedByUserId = ticket.CreatedByUserId,
            ChangedByDisplayName = creatorDisplayName,
            CreatedAt = ticket.CreatedAt
        });
        if (ticket.AssignedSuperAdminUserId is not null)
        {
            identityDb.SupportTicketHistory.Add(new SupportTicketHistory
            {
                TicketId = ticket.Id,
                EventType = "AutoAssigned",
                FromValue = "Open",
                ToValue = "Assigned",
                ChangedByUserId = ticket.CreatedByUserId,
                ChangedByDisplayName = "Automatic department routing",
                CreatedAt = ticket.CreatedAt
            });
        }
        identityDb.SupportTicketReadStates.Add(new SupportTicketReadState
        {
            TicketId = ticket.Id,
            UserId = ticket.CreatedByUserId,
            LastReadAt = ticket.CreatedAt
        });

        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ticket;
    }

    public async Task<SupportTicket> CreateDealerChallanAsync(
        SupportTicket ticket,
        SupportTicketDealerChallanDetail detail,
        SupportTicketApprovalRequest approval,
        IReadOnlyList<string> participantUserIds,
        string creatorDisplayName,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);

        var sequence = await identityDb.SupportTicketNumberSequences
            .SingleOrDefaultAsync(item => item.DealerCode == ticket.DealerCode, cancellationToken);
        if (sequence is null)
        {
            sequence = new SupportTicketNumberSequence { DealerCode = ticket.DealerCode, NextNumber = 1 };
            identityDb.SupportTicketNumberSequences.Add(sequence);
        }
        else
        {
            sequence.NextNumber++;
        }

        var yearSuffix = ticket.CreatedAt.ToString("yy", CultureInfo.InvariantCulture);
        ticket.TicketNumber = $"BG/{ticket.DealerCode}/{yearSuffix}/{sequence.NextNumber}";
        identityDb.SupportTickets.Add(ticket);
        identityDb.SupportTicketDealerChallanDetails.Add(detail);
        identityDb.SupportTicketApprovalRequests.Add(approval);
        identityDb.SupportTicketHistory.Add(new SupportTicketHistory
        {
            TicketId = ticket.Id,
            EventType = "Created",
            ToValue = ticket.Status,
            ChangedByUserId = ticket.CreatedByUserId,
            ChangedByDisplayName = creatorDisplayName,
            CreatedAt = ticket.CreatedAt
        });
        identityDb.SupportTicketHistory.Add(new SupportTicketHistory
        {
            TicketId = ticket.Id,
            EventType = "ApprovalRequested",
            ToValue = approval.CurrentApproverUserId,
            Note = approval.Reason,
            ChangedByUserId = ticket.CreatedByUserId,
            ChangedByDisplayName = creatorDisplayName,
            CreatedAt = ticket.CreatedAt
        });
        identityDb.SupportTicketReadStates.Add(new SupportTicketReadState
        {
            TicketId = ticket.Id,
            UserId = ticket.CreatedByUserId,
            LastReadAt = ticket.CreatedAt
        });
        identityDb.SupportTicketDealerChallanAccess.AddRange(
            participantUserIds
                .Where(userId => !string.IsNullOrWhiteSpace(userId))
                .Distinct(StringComparer.Ordinal)
                .Select(userId => new SupportTicketDealerChallanAccess
                {
                    TicketId = ticket.Id,
                    UserId = userId,
                    CreatedAt = ticket.CreatedAt
                }));

        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ticket;
    }

    public async Task<(IReadOnlyList<SupportTicketViewData> Tickets, int TotalCount)> GetPageAsync(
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
        CancellationToken cancellationToken)
    {
        var query = identityDb.SupportTickets.AsNoTracking().AsQueryable();
        if (!isAdmin)
        {
            var isHierarchyEmployee = await IsAssignableUserAsync(userId, cancellationToken);
            var visibleDealerCodes = await GetManagedDealerCodesForUserAsync(userId, cancellationToken);
            var dealerChallanTicketIds = await identityDb.SupportTicketDealerChallanAccess.AsNoTracking()
                .Where(access => access.UserId == userId)
                .Select(access => access.TicketId)
                .ToArrayAsync(cancellationToken);
            query = query.Where(ticket =>
                (isHierarchyEmployee
                    ? visibleDealerCodes.Contains(ticket.DealerCode)
                    : ticket.AssignedSuperAdminUserId == userId ||
                      (!string.IsNullOrWhiteSpace(dealerCode) && ticket.DealerCode == dealerCode) ||
                      visibleDealerCodes.Contains(ticket.DealerCode)) ||
                (ticket.Category == "Services" &&
                 ticket.Subcategory == "DC Info" &&
                 dealerChallanTicketIds.Contains(ticket.Id)));
        }
        else if (adminDepartmentScope is not null)
        {
            query = query.Where(ticket => ticket.TeamName == adminDepartmentScope);
        }
        if (!string.IsNullOrWhiteSpace(filterDealerCode))
            query = query.Where(t => t.DealerCode == filterDealerCode);
        if (!string.IsNullOrWhiteSpace(subcategory))
            query = query.Where(ticket => ticket.Subcategory == subcategory);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(t => t.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim();
            query = query.Where(ticket =>
                ticket.TicketNumber.Contains(searchTerm) ||
                ticket.DealerName.Contains(searchTerm) ||
                ticket.DealerCode.Contains(searchTerm) ||
                ticket.Category.Contains(searchTerm) ||
                ticket.Subcategory.Contains(searchTerm) ||
                ticket.Status.Contains(searchTerm) ||
                ticket.Remarks.Contains(searchTerm));
        }
        if (fromDate.HasValue)
        {
            var from = new DateTimeOffset(
                fromDate.Value.ToDateTime(TimeOnly.MinValue),
                TimeSpan.FromMinutes(330));
            query = query.Where(ticket => ticket.CreatedAt >= from);
        }
        if (toDate.HasValue)
        {
            var toExclusive = new DateTimeOffset(
                toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue),
                TimeSpan.FromMinutes(330));
            query = query.Where(ticket => ticket.CreatedAt < toExclusive);
        }

        var count = await query.CountAsync(cancellationToken);
        var tickets = await query
            .OrderByDescending(t => t.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        if (tickets.Count == 0)
            return (Array.Empty<SupportTicketViewData>(), count);

        var ids = tickets.Select(t => t.Id).ToArray();
        var assignedIds = tickets.Select(t => t.AssignedSuperAdminUserId)
            .OfType<string>().Distinct().ToArray();
        var assignedUsers = await GetAssignedUsersAsync(assignedIds, cancellationToken);
        var attachments = await identityDb.SupportTicketAttachments.AsNoTracking()
            .Where(a => ids.Contains(a.TicketId))
            .ToListAsync(cancellationToken);
        var readStates = await identityDb.SupportTicketReadStates.AsNoTracking()
            .Where(r => ids.Contains(r.TicketId) && r.UserId == userId)
            .ToDictionaryAsync(r => r.TicketId, cancellationToken);
        var approvals = await identityDb.SupportTicketApprovalRequests.AsNoTracking()
            .Where(approval => ids.Contains(approval.TicketId))
            .OrderByDescending(approval => approval.CreatedAt)
            .ToListAsync(cancellationToken);
        var dealerChallanDetails = await identityDb.SupportTicketDealerChallanDetails.AsNoTracking()
            .Where(detail => ids.Contains(detail.TicketId))
            .ToDictionaryAsync(detail => detail.TicketId, cancellationToken);
        var histories = await identityDb.SupportTicketHistory.AsNoTracking()
            .Where(history => ids.Contains(history.TicketId))
            .ToListAsync(cancellationToken);
        var unreadActivityCounts = new Dictionary<Guid, int>();
        var latestActivities = new Dictionary<Guid, SupportTicketHistory>();
        foreach (var history in histories)
        {
            if (!latestActivities.TryGetValue(history.TicketId, out var latest) ||
                history.CreatedAt > latest.CreatedAt)
                latestActivities[history.TicketId] = history;
            if (!readStates.TryGetValue(history.TicketId, out var readState) ||
                history.CreatedAt > readState.LastReadAt)
            {
                unreadActivityCounts[history.TicketId] =
                    unreadActivityCounts.GetValueOrDefault(history.TicketId) + 1;
            }
        }
        var views = tickets.Select(ticket =>
        {
            readStates.TryGetValue(ticket.Id, out var readState);
            assignedUsers.TryGetValue(ticket.AssignedSuperAdminUserId ?? string.Empty, out var assigned);
            return new SupportTicketViewData(
                ticket,
                assigned,
                attachments.Where(a => a.TicketId == ticket.Id).ToArray(),
                Array.Empty<SupportTicketHistory>(),
                approvals.FirstOrDefault(approval => approval.TicketId == ticket.Id),
                readState is null || ticket.UpdatedAt > readState.LastReadAt,
                unreadActivityCounts.GetValueOrDefault(ticket.Id),
                latestActivities.GetValueOrDefault(ticket.Id),
                dealerChallanDetails.GetValueOrDefault(ticket.Id)?.SnapshotJson);
        }).ToArray();
        return (views, count);
    }

    public async Task<SupportTicketViewData?> GetTicketAsync(
        Guid ticketId,
        string userId,
        CancellationToken cancellationToken)
    {
        var ticket = await identityDb.SupportTickets.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        if (ticket is null)
            return null;

        var assignedUsers = ticket.AssignedSuperAdminUserId is null
            ? new Dictionary<string, SupportTicketAssignableUser>()
            : await GetAssignedUsersAsync([ticket.AssignedSuperAdminUserId], cancellationToken);
        assignedUsers.TryGetValue(ticket.AssignedSuperAdminUserId ?? string.Empty, out var assignedUser);
        var attachments = await GetAttachmentsAsync(ticketId, cancellationToken);
        var history = await GetHistoryAsync(ticketId, cancellationToken);
        var approval = await identityDb.SupportTicketApprovalRequests.AsNoTracking()
            .Where(item => item.TicketId == ticketId)
            .OrderByDescending(item => item.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var dealerChallanSnapshotJson = await identityDb.SupportTicketDealerChallanDetails.AsNoTracking()
            .Where(detail => detail.TicketId == ticketId)
            .Select(detail => detail.SnapshotJson)
            .FirstOrDefaultAsync(cancellationToken);
        var readState = await identityDb.SupportTicketReadStates.AsNoTracking()
            .Where(x => x.TicketId == ticketId && x.UserId == userId)
            .Select(x => (DateTimeOffset?)x.LastReadAt)
            .FirstOrDefaultAsync(cancellationToken);
        var unreadActivityCount = history.Count(item =>
            readState is null || item.CreatedAt > readState.Value);
        return new SupportTicketViewData(
            ticket,
            assignedUser,
            attachments,
            history,
            approval,
            readState is null || ticket.UpdatedAt > readState.Value,
            unreadActivityCount,
            DealerChallanSnapshotJson: dealerChallanSnapshotJson);
    }

    public async Task<SupportTicketViewData?> GetScopedTicketAsync(
        Guid ticketId,
        string userId,
        bool isAdmin,
        string? adminDepartmentScope,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var view = await GetTicketAsync(ticketId, userId, cancellationToken);
        if (view is null)
            return null;
        if (isAdmin)
        {
            return adminDepartmentScope is null ||
                   NormalizeDepartment(view.Ticket.TeamName) == adminDepartmentScope
                ? view
                : null;
        }

        if (view.Ticket.Category == "Services" &&
            view.Ticket.Subcategory == "DC Info" &&
            await HasDealerChallanAccessAsync(ticketId, userId, cancellationToken))
            return view;

        var isHierarchyEmployee = await IsAssignableUserAsync(userId, cancellationToken);
        var visibleDealerCodes = isHierarchyEmployee || string.IsNullOrWhiteSpace(dealerCode)
            ? await GetManagedDealerCodesForUserAsync(userId, cancellationToken)
            : Array.Empty<string>();
        if (isHierarchyEmployee)
            return visibleDealerCodes.Contains(view.Ticket.DealerCode, StringComparer.OrdinalIgnoreCase)
                ? view
                : null;
        return
               string.Equals(view.Ticket.DealerCode, dealerCode, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(view.Ticket.AssignedSuperAdminUserId, userId, StringComparison.Ordinal) ||
               visibleDealerCodes.Contains(view.Ticket.DealerCode, StringComparer.OrdinalIgnoreCase)
            ? view
            : null;
    }

    public Task<SupportTicketApprovalRequest?> GetPendingApprovalAsync(
        Guid ticketId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketApprovalRequests
            .FirstOrDefaultAsync(
                approval => approval.TicketId == ticketId && approval.Status == "Pending",
                cancellationToken);

    public async Task AddApprovalRequestAsync(
        SupportTicket ticket,
        SupportTicketApprovalRequest request,
        SupportTicketHistory history,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTickets.Update(ticket);
        identityDb.SupportTicketApprovalRequests.Add(request);
        identityDb.SupportTicketHistory.Add(history);
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateApprovalRequestAsync(
        SupportTicket ticket,
        SupportTicketApprovalRequest request,
        SupportTicketHistory history,
        IReadOnlyList<SupportTicketHistory>? additionalHistory,
        IReadOnlyList<string>? accessUserIds,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTickets.Update(ticket);
        identityDb.SupportTicketApprovalRequests.Update(request);
        identityDb.SupportTicketHistory.Add(history);
        if (additionalHistory is { Count: > 0 })
            identityDb.SupportTicketHistory.AddRange(additionalHistory);
        if (accessUserIds is { Count: > 0 })
        {
            var existing = await identityDb.SupportTicketDealerChallanAccess.AsNoTracking()
                .Where(access => access.TicketId == ticket.Id && accessUserIds.Contains(access.UserId))
                .Select(access => access.UserId)
                .ToArrayAsync(cancellationToken);
            identityDb.SupportTicketDealerChallanAccess.AddRange(
                accessUserIds.Except(existing, StringComparer.Ordinal)
                    .Distinct(StringComparer.Ordinal)
                    .Select(userId => new SupportTicketDealerChallanAccess
                    {
                        TicketId = ticket.Id,
                        UserId = userId,
                        CreatedAt = DateTimeOffset.UtcNow
                    }));
        }
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    private async Task<string[]> GetManagedDealerCodesForUserAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await identityDb.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new { candidate.Email, candidate.UserName })
            .FirstOrDefaultAsync(cancellationToken);
        var emails = new[] { user?.Email, user?.UserName }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => NormalizeEmail(email!))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (emails.Length == 0)
            return [];

        var employees = await LoadHierarchyEmployeesAsync(null, null, cancellationToken);
        var employeeIds = employees
            .Where(employee => new[] { employee.EmailId, employee.Email }
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => NormalizeEmail(email!))
                .Any(emails.Contains))
            .Select(employee => employee.Id)
            .ToHashSet();
        if (employeeIds.Count == 0)
            return [];

        var byId = employees.ToDictionary(employee => employee.Id);
        var dealerCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mappedEmployee in employees.Where(employee =>
                     employee.IsActive && !string.IsNullOrWhiteSpace(employee.DealerCode)))
        {
            var mappedDealerCodes = ParseDealerCodes(mappedEmployee.DealerCode);
            if (mappedDealerCodes.Length == 0)
                continue;

            var current = mappedEmployee;
            var visited = new HashSet<int> { current.Id };
            for (var depth = 0; depth < 6; depth++)
            {
                if (employeeIds.Contains(current.Id))
                {
                    foreach (var code in mappedDealerCodes)
                        dealerCodes.Add(code);
                    break;
                }
                if (current.HierarchyOrder >=
                    SupportTicketCatalog.GetHierarchyOrder(current.DepartmentName, "VP"))
                    break;

                var delegateId = await GetActiveActingManagerIdAsync(current.Id, cancellationToken);
                var actingManager = delegateId.HasValue
                    ? employees.FirstOrDefault(employee =>
                        employee.Id == delegateId.Value &&
                        employee.IsActive &&
                        employee.DepartmentId == current.DepartmentId)
                    : null;
                var manager = actingManager ??
                    ResolveReportingEmployee(current.ReportingTo, byId, employees);
                if (manager is null || !visited.Add(manager.Id))
                    break;
                current = manager;
            }
        }

        return dealerCodes.ToArray();
    }

    private async Task<IReadOnlyList<SupportTicketAssignableUser>> LoadAssignableUsersAsync(
        IReadOnlyCollection<string>? userIds,
        CancellationToken cancellationToken)
    {
        var filterIds = userIds?.ToHashSet(StringComparer.Ordinal);
        var superAdmins = (await userManager.GetUsersInRoleAsync("SuperAdmin"))
            .Where(user => filterIds is null || filterIds.Contains(user.Id))
            .ToArray();
        var result = superAdmins.ToDictionary(
            user => user.Id,
            user => new SupportTicketAssignableUser(
                user,
                user.UserName ?? user.Email ?? user.Id,
                user.PhoneNumber,
                "SuperAdmin",
                user.Email),
            StringComparer.Ordinal);
        var employees = await LoadHierarchyEmployeesAsync(null, null, cancellationToken);
        foreach (var employeeUser in await MapEmployeesToIdentityUsersAsync(employees, cancellationToken))
        {
            if (filterIds is not null && !filterIds.Contains(employeeUser.User.Id))
                continue;
            if (result.TryGetValue(employeeUser.User.Id, out var existing))
                result[employeeUser.User.Id] = employeeUser with
                {
                    RoleName = $"{existing.RoleName}, {employeeUser.RoleName}"
                };
            else
                result[employeeUser.User.Id] = employeeUser;
        }

        return result.Values
            .OrderBy(user => user.HierarchyOrder)
            .ThenBy(user => user.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private async Task<IReadOnlyList<HierarchyEmployee>> LoadHierarchyEmployeesAsync(
        int? departmentId,
        IReadOnlySet<int>? zoneMasterIds,
        CancellationToken cancellationToken)
    {
        var employeeQuery = dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(employee => employee.Department.HasValue);
        if (departmentId.HasValue)
            employeeQuery = employeeQuery.Where(employee => employee.Department == departmentId.Value);

        var employeeRows = await employeeQuery
            .Select(employee => new
            {
                employee.Id,
                employee.FirstName,
                employee.LastName,
                employee.Mobile,
                employee.EmployeeCode,
                employee.TsmCode,
                employee.ReportingTo,
                employee.DealerCode,
                employee.EmailId,
                employee.Email,
                DepartmentId = employee.Department!.Value,
                DesignationId = employee.DesignationId,
                employee.MappedZoneMasterIds,
                employee.IsActive
            })
            .ToListAsync(cancellationToken);
        if (employeeRows.Count == 0)
            return Array.Empty<HierarchyEmployee>();

        var departmentNames = await dmsDb.DepartmentMasters.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => new { item.DepartmentId, item.DepartmentName })
            .ToDictionaryAsync(item => item.DepartmentId, item => item.DepartmentName, cancellationToken);
        var designationRows = await dmsDb.DesignationMasters.AsNoTracking()
            .Where(item => item.IsActive &&
                           (item.ApplicableTo == "BGEmployee" || item.ApplicableTo == "Both"))
            .Select(item => new { item.DesignationId, item.DepartmentId, item.DesignationName })
            .ToDictionaryAsync(item => item.DesignationId, cancellationToken);

        var result = new List<HierarchyEmployee>();
        foreach (var employee in employeeRows)
        {
            if (!departmentNames.TryGetValue(employee.DepartmentId, out var rawDepartmentName) ||
                !designationRows.TryGetValue(employee.DesignationId, out var designation) ||
                designation.DepartmentId != employee.DepartmentId)
                continue;

            var departmentName = NormalizeDepartment(rawDepartmentName);
            var hierarchyOrder = SupportTicketCatalog.GetHierarchyOrder(departmentName, designation.DesignationName);
            if (hierarchyOrder < 0)
                continue;

            var employeeZones = ParseZoneMasterIds(employee.MappedZoneMasterIds);
            if (zoneMasterIds is not null &&
                (employeeZones.Count == 0 || !employeeZones.Overlaps(zoneMasterIds)))
                continue;

            result.Add(new HierarchyEmployee(
                employee.Id,
                string.Join(" ", new[] { employee.FirstName, employee.LastName }
                    .Where(name => !string.IsNullOrWhiteSpace(name))).Trim(),
                employee.Mobile,
                employee.EmailId,
                employee.Email,
                employee.DepartmentId,
                departmentName,
                designation.DesignationName,
                hierarchyOrder,
                employeeZones,
                employee.EmployeeCode,
                employee.TsmCode,
                employee.ReportingTo,
                employee.DealerCode,
                employee.IsActive));
        }

        return result;
    }

    private async Task<IReadOnlyList<SupportTicketAssignableUser>> MapEmployeesToIdentityUsersAsync(
        IReadOnlyList<HierarchyEmployee> employees,
        CancellationToken cancellationToken)
    {
        var normalizedEmails = employees
            .SelectMany(employee => new[] { employee.EmailId, employee.Email })
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => NormalizeEmail(email!))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (normalizedEmails.Length == 0)
            return Array.Empty<SupportTicketAssignableUser>();

        var identityUsers = await identityDb.Users.AsNoTracking()
            .Where(user =>
                (user.NormalizedEmail != null && normalizedEmails.Contains(user.NormalizedEmail)) ||
                (user.NormalizedUserName != null && normalizedEmails.Contains(user.NormalizedUserName)))
            .ToListAsync(cancellationToken);
        var usersByEmail = new Dictionary<string, ApplicationUser>(StringComparer.Ordinal);
        foreach (var user in identityUsers)
        {
            if (!string.IsNullOrWhiteSpace(user.NormalizedEmail))
                usersByEmail.TryAdd(user.NormalizedEmail, user);
            if (!string.IsNullOrWhiteSpace(user.NormalizedUserName))
                usersByEmail.TryAdd(user.NormalizedUserName, user);
        }

        var result = new Dictionary<string, SupportTicketAssignableUser>(StringComparer.Ordinal);
        foreach (var employee in employees)
        {
            if (!employee.IsActive)
                continue;
            var employeeEmails = new[] { employee.EmailId, employee.Email }
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => email!.Trim())
                .ToArray();
            var user = employeeEmails
                .Select(NormalizeEmail)
                .Select(email => usersByEmail.GetValueOrDefault(email))
                .FirstOrDefault(candidate => candidate is not null);
            if (user is null)
                continue;

            result.TryAdd(user.Id, new SupportTicketAssignableUser(
                user,
                string.IsNullOrWhiteSpace(employee.DisplayName)
                    ? user.UserName ?? user.Email ?? user.Id
                    : employee.DisplayName,
                employee.PhoneNumber ?? user.PhoneNumber,
                employee.DesignationName,
                user.Email ?? employeeEmails.FirstOrDefault(),
                employee.HierarchyOrder));
        }

        return result.Values.ToArray();
    }

    private static HashSet<int> ParseZoneMasterIds(string? mappedIds) =>
        (mappedIds ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(value => int.TryParse(value, out var id) ? id : 0)
        .Where(id => id > 0)
        .ToHashSet();

    private static string NormalizeDepartment(string? departmentName)
        => SupportTicketCatalog.NormalizeDepartment(departmentName);

    private sealed record HierarchyEmployee(
        int Id,
        string DisplayName,
        string? PhoneNumber,
        string? EmailId,
        string? Email,
        int DepartmentId,
        string DepartmentName,
        string DesignationName,
        int HierarchyOrder,
        HashSet<int> ZoneMasterIds,
        string? EmployeeCode,
        string? TsmCode,
        string? ReportingTo,
        string? DealerCode,
        bool IsActive);

    private async Task<Dictionary<string, SupportTicketAssignableUser>> GetAssignedUsersAsync(
        IReadOnlyCollection<string> assignedIds,
        CancellationToken cancellationToken)
    {
        if (assignedIds.Count == 0)
            return new Dictionary<string, SupportTicketAssignableUser>(StringComparer.Ordinal);

        var result = (await LoadAssignableUsersAsync(assignedIds, cancellationToken))
            .ToDictionary(candidate => candidate.User.Id, StringComparer.Ordinal);
        var missingIds = assignedIds.Where(id => !result.ContainsKey(id)).ToArray();
        if (missingIds.Length > 0)
        {
            var users = await identityDb.Users.AsNoTracking()
                .Where(user => missingIds.Contains(user.Id))
                .ToListAsync(cancellationToken);
            foreach (var user in users)
            {
                result[user.Id] = new SupportTicketAssignableUser(
                    user,
                    user.UserName ?? user.Email ?? user.Id,
                    user.PhoneNumber,
                    "Assigned",
                    user.Email);
            }
        }

        var usersWithoutPhone = result.Values
            .Where(assigned => string.IsNullOrWhiteSpace(assigned.PhoneNumber))
            .ToArray();
        var employeeEmailKeys = usersWithoutPhone
            .SelectMany(assigned => new[] { assigned.User.Email, assigned.User.UserName })
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => NormalizeEmail(email!))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (employeeEmailKeys.Length == 0)
            return result;

        var employeePhones = await dmsDb.BgEmployeeMasters.AsNoTracking()
            .Where(employee =>
                (employee.EmailId != null && employeeEmailKeys.Contains(employee.EmailId.Trim().ToUpper())) ||
                (employee.Email != null && employeeEmailKeys.Contains(employee.Email.Trim().ToUpper())))
            .Select(employee => new { employee.EmailId, employee.Email, employee.Mobile })
            .ToListAsync(cancellationToken);
        var phoneByEmail = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var employee in employeePhones)
        {
            if (string.IsNullOrWhiteSpace(employee.Mobile))
                continue;

            foreach (var email in new[] { employee.EmailId, employee.Email })
            {
                if (!string.IsNullOrWhiteSpace(email))
                    phoneByEmail.TryAdd(NormalizeEmail(email), employee.Mobile.Trim());
            }
        }

        foreach (var assigned in usersWithoutPhone)
        {
            var phone = new[] { assigned.User.Email, assigned.User.UserName }
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => phoneByEmail.GetValueOrDefault(NormalizeEmail(email!)))
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (!string.IsNullOrWhiteSpace(phone))
                result[assigned.User.Id] = assigned with { PhoneNumber = phone };
        }

        return result;
    }

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    public async Task<int> GetUnreadCountAsync(
        string userId,
        string? adminDepartmentScope,
        CancellationToken cancellationToken) =>
        await identityDb.SupportTickets.AsNoTracking()
            .Where(ticket => adminDepartmentScope == null || ticket.TeamName == adminDepartmentScope)
            .CountAsync(ticket => !identityDb.SupportTicketReadStates.Any(read =>
                read.TicketId == ticket.Id &&
                read.UserId == userId &&
                read.LastReadAt >= ticket.UpdatedAt), cancellationToken);

    public Task<SupportTicketAttachment?> GetAttachmentAsync(
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken) =>
        identityDb.SupportTicketAttachments.AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.TicketId == ticketId && a.Id == attachmentId,
                cancellationToken);

    public async Task<IReadOnlyList<SupportTicketHistory>> GetHistoryAsync(
        Guid ticketId,
        CancellationToken cancellationToken) =>
        await identityDb.SupportTicketHistory.AsNoTracking()
            .Where(h => h.TicketId == ticketId)
            .OrderBy(h => h.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SupportTicketAttachment>> GetAttachmentsAsync(
        Guid ticketId,
        CancellationToken cancellationToken) =>
        await identityDb.SupportTicketAttachments.AsNoTracking()
            .Where(a => a.TicketId == ticketId)
            .OrderBy(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task UpdateAsync(
        SupportTicket ticket,
        IReadOnlyList<SupportTicketHistory> history,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTickets.Update(ticket);
        identityDb.SupportTicketHistory.AddRange(history);
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task AddDealerChallanAccessAsync(
        Guid ticketId,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken)
    {
        var normalizedIds = userIds
            .Where(userId => !string.IsNullOrWhiteSpace(userId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (normalizedIds.Length == 0)
            return;

        var existingIds = await identityDb.SupportTicketDealerChallanAccess.AsNoTracking()
            .Where(access => access.TicketId == ticketId && normalizedIds.Contains(access.UserId))
            .Select(access => access.UserId)
            .ToArrayAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        identityDb.SupportTicketDealerChallanAccess.AddRange(
            normalizedIds.Except(existingIds, StringComparer.Ordinal)
                .Select(userId => new SupportTicketDealerChallanAccess
                {
                    TicketId = ticketId,
                    UserId = userId,
                    CreatedAt = now
                }));
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task AddActivityAsync(
        SupportTicket ticket,
        SupportTicketHistory history,
        IReadOnlyList<SupportTicketAttachment> attachments,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(cancellationToken);
        identityDb.SupportTickets.Update(ticket);
        identityDb.SupportTicketHistory.Add(history);
        await identityDb.SaveChangesAsync(cancellationToken);

        foreach (var attachment in attachments)
            attachment.ActivityHistoryId = history.Id;
        if (attachments.Count != 0)
        {
            identityDb.SupportTicketAttachments.AddRange(attachments);
            await identityDb.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateEmailThreadAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken)
    {
        identityDb.SupportTickets.Update(ticket);
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkReadAsync(Guid ticketId, string userId, CancellationToken cancellationToken)
    {
        var state = await identityDb.SupportTicketReadStates
            .FirstOrDefaultAsync(x => x.TicketId == ticketId && x.UserId == userId, cancellationToken);
        if (state is null)
        {
            identityDb.SupportTicketReadStates.Add(new SupportTicketReadState
            {
                TicketId = ticketId,
                UserId = userId,
                LastReadAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            state.LastReadAt = DateTimeOffset.UtcNow;
        }
        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SupportTicketEmailRoute>> GetRoutesAsync(CancellationToken cancellationToken) =>
        await identityDb.SupportTicketEmailRoutes.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Category)
            .ThenBy(x => x.EmailAddress)
            .ToListAsync(cancellationToken);

    public async Task NormalizeOpenTicketAssignmentsAsync(CancellationToken cancellationToken)
    {
        var tickets = await identityDb.SupportTickets
            .Where(ticket =>
                ticket.AssignedSuperAdminUserId != null &&
                ticket.Status != "Closed" &&
                ticket.Status != "Rejected" &&
                ticket.Status != "Resolved" &&
                ticket.Status != "Completed")
            .ToArrayAsync(cancellationToken);

        foreach (var ticket in tickets)
        {
            var assignedId = ticket.AssignedSuperAdminUserId!;
            var assignedUser = await identityDb.Users.AsNoTracking()
                .FirstOrDefaultAsync(user => user.Id == assignedId, cancellationToken);
            var shouldFallback = assignedUser is null;

            if (!shouldFallback && assignedUser is not null)
            {
                if (!await userManager.IsInRoleAsync(assignedUser, "SuperAdmin"))
                {
                    var normalizedEmails = new[] { assignedUser.Email, assignedUser.UserName }
                        .Where(email => !string.IsNullOrWhiteSpace(email))
                        .Select(email => NormalizeEmail(email!))
                        .ToHashSet(StringComparer.Ordinal);
                    var employeeActive = await dmsDb.BgEmployeeMasters.AsNoTracking()
                        .AnyAsync(employee =>
                            employee.IsActive &&
                            ((employee.EmailId != null && normalizedEmails.Contains(employee.EmailId.Trim().ToUpper())) ||
                             (employee.Email != null && normalizedEmails.Contains(employee.Email.Trim().ToUpper()))),
                            cancellationToken);
                    shouldFallback = !employeeActive;
                }
            }

            var assignmentEvent = "AssignmentFallback";
            var fallbackNote = "Previous assignee was inactive or unavailable; assignment moved to a safe fallback.";
            SupportTicketAssignableUser? actingManagerUser = null;
            if (!shouldFallback && assignedUser is not null &&
                !await userManager.IsInRoleAsync(assignedUser, "SuperAdmin"))
            {
                var hierarchyEmployees = await GetTicketHierarchyEmployeesAsync(ticket, cancellationToken);
                var assignedEmails = new[] { assignedUser.Email, assignedUser.UserName }
                    .Where(email => !string.IsNullOrWhiteSpace(email))
                    .Select(email => NormalizeEmail(email!))
                    .ToHashSet(StringComparer.Ordinal);
                var assignedEmployee = hierarchyEmployees.FirstOrDefault(employee =>
                    employee.IsActive &&
                    new[] { employee.EmailId, employee.Email }
                        .Where(email => !string.IsNullOrWhiteSpace(email))
                        .Select(email => NormalizeEmail(email!))
                        .Any(assignedEmails.Contains));
                if (assignedEmployee is not null)
                {
                    var delegateId = await GetActiveActingManagerIdAsync(
                        assignedEmployee.Id,
                        cancellationToken);
                    var delegateEmployee = delegateId.HasValue
                        ? hierarchyEmployees.FirstOrDefault(employee =>
                            employee.Id == delegateId.Value && employee.IsActive)
                        : null;
                    if (delegateEmployee is not null)
                    {
                        actingManagerUser = (await MapEmployeesToIdentityUsersAsync(
                                [delegateEmployee],
                                cancellationToken))
                            .FirstOrDefault(user => user.User.Id != assignedUser.Id);
                    }
                }

                if (actingManagerUser is not null)
                {
                    shouldFallback = true;
                    assignmentEvent = "AssignmentDelegated";
                    fallbackNote = "Assignment moved to the active acting manager for the effective coverage period.";
                }
            }

            if (!shouldFallback)
                continue;

            var oldId = ticket.AssignedSuperAdminUserId;
            var options = await GetAssignmentOptionsAsync(ticket, cancellationToken);
            var fallback = actingManagerUser ?? options.Users
                .FirstOrDefault(user => user.HierarchyOrder < int.MaxValue && user.User.Id != oldId)
                ?? options.Users.FirstOrDefault(user =>
                    user.RoleName.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase));

            ticket.AssignedSuperAdminUserId = fallback?.User.Id;
            ticket.Status = fallback is null ? "Open" : "Assigned";
            ticket.UpdatedAt = DateTimeOffset.UtcNow;
            identityDb.SupportTicketHistory.Add(new SupportTicketHistory
            {
                TicketId = ticket.Id,
                EventType = assignmentEvent,
                FromValue = oldId,
                ToValue = fallback?.DisplayName ?? "SuperAdmin support queue",
                Note = fallbackNote,
                ChangedByUserId = "system",
                ChangedByDisplayName = "System",
                CreatedAt = ticket.UpdatedAt
            });
        }

        await identityDb.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceRouteAsync(
        string category,
        string teamName,
        IReadOnlyList<string> emails,
        string updatedByUserId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(cancellationToken);
        var existing = await identityDb.SupportTicketEmailRoutes
            .Where(x => x.Category == category && x.TeamName == teamName)
            .ToListAsync(cancellationToken);
        identityDb.SupportTicketEmailRoutes.RemoveRange(existing);
        var updatedAt = DateTimeOffset.UtcNow;
        identityDb.SupportTicketEmailRoutes.AddRange(emails.Select(email => new SupportTicketEmailRoute
        {
            Id = Guid.NewGuid(),
            Category = category,
            TeamName = teamName,
            EmailAddress = email,
            IsActive = true,
            UpdatedAt = updatedAt,
            UpdatedByUserId = updatedByUserId
        }));
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
