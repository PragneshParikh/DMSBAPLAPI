// DMS_BAPL_Data\Services\MenuRightsService\MenuPermissionResolver.cs
// 25.12.2026 Effective page rights (SubMenuId -> permission bits) of the logged-in user, used by the server rights filter
// and by GET api/menu-rights/my. Same rules as the Role Menu Rights screens:
//   * SuperAdmin / Admin                      -> full rights (null = no restriction)
//   * BG employee with his own rights          -> dbo.BgEmployeeMenuRight (his rows only)
//   * otherwise                                -> dbo.RoleWiseMenuRights of his roles: identity roles (a BG employee's
//                                                 "Employee" role replaced by the roles mapped in BG Employee Master)
//                                                 + the location role of a location login (LocationRoleId claim)
// Several rows for one page are OR-ed together. Cached per user for 2 minutes; a rights save clears the cache.
using System.Security.Claims;
using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DMS_BAPL_Data.Services.MenuRightsService
{
    public interface IMenuPermissionResolver
    {
        /// <summary>null = full access (SuperAdmin / Admin). Otherwise SubMenuId -> permission bits.</summary>
        Task<IReadOnlyDictionary<int, int>?> GetAsync(ClaimsPrincipal user, CancellationToken ct = default);
        bool IsFullAccess(ClaimsPrincipal user);
        /// <summary>25.12.2026 rights of the dealer's own login role(s): the most a dealer can give his employees</summary>
        Task<IReadOnlyDictionary<int, int>> DealerCeilingAsync(string dealerCode, CancellationToken ct = default);
        /// <summary>25.12.2026 a dealer's employee with own rights (/employee-rights): those rights within the dealer's; else null</summary>
        Task<IReadOnlyDictionary<int, int>?> DealerEmployeeRightsAsync(ClaimsPrincipal user, CancellationToken ct = default);
    }

    public sealed class MenuPermissionResolver : IMenuPermissionResolver
    {
        private static int _version;   // bumped by Invalidate() - old cache entries are simply never read again
        public static void Invalidate() => Interlocked.Increment(ref _version);

        private readonly BapldmsvadContext _db;
        private readonly BAPLdbIdentityContext _identity;
        private readonly IMemoryCache _cache;

        public MenuPermissionResolver(BapldmsvadContext db, BAPLdbIdentityContext identity, IMemoryCache cache)
        {
            _db = db; _identity = identity; _cache = cache;
        }

        public bool IsFullAccess(ClaimsPrincipal user) =>
            user.FindAll(ClaimTypes.Role).Any(r =>
                r.Value.Equals("superadmin", StringComparison.OrdinalIgnoreCase) ||
                r.Value.Equals("admin", StringComparison.OrdinalIgnoreCase));

        public async Task<IReadOnlyDictionary<int, int>?> GetAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            if (IsFullAccess(user)) return null;
            var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "";
            var locationRoleId = user.FindFirst("LocationRoleId")?.Value;
            var dealerCode = user.FindFirst("DealerCode")?.Value;
            var isEmployee = user.FindAll(ClaimTypes.Role).Any(r => r.Value.Equals("employee", StringComparison.OrdinalIgnoreCase));
            var key = $"menuperm:{Volatile.Read(ref _version)}:{userId}:{locationRoleId}:{isEmployee}";
            if (_cache.TryGetValue(key, out IReadOnlyDictionary<int, int>? hit) && hit != null) return hit;

            // 25.12.2026 a dealer's employee (EmployeeMaster) with rights given on /employee-rights - whether he signs in
            // with the Location Login or with his own login account (email): exactly those rights, never more than the dealer's
            var emp = await DealerEmployeeOfAsync(user, ct);
            if (emp != null)
            {
                var own = await EmployeeRightsAsync(emp.Value.Id, ct);
                if (own.Count > 0)
                {
                    var dc = string.IsNullOrWhiteSpace(emp.Value.DealerCode) ? dealerCode : emp.Value.DealerCode;
                    var ceiling = string.IsNullOrWhiteSpace(dc) ? new Dictionary<int, int>() : await DealerCeilingAsync(dc!, ct);
                    IReadOnlyDictionary<int, int> clipped = own.ToDictionary(r => r.Key, r => r.Value & ceiling.GetValueOrDefault(r.Key));
                    _cache.Set(key, clipped, TimeSpan.FromMinutes(2));
                    return clipped;
                }
            }

            var result = await LoadAsync(userId, locationRoleId, ct);
            _cache.Set(key, result, TimeSpan.FromMinutes(2));
            return result;
        }

        public async Task<IReadOnlyDictionary<int, int>?> DealerEmployeeRightsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            if (IsFullAccess(user)) return null;
            var emp = await DealerEmployeeOfAsync(user, ct);
            if (emp == null) return null;
            var own = await EmployeeRightsAsync(emp.Value.Id, ct);
            if (own.Count == 0) return null;
            return await GetAsync(user, ct);   // same clipped (cached) rights the API checks
        }

        private sealed record Row(int SubMenuId, int Permission);

        /// <summary>
        /// EmployeeMaster row of the signed-in user when he is a dealer's employee:
        ///  * Location Login token  - role "Employee", NameIdentifier = EmployeeMaster.Id
        ///  * own login account      - email claim = EmployeeMaster.EmailId (or LocationLoginId)
        /// Never for SuperAdmin / Admin / Dealer logins.
        /// </summary>
        private async Task<(int Id, string? DealerCode)?> DealerEmployeeOfAsync(ClaimsPrincipal user, CancellationToken ct)
        {
            var roles = user.FindAll(ClaimTypes.Role).Select(r => (r.Value ?? "").Trim().ToLowerInvariant()).ToList();
            if (roles.Any(r => r is "superadmin" or "admin" or "dealer")) return null;
            try
            {
                if (roles.Contains("employee") && int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id))
                {
                    var byId = await _db.EmployeeMasters.AsNoTracking().Where(e => e.Id == id)
                        .Select(e => new { e.Id, e.DealerCode }).FirstOrDefaultAsync(ct);
                    if (byId != null) return (byId.Id, byId.DealerCode);
                }
                var email = (user.FindFirst(ClaimTypes.Email)?.Value ?? "").Trim().ToLower();
                if (email.Length == 0) return null;
                var byMail = await _db.EmployeeMasters.AsNoTracking()
                    .Where(e => e.IsActive && ((e.EmailId != null && e.EmailId.ToLower() == email) || (e.LocationLoginId != null && e.LocationLoginId.ToLower() == email)))
                    .OrderBy(e => e.Id)
                    .Select(e => new { e.Id, e.DealerCode }).FirstOrDefaultAsync(ct);
                return byMail == null ? null : (byMail.Id, byMail.DealerCode);
            }
            catch { return null; }
        }

        /// <summary>dbo.DealerEmployeeMenuRight rows of one employee (empty when the table is not created yet)</summary>
        private async Task<Dictionary<int, int>> EmployeeRightsAsync(int employeeId, CancellationToken ct)
        {
            try
            {
                var rows = await _db.Database.SqlQuery<Row>(
                        $"SELECT SubMenuId, Permission FROM dbo.DealerEmployeeMenuRight WHERE EmployeeId = {employeeId} AND Permission > 0")
                    .ToListAsync(ct);
                return rows.GroupBy(r => r.SubMenuId).ToDictionary(g => g.Key, g => g.Aggregate(0, (a, r) => a | r.Permission));
            }
            catch { return new Dictionary<int, int>(); }
        }

        public async Task<IReadOnlyDictionary<int, int>> DealerCeilingAsync(string dealerCode, CancellationToken ct = default)
        {
            var roleIds = await _db.Database.SqlQuery<string>(
                    $@"SELECT DISTINCT ur.RoleId AS Value FROM dbo.AspNetUsers u
                       JOIN dbo.AspNetUserRoles ur ON ur.UserId = u.Id JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId
                       WHERE u.DealerCode = {dealerCode} AND r.Name <> 'Employee'
                         AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles ue JOIN dbo.AspNetRoles re ON re.Id = ue.RoleId
                                         WHERE ue.UserId = u.Id AND re.Name = 'Employee')")
                .ToListAsync(ct);
            if (roleIds.Count == 0) return new Dictionary<int, int>();
            var rows = await _db.RoleWiseMenuRights.AsNoTracking()
                .Where(r => roleIds.Contains(r.RoleId) && r.Permission > 0)
                .Select(r => new Row(r.SubMenuId, r.Permission)).ToListAsync(ct);
            return Merge(rows);
        }

        private async Task<IReadOnlyDictionary<int, int>> LoadAsync(string userId, string? locationRoleId, CancellationToken ct)
        {
            var identityUser = string.IsNullOrWhiteSpace(userId) ? null
                : await _identity.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);

            // BG employee: his own rights win (same rule as EmployeeMenuRightsController / ApplicationPermissionService)
            BgEmployeeMaster? employee = null;
            if (identityUser != null)
            {
                var emails = new[] { identityUser.Email, identityUser.UserName }
                    .Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e!.Trim().ToUpper()).ToArray();
                if (emails.Length > 0)
                    employee = await _db.BgEmployeeMasters.AsNoTracking()
                        .Where(e => (e.EmailId != null && emails.Contains(e.EmailId.Trim().ToUpper())) ||
                                    (e.Email != null && emails.Contains(e.Email.Trim().ToUpper())))
                        .FirstOrDefaultAsync(ct);
            }
            if (employee != null)
            {
                var own = await _db.Database.SqlQuery<Row>(
                        $"SELECT SubMenuId, Permission FROM dbo.BgEmployeeMenuRight WHERE BgEmployeeId = {employee.Id} AND Permission > 0")
                    .ToListAsync(ct);
                if (own.Count > 0) return Merge(own);
            }

            var roleIds = new List<string>();
            if (identityUser != null)
                roleIds.AddRange(await _identity.UserRoles.AsNoTracking().Where(r => r.UserId == identityUser.Id).Select(r => r.RoleId).ToListAsync(ct));
            if (employee != null)
            {
                var mapped = await _db.BgEmployeeRoleMappings.AsNoTracking()
                    .Where(m => m.BgEmployeeId == employee.Id).Select(m => m.RoleName).ToListAsync(ct);
                var names = mapped.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim().ToUpperInvariant()).Distinct().ToArray();
                if (names.Length > 0)
                {
                    var mappedIds = await _db.AspNetRoles.AsNoTracking()
                        .Where(r => r.NormalizedName != null && names.Contains(r.NormalizedName)).Select(r => r.Id).ToListAsync(ct);
                    var employeeRoleIds = await _db.AspNetRoles.AsNoTracking()
                        .Where(r => r.NormalizedName == "EMPLOYEE").Select(r => r.Id).ToListAsync(ct);
                    roleIds = roleIds.Except(employeeRoleIds).Concat(mappedIds).ToList();
                }
            }
            if (!string.IsNullOrWhiteSpace(locationRoleId)) roleIds.Add(locationRoleId);
            roleIds = roleIds.Distinct(StringComparer.Ordinal).ToList();
            if (roleIds.Count == 0) return new Dictionary<int, int>();

            var rows = await _db.RoleWiseMenuRights.AsNoTracking()
                .Where(r => roleIds.Contains(r.RoleId))
                .Select(r => new Row(r.SubMenuId, r.Permission)).ToListAsync(ct);
            return Merge(rows);
        }

        private static IReadOnlyDictionary<int, int> Merge(IEnumerable<Row> rows) =>
            rows.GroupBy(r => r.SubMenuId).ToDictionary(g => g.Key, g => g.Aggregate(0, (a, r) => a | r.Permission));
    }
}
