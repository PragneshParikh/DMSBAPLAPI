// DMS_BAPL\Helpers\MenuRightsFilter.cs
// 25.12.2026 Server-side action rights for EVERY API call (registered globally in Program.cs).
//   Page   : the Angular page the call comes from - header X-Menu-Id (route data[0] = MenuMaster SubMenuId), sent by
//            auth.interceptor.ts on every DMS request.
//   Action : [MenuAction(...)] on the endpoint, else worked out from the HTTP method + endpoint name
//            (DELETE / Delete* = Delete, PUT / Update* = Edit, Insert* / Add* = Add, Approve* = Approve, *Excel / download = Export ...).
//   Rights : IMenuPermissionResolver (same rights the Role Menu Rights screen saves). SuperAdmin / Admin always pass.
// A refused call gets 403 { success:false, message:"You do not have permission to <action> on this page." } - the same
// rule whether the button was clicked or the endpoint was called from Postman.
// appsettings "MenuRights:Mode": "Enforce" (default) | "Log" (only logs what would be refused) | "Off".
using System.Text.RegularExpressions;
using DMS_BAPL_Data.Services.MenuRightsService;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DMS_BAPL_Api.Security
{
    /// <summary>Exact right an endpoint needs (any one of the given bits). Overrides the name-based guess.</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class MenuActionAttribute : Attribute
    {
        public int AnyOf { get; }
        public MenuActionAttribute(int anyOf) { AnyOf = anyOf; }
    }

    /// <summary>Endpoint / controller not tied to one page (login, sidebar, notifications, rights admin ...).</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class SkipMenuRightsAttribute : Attribute { }

    public sealed class MenuRightsFilter : IAsyncActionFilter
    {
        public const string MenuHeader = "X-Menu-Id";
        public const string PathHeader = "X-Menu-Path";   // 02.01.2027 page route (e.g. /vehicle-transfer-report), sent with X-Menu-Id

        // cross-cutting controllers: used from the top bar / login / rights screens on every page
        private static readonly HashSet<string> SkipControllers = new(StringComparer.OrdinalIgnoreCase)
        {
            "Auth", "Menu", "MenuRights", "EmployeeMenuRights", "RoleWiseMenuRight", "MenuMasterAdmin", "UserRole",
            "SupportTickets", "ApplicationPermissions", "ImportProgress", "Files", "Seed",
            "DashboardSales", "DashboardWorkshop", "DashboardJobCard", "DealerEmployeeRights"
        };

        private readonly IMenuPermissionResolver _resolver;
        private readonly ILogger<MenuRightsFilter> _log;
        private readonly string _mode;

        public MenuRightsFilter(IMenuPermissionResolver resolver, ILogger<MenuRightsFilter> log, IConfiguration config)
        {
            _resolver = resolver; _log = log;
            _mode = (config["MenuRights:Mode"] ?? "Enforce").Trim();
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
        {
            var http = ctx.HttpContext;
            var ad = ctx.ActionDescriptor as ControllerActionDescriptor;
            if (_mode.Equals("Off", StringComparison.OrdinalIgnoreCase) || ad == null
                || http.User?.Identity?.IsAuthenticated != true
                || SkipControllers.Contains(ad.ControllerName)
                || ctx.ActionDescriptor.EndpointMetadata.Any(m => m is IAllowAnonymous || m is SkipMenuRightsAttribute)
                || _resolver.IsFullAccess(http.User))
            {
                await next(); return;
            }

            var method = http.Request.Method.ToUpperInvariant();
            int.TryParse(http.Request.Headers[MenuHeader].FirstOrDefault(), out var menuId);
            if (menuId <= 0)
            {
                // 25.12.2026 no page id: the call comes from a screen outside Role Menu Rights (Overview dashboard, header,
                // notifications, profile, login history ...). Those screens also POST (filters, searches, mark-as-read),
                // so the call is let through and only logged - page rights are checked when the call names its page.
                if (method != "GET")
                    _log.LogInformation("MenuRights: {Method} {Controller}.{Action} without page id (X-Menu-Id) - allowed",
                        method, ad.ControllerName, ad.ActionName);
                await next(); return;
            }

            await ScreenMap.EnsureAsync(http.RequestServices, http.RequestAborted);   // 29.12.2026 sub-screens use their page's actions
            var rights = await _resolver.GetAsync(http.User, http.RequestAborted);
            var perm = rights == null ? MenuPermission.All : rights.GetValueOrDefault(menuId);
            if (rights != null && (perm & MenuPermission.View) == 0)
                perm |= SamePageRights(rights, menuId, http.Request.Headers[PathHeader].FirstOrDefault());
            var needed = ad.MethodInfo.GetCustomAttributes(typeof(MenuActionAttribute), true).Cast<MenuActionAttribute>().FirstOrDefault()?.AnyOf
                      ?? ad.ControllerTypeInfo.GetCustomAttributes(typeof(MenuActionAttribute), true).Cast<MenuActionAttribute>().FirstOrDefault()?.AnyOf
                      ?? Infer(method, ad.ActionName + " " + (ad.AttributeRouteInfo?.Template ?? ""));

            if ((perm & MenuPermission.View) == 0)
            {
                if (Refuse(ctx, ad, menuId, needed, "You do not have access to this page.")) return;
            }
            else if (!Allowed(menuId, perm, needed))
            {
                if (Refuse(ctx, ad, menuId, needed, $"You do not have permission to {Label(needed)} on this page.")) return;
            }
            await next();
        }

        /// <summary>
        /// 02.01.2027 rights of the same page under another menu row, used only when the user has no View on the row the call
        /// names. Covers: a sub-screen (add / edit page) whose own row was not ticked -> its page's rights; a page whose
        /// Angular route id differs from the MenuMaster row the rights were saved on (same path) -> that row's rights.
        /// Dealer employees (/employee-rights) are given pages only, so without this their add screens and some reports
        /// answered 403 "You do not have access to this page." although the page shows in their menu.
        /// </summary>
        private static int SamePageRights(IReadOnlyDictionary<int, int> rights, int menuId, string? path)
        {
            var ids = new HashSet<int>();
            var parent = ScreenMap.ParentOf(menuId);
            if (parent.HasValue) ids.Add(parent.Value);
            foreach (var id in ScreenMap.IdsOfPath(ScreenMap.PathOf(menuId))) ids.Add(id);
            if (!string.IsNullOrWhiteSpace(path))
            {
                // the route path and its first segment ("/b2bjobcards/12" -> "/b2bjobcards")
                foreach (var id in ScreenMap.IdsOfPath(path)) ids.Add(id);
                var first = ScreenMap.NormPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (first != null) foreach (var id in ScreenMap.IdsOfPath(first)) ids.Add(id);
            }
            ids.Remove(menuId);
            var perm = 0;
            foreach (var id in ids)
            {
                var p = rights.GetValueOrDefault(id);
                if ((p & MenuPermission.View) != 0) perm |= p;
                // a screen row found by path: its page's rights count too
                var pp = ScreenMap.ParentOf(id);
                if (pp.HasValue && (rights.GetValueOrDefault(pp.Value) & MenuPermission.View) != 0) perm |= rights.GetValueOrDefault(pp.Value);
            }
            return perm;
        }

        /// <summary>
        /// any one of the needed bits is enough. A new bit the page does not offer falls back to the old right that covered it.
        /// A core right (Add / Edit / Delete / Print) the catalog says the page does NOT have can only be reached if the button
        /// scan missed it: such a call is let through (the user has View) and logged as a catalog gap - add the action to
        /// MenuActionCatalog rather than block users by mistake.
        /// </summary>
        private bool Allowed(int menuId, int perm, int needed)
        {
            var available = MenuPermission.Available(menuId);
            // the page offers at least one of the needed actions: the user must have one of those (strict)
            if ((needed & available) != 0) return (perm & needed & available) != 0;
            // none offered: new actions fall back to the old right; core actions = catalog gap
            var gap = false;
            foreach (var (bit, _, _) in MenuPermission.Actions)
            {
                if ((needed & bit) == 0) continue;
                if ((bit & MenuPermission.Legacy) != 0) { gap = true; continue; }
                var fb = MenuPermission.LegacyFallback(bit);
                if ((perm & fb) != 0) return true;
                if ((available & fb) == 0) gap = true;   // the page offers neither the action nor its old right
            }
            if (gap)
            {
                _log.LogWarning("MenuRights catalog gap: page {MenuId} has no action {Needed} in MenuActionCatalog - call allowed", menuId, needed);
                return true;
            }
            return false;
        }

        private bool Refuse(ActionExecutingContext ctx, ControllerActionDescriptor ad, int menuId, int needed, string message)
        {
            var user = ctx.HttpContext.User?.Identity?.Name;
            _log.LogWarning("MenuRights {Mode}: refused {Controller}.{Action} page {MenuId} needs {Needed} user {User}",
                _mode, ad.ControllerName, ad.ActionName, menuId, needed, user);
            if (!_mode.Equals("Enforce", StringComparison.OrdinalIgnoreCase)) return false;   // Log mode: let it through
            ctx.Result = new ObjectResult(new { success = false, message }) { StatusCode = StatusCodes.Status403Forbidden };
            return true;
        }

        private static string Label(int needed) => string.Join(" / ",
            MenuPermission.Actions.Where(a => (needed & a.Bit) != 0).Select(a => a.Label.ToLowerInvariant()));

        private static readonly Regex ReadWords = new(@"get|list|search|report|filter|fetch|load|lookup|find|check|validate|calc|preview|count|summary|dropdown|history|byid|paged|next|track", RegexOptions.IgnoreCase);

        /// <summary>right needed by an endpoint, from its HTTP method and name (any one of the returned bits)</summary>
        public static int Infer(string method, string name)
        {
            var n = name.ToLowerInvariant();
            if (method == "GET")   // reads: only a file / print output needs more than View
            {
                if (Regex.IsMatch(n, @"export|excel|xlsx|csv|download")) return n.Contains("pdf") ? MenuPermission.Print | MenuPermission.Export : MenuPermission.Export;
                if (Regex.IsMatch(n, @"\bprint|print/|forprint|printdetails|pdf")) return MenuPermission.Print;
                return MenuPermission.View;
            }
            if (Regex.IsMatch(n, @"attachment|photo|image")) return method == "GET" ? MenuPermission.View
                : method == "DELETE" ? MenuPermission.Create | MenuPermission.Edit | MenuPermission.Delete
                : MenuPermission.Create | MenuPermission.Edit;
            if (n.Contains("approv")) return MenuPermission.Approve;
            if (n.Contains("reject")) return MenuPermission.Reject;
            if (n.Contains("verif")) return MenuPermission.Approve | MenuPermission.Reject | MenuPermission.Verify;
            if (Regex.IsMatch(n, @"import|upload|erpsync|erp-sync|\bsync")) return method == "GET" ? MenuPermission.View : MenuPermission.Import;
            if (Regex.IsMatch(n, @"export|excel|xlsx|csv|download")) return n.Contains("pdf") ? MenuPermission.Print | MenuPermission.Export : MenuPermission.Export;
            if (Regex.IsMatch(n, @"print|pdf|email")) return MenuPermission.Print;
            if (method == "DELETE" || Regex.IsMatch(n, @"delete|remove")) return MenuPermission.Delete;
            if (n.Contains("dispatch") && method != "GET" && !ReadWords.IsMatch(n)) return MenuPermission.Dispatch | MenuPermission.Create | MenuPermission.Edit;
            if (method == "GET") return MenuPermission.View;
            if (n.Contains("generate")) return MenuPermission.Create | MenuPermission.Edit | MenuPermission.Print;   // e.g. Generate Performa (print data)
            if (ReadWords.IsMatch(n) && !Regex.IsMatch(n, @"insert|update|save|create|add")) return MenuPermission.View;
            if (method is "PUT" or "PATCH" || Regex.IsMatch(n, @"update|edit|modify|status|cancel|close|reopen")) return MenuPermission.Edit;
            if (Regex.IsMatch(n, @"insert|\badd|create|new")) return MenuPermission.Create;
            return MenuPermission.Create | MenuPermission.Edit;   // Save / Submit / Generate: either right is enough
        }
    }
}
