using DMS_BAPL_Data.DBModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Helpers
{
    /// <summary>
    /// 27.11.2026 - menu / page / button rights of a logged-in BG employee.
    ///   1. Employee-wise rights (table BgEmployeeMenuRight) - when present they are the ONLY source.
    ///   2. Otherwise the roles ticked in BG Employee Master (BgEmployeeRoleMapping, e.g. Service / Sales).
    ///   3. Otherwise the login role (Employee) - unchanged behaviour.
    /// </summary>
    public static class BgEmployeeAccess
    {
        public class RightRow
        {
            public int MenuId { get; set; }
            public int SubMenuId { get; set; }
            public int Permission { get; set; }
        }

        public class EmployeeAccess
        {
            public int EmployeeId { get; set; }
            public int DesignationId { get; set; }
            /// <summary>AspNetRoles ids of the roles ticked in BG Employee Master.</summary>
            public List<string> MappedRoleIds { get; set; } = new();
            /// <summary>Employee-wise rights; null / empty = use the roles.</summary>
            public List<RightRow>? OwnRights { get; set; }
            public bool HasOwnRights => OwnRights != null && OwnRights.Count > 0;
            /// <summary>Designation-wise rights; null / empty = use role rights.</summary>
            public List<RightRow>? DesignationRights { get; set; }
            public bool HasDesignationRights => DesignationRights != null && DesignationRights.Count > 0;
        }

        /// <summary>Null when the email is not an active BG employee.</summary>
        public static async Task<EmployeeAccess?> ResolveAsync(
            BapldmsvadContext ctx,
            IEnumerable<string?> emails,
            CancellationToken cancellationToken = default)
        {
            var normalizedEmails = emails
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => email!.Trim().ToUpperInvariant())
                .Distinct()
                .ToArray();
            if (normalizedEmails.Length == 0) return null;

            var employee = await ctx.BgEmployeeMasters.AsNoTracking()
                .Where(x => x.IsActive &&
                    ((x.EmailId != null && normalizedEmails.Contains(x.EmailId.Trim().ToUpper())) ||
                     (x.Email != null && normalizedEmails.Contains(x.Email.Trim().ToUpper()))))
                .Select(x => new { x.Id, x.DesignationId })
                .FirstOrDefaultAsync(cancellationToken);
            if (employee == null) return null;

            var roleNames = await ctx.BgEmployeeRoleMappings.AsNoTracking()
                .Where(m => m.BgEmployeeId == employee.Id)
                .Select(m => m.RoleName)
                .Distinct()
                .ToListAsync(cancellationToken);
            var upper = roleNames.Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim().ToUpperInvariant()).ToList();

            var roleIds = upper.Count == 0
                ? new List<string>()
                : await ctx.AspNetRoles.AsNoTracking()
                    .Where(r => r.NormalizedName != null && upper.Contains(r.NormalizedName))
                    .Select(r => r.Id)
                    .ToListAsync(cancellationToken);

            return new EmployeeAccess
            {
                EmployeeId = employee.Id,
                DesignationId = employee.DesignationId,
                MappedRoleIds = roleIds,
                OwnRights = await GetOwnRightsAsync(ctx, employee.Id, cancellationToken),
                DesignationRights = await GetDesignationRightsAsync(ctx, employee.DesignationId, cancellationToken)
            };
        }

        /// <summary>Rows of BgEmployeeMenuRight; null when the table does not exist yet (script not run).</summary>
        public static async Task<List<RightRow>?> GetOwnRightsAsync(
            BapldmsvadContext ctx,
            int employeeId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await ctx.Database
                    .SqlQuery<RightRow>($"SELECT MenuId, SubMenuId, Permission FROM dbo.BgEmployeeMenuRight WHERE BgEmployeeId = {employeeId} AND Permission > 0")
                    .ToListAsync(cancellationToken);
            }
            catch (Exception exception) when (IsMissingEmployeeRightsTable(exception))
            {
                return null;
            }
        }

        /// <summary>Rows of BgDesignationMenuRight; null when the table does not exist yet.</summary>
        public static async Task<List<RightRow>?> GetDesignationRightsAsync(
            BapldmsvadContext ctx,
            int designationId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await ctx.Database
                    .SqlQuery<RightRow>($"SELECT MenuId, SubMenuId, Permission FROM dbo.BgDesignationMenuRight WHERE DesignationId = {designationId} AND Permission > 0")
                    .ToListAsync(cancellationToken);
            }
            catch (Exception exception) when (IsMissingDesignationRightsTable(exception))
            {
                return null;
            }
        }

        private static bool IsMissingEmployeeRightsTable(Exception exception) =>
            exception.GetBaseException() is SqlException { Number: 208 } sqlException &&
            sqlException.Message.Contains("BgEmployeeMenuRight", StringComparison.OrdinalIgnoreCase);

        private static bool IsMissingDesignationRightsTable(Exception exception) =>
            exception.GetBaseException() is SqlException { Number: 208 } sqlException &&
            sqlException.Message.Contains("BgDesignationMenuRight", StringComparison.OrdinalIgnoreCase);

        /// <summary>The employee rows as RoleWiseMenuRight objects (same shape the menu / guard code already uses).</summary>
        public static List<RoleWiseMenuRight> AsRoleRights(IEnumerable<RightRow> rows) =>
            rows.Select(r => new RoleWiseMenuRight
            {
                RoleId = "employee",
                MenuId = r.MenuId,
                SubMenuId = r.SubMenuId,
                Permission = r.Permission,
                CreatedBy = "employee",
                CreatedDate = DateTime.Now
            }).ToList();
    }
}
