using DMS_BAPL_Data.Services.JobCardServiceHistoryImportService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers
{
    /// <summary>
    /// Job card creation (Android app): look a vehicle up in the imported service history
    /// (dbo.DMS_ServiceHistory - see JcshTarget; was BAPLDMSvad.dbo.JobCardServiceHistory until 23.11.2026) by Chassis No or
    /// Registration No - typed or read by OCR - and return its details to pre-fill the job card.
    ///
    /// Added 18.11.2026, dealer scope added 19.11.2026. Additive only: no existing endpoint, service or table changed.
    /// Any logged-in DMS user may call it (dealers create job cards; the report endpoints are Admin / SuperAdmin only).
    ///   GET api/jobcard-servicehistory-lookup/suggest?term=P6DEC&amp;scope=dealer|all
    ///       up to 15 chassis + 15 reg numbers starting with the term (no customer data)
    ///   GET api/jobcard-servicehistory-lookup/vehicle?value=...&amp;scope=dealer|all
    ///       one picked value (exact match on ChassisNo / RegNo): vehicle(s) with their jobs, newest first
    /// Non-admin users are limited to dealer codes from the JWT; the scope query parameter cannot widen access.
    /// Admin / SuperAdmin may query all dealers.
    /// Read-only; all SQL parameterised.
    /// </summary>
    [Route("api/jobcard-servicehistory-lookup")]
    [ApiController]
    public class JobCardServiceHistoryLookupController : ControllerBase
    {
        private readonly IJobCardServiceHistoryReportService _report;
        private readonly ILogger<JobCardServiceHistoryLookupController> _logger;

        public JobCardServiceHistoryLookupController(IJobCardServiceHistoryReportService report,
            ILogger<JobCardServiceHistoryLookupController> logger)
        {
            _report = report;
            _logger = logger;
        }

        /// <summary>assigned dealer codes, or null for Admin / SuperAdmin</summary>
        private string? DealerFilter()
        {
            if (GetUserInfoFromToken.GetUserGroup(HttpContext)) return null;          // Admin / SuperAdmin
            return string.Join(",", GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext));
        }

        private async Task<IActionResult> Run(Func<Task<IActionResult>> action, string what)
        {
            if (User?.Identity?.IsAuthenticated != true) return Unauthorized();
            try { return await action(); }
            catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); }
            catch (OperationCanceledException) { return StatusCode(499); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Job card service history lookup {What} failed", what);
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { success = false, message = $"{what} failed: " + ex.GetBaseException().Message });
            }
        }

        [HttpGet("suggest")]
        public Task<IActionResult> Suggest([FromQuery] string? term, [FromQuery] string? scope, CancellationToken ct) =>
            Run(async () =>
            {
                var dealer = DealerFilter();
                if (dealer == null) return Ok(await _report.SuggestAsync(term, ct));
                if (dealer.Length == 0) return Ok(Array.Empty<JcshSuggestion>());
                return Ok(await _report.SuggestAsync(term, ct, dealer));
            }, "Service history suggestions");

        [HttpGet("vehicle")]
        public Task<IActionResult> Vehicle([FromQuery] string? value, [FromQuery] string? scope, CancellationToken ct) =>
            Run(async () =>
            {
                var v = (value ?? "").Trim();
                if (v.Length < 3) return BadRequest(new { success = false, message = "Enter a Chassis No or Registration No." });
                var dealer = DealerFilter();
                if (dealer == string.Empty)
                    return Ok(new JcshHistoryCard { Vehicles = new List<JcshCardVehicle>() });

                return Ok(await _report.HistoryCardAsync(new JcshServiceHistoryQuery
                {
                    Search = v,
                    Exact = true,
                    DealerCode = dealer
                }, ct));
            }, "Service history vehicle lookup");
    }
}
