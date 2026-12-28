// DMS_BAPL\Controllers\JobCategoryController.cs
// 28.12.2026 Job Category of the job masters + B2B Priority Master (docs/05_job_category_b2b_priority.sql)
//   GET    api/job-category/{master}               master = JobType | ServiceHead | ServiceType | JobSource -> [{ masterId, jobCategory }]
//   PUT    api/job-category/{master}/{id}          { jobCategory: "B2B" | "B2C" | "Both" }
//   GET    api/job-category/b2b-priority           all priorities (active and inactive)
//   POST   api/job-category/b2b-priority           { priorityName, sortOrder, isActive }
//   PUT    api/job-category/b2b-priority/{id}      { priorityName, sortOrder, isActive }
//   DELETE api/job-category/b2b-priority/{id}
// Page rights: X-Menu-Id of the calling master page (Job Type / Service Head / Service Type / Job Source / B2B Priority Master).
using DMS_BAPL_Api.Security;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/job-category")]
    [ApiController]
    public class JobCategoryController : ControllerBase
    {
        private static readonly string[] AllowedCategories = { "B2B", "B2C", "Both" };
        private readonly BapldmsvadContext _db;
        private readonly ILogger<JobCategoryController> _log;

        public JobCategoryController(BapldmsvadContext db, ILogger<JobCategoryController> log) { _db = db; _log = log; }

        public sealed class CategoryRow { public int MasterId { get; set; } public string JobCategory { get; set; } = "B2C"; }
        public sealed class CategoryBody { public string? JobCategory { get; set; } }
        public sealed class PriorityRow
        {
            public int Id { get; set; }
            public string PriorityName { get; set; } = "";
            public int SortOrder { get; set; }
            public bool IsActive { get; set; }
        }
        public sealed class PriorityBody { public string? PriorityName { get; set; } public int SortOrder { get; set; } public bool IsActive { get; set; } = true; }

        private string? User() => GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        private static string? Master(string m) => JobCategoryFilter.Masters.FirstOrDefault(x => x.Equals(m, StringComparison.OrdinalIgnoreCase));
        private ObjectResult NotSetUp() => StatusCode(409, new { success = false, message = "Run docs/05_job_category_b2b_priority.sql on the DMS database first." });

        [HttpGet("{master}")]
        public async Task<IActionResult> Categories(string master, CancellationToken ct)
        {
            var m = Master(master);
            if (m == null) return BadRequest(new { success = false, message = "Unknown master." });
            try
            {
                var rows = await _db.Database.SqlQuery<CategoryRow>(
                    $"SELECT MasterId, JobCategory FROM dbo.MasterJobCategory WHERE MasterName = {m}").ToListAsync(ct);
                return Ok(rows);
            }
            catch (SqlException) { return Ok(Array.Empty<CategoryRow>()); }   // not set up yet: everything B2C
        }

        [HttpPut("{master}/{id:int}")]
        public async Task<IActionResult> SetCategory(string master, int id, [FromBody] CategoryBody body, CancellationToken ct)
        {
            var m = Master(master);
            var cat = AllowedCategories.FirstOrDefault(c => c.Equals(body?.JobCategory?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (m == null || cat == null || id <= 0) return BadRequest(new { success = false, message = "Choose B2B, B2C or Both." });
            var user = User();
            try
            {
                await _db.Database.ExecuteSqlAsync($@"
MERGE dbo.MasterJobCategory AS t
USING (SELECT {m} AS MasterName, {id} AS MasterId) AS s ON t.MasterName = s.MasterName AND t.MasterId = s.MasterId
WHEN MATCHED THEN UPDATE SET JobCategory = {cat}, UpdatedBy = {user}, UpdatedDate = GETDATE()
WHEN NOT MATCHED THEN INSERT (MasterName, MasterId, JobCategory, UpdatedBy, UpdatedDate) VALUES ({m}, {id}, {cat}, {user}, GETDATE());", ct);
                return Ok(new { success = true, message = $"Job Category set to {cat}." });
            }
            catch (SqlException ex) { _log.LogWarning(ex, "Job Category not saved"); return NotSetUp(); }
        }

        // ------------------------------------------------------------ B2B Priority Master
        [HttpGet("b2b-priority")]
        public async Task<IActionResult> Priorities(CancellationToken ct)
        {
            try
            {
                return Ok(await _db.Database.SqlQuery<PriorityRow>(
                    $"SELECT Id, PriorityName, SortOrder, IsActive FROM dbo.B2BPriorityMaster ORDER BY SortOrder, PriorityName").ToListAsync(ct));
            }
            catch (SqlException) { return NotSetUp(); }
        }

        private static string? CleanName(string? n) { n = (n ?? "").Trim(); return n.Length is 0 or > 50 ? null : n; }

        [HttpPost("b2b-priority")]
        public async Task<IActionResult> AddPriority([FromBody] PriorityBody body, CancellationToken ct)
        {
            var name = CleanName(body?.PriorityName);
            if (name == null) return BadRequest(new { success = false, message = "Priority name is required (max 50 characters)." });
            try
            {
                var exists = await _db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.B2BPriorityMaster WHERE PriorityName = {name}").SingleAsync(ct);
                if (exists > 0) return BadRequest(new { success = false, message = $"Priority {name} already exists." });
                var user = User();
                await _db.Database.ExecuteSqlAsync($"INSERT dbo.B2BPriorityMaster (PriorityName, SortOrder, IsActive, CreatedBy, CreatedDate) VALUES ({name}, {body!.SortOrder}, {body.IsActive}, {user}, GETDATE())", ct);
                return Ok(new { success = true, message = $"Priority {name} added." });
            }
            catch (SqlException ex) { _log.LogWarning(ex, "B2B priority not added"); return NotSetUp(); }
        }

        [HttpPut("b2b-priority/{id:int}")]
        public async Task<IActionResult> UpdatePriority(int id, [FromBody] PriorityBody body, CancellationToken ct)
        {
            var name = CleanName(body?.PriorityName);
            if (name == null) return BadRequest(new { success = false, message = "Priority name is required (max 50 characters)." });
            try
            {
                var clash = await _db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.B2BPriorityMaster WHERE PriorityName = {name} AND Id <> {id}").SingleAsync(ct);
                if (clash > 0) return BadRequest(new { success = false, message = $"Priority {name} already exists." });
                var user = User();
                var n = await _db.Database.ExecuteSqlAsync($"UPDATE dbo.B2BPriorityMaster SET PriorityName = {name}, SortOrder = {body!.SortOrder}, IsActive = {body.IsActive}, UpdatedBy = {user}, UpdatedDate = GETDATE() WHERE Id = {id}", ct);
                return n > 0 ? Ok(new { success = true, message = $"Priority {name} updated." }) : NotFound(new { success = false, message = "Priority not found." });
            }
            catch (SqlException ex) { _log.LogWarning(ex, "B2B priority not updated"); return NotSetUp(); }
        }

        [HttpDelete("b2b-priority/{id:int}")]
        public async Task<IActionResult> DeletePriority(int id, CancellationToken ct)
        {
            try
            {
                var n = await _db.Database.ExecuteSqlAsync($"DELETE FROM dbo.B2BPriorityMaster WHERE Id = {id}", ct);
                return n > 0 ? Ok(new { success = true, message = "Priority deleted." }) : NotFound(new { success = false, message = "Priority not found." });
            }
            catch (SqlException ex) { _log.LogWarning(ex, "B2B priority not deleted"); return NotSetUp(); }
        }
    }
}
