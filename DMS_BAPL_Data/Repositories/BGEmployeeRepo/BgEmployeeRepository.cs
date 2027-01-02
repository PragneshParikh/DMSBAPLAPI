using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.SupportTickets;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.BgEmployeeMasterRepo
{
    public sealed record ActingManagerSqlDto(
        int EmployeeId,
        int DelegateEmployeeId,
        string? DelegateName,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveUntil);

    public partial class BgEmployeeMasterRepo : IBgEmployeeMasterRepo
    {
        private readonly BapldmsvadContext _context;

        public BgEmployeeMasterRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        // =====================================================
        // GET ALL
        // =====================================================

        async Task<IEnumerable<BgEmployeeMaster>> IBgEmployeeMasterRepo.Get()
        {
            try
            {
                return await Task.FromResult(_context.BgEmployeeMasters.ToList());
            }
            catch { throw; }
        }

        // =====================================================
        // GET BY ID
        // =====================================================

        async Task<BgEmployeeMaster?> IBgEmployeeMasterRepo.GetById(int id)
        {
            try
            {
                return await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.Id == id);
            }
            catch { throw; }
        }

        // =====================================================
        // CREATE — plain insert, no duplicate-check here
        // =====================================================

        async Task<BgEmployeeMaster> IBgEmployeeMasterRepo.Create(BgEmployeeMaster bgEmployee)
        {
            try
            {
                bgEmployee.CreatedDate = DateTime.Now;
                bgEmployee.UpdatedDate = DateTime.Now;

                // FIXED: see header comment. Force new BG employees active
                // by default — Login rejects with 401 whenever this is
                // false, and it defaults to false unless explicitly set.
                bgEmployee.IsActive = true;

                _context.BgEmployeeMasters.Add(bgEmployee);
                await _context.SaveChangesAsync();

                return bgEmployee;
            }
            catch { throw; }
        }

        // =====================================================
        // UPDATE — FIXED: now copies every field MapToEntity sets,
        // and honors the caller's UpdatedBy instead of hardcoding it.
        // =====================================================

        async Task<int> IBgEmployeeMasterRepo.Update(BgEmployeeMaster bgEmployee)
        {
            try
            {
                var existing = await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.Id == bgEmployee.Id);

                if (existing == null)
                    return 0;

                existing.EmployeeCode = bgEmployee.EmployeeCode;
                existing.TsmCode = bgEmployee.TsmCode;
                existing.AreaOfficeId = bgEmployee.AreaOfficeId;
                existing.FirstName = bgEmployee.FirstName;
                existing.LastName = bgEmployee.LastName;
                existing.Gender = bgEmployee.Gender;
                existing.Mobile = bgEmployee.Mobile;
                existing.State = bgEmployee.State;
                existing.City = bgEmployee.City;
                existing.Pincode = bgEmployee.Pincode;
                existing.DateOfBirth = bgEmployee.DateOfBirth;
                existing.DateOfJoin = bgEmployee.DateOfJoin;
                existing.EffectiveDate = bgEmployee.EffectiveDate;
                existing.ReportingTo = bgEmployee.ReportingTo;
                existing.IsActive = bgEmployee.IsActive;
                existing.Department = bgEmployee.Department;
                existing.DesignationId = bgEmployee.DesignationId;
                existing.PayrollCode = bgEmployee.PayrollCode;
                existing.DateOfAnniversary = bgEmployee.DateOfAnniversary;
                existing.PANNo = bgEmployee.PANNo;
                existing.Qualification = bgEmployee.Qualification;
                existing.LedgerCode = bgEmployee.LedgerCode;
                existing.MethodOfPayment = bgEmployee.MethodOfPayment;
                existing.BankName = bgEmployee.BankName;
                existing.IFSCCode = bgEmployee.IFSCCode;
                existing.MICRCode = bgEmployee.MICRCode;
                existing.AccountNo = bgEmployee.AccountNo;
                existing.LoginRequired = bgEmployee.LoginRequired;
                existing.DateOfExit = bgEmployee.DateOfExit;
                existing.BaseLocation = bgEmployee.BaseLocation;
                existing.ZoneCode = bgEmployee.ZoneCode;
                existing.ProfileId = bgEmployee.ProfileId;
                existing.EmailId = bgEmployee.EmailId;
                existing.Email = bgEmployee.Email;
                existing.MappedZones = bgEmployee.MappedZones;
                existing.MappedZoneIds = bgEmployee.MappedZoneIds;
                existing.MappedZoneMasterIds = bgEmployee.MappedZoneMasterIds;
                existing.MappedEmployeeIds = bgEmployee.MappedEmployeeIds;
                existing.MappedEmployees = bgEmployee.MappedEmployees;
                existing.ProfileImage = bgEmployee.ProfileImage;
                existing.DealerCode = bgEmployee.DealerCode;
                existing.LocationCode = bgEmployee.LocationCode;

                // ---- NEW ----
                existing.Address1 = bgEmployee.Address1;
                existing.Address2 = bgEmployee.Address2;
                existing.IsAccepted = bgEmployee.IsAccepted;

                // FIXED: was hardcoded to "admin", silently discarding
                // "system" (conflict-resolution) and "TSM-Sync" tags.
                existing.UpdatedBy = string.IsNullOrWhiteSpace(bgEmployee.UpdatedBy)
                    ? "admin"
                    : bgEmployee.UpdatedBy;
                existing.UpdatedDate = DateTime.Now;

                if (!string.IsNullOrWhiteSpace(bgEmployee.Password))
                    existing.Password = bgEmployee.Password;

                return await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        // =====================================================
        // UPDATE STATUS ONLY
        // =====================================================

        async Task<int> IBgEmployeeMasterRepo.UpdateStatus(int id, bool isActive)
        {
            try
            {
                var existing = await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (existing == null)
                    return 0;

                existing.IsActive = isActive;
                existing.UpdatedBy = "admin";
                existing.UpdatedDate = DateTime.Now;

                return await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        async Task<ActingManagerViewDto?> IBgEmployeeMasterRepo.GetActingManager(int employeeId)
        {
            var row = await _context.Database
                .SqlQuery<ActingManagerSqlDto>(
                    $@"SELECT am.EmployeeId, am.DelegateEmployeeId,
                              (LTRIM(RTRIM(delegate.FirstName)) + N' ' + LTRIM(RTRIM(delegate.LastName))) AS DelegateName,
                              am.EffectiveFrom, am.EffectiveUntil
                       FROM dbo.BgEmployeeActingManager am
                       INNER JOIN dbo.BgEmployeeMaster delegate ON delegate.Id = am.DelegateEmployeeId
                       WHERE am.EmployeeId = {employeeId}")
                .FirstOrDefaultAsync();
            return row is null
                ? null
                : new ActingManagerViewDto(
                    row.EmployeeId,
                    row.DelegateEmployeeId,
                    row.DelegateName?.Trim(),
                    row.EffectiveFrom,
                    row.EffectiveUntil);
        }

        async Task IBgEmployeeMasterRepo.SaveActingManager(
            int employeeId,
            int? delegateEmployeeId,
            DateTimeOffset? effectiveFrom,
            DateTimeOffset? effectiveUntil,
            string actorUserId)
        {
            if (!delegateEmployeeId.HasValue)
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM dbo.BgEmployeeActingManager WHERE EmployeeId = {employeeId}");
                return;
            }

            var employee = await _context.BgEmployeeMasters.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == employeeId);
            var actingManager = await _context.BgEmployeeMasters.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == delegateEmployeeId.Value);
            if (employee is null || actingManager is null)
                throw new InvalidOperationException("The employee or acting manager was not found.");
            if (!employee.IsActive)
                throw new InvalidOperationException("An acting manager can only be assigned to an active employee.");
            if (!actingManager.IsActive)
                throw new InvalidOperationException("The acting manager must be active.");
            if (!employee.Department.HasValue || actingManager.Department != employee.Department)
                throw new InvalidOperationException("The acting manager must be in the same department.");
            if (employeeId == delegateEmployeeId.Value)
                throw new InvalidOperationException("An employee cannot act as their own manager.");
            var departmentName = await _context.DepartmentMasters.AsNoTracking()
                .Where(item => item.DepartmentId == employee.Department.Value)
                .Select(item => item.DepartmentName)
                .FirstOrDefaultAsync();
            var designationIds = new[] { employee.DesignationId, actingManager.DesignationId }
                .Distinct()
                .ToArray();
            var designations = await _context.DesignationMasters.AsNoTracking()
                .Where(item => item.IsActive && designationIds.Contains(item.DesignationId))
                .ToDictionaryAsync(item => item.DesignationId, item => item.DesignationName);
            if (!designations.TryGetValue(employee.DesignationId, out var employeeDesignation) ||
                !designations.TryGetValue(actingManager.DesignationId, out var actingDesignation))
                throw new InvalidOperationException("Both employees must have active designations.");
            var department = SupportTicketCatalog.NormalizeDepartment(departmentName);
            var employeeRank = SupportTicketCatalog.GetHierarchyOrder(department, employeeDesignation);
            var actingManagerRank = SupportTicketCatalog.GetHierarchyOrder(department, actingDesignation);
            if (employeeRank < 0 || actingManagerRank < employeeRank)
                throw new InvalidOperationException("The acting manager must be at the same or a higher hierarchy level.");
            if (effectiveUntil.HasValue && effectiveUntil.Value < (effectiveFrom ?? DateTimeOffset.UtcNow))
                throw new InvalidOperationException("Effective until cannot be earlier than effective from.");

            var rows = await _context.BgEmployeeMasters.AsNoTracking()
                .Select(x => new { x.Id, x.EmployeeCode, x.TsmCode, x.ReportingTo })
                .ToListAsync();
            var byId = rows.ToDictionary(x => x.Id);
            var visited = new HashSet<int> { delegateEmployeeId.Value };
            var current = delegateEmployeeId.Value;
            for (var depth = 0; depth < 12; depth++)
            {
                if (!byId.TryGetValue(current, out var row) ||
                    string.IsNullOrWhiteSpace(row.ReportingTo))
                    break;
                int? nextId = int.TryParse(row.ReportingTo.Trim(), out var id) ? id : null;
                nextId ??= rows.FirstOrDefault(x =>
                    string.Equals(x.EmployeeCode, row.ReportingTo.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.TsmCode, row.ReportingTo.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;
                if (!nextId.HasValue || !visited.Add(nextId.Value))
                    break;
                if (nextId.Value == employeeId)
                    throw new InvalidOperationException("The acting manager assignment would create a reporting cycle.");
                current = nextId.Value;
            }

            var from = effectiveFrom ?? DateTimeOffset.UtcNow;
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $@"MERGE dbo.BgEmployeeActingManager WITH (HOLDLOCK) AS target
                   USING (SELECT {employeeId} AS EmployeeId, {delegateEmployeeId.Value} AS DelegateEmployeeId,
                                 {from} AS EffectiveFrom, {effectiveUntil} AS EffectiveUntil,
                                 {actorUserId} AS ActorUserId) AS source
                   ON target.EmployeeId = source.EmployeeId
                   WHEN MATCHED THEN UPDATE SET DelegateEmployeeId = source.DelegateEmployeeId,
                        EffectiveFrom = source.EffectiveFrom, EffectiveUntil = source.EffectiveUntil,
                        UpdatedByUserId = source.ActorUserId, UpdatedAt = SYSDATETIMEOFFSET()
                   WHEN NOT MATCHED THEN INSERT
                        (EmployeeId, DelegateEmployeeId, EffectiveFrom, EffectiveUntil,
                         CreatedByUserId, CreatedAt)
                   VALUES (source.EmployeeId, source.DelegateEmployeeId, source.EffectiveFrom,
                           source.EffectiveUntil, source.ActorUserId, SYSDATETIMEOFFSET());");
        }

        // =====================================================
        // DELETE
        // =====================================================

        async Task<int> IBgEmployeeMasterRepo.Delete(int id)
        {
            try
            {
                var existing = await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (existing == null)
                    return 0;

                // 27.11.2026 - its role mappings go with it (BgEmployeeMenuRight rows cascade in the DB)
                _context.BgEmployeeRoleMappings.RemoveRange(_context.BgEmployeeRoleMappings.Where(m => m.BgEmployeeId == id));
                _context.BgEmployeeMasters.Remove(existing);
                return await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        // =====================================================
        // GET BY EMAIL
        // =====================================================

        async Task<BgEmployeeMaster?> IBgEmployeeMasterRepo.GetByEmail(string email)
        {
            try
            {
                var normalizedEmail = email?.Trim().ToLowerInvariant();

                return await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.EmailId.ToLower() == normalizedEmail);
            }
            catch { throw; }
        }

        async Task<bool> IBgEmployeeMasterRepo.IsActiveDesignationForDepartment(int? departmentId, int designationId)
        {
            if (!departmentId.HasValue)
                return false;

            return await _context.DesignationMasters.AsNoTracking().AnyAsync(designation =>
                designation.DesignationId == designationId &&
                designation.DepartmentId == departmentId.Value &&
                (designation.ApplicableTo == "BGEmployee" || designation.ApplicableTo == "Both") &&
                designation.IsActive);
        }

        async Task<IEnumerable<AssignedDealerInfo>> IBgEmployeeMasterRepo.GetAssignedDealerCodes(int excludeEmployeeId)
        {
            var rows = await _context.BgEmployeeMasters
                .Where(e => e.IsActive
                         && !string.IsNullOrWhiteSpace(e.DealerCode)
                         && e.Id != excludeEmployeeId)
                .Select(e => new
                {
                    e.Id,
                    e.EmployeeCode,
                    e.FirstName,
                    e.LastName,
                    e.DealerCode
                })
                .ToListAsync();

            return rows.SelectMany(e =>
                (e.DealerCode ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(code => new AssignedDealerInfo(
                        e.Id,
                        e.EmployeeCode,
                        $"{e.FirstName} {e.LastName}".Trim(),
                        code.Trim()
                    ))
            );
        }

        async Task<int> IBgEmployeeMasterRepo.UpdateEntity(BgEmployeeMaster bgEmployee)
        {
            try
            {
                var existing = await _context.BgEmployeeMasters
                    .FirstOrDefaultAsync(x => x.Id == bgEmployee.Id);

                if (existing == null) return 0;

                existing.DealerCode = bgEmployee.DealerCode;
                existing.MappedZones = bgEmployee.MappedZones;
                existing.MappedZoneIds = bgEmployee.MappedZoneIds;
                existing.UpdatedBy = bgEmployee.UpdatedBy;
                existing.UpdatedDate = bgEmployee.UpdatedDate;

                return await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        async Task IBgEmployeeMasterRepo.SaveRoleMappings(int employeeId, List<RoleMappingDto> roleMappings)
        {
            try
            {
                var existing = _context.BgEmployeeRoleMappings
                    .Where(m => m.BgEmployeeId == employeeId);

                _context.BgEmployeeRoleMappings.RemoveRange(existing);

                if (roleMappings?.Any() == true)
                {
                    var newRows = roleMappings
                        .Where(m => !string.IsNullOrWhiteSpace(m.Category) && !string.IsNullOrWhiteSpace(m.RoleName))
                        .Select(m => new BgEmployeeRoleMapping
                        {
                            BgEmployeeId = employeeId,
                            Category = m.Category.Trim(),
                            RoleName = m.RoleName.Trim(),
                            CreatedDate = DateTime.Now,
                            CreatedBy = "system"
                        });

                    await _context.BgEmployeeRoleMappings.AddRangeAsync(newRows);
                }

                await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        async Task<IEnumerable<BgEmployeeRoleMapping>> IBgEmployeeMasterRepo.GetRoleMappings(int employeeId)
        {
            try
            {
                return await _context.BgEmployeeRoleMappings
                    .Where(m => m.BgEmployeeId == employeeId)
                    .ToListAsync();
            }
            catch { throw; }
        }

        async Task<IEnumerable<BgEmployeeListItemViewModel>> IBgEmployeeMasterRepo.GetEmployeeListView()
        {
            try
            {
                var employees = await _context.BgEmployeeMasters.ToListAsync();

                var dealers = await _context.DealerMasters
                    .Select(d => new { d.Dealercode, d.Compname })
                    .ToListAsync();

                var dealerMap = dealers
                    .Where(d => !string.IsNullOrWhiteSpace(d.Dealercode))
                    .GroupBy(d => d.Dealercode.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().Compname, StringComparer.OrdinalIgnoreCase);

                var roleMappings = await _context.BgEmployeeRoleMappings.ToListAsync();
                var roleMap = roleMappings
                    .GroupBy(r => r.BgEmployeeId)
                    .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.RoleName).Distinct()));
                var designationMap = await _context.DesignationMasters
                    .AsNoTracking()
                    .ToDictionaryAsync(d => d.DesignationId, d => d.DesignationName);
                var departmentMap = await _context.DepartmentMasters
                    .AsNoTracking()
                    .ToDictionaryAsync(d => d.DepartmentId, d => d.DepartmentName);
                var zoneNamesById = await _context.ZoneMasters.AsNoTracking()
                    .Where(zone => zone.IsActive && zone.Zone != null)
                    .ToDictionaryAsync(zone => zone.Id, zone => zone.Zone!.Trim());
                var actingManagers = await _context.Database
                    .SqlQuery<ActingManagerSqlDto>(
                        $@"SELECT am.EmployeeId, am.DelegateEmployeeId,
                                  (LTRIM(RTRIM(delegate.FirstName)) + N' ' + LTRIM(RTRIM(delegate.LastName))) AS DelegateName,
                                  am.EffectiveFrom, am.EffectiveUntil
                           FROM dbo.BgEmployeeActingManager am
                           INNER JOIN dbo.BgEmployeeMaster delegate ON delegate.Id = am.DelegateEmployeeId")
                    .ToDictionaryAsync(acting => acting.EmployeeId);

                var employeeNameMap = employees
                    .ToDictionary(e => e.Id, e => $"{e.FirstName} {e.LastName}".Trim());

                var result = employees.Select(e =>
                {
                    var dealerCodes = (e.DealerCode ?? "")
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(c => c.Trim())
                        .Where(c => !string.IsNullOrEmpty(c))
                        .ToList();

                    var dealerNames = dealerCodes
                        .Select(c => dealerMap.TryGetValue(c, out var name) ? name : c)
                        .Distinct();
                    actingManagers.TryGetValue(e.Id, out var actingManager);

                    string? reportingToName = null;
                    if (!string.IsNullOrWhiteSpace(e.ReportingTo))
                    {
                        reportingToName = int.TryParse(e.ReportingTo, out var reportId)
                                           && employeeNameMap.TryGetValue(reportId, out var name)
                            ? name
                            : e.ReportingTo;
                    }

                    return new BgEmployeeListItemViewModel
                    {
                        Id = e.Id,
                        EmployeeCode = !string.IsNullOrWhiteSpace(e.EmployeeCode) ? e.EmployeeCode : e.TsmCode,
                        EmployeeName = $"{e.FirstName} {e.LastName}".Trim(),
                        DealerCode = e.DealerCode,
                        DealerName = string.Join(", ", dealerNames),
                        DepartmentId = e.Department,
                        DepartmentName = e.Department.HasValue &&
                                         departmentMap.TryGetValue(e.Department.Value, out var departmentName)
                            ? departmentName
                            : null,
                        Email = !string.IsNullOrWhiteSpace(e.EmailId) ? e.EmailId : e.Email,
                        Zone = e.MappedZones,
                        HierarchyZones = string.Join(", ",
                            (e.MappedZoneMasterIds ?? string.Empty)
                                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                .Select(id => int.TryParse(id, out var zoneId) ? zoneId : 0)
                                .Where(zoneId => zoneId > 0 && zoneNamesById.ContainsKey(zoneId))
                                .Select(zoneId => zoneNamesById[zoneId])
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .OrderBy(zoneName => zoneName)),
                        DesignationName = designationMap.TryGetValue(e.DesignationId, out var designationName)
                                ? designationName
                                : null,
                        JobRoles = roleMap.TryGetValue(e.Id, out var roles) ? roles : "",
                        CreatedDate = e.CreatedDate,
                        UpdatedDate = e.UpdatedDate,
                        ReportingTo = reportingToName,
                        CreatedBy = e.CreatedBy,
                        IsActive = e.IsActive,
                        ProfileImage = e.ProfileImage,
                        ActingManagerEmployeeId = actingManager?.DelegateEmployeeId,
                        ActingManagerName = actingManager?.DelegateName?.Trim(),
                        ActingManagerEffectiveFrom = actingManager?.EffectiveFrom,
                        ActingManagerEffectiveUntil = actingManager?.EffectiveUntil,
                    };
                });

                return result;
            }
            catch { throw; }
        }

        async Task<IReadOnlyList<BgEmployeeHierarchyEmployeeViewModel>?> IBgEmployeeMasterRepo
            .GetReportingHierarchyForEmail(string email, CancellationToken cancellationToken)
        {
            var normalizedEmail = email.Trim();
            var employees = await _context.BgEmployeeMasters
                .AsNoTracking()
                .Where(employee => employee.IsActive)
                .Select(employee => new
                {
                    employee.Id,
                    employee.EmployeeCode,
                    employee.TsmCode,
                    employee.FirstName,
                    employee.LastName,
                    employee.EmailId,
                    employee.ReportingTo,
                    employee.DesignationId,
                    employee.Department,
                    employee.DealerCode
                })
                .ToListAsync(cancellationToken);

            var currentEmployee = employees.FirstOrDefault(employee =>
                string.Equals(employee.EmailId?.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase));
            if (currentEmployee is null)
                return null;

            var employeesById = employees.ToDictionary(employee => employee.Id);
            var employeeIdByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var employee in employees)
            {
                foreach (var code in new[] { employee.EmployeeCode, employee.TsmCode })
                {
                    if (!string.IsNullOrWhiteSpace(code))
                        employeeIdByCode.TryAdd(code.Trim(), employee.Id);
                }
            }

            var parentIdByEmployeeId = employees.ToDictionary(
                employee => employee.Id,
                employee =>
                {
                    var reportingTo = employee.ReportingTo?.Trim();
                    if (string.IsNullOrEmpty(reportingTo))
                        return (int?)null;
                    if (int.TryParse(reportingTo, out var managerId) && employeesById.ContainsKey(managerId))
                        return managerId;
                    return employeeIdByCode.TryGetValue(reportingTo, out managerId) ? managerId : null;
                });

            var childrenByManagerId = parentIdByEmployeeId
                .Where(item => item.Value.HasValue)
                .GroupBy(item => item.Value!.Value)
                .ToDictionary(group => group.Key, group => group.Select(item => item.Key).ToList());
            var hierarchy = new List<(int EmployeeId, int Level)>();
            var visited = new HashSet<int> { currentEmployee.Id };
            var pending = new Queue<(int EmployeeId, int Level)>();
            pending.Enqueue((currentEmployee.Id, 0));

            while (pending.Count > 0)
            {
                var (employeeId, level) = pending.Dequeue();
                hierarchy.Add((employeeId, level));

                if (!childrenByManagerId.TryGetValue(employeeId, out var childIds))
                    continue;

                foreach (var childId in childIds)
                {
                    if (visited.Add(childId))
                        pending.Enqueue((childId, level + 1));
                }
            }

            var hierarchyEmployees = hierarchy.Select(item => employeesById[item.EmployeeId]).ToList();
            var designationIds = hierarchyEmployees.Select(employee => employee.DesignationId).Distinct().ToList();
            var departmentIds = hierarchyEmployees
                .Where(employee => employee.Department.HasValue)
                .Select(employee => employee.Department!.Value)
                .Distinct()
                .ToList();

            var designationNames = designationIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.DesignationMasters.AsNoTracking()
                    .Where(designation => designationIds.Contains(designation.DesignationId))
                    .ToDictionaryAsync(
                        designation => designation.DesignationId,
                        designation => designation.DesignationName,
                        cancellationToken);
            var departmentNames = departmentIds.Count == 0
                ? new Dictionary<int, string>()
                : await _context.DepartmentMasters.AsNoTracking()
                    .Where(department => departmentIds.Contains(department.DepartmentId))
                    .ToDictionaryAsync(
                        department => department.DepartmentId,
                        department => department.DepartmentName,
                        cancellationToken);

            var dealerCodesByEmployeeId = hierarchyEmployees.ToDictionary(
                employee => employee.Id,
                employee => (employee.DealerCode ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList());
            var dealerCodes = dealerCodesByEmployeeId.Values
                .SelectMany(codes => codes)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var dealerNames = dealerCodes.Count == 0
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : (await _context.DealerMasters.AsNoTracking()
                    .Where(dealer => dealer.Dealercode != null && dealerCodes.Contains(dealer.Dealercode))
                    .Select(dealer => new { dealer.Dealercode, dealer.Compname })
                    .ToListAsync(cancellationToken))
                .Where(dealer => !string.IsNullOrWhiteSpace(dealer.Dealercode))
                .GroupBy(dealer => dealer.Dealercode!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().Compname ?? group.Key,
                    StringComparer.OrdinalIgnoreCase);

            return hierarchy.Select(item =>
            {
                var employee = employeesById[item.EmployeeId];
                var dealers = dealerCodesByEmployeeId[employee.Id]
                    .Select(code => new BgEmployeeHierarchyDealerViewModel(
                        code,
                        dealerNames.TryGetValue(code, out var dealerName) ? dealerName : code))
                    .ToList();

                return new BgEmployeeHierarchyEmployeeViewModel(
                    employee.Id,
                    employee.EmployeeCode ?? employee.TsmCode ?? employee.Id.ToString(),
                    $"{employee.FirstName} {employee.LastName}".Trim(),
                    designationNames.TryGetValue(employee.DesignationId, out var designationName)
                        ? designationName
                        : null,
                    employee.Department.HasValue &&
                    departmentNames.TryGetValue(employee.Department.Value, out var departmentName)
                        ? departmentName
                        : null,
                    parentIdByEmployeeId[employee.Id],
                    item.Level,
                    employee.Id == currentEmployee.Id,
                    dealers);
            }).ToList();
        }
    }
}