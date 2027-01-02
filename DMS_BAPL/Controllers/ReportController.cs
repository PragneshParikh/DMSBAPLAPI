using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.EmployeeMasterService;
using DMS_BAPL_Data.Services.ReportService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Office2021.DocumentTasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualBasic;
using System.Security.Claims;

namespace DMS_BAPL_Api.Controllers
{
    [ApiController]
    [Route("api/Report")]
    public class ReportController : ControllerBase
    {
        private readonly IReportService _reportService;
        private readonly ILogger<ReportController> _logger;
        private readonly IEmployeeService _employeeService;

        public ReportController(IReportService reportService, ILogger<ReportController> logger, IEmployeeService employeeService)
        {
            _reportService = reportService;
            _logger = logger;
            _employeeService = employeeService;
        }


        private async Task<string?> GetLiveLocationCodeAsync(string? tokenLocationCode)
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value;
            if (string.IsNullOrWhiteSpace(email))
                return tokenLocationCode;

            var employee = await _employeeService.GetEmployeeByEmail(email);

            return !string.IsNullOrWhiteSpace(employee?.LocationCode)
                ? employee.LocationCode
                : tokenLocationCode;
        }

        // ─────────────────────────────────────────────────────────────────────
        // STOCK
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Get Dealer Wise Stock Report</summary>
        [HttpGet("dealer-wise")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetDealerWiseReport([FromQuery] string? dealerCode = null)
        {
            try
            {
                string userId =
                    GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // Dealer users see only their stock
                if (!User.IsInRole("SuperAdmin"))
                {
                    dealerCode =
                        User.FindFirst("DealerCode")?.Value;
                }

                var result =
                    await _reportService
                        .GetDealerWiseStockReportAsync(dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error fetching dealer wise stock report");

                return StatusCode(500, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [HttpGet("model-list")]
        public async Task<IActionResult> GetModelList()
        {
            var result =
                await _reportService.GetModelListAsync();

            return Ok(result);
        }

        [HttpGet("chassis-list")]
        public async Task<IActionResult> GetChassisList()
        {
            var result =
                await _reportService.GetChassisListAsync();

            return Ok(result);
        }

        // ─────────────────────────────────────────────────────────────────────
        // JOB CARD
        // ─────────────────────────────────────────────────────────────────────


        [HttpPost("job-card")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobCardReport([FromBody] JobReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;


                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.ServiceLocation = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("Job Card Report API Called");
                var result = await _reportService.GetJobReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, ex.ToString());
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Get Dealer Wise Job Card Summary Report</summary>
        [HttpGet("job-card/dealer-wise")]
        [ProducesResponseType(typeof(List<DealerWiseJobReportSummary>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobCardDealerWiseReport(
            [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: token always wins ─────────────────────
                string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                if (!string.IsNullOrEmpty(tokenDealerCode))
                    dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                // ─────────────────────────────────────────────────────────────

                var result = await _reportService.GetDealerWiseStockReportAsync(dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching dealer wise stock report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Get Job Report for specific dealer</summary>
        [HttpGet("job-card/{dealerCode}")]
        [ProducesResponseType(typeof(JobReportPagedResponse<JobReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobCardReportByDealer
            (string dealerCode, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20,
            [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");


                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetJobReportByDealerAsync(
                    dealerCode, pageIndex, pageSize, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error fetching job card report for dealer: {dealerCode}");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }


        [HttpPost("job-card/filter")]
        [ProducesResponseType(typeof(JobReportPagedResponse<JobReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetFilteredJobCardReport([FromBody] JobReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer + location restriction: this hits the exact same
                // query as /job-card, so it needs the exact same lockdown —
                // otherwise it's a straight bypass of that endpoint's restriction. ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.ServiceLocation = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetFilteredJobReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching filtered job card report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpGet("job-card/export")]
        [ProducesResponseType(typeof(List<JobReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportJobCardReport([FromQuery] string? dealerCode,
                    [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetJobReportForExportAsync(dealerCode, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting job card report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }


        [HttpGet("job-card/summary-stats")]
        [ProducesResponseType(typeof(JobReportSummaryStats), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobReportSummaryStats(
            [FromQuery] string? dealerCode = null, [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction ────────────────────────────────────────────
                string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                if (!string.IsNullOrEmpty(tokenDealerCode))
                    dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetReportSummaryStatsAsync(dealerCode, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching job report summary stats");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // VEHICLE SALE
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Get Vehicle Sale Report</summary>
        [HttpGet("vehicle-sale")]
        [ProducesResponseType(typeof(List<VehicleSaleReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetVehicleSaleReport(
        [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");


                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetVehicleSaleReportAsync(fromDate, toDate, dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle sale report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpGet("total-sale-dealer-wise")]
        [ProducesResponseType(typeof(TotalSaleReportDealerWiseResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetTotalSaleReportDealerWise(
        [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: this report exists specifically to show
                // only a dealer's own data, so non-admins can never override it
                // via the dealerCode query param. ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }

                var result = await _reportService.GetTotalSaleReportDealerWiseAsync(fromDate, toDate, dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching total sale report (dealer wise)");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }


        [HttpGet("model-wise-sale-count")]
        [ProducesResponseType(typeof(ModelWiseSalePivotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetModelWiseSaleCountReport(
        [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");


                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }

                var result = await _reportService.GetModelWiseSaleCountReportAsync(fromDate, toDate, dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model wise sale count report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Get Model-wise Current Stock Report (Count-wise) — pivoted Dealer x Model</summary>
        [HttpGet("model-wise-stock-count")]
        [ProducesResponseType(typeof(ModelWiseStockPivotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetModelWiseStockCountReport(
        [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: non-admins always see only their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }

                var result = await _reportService.GetModelWiseStockCountReportAsync(dealerCode, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model-wise current stock count report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpPost("current-stock")]
        [ProducesResponseType(typeof(PagedResponse<CurrentStockReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetCurrentStockReport([FromBody] CurrentStockFilterModel filter)
        {
            try
            {
                if (filter == null)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Filter model is null"
                    });
                }

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1)
                    filter.PageIndex = 1;

                if (filter.PageSize < 1)
                    filter.PageSize = 20;

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService
                    .GetCurrentStockReportAsync(filter);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching current stock report");

                return StatusCode(500, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [HttpPost("po-tracking")]
        [ProducesResponseType(typeof(PagedResponse<POTrackingReportViewModel>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPOTrackingReport([FromBody] POTrackingFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                var result =
                    await _reportService
                    .GetPOTrackingReportAsync(filter);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching PO Tracking Report");

                return StatusCode(
                    500,
                    new
                    {
                        success = false,
                        message = ex.Message
                    });
            }
        }

        [HttpGet("po-tracking/dropdown/po-type")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPOTypeDropdown()
        {
            try
            {
                var result = await _reportService.GetPOTypeDropdownAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching PO Type dropdown");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpGet("po-tracking/dropdown/po-status")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPOStatusDropdown()
        {
            try
            {
                var result = await _reportService.GetPOStatusDropdownAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching PO Status dropdown");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Get Parts Dispatch Report
        /// </summary>
        [HttpGet("parts-dispatch")]
        [ProducesResponseType(typeof(List<PartsDispatchReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartsDispatchReport(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? dealerCode)
        {
            try
            {
                string userId =
                    GetUserInfoFromToken
                    .GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result =
                    await _reportService
                    .GetPartsDispatchReportAsync(
                        fromDate,
                        toDate,
                        dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching Parts Dispatch Report");

                return StatusCode(500,
                    new
                    {
                        success = false,
                        message = ex.Message
                    });
            }
        }

        [HttpGet("dealer-list")]
        [ProducesResponseType(typeof(List<PartsDispatchReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetDealerList()
        {
            var result =
                await _reportService
                .GetDealerListAsync();

            return Ok(result);
        }

        [HttpGet("model-list/{dealerCode}")]
        [ProducesResponseType(typeof(List<PartsDispatchReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetModelListByDealer(string dealerCode)
        {
            string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized("User not authorized");
            bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            if (!isAdmin)
            {
                string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                if (!string.IsNullOrEmpty(tokenDealerCode))
                    dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
            }
            // ─────────────────────────────────────────────────────────────────

            var result =
                await _reportService
                .GetModelListByDealerAsync(
                    dealerCode);

            return Ok(result);
        }

        [HttpGet("part-dispatch-kit")]
        [ProducesResponseType(typeof(List<PartsDispatchReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartDispatchKitReport([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate, [FromQuery] string? dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: non-admins always see only their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result =
                    await _reportService
                    .GetPartDispatchKitReportAsync(
                        fromDate,
                        toDate,
                        dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching Part Dispatch Kit Report");

                return StatusCode(500,
                    new
                    {
                        success = false,
                        message = ex.Message
                    });
            }
        }

        [HttpGet("part-dispatch-kit-po-types")]
        [ProducesResponseType(typeof(List<PartsDispatchReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartDispatchKitPOTypeDropdown()
        {
            var result =
                await _reportService
                    .GetPartDispatchKitPOTypeDropdownAsync();

            return Ok(result);
        }

        /// <summary>
        /// Get Form 22 report for Vehicle Sale Bill
        /// </summary>
        [HttpGet("Form22")]
        public async Task<Form22SlipViewModel> GenerateForm22Report(string chassisNo)
        {
            try
            {
                return await _reportService.GenerateForm22Report(chassisNo);
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // VEHICLE SALE BILL REPORT
        // ─────────────────────────────────────────────────────────────────────

        [HttpPost("sale-bill")]
        [ProducesResponseType(typeof(VehicleSaleBillReportPagedResponse), StatusCodes.Status200OK)]
        /// <summary>Get Vehicle Sale Bill Report (paged, with totals)</summary>
        [HttpPost("vehicle-sale-bill")]
        [ProducesResponseType(typeof(VehicleSaleBillReportResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetVehicleSaleBillReport([FromBody] VehicleSaleBillReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                // ── Dealer restriction: admins/superadmins see all dealers ────
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                // Dealer restriction: non-admins are forced to their own dealer
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }
                // ─────────────────────────────────────────────────────────────

                _logger.LogInformation("Vehicle Sale Bill Report API called");

                var result = await _reportService.GetVehicleSaleBillReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle sale bill report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }


        [HttpGet("sale-bill/export")]
        [ProducesResponseType(typeof(List<VehicleSaleBillReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportVehicleSaleBillReport([FromQuery] string? dealerCode,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: admins/superadmins see all dealers ────
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────

                var result = await _reportService.GetVehicleSaleBillReportForExportAsync(
                    dealerCode, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting vehicle sale bill report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Sale Type dropdown for the Sale Bill Report filter</summary>
        [HttpGet("sale-bill/dropdown/sale-type")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetSaleTypeDropdown()
        {
            try
            {
                var result = await _reportService.GetSaleTypeDropdownAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching sale type dropdown");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Status dropdown for the Sale Bill Report filter</summary>
        [HttpGet("sale-bill/dropdown/status")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetSaleBillStatusDropdown()
        {
            try
            {
                var result = await _reportService.GetSaleBillStatusDropdownAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching sale bill status dropdown");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpGet("print/{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetCounterBillPrint(int id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _reportService.GetCounterBillPrintById(id);

                if (result == null)
                    return NotFound("Counter Bill not found.");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode) &&
                        !string.Equals(result.DealerCode, tokenDealerCode, StringComparison.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                }
                // ─────────────────────────────────────────────────────────────────

                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // VEHICLE INWARD REPORT
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Get Vehicle Inward Report (paged, with totals)</summary>
        [HttpPost("vehicle-inward")]
        [ProducesResponseType(typeof(VehicleInwardReportResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetVehicleInwardReport([FromBody] VehicleInwardReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                // ── Dealer restriction: non-admins are forced to their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.LocationCode = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("Vehicle Inward Report API called");

                var result = await _reportService.GetVehicleInwardReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle inward report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Get Model-wise Variant Stock Report (Count-wise) — pivoted Model x Colour Variant</summary>
        [HttpGet("model-wise-variant-stock-count")]
        [ProducesResponseType(typeof(ModelWiseVariantStockPivotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetModelWiseVariantStockCountReport(
        [FromQuery] string? dealerCode, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: non-admins always see only their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }

                var result = await _reportService.GetModelWiseVariantStockCountReportAsync(dealerCode, fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model-wise variant stock count report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpPost("d2d-report")]
        [ProducesResponseType(typeof(D2DReportResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetD2DReport([FromBody] D2DReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                // ── Dealer restriction: non-admins are forced to their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);


                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.LocationCode = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("D2D Report API called");

                var result = await _reportService.GetD2DReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching D2D report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Export D2D Report (unpaged, full dataset matching current filters)</summary>
        [HttpPost("d2d-report/export")]
        [ProducesResponseType(typeof(List<D2DReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportD2DReport([FromBody] D2DReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // ── Dealer restriction: non-admins are forced to their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    // ── Location restriction: logins pinned to one location can't
                    // widen the report to the rest of the dealer's locations by
                    // passing a different LocationCode. Resolved live from
                    // Employee Master so a location reassignment takes effect
                    // immediately, not just on the employee's next login. ──
                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.LocationCode = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("D2D Report Export API called");

                var result = await _reportService.GetD2DReportForExportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting D2D report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // MATERIAL TRANSFER REPORT
        // ─────────────────────────────────────────────────────────────────────

        [HttpPost("material-transfer")]
        [ProducesResponseType(typeof(MaterialTransferReportPagedResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetMaterialTransferReport([FromBody] MaterialTransferReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                // ── Dealer restriction: non-admins are forced to their own dealer ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("Material Transfer Report API called");

                var result = await _reportService.GetMaterialTransferReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching material transfer report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Export Material Transfer Report (unpaged, full dataset matching current filters)</summary>
        [HttpPost("material-transfer/export")]
        [ProducesResponseType(typeof(List<MaterialTransferReportRowViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportMaterialTransferReport([FromBody] MaterialTransferReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                _logger.LogInformation("Material Transfer Report Export API called");

                var result = await _reportService.GetMaterialTransferReportForExportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting material transfer report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // REPAIR BILL REPORT
        // ─────────────────────────────────────────────────────────────────────

        [HttpPost("repair-bill")]
        [ProducesResponseType(typeof(RepairBillReportPagedResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetRepairBillReport([FromBody] RepairBillReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                _logger.LogInformation("Repair Bill Report API called");

                var result = await _reportService.GetRepairBillReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching repair bill report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Export Repair Bill Report (unpaged, full dataset matching current filters)</summary>
        [HttpPost("repair-bill/export")]
        [ProducesResponseType(typeof(List<RepairBillReportRowViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportRepairBillReport([FromBody] RepairBillReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                _logger.LogInformation("Repair Bill Report Export API called");

                var result = await _reportService.GetRepairBillReportForExportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting repair bill report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // COMPARISON REPORT
        // ─────────────────────────────────────────────────────────────────────

        [HttpPost("comparison-report")]
        [ProducesResponseType(typeof(ComparisonReportPagedResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetComparisonReport([FromBody] ComparisonReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                _logger.LogInformation("Comparison Report API called");

                var result = await _reportService.GetComparisonReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching comparison report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpPost("comparison-report/export")]
        [ProducesResponseType(typeof(List<ComparisonReportRowViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportComparisonReport([FromBody] ComparisonReportFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
                }

                _logger.LogInformation("Comparison Report Export API called");

                var result = await _reportService.GetComparisonReportForExportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting comparison report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [Authorize]
        [HttpGet("GetPartBalanceStockForAdjustment")]
        [ProducesResponseType(typeof(List<PartBalanceStockViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartBalanceStockForAdjustment(
        [FromQuery] string? dealerCode = null,
        [FromQuery] string? locationCode = null)
        {
            try
            {
                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                    if (string.IsNullOrWhiteSpace(dealerCode))
                        return Unauthorized("Dealer code not found");
                }

                if (string.IsNullOrWhiteSpace(dealerCode))
                    return BadRequest("Dealer code is required.");

                var result = await _reportService.GetPartBalanceStockForAdjustmentAsync(dealerCode,locationCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching part balance stock for dealer {DealerCode}", dealerCode);
                return StatusCode(StatusCodes.Status500InternalServerError, "Unable to fetch stock details.");
            }
        }

        [Authorize]
        [HttpPost("SaveStockAdjustment")]
        [ProducesResponseType(typeof(StockAdjustmentSaveResponseViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SaveStockAdjustment(
            [FromBody] StockAdjustmentCreateViewModel request)
        {
            var createdBy = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrWhiteSpace(createdBy))
                return Unauthorized("User not authorized");

            bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            if (!isAdmin)
            {
                var tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                if (string.IsNullOrWhiteSpace(tokenDealerCode))
                    return Unauthorized("Dealer code not found");

                request.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, request.DealerCode);
            }

            try
            {
                var result = await _reportService.SaveStockAdjustmentAsync(request, createdBy);
                return Ok(result);
            }
            catch (StockAdjustmentValidationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (StockAdjustmentConflictException ex)
            {
                return Conflict(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving stock adjustment draft");
                return StatusCode(StatusCodes.Status500InternalServerError, "Unable to save stock adjustment.");
            }
        }

        [HttpPost("ImportStockAdjustmentExcel")]
        public async Task<IActionResult> ImportStockAdjustmentExcel(IFormFile file)
        {
            try
            {
                var result =
                    await _reportService
                        .ImportStockAdjustmentExcelAsync(file);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error importing stock adjustment excel");

                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "Unable to import excel.");
            }

        }

        [HttpGet("ExportStockAdjustmentExcel")]
        public async Task<IActionResult> ExportStockAdjustmentExcel(DateTime fromDate, DateTime toDate, string? locationCode)
        {
            var fileBytes =
                await _reportService.ExportStockAdjustmentExcelAsync(
                    fromDate,
                    toDate,
                    locationCode);

            return File(
                fileBytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"StockAdjustment_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
        }



        [Authorize]
        [HttpGet("GetStockAdjustmentList")]
        public async Task<IActionResult> GetStockAdjustmentList(DateTime fromDate, DateTime toDate, string? locationCode)
        {
            try
            {
                var result = await _reportService.GetStockAdjustmentListAsync(
                    fromDate,
                    toDate,
                    locationCode);



                foreach (var item in result)
                {
                    var json = System.Text.Json.JsonSerializer.Serialize(item);
                }

                return Ok(result);


            }


            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching stock adjustment list");

                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        Message = ex.Message,
                        InnerException = ex.InnerException?.Message
                    });
            }
        }

        [HttpGet("GetStockAdjustmentById/{id}")]
        public async Task<IActionResult> GetStockAdjustmentById(int id)
        {
            var result = await _reportService.GetStockAdjustmentByIdAsync(id);

            if (result == null)
                return NotFound();

            return Ok(result);
        }

        [HttpDelete("DeleteStockAdjustment/{id}")]
        public async Task<IActionResult> DeleteStockAdjustment(int id)
        {
            await _reportService.DeleteStockAdjustmentAsync(id);

            return Ok(new
            {
                Success = true,
                Message = "Deleted Successfully"
            });
        }

        [HttpGet("GetPartsStockDetailsByDealer")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartsStockDetailsByDealer(
            [FromQuery] int groupId,
            [FromQuery] DateTime fromDate,
            [FromQuery] DateTime toDate,
            [FromQuery] string? dealerCode = null,
            [FromQuery] string? locationCode = null,
            [FromQuery] string? locationDealerCode = null
            )
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");


                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
                }
                // ─────────────────────────────────────────────────────────────────

                var result = await _reportService.GetPartsStockDetailsByDealer(groupId, fromDate, toDate, dealerCode, locationCode, locationDealerCode);

                return Ok(result);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPost("warranty-register")]
        [ProducesResponseType(typeof(WarrantyRegisterPagedResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetWarrantyRegisterReport([FromBody] WarrantyRegisterFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                // ── Dealer + location restriction: same lockdown every other
                // report on this controller applies — non-admins can never
                // widen the report beyond their own dealer/location via the
                // request body. ──
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.LocationCode = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("Warranty Register Report API called");

                var result = await _reportService.GetWarrantyRegisterReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching warranty register report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>Export Warranty Register Report (unpaged, full dataset matching current filters)</summary>
        [HttpPost("warranty-register/export")]
        [ProducesResponseType(typeof(List<WarrantyRegisterViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ExportWarrantyRegisterReport([FromBody] WarrantyRegisterFilterModel filter)
        {
            try
            {
                if (filter == null)
                    return BadRequest(new { success = false, message = "Filter model is null" });

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                {
                    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                    if (!string.IsNullOrEmpty(tokenDealerCode))
                        filter.DealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);

                    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                    string liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                    if (!string.IsNullOrEmpty(liveLocationCode))
                        filter.LocationCode = liveLocationCode;
                }
                // ─────────────────────────────────────────────────────────────────

                _logger.LogInformation("Warranty Register Report Export API called");

                var result = await _reportService.GetWarrantyRegisterReportForExportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting warranty register report");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }





        [Authorize]
        [HttpGet("GetStockAdjustmentReport")]
        [ProducesResponseType(typeof(List<StockAdjustmentReportViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetStockAdjustmentReport(
          [FromQuery] DateTime fromDate,
          [FromQuery] DateTime toDate,
          [FromQuery] string? dealerCode = null,
          [FromQuery] string? locationCode = null,
          [FromQuery] string? locationDealerCode = null)
        {
            try
            {
                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);

                    if (string.IsNullOrWhiteSpace(dealerCode))
                        return Unauthorized("Dealer code not found");
                }

                var result = await _reportService
                    .GetStockAdjustmentReportAsync(
                        fromDate,
                        toDate,
                        dealerCode,
                        locationCode,
                        locationDealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching Stock Adjustment Report");

                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "Unable to fetch stock adjustment report.");
            }
        }

        [HttpPost("import-parts-stock-details")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ImportPartsStockDetails(
        IFormFile file,
        [FromQuery] string? dealerCode = null,
        [FromQuery] string? locationCode = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (file == null || file.Length == 0)
                    return BadRequest(new { success = false, message = "Please select a valid Excel file." });

                dealerCode = string.IsNullOrWhiteSpace(dealerCode) ? null : dealerCode.Trim();
                locationCode = string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim();

                //bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                //if (!isAdmin)
                //{
                //    string tokenDealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext);
                //    if (!string.IsNullOrEmpty(tokenDealerCode))
                //        dealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);

                //    string tokenLocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                //    string? liveLocationCode = await GetLiveLocationCodeAsync(tokenLocationCode);
                //    if (!string.IsNullOrEmpty(liveLocationCode))
                //        locationCode = liveLocationCode.Trim();
                //}
                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                if (!isAdmin)
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new { success = false, message = "Only admin can import opening stock." });

                if (string.IsNullOrWhiteSpace(dealerCode))
                    return BadRequest(new { success = false, message = "Dealer code is required." });

                if (string.IsNullOrWhiteSpace(locationCode))
                    return BadRequest(new { success = false, message = "Please select a Location before importing." });

                if (string.IsNullOrWhiteSpace(dealerCode))
                    return BadRequest(new { success = false, message = "Dealer code is required." });

                var result = await _reportService.ImportPartsStockDetailsExcelAsync(file, dealerCode, locationCode, userId);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error importing Parts Stock Details Excel");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
    }
}