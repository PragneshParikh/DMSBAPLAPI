// DMS_BAPL\Helpers\JobCategoryFilter.cs
// 28.12.2026 Job Category (B2B / B2C / Both) of the job masters, dbo.MasterJobCategory (docs/05_job_category_b2b_priority.sql).
// The B2C job card endpoints (api/JobCard/GetJobType, GetServiceHead, GetServiceType, GetJobSource) leave out the rows
// tagged B2B, so the B2B Job Types / Service Heads copied from JobCardScanner never show on a B2C job card.
// A row without an entry counts as B2C. Until the script has run nothing is filtered.
using System.Text.Json;
using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Security
{
    public static class JobCategoryFilter
    {
        public static readonly string[] Masters = { "JobType", "ServiceHead", "ServiceType", "JobSource", "Complaint" };
        private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

        /// <summary>the list without the rows whose Job Category is B2B (B2C job card dropdowns)</summary>
        public static async Task<object?> ExceptB2BAsync(HttpContext http, string master, object? list, params string[] idProps)
        {
            if (list == null) return list;
            HashSet<int> b2b;
            try
            {
                var db = http.RequestServices.GetRequiredService<BapldmsvadContext>();
                b2b = (await db.Database.SqlQuery<int>(
                        $"SELECT MasterId AS Value FROM dbo.MasterJobCategory WHERE MasterName = {master} AND JobCategory = 'B2B'")
                    .ToListAsync(http.RequestAborted)).ToHashSet();
            }
            catch { return list; }   // table not created yet
            if (b2b.Count == 0) return list;

            var json = JsonSerializer.SerializeToElement(list, Web);
            if (json.ValueKind != JsonValueKind.Array) return list;
            return json.EnumerateArray().Where(e => !(TryId(e, idProps, out var id) && b2b.Contains(id))).ToList();
        }

        private static bool TryId(JsonElement e, string[] props, out int id)
        {
            id = 0;
            if (e.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in props)
            {
                foreach (var prop in e.EnumerateObject())
                {
                    if (!prop.Name.Equals(p, StringComparison.OrdinalIgnoreCase)) continue;
                    if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out id)) return true;
                    if (prop.Value.ValueKind == JsonValueKind.String && int.TryParse(prop.Value.GetString(), out id)) return true;
                }
            }
            return false;
        }
    }
}
