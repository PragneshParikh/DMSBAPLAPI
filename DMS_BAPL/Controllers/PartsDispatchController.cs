using DMS_BAPL_Data.Services.PartsDispatchService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/parts-dispatch-data")]
    [ApiController]
    public class PartsDispatchController : ControllerBase
    {
        private readonly IPartsDispatchService _service;
        private readonly ILogger<PartsDispatchController> _logger;

        public PartsDispatchController(IPartsDispatchService service, ILogger<PartsDispatchController> logger)
        {
            _service = service;
            _logger = logger;
        }

        private bool IsAdminOrSuperAdmin()
        {
            var roles = User?.Claims
                .Where(c => c.Type == ClaimTypes.Role || c.Type.EndsWith("/role", StringComparison.OrdinalIgnoreCase) || c.Type.Equals("role", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Value?.Trim().ToLowerInvariant())
                .Where(v => !string.IsNullOrEmpty(v))
                .ToList() ?? new List<string>();

            var empCode = User?.FindFirst("EmployeeCode")?.Value
                          ?? User?.FindFirst("employeeCode")?.Value
                          ?? string.Empty;

            return roles.Any(r => r is "superadmin" or "admin" or "administrator")
                   || !string.IsNullOrWhiteSpace(empCode);
        }

        [HttpPost("report")]
        [ProducesResponseType(typeof(PartsDispatchReportResponse), StatusCodes.Status200OK)]
        public async Task<IActionResult> Report([FromBody] PartsDispatchReportFilter? filter)
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized();

            try
            {
                filter ??= new PartsDispatchReportFilter();

                if (!IsAdminOrSuperAdmin())
                {
                    var dealerCode = GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext)
                        ?? User?.Claims.FirstOrDefault(c =>
                            c.Type.Equals("DealerCode", StringComparison.OrdinalIgnoreCase) ||
                            c.Type.Equals("dealer_code", StringComparison.OrdinalIgnoreCase))?.Value;

                    if (string.IsNullOrWhiteSpace(dealerCode))
                        return Forbid();

                    filter.DealerCode = dealerCode.Trim();
                }

                var result = await _service.GetReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Parts dispatch report failed");
                return StatusCode(500, new
                {
                    success = false,
                    message = ex.GetBaseException().Message,
                    detail = ex.ToString()
                });
            }
        }
    }
}