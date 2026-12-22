using DMS_BAPL_Data.Services.PartsAgingService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/Reports")]
    [ApiController]
    public class PartsAgingReportController : ControllerBase
    {
        private readonly IPartsAgingService _partsAgingService;
        private readonly ILogger<PartsAgingReportController> _logger;

        public PartsAgingReportController(
            IPartsAgingService partsAgingService,
            ILogger<PartsAgingReportController> logger)
        {
            _partsAgingService = partsAgingService;
            _logger = logger;
        }

        [HttpGet("PartsAgingMovement")]
        [ProducesResponseType(typeof(IEnumerable<StockAgingMovementItemViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartsAgingMovement([FromQuery] PartsAgingFilterViewModel filter)
        {
            try
            {
                var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var data = await _partsAgingService.GetStockAgingMovementAsync(filter);
                return Ok(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching Stock Aging & Movement report.");
                throw;
            }
        }

        [HttpGet("FastSlowMovingParts")]
        [ProducesResponseType(typeof(IEnumerable<FastSlowMovingPartItemViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetFastSlowMovingParts([FromQuery] PartsAgingFilterViewModel filter)
        {
            try
            {
                var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var data = await _partsAgingService.GetFastSlowMovingPartsAsync(filter);
                return Ok(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching Fast / Slow Moving Parts report.");
                throw;
            }
        }
    }
}