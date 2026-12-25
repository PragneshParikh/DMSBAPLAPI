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
            var key = $"menuperm:{Volatile.Read(ref _version)}:{userId}:{locationRoleId}";
            if (_cache.TryGetValue(key, out IReadOnlyDictionary<int, int>? hit) && hit != null) return hit;

            var result = await LoadAsync(userId, locationRoleId, ct);
            _cache.Set(key, result, TimeSpan.FromMinutes(2));
            return result;
        }

        private sealed record Row(int SubMenuId, int Permission);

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
