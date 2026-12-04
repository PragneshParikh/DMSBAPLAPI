using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.FreeServiceClaimService;
using DMS_BAPL_Data.Services.PrefixService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Office2021.DocumentTasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.ClientModel.Primitives;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/free-service-claim")]
    [ApiController]
    public class FreeServiceClaimController : ControllerBase
    {
        private readonly IFreeServiceClaimService _freeServiceClaimService;
        private readonly IPrefixService _prefixService;

        public FreeServiceClaimController(IFreeServiceClaimService freeServiceClaimService, IPrefixService prefixService)
        {
            _freeServiceClaimService = freeServiceClaimService;
            _prefixService = prefixService;
        }

        [HttpGet]
        [ProducesResponseType(typeof(FreeServiceClaimHeader), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> Get()
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var serviceClaim = await _freeServiceClaimService.Get();

                return Ok(serviceClaim);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet("GetPendingApprovalJobCard")]
        [ProducesResponseType(typeof(IEnumerable<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> GetPendingApprovalJobCard([FromQuery] string? dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var freeClaims = await _freeServiceClaimService.GetPendingApprovalJobCard(dealerCode);

                return Ok(freeClaims);
            }
            catch (Exception ex)
            {
                // throw;
                return StatusCode(500, new
                {
                    message = ex.Message,
                    inner = ex.InnerException?.Message
                });
            }
        }

        [HttpGet("GetWarrantyClaimByDealerCode")]
        [ProducesResponseType(typeof(FreeServiceClaimHeaderViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> GetWarrantyClaimByDealerCode(
            [FromQuery] string? dealerCode,
            [FromQuery] int pageSize = 10,
            [FromQuery] int pageIndex = 1,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var claims = await _freeServiceClaimService.GetWarrantyClaimByDealerCode(dealerCode, pageSize, pageIndex, fromDate, toDate);
                return Ok(claims);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet("GetPendingApprovalClaims")]
        public async Task<ActionResult> GetPendingApprovalClaims(
            [FromQuery] string? dealerCode,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] bool includeProcessed = false)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var claims = await _freeServiceClaimService.GetPendingApprovalClaims(dealerCode, fromDate, toDate, includeProcessed);

                return Ok(claims);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPut("ApproveRejectClaimDetails")]
        public async Task<ActionResult> ApproveRejectClaimDetails([FromBody] List<ApproveRejectDetailViewModel> items)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                items = items?.Where(x => x.IsApproved != null).ToList() ?? new List<ApproveRejectDetailViewModel>();

                if (items.Count == 0)
                    return BadRequest("No rows selected.");

                if (items.Any(x => x.IsApproved == false && string.IsNullOrWhiteSpace(x.RejectReason)))
                    return BadRequest("Reject reason cannot be left blank.");

                var result = await _freeServiceClaimService.ApproveRejectClaimDetails(items, userId);

                return Ok(result);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet("{Id}")]
        [ProducesResponseType(typeof(FreeServiceClaimViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> GetClaimById(int Id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var claims = await _freeServiceClaimService.GetClaimById(Id);

                return Ok(claims);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> Insert([FromBody] FreeServiceClaimViewModel freeServiceClaimViewModel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var freeClaim = await _freeServiceClaimService.Insert(freeServiceClaimViewModel);

                if (freeClaim)
                {
                    await _prefixService.UpdateNextNumberByDealerByModule(freeServiceClaimViewModel.DealerCode, "free_service_claim");
                }

                return Ok(freeClaim);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPut]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> Update([FromBody] FreeServiceClaimViewModel freeServiceClaimViewModel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var claims = await _freeServiceClaimService.Update(freeServiceClaimViewModel);

                return Ok(claims);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPut("GenerateInvoice/{id}")]
        public async Task<ActionResult> GenerateInvoice(int id)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                var invoiceNo = await _freeServiceClaimService.GenerateInvoice(id, userId);
                return Ok(new { invoiceNo });
            }
            catch (Exception ex) { return BadRequest(ex.Message); }
        }

        [HttpGet("GetSavedClaimReport")]
        public async Task<ActionResult> GetSavedClaimReport(
        [FromQuery] string? dealerCode,
        [FromQuery] string? locationCode,
        [FromQuery] string? claimNo,
        [FromQuery] string? chassisNo,
        [FromQuery] string? status,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 25)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _freeServiceClaimService.GetSavedClaimReport(dealerCode, locationCode, claimNo, chassisNo, status, fromDate, toDate, pageIndex, pageSize);

                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpGet("ExportSavedClaimReport")]
        public async Task<ActionResult> ExportSavedClaimReport(
    [FromQuery] string? dealerCode,
    [FromQuery] string? locationCode,
    [FromQuery] string? claimNo,
    [FromQuery] string? chassisNo,
    [FromQuery] string? status,
    [FromQuery] DateTime? fromDate,
    [FromQuery] DateTime? toDate)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var bytes = await _freeServiceClaimService.ExportSavedClaimReport(
                    dealerCode, locationCode, claimNo, chassisNo, status, fromDate, toDate);

                return File(
                    bytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"NewFreeServiceClaimReport_{DateTime.Now:yyyy-MM-dd}.xlsx"
                );
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message });
            }
        }
    }
}
