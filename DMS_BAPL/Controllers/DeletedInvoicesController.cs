using DMS_BAPL_Data.Repositories.DeletedInvoicesRepo;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/deleted-invoices-report")]
    [ApiController]
    public class DeletedInvoicesController : ControllerBase
    {
        private readonly IDeletedInvoicesRepo _repo;
        private readonly ILogger<DeletedInvoicesController> _logger;

        public DeletedInvoicesController(IDeletedInvoicesRepo repo, ILogger<DeletedInvoicesController> logger)
        {
            _repo = repo;
            _logger = logger;
        }

        private bool IsAdminOrSuperAdmin()
        {
            var roles = User?.Claims
                .Where(c => c.Type == ClaimTypes.Role || c.Type.EndsWith("/role", StringComparison.OrdinalIgnoreCase) || c.Type.Equals("role", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Value?.Trim().ToLowerInvariant())
                .Where(v => !string.IsNullOrEmpty(v))
                .ToList() ?? new();

            var empCode = User?.FindFirst("EmployeeCode")?.Value
                          ?? User?.FindFirst("employeeCode")?.Value
                          ?? string.Empty;

            return roles.Any(r => r is "superadmin" or "admin" or "administrator")
                   || !string.IsNullOrWhiteSpace(empCode);
        }

        [HttpPost("report")]
        [ProducesResponseType(typeof(DeletedInvoicesReportResponse), StatusCodes.Status200OK)]
        public async Task<IActionResult> Report([FromBody] DeletedInvoicesReportFilter? filter)
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Unauthorized();

            try
            {
                filter ??= new DeletedInvoicesReportFilter();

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

                var result = await _repo.GetReportAsync(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Deleted invoices report failed");
                return StatusCode(500, new { success = false, message = ex.GetBaseException().Message });
            }
        }
    }
}