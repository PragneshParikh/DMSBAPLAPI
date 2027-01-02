// DMS_BAPL\Helpers\ScreenMap.cs
// 29.12.2026 Sub-screens (add / edit / detail / print pages of a page) have their own rights row: MenuMaster rows with
// IsScreen = 1 and ParentMenuId = the page. This keeps MenuActionCatalog.ScreenParents (screen -> page) filled from the
// database, so a screen offers the same actions / page buttons as its page. Refreshed every 5 minutes.
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Security
{
    public static class ScreenMap
    {
        private static DateTime _loadedAt = DateTime.MinValue;
        private static readonly SemaphoreSlim _lock = new(1, 1);
        private static List<(int Id, int ParentId, string Path)> _screens = new();

        public static IReadOnlyList<(int Id, int ParentId, string Path)> Screens => _screens;

        // 02.01.2027 every menu row by its path ("/vehicle-transfer-report" -> ids). A page can have more than one
        // MenuMaster row (or the Angular route id differs from the row the rights were given on); the rights filter
        // then also accepts the rights of a row with the same path, so an employee who sees the page can use it.
        private static Dictionary<string, int[]> _pathIds = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<int, string> _idPath = new();
        public static string NormPath(string? p) => "/" + (p ?? "").Trim().Split('?', '#')[0].Trim('/').ToLowerInvariant();
        public static IReadOnlyList<int> IdsOfPath(string? path)
        {
            var n = NormPath(path);
            return n.Length > 1 && _pathIds.TryGetValue(n, out var ids) ? ids : Array.Empty<int>();
        }
        public static string? PathOf(int id) => _idPath.TryGetValue(id, out var p) ? p : null;
        public static int? ParentOf(int id)
        {
            foreach (var s in _screens) if (s.Id == id) return s.ParentId;
            return null;
        }

        public static async Task EnsureAsync(IServiceProvider services, CancellationToken ct = default)
        {
            if (DateTime.UtcNow - _loadedAt < TimeSpan.FromMinutes(5)) return;
            await _lock.WaitAsync(ct);
            try
            {
                if (DateTime.UtcNow - _loadedAt < TimeSpan.FromMinutes(5)) return;
                var db = services.GetService(typeof(BapldmsvadContext)) as BapldmsvadContext;
                if (db == null) { _loadedAt = DateTime.UtcNow; return; }
                var rows = await db.MenuMasters.AsNoTracking()
                    .Where(m => m.IsScreen && m.ParentMenuId != null)
                    .Select(m => new { m.Id, ParentId = m.ParentMenuId!.Value, m.PathName })
                    .ToListAsync(ct);
                _screens = rows.Select(r => (r.Id, r.ParentId, r.PathName ?? "")).ToList();
                MenuActionCatalog.ScreenParents = rows.ToDictionary(r => r.Id, r => r.ParentId);
                await LoadPathsAsync(db, ct);
                _loadedAt = DateTime.UtcNow;
            }
            catch
            {
                try { if (services.GetService(typeof(BapldmsvadContext)) is BapldmsvadContext db2) await LoadPathsAsync(db2, ct); } catch { }
                // column IsScreen not there yet (SQL 08 not run): no screens, every screen uses its page as before
                _loadedAt = DateTime.UtcNow;
            }
            finally { _lock.Release(); }
        }

        private static async Task LoadPathsAsync(BapldmsvadContext db, CancellationToken ct)
        {
            var all = await db.MenuMasters.AsNoTracking()
                .Where(m => m.PathName != null && m.PathName != "")
                .Select(m => new { m.Id, m.PathName }).ToListAsync(ct);
            _idPath = all.ToDictionary(m => m.Id, m => NormPath(m.PathName));
            _pathIds = all.GroupBy(m => NormPath(m.PathName), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Key.Length > 1)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Id).Distinct().ToArray(), StringComparer.OrdinalIgnoreCase);
        }
    }
}
