using DMS_BAPL_Data.Repositories.UwLineItemRepo;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/UwLineItem")]
    [ApiController]
    public class UwLineItemController : ControllerBase
    {
        private readonly IUwLineItemRepo _uwLineItemRepo;
        private readonly ILogger<UwLineItemController> _logger;

        public UwLineItemController(IUwLineItemRepo uwLineItemRepo, ILogger<UwLineItemController> logger)
        {
            _uwLineItemRepo = uwLineItemRepo;
            _logger = logger;
        }

        private string CurrentUserId =>
            User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.Identity?.Name ?? "system";

        private bool IsSuperAdmin =>
            User?.FindAll(ClaimTypes.Role).Any(role =>
                string.Equals(role.Value, "SuperAdmin", StringComparison.OrdinalIgnoreCase)) == true;

        private (bool IsAllowed, string? DealerCodes, string? LocationCode) GetCallerScope()
        {
            if (GetUserInfoFromToken.GetUserGroup(HttpContext))
                return (true, null, null);

            var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
            if (allowedDealerCodes.Count == 0)
                return (false, null, null);

            return (
                true,
                string.Join(",", allowedDealerCodes),
                GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext));
        }

        [HttpPost("SearchUwLineItems")]
        [ProducesResponseType(typeof(UwLineItemSearchResultViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchUwLineItems([FromBody] UwLineItemSearchViewModel filter)
        {
            try
            {
                if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                {
                    var allowedDealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
                    if (allowedDealerCodes.Count == 0)
                        return Forbid();

                    filter.DealerCode = string.Join(",", allowedDealerCodes);
                    filter.LocationCode = GetUserInfoFromToken.GetLocationCodeFromToken(HttpContext);
                }

                var result = await _uwLineItemRepo.SearchUwLineItems(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchUwLineItems");
                return StatusCode(500, $"An error occurred while searching UW Line Items: {ex.Message}");
            }
        }

        [HttpPut("ApproveUwLineItem")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ApproveUwLineItem([FromBody] UwLineItemActionViewModel model)
        {
            if (!IsSuperAdmin)
                return Forbid();

            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            try
            {
                var scope = GetCallerScope();
                if (!scope.IsAllowed)
                    return Forbid();

                var (success, errorMessage) = await _uwLineItemRepo.ApproveUwLineItem(
                    model, CurrentUserId, scope.DealerCodes, scope.LocationCode);
                if (!success)
                    return NotFound(errorMessage);

                return Ok(new { message = "Claim approved successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in ApproveUwLineItem");
                return StatusCode(500, $"An error occurred while approving the claim: {ex.Message}");
            }
        }

        [HttpPut("RejectUwLineItem")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> RejectUwLineItem([FromBody] UwLineItemActionViewModel model)
        {
            if (!IsSuperAdmin)
                return Forbid();

            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            try
            {
                var scope = GetCallerScope();
                if (!scope.IsAllowed)
                    return Forbid();

                var (success, errorMessage) = await _uwLineItemRepo.RejectUwLineItem(
                    model, CurrentUserId, scope.DealerCodes, scope.LocationCode);
                if (!success)
                    return NotFound(errorMessage);

                return Ok(new { message = "Claim rejected successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in RejectUwLineItem");
                return StatusCode(500, $"An error occurred while rejecting the claim: {ex.Message}");
            }
        }

        [HttpDelete("DeleteUwLineItem/{id}")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> DeleteUwLineItem(int id)
        {
            if (id <= 0)
                return BadRequest("Invalid line item Id.");

            if (!GetUserInfoFromToken.GetUserGroup(HttpContext))
                return Forbid();

            try
            {
                var (success, errorMessage) = await _uwLineItemRepo.DeleteUwLineItem(id);
                if (!success)
                    return NotFound(errorMessage);

                return Ok(new { message = "Line item deleted successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in DeleteUwLineItem");
                return StatusCode(500, $"An error occurred while deleting the line item: {ex.Message}");
            }
        }

    }
}