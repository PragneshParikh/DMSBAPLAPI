using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.DesignationService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/designation")]
    [ApiController]
    public class DesignationController : ControllerBase
    {
        private readonly IDesignationService _designationService;
        public DesignationController(IDesignationService designationService)
        {
            _designationService = designationService;
        }

        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<DesignationMaster>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IEnumerable<DesignationMaster>>> Get([FromQuery] string? applicableTo = null)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var designation = await _designationService.Get();
                if (!string.IsNullOrWhiteSpace(applicableTo))
                {
                    if (!TryNormalizeApplicability(applicableTo, out var normalizedApplicability))
                        return BadRequest("ApplicableTo must be BGEmployee, DealerEmployee, or Both.");

                    designation = designation.Where(item =>
                        string.Equals(item.ApplicableTo, normalizedApplicability, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(item.ApplicableTo, "Both", StringComparison.OrdinalIgnoreCase));
                }

                return Ok(designation);
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        [HttpPost]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> Insert(DesignationViewModel designationViewMpodel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!TryNormalizeApplicability(designationViewMpodel.ApplicableTo, out var applicableTo))
                    return BadRequest("ApplicableTo must be BGEmployee, DealerEmployee, or Both.");
                designationViewMpodel.ApplicableTo = applicableTo;
                if (applicableTo == "DealerEmployee")
                    designationViewMpodel.DepartmentId = null;

                var designation = await _designationService.Insert(designationViewMpodel);

                return Ok(designation);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpPut]
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<DesignationMaster>> Update(DesignationViewModel designationViewModel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                if (!TryNormalizeApplicability(designationViewModel.ApplicableTo, out var applicableTo))
                    return BadRequest("ApplicableTo must be BGEmployee, DealerEmployee, or Both.");
                designationViewModel.ApplicableTo = applicableTo;
                if (applicableTo == "DealerEmployee")
                    designationViewModel.DepartmentId = null;

                var designation = await _designationService.Update(designationViewModel);

                return Ok(designation);
            }
            catch (Exception)
            {
                throw;
            }
        }

        private static bool TryNormalizeApplicability(string? value, out string normalized)
        {
            normalized = value?.Trim().ToLowerInvariant() switch
            {
                "bgemployee" => "BGEmployee",
                "dealeremployee" => "DealerEmployee",
                "both" => "Both",
                _ => string.Empty
            };
            return normalized.Length > 0;
        }
    }
}
