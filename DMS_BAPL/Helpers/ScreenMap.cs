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
                _loadedAt = DateTime.UtcNow;
            }
            catch
            {
                // column IsScreen not there yet (SQL 08 not run): no screens, every screen uses its page as before
                _loadedAt = DateTime.UtcNow;
            }
            finally { _lock.Release(); }
        }
    }
}
