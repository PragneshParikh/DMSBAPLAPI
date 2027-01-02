using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.JobCardRepo;
using DMS_BAPL_Data.Services.PrefixService;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Office2010.Excel;
using DocumentFormat.OpenXml.Office2021.DocumentTasks;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MimeKit;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class JobCardController : ControllerBase
    {
        private readonly IJobCardRepo _jobCardRepo;
        private readonly ILogger<JobCardController> _logger;
        private readonly IPrefixService _prefixService;
        public JobCardController(IJobCardRepo jobCardRepo, ILogger<JobCardController> logger, IPrefixService prefixService)
        {
            _jobCardRepo = jobCardRepo;
            _logger = logger;
            _prefixService = prefixService;
        }

        [HttpGet("GetJobType")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobType()
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var jobTypes = await _jobCardRepo.GetJobtype();

                // 28.12.2026 B2C job card: no B2B Job Types (Job Category)
                return Ok(await DMS_BAPL_Api.Security.JobCategoryFilter.ExceptB2BAsync(HttpContext, "JobType", jobTypes, "jobTypeId", "id"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetJobType");
                return StatusCode(500, "An error occurred while fetching job types.");
            }

        }

        [HttpGet("GetServiceDataByJobType")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetServiceDataByJobType(string jobTypeName)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var serviceData = await _jobCardRepo.GetServiceDataByJobType(jobTypeName);
                return Ok(serviceData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetServiceDataByJobType");
                return StatusCode(500, "An error occurred while fetching service data.");
            }
        }
        [HttpGet("GetServiceHead")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetServiceHead(int jobTypeId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var serviceHeads = await _jobCardRepo.GetServiceHead(jobTypeId);
                return Ok(await DMS_BAPL_Api.Security.JobCategoryFilter.ExceptB2BAsync(HttpContext, "ServiceHead", serviceHeads, "serviceHeadId", "id"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetServiceHead");
                return StatusCode(500, "An error occurred while fetching service heads.");
            }
        }

        [HttpGet("GetServiceType")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetServiceType(int serviceHeadId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var serviceTypes = await _jobCardRepo.GetServiceType(serviceHeadId);
                return Ok(await DMS_BAPL_Api.Security.JobCategoryFilter.ExceptB2BAsync(HttpContext, "ServiceType", serviceTypes, "serviceTypeId", "id"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetServiceType");
                return StatusCode(500, "An error occurred while fetching service types.");
            }
        }
        [HttpGet("GetAllInspectedChassis/{dealerCode}/{jobTypeId}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetAllInspectedChassis(string dealerCode, int jobTypeId, [FromQuery] bool useServiceHistoryVehicle = false, [FromQuery] string? term = null, [FromQuery] string? locationCode = null, [FromQuery] string? searchBy = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    if (allowedDealerCodes.Count == 0 ||
                        !allowedDealerCodes.Contains(dealerCode.Trim(), StringComparer.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                }

                // 24.12.2026 term = typed text (3+ characters): only matching chassis / reg nos, answered quickly
                DMS_BAPL_Data.Helpers.ChassisSearchTiming.Start();
                var data = await _jobCardRepo.GetAllInspectedLotChassisAsync(dealerCode, jobTypeId, useServiceHistoryVehicle,
                    string.IsNullOrWhiteSpace(term) ? null : term,   // 31.12.2026 from 1 character (was 2)
                    string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim(),    // 30.12.2026 PDI: employee's location
                    string.IsNullOrWhiteSpace(searchBy) ? null : searchBy.Trim());           // 31.12.2026 Search Criteria: chassis | reg
                // 28.12.2026 step timings (F12 > Network > this request > Timing): shows which step is slow
                var timing = DMS_BAPL_Data.Helpers.ChassisSearchTiming.Header();
                var searchError = DMS_BAPL_Data.Helpers.ChassisSearchTiming.ErrorHeader();   // 02.01.2027
                if (searchError != null)
                {
                    Response.Headers["X-Search-Error"] = searchError;
                    _logger.LogError("Chassis search {JobType} term={Term} FAILED: {Error}", jobTypeId, term, searchError);
                }
                if (timing != null)
                {
                    Response.Headers["Server-Timing"] = timing;
                    Response.Headers["Access-Control-Expose-Headers"] = "Server-Timing, X-Search-Error";
                    _logger.LogInformation("Chassis search {JobType} term={Term} rows={Rows}: {Timing}", jobTypeId, term, data?.Count, timing);
                }

                //if (data == null || !data.Any())
                //{
                //    return NotFound("No inspected records found.");
                //}

                return Ok(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetAllInspectedChassis");
                return StatusCode(500, "An error occurred while fetching inspected chassis.");
            }
        }

        [HttpGet("SearchVehicleSalesChassis")]
        [ProducesResponseType(typeof(VehicleSalesChassisSearchVM), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchVehicleSalesChassis(
            [FromQuery] string searchText,
            [FromQuery] int pageIndex = 0,
            [FromQuery] string searchCriteria = "chassis")
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (string.IsNullOrWhiteSpace(searchText) || searchText.Trim().Length < 2)
                    return BadRequest("Enter at least two characters to search.");
                if (!string.Equals(searchCriteria, "chassis", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(searchCriteria, "regNo", StringComparison.OrdinalIgnoreCase))
                    return BadRequest("Search criteria must be chassis or regNo.");

                var dealerCodes = GetUserInfoFromToken.GetUserGroup(HttpContext)
                    ? null
                    : GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                if (dealerCodes is { Count: 0 })
                    return Forbid();

                var result = await _jobCardRepo.SearchVehicleSalesChassis(
                    searchText.Trim(),
                    Math.Max(pageIndex, 0),
                    dealerCodes,
                    string.Equals(searchCriteria, "regNo", StringComparison.OrdinalIgnoreCase));

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchVehicleSalesChassis");
                return StatusCode(500, "An error occurred while searching vehicle-sale chassis numbers.");
            }
        }

        [HttpGet("GetJobSource")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobSource()
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var jobSources = await _jobCardRepo.GetJobSource();
                return Ok(await DMS_BAPL_Api.Security.JobCategoryFilter.ExceptB2BAsync(HttpContext, "JobSource", jobSources, "jobSourceId", "id"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetJobSource");
                return StatusCode(500, "An error occurred while fetching job sources.");
            }
        }
        [HttpGet("GetPdiChecklist")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPdiChecklist(int oemModelId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var checklist = await _jobCardRepo.GetPdichecklist(oemModelId);
                return Ok(checklist);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetPdiChecklist");
                return StatusCode(500, "An error occurred while fetching PDI checklist.");
            }
        }
        [HttpGet("GetJobCardList")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobCardList([FromQuery] JobCardSearchVM search)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    if (allowedDealerCodes.Count == 0)
                        return Forbid();

                    var requestedDealerCodes = GetUserInfoFromToken.SplitCodes(search.DealerCode);
                    if (requestedDealerCodes.Any(code =>
                            !allowedDealerCodes.Contains(code, StringComparer.OrdinalIgnoreCase)))
                        return Forbid();

                    search.DealerCode = requestedDealerCodes.Count == 0
                        ? string.Join(",", allowedDealerCodes)
                        : string.Join(",", requestedDealerCodes);
                }

                var jobCardList = await _jobCardRepo.GetJobCardListViewAsync(search);
                //if (jobCardList == null || !jobCardList.Any())
                //{
                //    return NotFound(StringConstants.JobCardNotFound);
                //}
                return Ok(jobCardList);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetJobCardList");
                return StatusCode(500, "An error occurred while fetching job card list.");
            }
        }

        [HttpPost("SaveJobCardDetails")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SaveJobCardDetails(JobCardDetailsViewModel jobCardDetailsView)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                jobCardDetailsView.JobCardHeader.CreationSource =
                    string.Equals(Request.Headers["X-Client-Source"].ToString(), "App", StringComparison.OrdinalIgnoreCase)
                        ? "App"
                        : "Portal";
                var result = await _jobCardRepo.InsertJobCardinfoDetails(jobCardDetailsView, userId);
                if (result > 0)
                {
                    await _prefixService.UpdateNextNumberByDealerByModule(jobCardDetailsView.JobCardHeader.DealerCode, "job_card");
                    return Ok(new
                    {
                        message = StringConstants.JobCardDetailsSaved,
                        id = result   // 25.11.2026: new JobCardHeader.Id - the form links the uploaded photos to it
                    });
                }
                else
                {
                    _logger.LogError("Failed to insert JobCard.");
                    return StatusCode(500, "An error occurred while saving job card details.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SaveJobCardDetails");
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("UpdateJobCardDetails")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> UpdateJobCardDetails([FromBody] UpdateJobCardVM updateJobCardDetails)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (updateJobCardDetails == null)
                    return BadRequest("Invalid data");

                var result = await _jobCardRepo.UpdateJobCardinfoDetails(updateJobCardDetails);

                if (result > 0)
                    return Ok(new { message = "Job card updated successfully" });

                return NotFound(new { message = "Job card not found" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in UpdateJobCardDetails");
                return StatusCode(500, "An error occurred while updating job card details.");
            }
        }

        [HttpGet("{Id}")]
        [ProducesResponseType(typeof(JobCardHeader), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<JobCardHeader>> GetJobCardDetailsById(int Id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var jobCard = await _jobCardRepo.GetJobCardById(Id);

                return Ok(jobCard.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error while getting job card by Id : ${ex.Message}");
                throw;
            }
        }

        [HttpGet("GetJobCardStatusById/{Id}")]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> GetJobCardStatusById(int Id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var jobCardStatus = await _jobCardRepo.GetJobCardStatusById(Id);

                return Ok(jobCardStatus);
            }
            catch (Exception)
            {
                throw;
            }
        }
        [HttpGet("GetFilteredJobCard")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<PagedResponse<object>>> GetFilterJobCardDetails(
            [FromQuery] int pageSize,
            [FromQuery] int pageIndex,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] int? jobNo,
            [FromQuery] int? manualJobNo,
            [FromQuery] string? dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isSuperAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                string? effectiveDealerCode = isSuperAdmin
                    ? dealerCode
                    : GetUserInfoFromToken.GetDealerCode(HttpContext);

                var jobCards = await _jobCardRepo.GetFilterdJobCardDetails(fromDate, toDate, jobNo, manualJobNo, pageIndex, pageSize, effectiveDealerCode);

                return Ok(jobCards);
            }
            catch (Exception ex)
            {
                throw;
            }
        }
        [HttpDelete("DeleteJobCard/{id}/{role}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> DeleteJobCard(int id, string role)
        {
            try
            {
                if (role != "SuperAdmin")
                    return Unauthorized("Only Super Admin can delete");

                var result = await _jobCardRepo.DeleteJobCard(id, role);

                if (result > 0)
                    return Ok(new { message = "Deleted Successfully" });

                return NotFound("Job Card not found");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in DeleteJobCard");
                return StatusCode(500, "An error occurred while deleting the job card.");
            }

        }

        [HttpPost("SearchJobCard")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchJobCard([FromBody] JobCardSearchModel model)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                var result = await _jobCardRepo.SearchJobCards(model);
                return Ok(result);

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchJobCard");
                return StatusCode(500, "An error occurred while searching job cards.");
            }
        }
        [HttpGet("GetServiceHistory/{chassisNo}/{jobCardId}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetServiceHistory(string chassisNo, int? jobCardId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                var result = await _jobCardRepo.GetServiceHistoryViewModellist(chassisNo, jobCardId);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetServiceHistory");
                return StatusCode(500, "An error occurred while fetching service history.");
            }

        }

        [HttpGet("GetCIRJobCardDetails/{id}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetCIRJobCardDetails(int id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");
                var result = await _jobCardRepo.GetCIRJobCardDetails(id);
                if (result == null)
                    return NotFound("Job card not found.");
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetCIRJobCardDetails");
                return StatusCode(500, "An error occurred while fetching CIR job card details.");
            }
        }

        [HttpGet("GetNextJobNo/{dealerCode}")]
        [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<int>> GetNextJobNumber(string dealerCode, [FromQuery] string? jobPrefix = null)
        {
            try
            {

                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                // 02.01.2027 per Job Prefix: a new dealer / new prefix starts at 1
                var jobNo = await _jobCardRepo.GetNextJobNumber(dealerCode, jobPrefix);

                return Ok(jobNo);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error while featching next job no : {ex.Message}");
                throw;
            }
        }

        [HttpGet("GetMaterialedJobCardList/{jobId}/{dealerCode}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetMaterialedJobCardList(int jobId, string dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _jobCardRepo.GetMaterialedJobCardList(jobId, dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetMaterialedJobCardList");
                return StatusCode(500, "An error occurred while fetching materialed job card list.");
            }
        }

        [HttpGet("GetInspectedChassisListDropDown/{dealerCode}")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetInspectedChassisListDropDown(string dealerCode)
        {
            try
            {

                var result = await _jobCardRepo.GetInspectedChassisListDropdown(dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetMaterialedJobCardList");
                return StatusCode(500, "An error occurred while fetching materialed job card list.");
            }
        }

        [HttpGet("GetJobCardListRepairBill")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetJobCardListRepairBill([FromQuery] JobCardSearchVM search)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    if (allowedDealerCodes.Count == 0)
                        return Forbid();

                    var requestedDealerCodes = GetUserInfoFromToken.SplitCodes(search.DealerCode);
                    if (requestedDealerCodes.Any(code =>
                            !allowedDealerCodes.Contains(code, StringComparer.OrdinalIgnoreCase)))
                        return Forbid();

                    search.DealerCode = requestedDealerCodes.Count == 0
                        ? string.Join(",", allowedDealerCodes)
                        : string.Join(",", requestedDealerCodes);
                }

                var jobCardList = await _jobCardRepo.GetJobCardListRepairBill(search);

                return Ok(jobCardList);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetJobCardList");
                return StatusCode(500, "An error occurred while fetching job card list.");
            }
        }

        [HttpGet("GetJobCardByStatus")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> GetJobCardByStatus(
            [FromQuery] int pageSize,
            [FromQuery] int pageIndex,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] int? jobNo,
            [FromQuery] int? manualJobNo,
            [FromQuery] bool isClosed,
            [FromQuery] string? dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                bool isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
                string? effectiveDealerCode = isAdmin
                    ? dealerCode
                    : GetUserInfoFromToken.GetDealerCode(HttpContext);

                if (!isAdmin && string.IsNullOrWhiteSpace(effectiveDealerCode))
                    return Forbid();

                var jobCards = await _jobCardRepo.GetJobCardByStatus(fromDate, toDate, jobNo, manualJobNo, isClosed, pageIndex, pageSize, effectiveDealerCode);

                return Ok(jobCards);
            }
            catch (Exception)
            {
                throw;
            }
        }
        [HttpGet("GetIssueTypebasedJobDetails")]
        [ProducesResponseType(typeof(PagedResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetIssueTypebasedJobDetails(
            [FromQuery] string? dealerCode,
            [FromQuery] int? jobNo,
            [FromQuery] string? serviceloc,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? b2bJobNo)
        {
            try
            {
                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    if (allowedDealerCodes.Count == 0)
                        return Forbid();

                    var requestedDealerCodes = GetUserInfoFromToken.SplitCodes(dealerCode);
                    if (requestedDealerCodes.Count > 0
                        && requestedDealerCodes.Any(code => !allowedDealerCodes.Contains(code, StringComparer.OrdinalIgnoreCase)))
                        return Forbid();

                    dealerCode = requestedDealerCodes.Count == 0
                        ? string.Join(",", allowedDealerCodes)
                        : string.Join(",", requestedDealerCodes);
                }

                var jobCardList = await _jobCardRepo.GetIssueTypebasedJobDetail(
                    dealerCode, jobNo, serviceloc, fromDate, toDate, b2bJobNo);

                return Ok(jobCardList);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetIssueTypebasedJobDetails");
                return StatusCode(500, "An error occurred while fetching job details.");
            }
        }
        [HttpGet("GetJobCardForPrint/{jobId}")]
        public async Task<IActionResult> GetJobCardForPrint(int jobId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _jobCardRepo.GetJobCardForPrint(jobId);
                if (result == null) return NotFound("Job card not found");
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetJobCardForPrint");
                return StatusCode(500, "An error occurred while fetching job card for print.");
            }
        }

        [HttpGet("GetLabourCodesByPart")]
        [ProducesResponseType(typeof(List<LabourCodeDetails>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetLabourCodesByPart([FromQuery] string partCode, [FromQuery] int jobId)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _jobCardRepo.GetLabourCodesByPartAndJob(partCode, jobId);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetLabourCodesByPart");
                return StatusCode(500, "An error occurred while fetching labour codes for the part.");
            }
        }

        [HttpGet("GetFreeServiceLabour")]
        public async Task<ActionResult> GetFreeServiceLabour([FromQuery] int jobId, [FromQuery] string? dealerCode)
        {
            string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized("User not authorized");

            var result = await _jobCardRepo.GetFreeServiceLabour(jobId, dealerCode);
            return Ok(result);
        }


    }
}