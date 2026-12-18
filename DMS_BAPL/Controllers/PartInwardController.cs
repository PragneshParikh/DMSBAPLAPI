using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.PartsInwardService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/parts-inward")]
    [ApiController]
    public class PartInwardController : ControllerBase
    {
        private readonly IPartInwardService _partInwardService;
        private readonly ILogger<PartInwardController> _logger;

        public PartInwardController(IPartInwardService partInwardService, ILogger<PartInwardController> logger)
        {
            _partInwardService = partInwardService;
            _logger = logger;
        }

        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<PartsInward>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Get()
        {
            try
            {
                string dealerCode = GetUserInfoFromToken.GetDealerCode(HttpContext);

                if (string.IsNullOrEmpty(dealerCode))
                    return Unauthorized("Dealer Code is missing or invalid.");

                var partInwards = await _partInwardService.Get();

                return Ok(partInwards);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching part inward records.");
                throw;
            }
        }

        [HttpGet("NotificationsByDealerEbw/{dealerCode}")]
        [ProducesResponseType(typeof(IEnumerable<PartsInward>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetEbwByDealer(string dealerCode)
        {
            try
            {
                if (string.IsNullOrEmpty(dealerCode))
                    return BadRequest("Dealer Code is missing or invalid.");

                var partInwards = await _partInwardService.GetEbwPartInwardByDealerAsync(dealerCode);

                return Ok(partInwards);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching EBW part inward records for dealer {DealerCode}.", dealerCode);
                throw;
            }
        }

        //[HttpGet("NotificationsByDealer/{dealerCode}")]
        //[ProducesResponseType(typeof(IEnumerable<PartsInward>), StatusCodes.Status200OK)]
        //[ProducesResponseType(StatusCodes.Status401Unauthorized)]
        //[ProducesResponseType(StatusCodes.Status500InternalServerError)]
        //public async Task<IActionResult> GetByDealer(string dealerCode)
        //{
        //    try
        //    {
        //        if (string.IsNullOrWhiteSpace(dealerCode) || dealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        //            dealerCode = "";

        //        var partInwards = await _partInwardService.GetPartInwardByDealerAsync(dealerCode);

        //        return Ok(partInwards);
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "An error occurred while fetching part inward records for dealer {DealerCode}.", dealerCode);
        //        throw;
        //    }
        //}

        [HttpGet("NotificationsByDealer/{dealerCode}")]
        [ProducesResponseType(typeof(IEnumerable<PartsInward>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetByDealer(string dealerCode)
        {
            try
            {
                if (IsAdminOrSuperAdmin() || string.IsNullOrWhiteSpace(dealerCode) || dealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                    dealerCode = "";

                var partInwards = await _partInwardService.GetPartInwardByDealerAsync(dealerCode);

                return Ok(partInwards);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching part inward records for dealer {DealerCode}.", dealerCode);
                throw;
            }
        }

        [HttpGet("GetPendingPartInwardDetailByLocation")]
        [ProducesResponseType(typeof(IEnumerable<PartsInward>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPendingPartInwardDetailByLocation([FromQuery] string locationCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var parts = await _partInwardService.GetPendingPartInwardDetailByLocation(locationCode);

                return Ok(parts);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet("GetInwardPartDetailsByInvoiceNo/{invoiceNo}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetInwardPartDetailsByInvoiceNo([FromRoute] string invoiceNo)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var partsInward = await _partInwardService.GetInwardPartDetailsByInvoiceNo(invoiceNo);

                return Ok(partsInward);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPost]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> PartsInward([FromBody] PartsInwardViewModel partsInwardViewModel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var parts = await _partInwardService.PartsInward(partsInwardViewModel);

                return Ok(parts);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error while inserting part inward data : {ex.Message}");
                throw;
            }
        }

        [HttpPut("UpdateByInvoice")]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<bool>> UpdateByInvoice([FromBody] PartsInwardDetailsViewModel partsInwardDetailsViewModel)
        {
            try
            {
                string dealerCode = GetUserInfoFromToken.GetDealerCode(HttpContext);

                if (string.IsNullOrEmpty(dealerCode))
                    return Unauthorized("User not authorized");

                var result = await _partInwardService.UpdateByInvoice(partsInwardDetailsViewModel);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error while updating the parts status : ${ex.Message}");
                throw;
            }
        }

        [HttpGet("GetPartsInwardDetailsByDealer")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartsInwardDetailsByDealer(
            [FromQuery] int pageIndex,
            [FromQuery] int pageSize,
            [FromQuery] DateTime fromDate,
            [FromQuery] DateTime toDate,
            [FromQuery] string? dealerCode)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var result = await _partInwardService.GetPartsInwardDetailsByDealer(pageIndex, pageSize, fromDate, toDate, dealerCode);

                return Ok(result);
            }
            catch (Exception ex)
            {
                throw;
            }
        }


        [HttpGet("DownloadPartsInwardExcel")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> DownloadPartsInwardExcel(
            [FromQuery] DateTime fromDate,
            [FromQuery] DateTime toDate,
            [FromQuery] string? dealerCode
            )
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var fileBytes = await _partInwardService.DownloadPartsInwardExcel(fromDate, toDate, dealerCode);

                return File(
                    fileBytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "PartsInwardExcel.xlsx"
                );
            }
            catch (Exception)
            {

                throw;
            }
        }

        [HttpGet("latest-by-partno/{partNo}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetLatestByPartNo(string partNo)
        {
            try
            {
                var result = await _partInwardService.GetLatestByPartNoAsync(partNo);
                if (result == null)
                    return NotFound(new { success = false, message = "No PartsInward record found for this part." });

                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = ex.Message });
            }
        }


        //[HttpPost("DeleteInvoice")]
        //[ProducesResponseType(StatusCodes.Status200OK)]
        //[ProducesResponseType(StatusCodes.Status400BadRequest)]
        //[ProducesResponseType(StatusCodes.Status401Unauthorized)]
        //[ProducesResponseType(StatusCodes.Status403Forbidden)]
        //public async Task<IActionResult> DeleteInvoice([FromQuery] string invoiceNo)
        //{
        //    try
        //    {
        //        string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        //        if (string.IsNullOrEmpty(userId))
        //            return Unauthorized("User not authorized");

        //        if (!IsAdminOrSuperAdmin())
        //            return StatusCode(StatusCodes.Status403Forbidden, new
        //            {
        //                valid = false,
        //                description = "Only Admin or Super Admin can delete/revert part invoice."
        //            });

        //        if (string.IsNullOrWhiteSpace(invoiceNo))
        //            return BadRequest(new
        //            {
        //                valid = false,
        //                description = "Invoice number is required."
        //            });

        //        var result = await _partInwardService.DeleteInvoiceAsync(invoiceNo.Trim(), userId);
        //        return Ok(result);
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "An error occurred while deleting/reverting part invoice {InvoiceNo}.", invoiceNo);
        //        return StatusCode(StatusCodes.Status500InternalServerError, new
        //        {
        //            valid = false,
        //            description = "An error occurred while processing the request."
        //        });
        //    }
        //}

        //private bool IsAdminOrSuperAdmin()
        //{
        //    var roleClaims = User?.Claims
        //        .Where(c => c.Type.EndsWith("/role", StringComparison.OrdinalIgnoreCase)
        //                  || c.Type.Equals("role", StringComparison.OrdinalIgnoreCase))
        //        .Select(c => c.Value?.Trim().ToLowerInvariant())
        //        .Where(v => !string.IsNullOrEmpty(v))
        //        .ToList() ?? new List<string>();

        //    string empCode = User?.FindFirst("EmployeeCode")?.Value
        //                  ?? User?.FindFirst("employeeCode")?.Value
        //                  ?? string.Empty;

        //    return roleClaims.Any(r => r is "superadmin" or "admin" or "administrator")
        //           || !string.IsNullOrWhiteSpace(empCode);
        //}

        [HttpPost("DeleteSelectedInvoices")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> DeleteSelectedInvoices([FromBody] List<string> invoiceNos, [FromQuery] bool fromNotification = false)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!IsAdminOrSuperAdmin())
                    return StatusCode(StatusCodes.Status403Forbidden, new
                    {
                        valid = false,
                        description = "Only Admin or Super Admin can delete part invoices."
                    });

                var result = await _partInwardService.DeleteSelectedInvoicesAsync(invoiceNos, userId, fromNotification);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while deleting selected part invoices.");
                throw;
            }
        }
        private bool IsAdminOrSuperAdmin()
        {
            var roleClaims = User?.Claims
                .Where(c => c.Type.EndsWith("/role", StringComparison.OrdinalIgnoreCase)
                          || c.Type.Equals("role", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Value?.Trim().ToLowerInvariant())
                .Where(v => !string.IsNullOrEmpty(v))
                .ToList() ?? new List<string>();

            string empCode = User?.FindFirst("EmployeeCode")?.Value
                          ?? User?.FindFirst("employeeCode")?.Value
                          ?? string.Empty;

            return roleClaims.Any(r => r is "superadmin" or "admin" or "administrator")
                   || !string.IsNullOrWhiteSpace(empCode);
        }

    }
}