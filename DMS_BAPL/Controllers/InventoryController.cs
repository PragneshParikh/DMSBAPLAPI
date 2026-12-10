using DMS_BAPL_Data.Services.InventoryService;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/inventory")]
    [ApiController]
    public class PartInventoryController : ControllerBase
    {
        private readonly IPartInventoryService _partInventoryService;

        public PartInventoryController(IPartInventoryService partInventoryService)
        {
            _partInventoryService = partInventoryService;
        }

        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Get()
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var inventory = await _partInventoryService.Get();

                return Ok(inventory);
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        [HttpGet("GetByItemCode")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetByItemCode(List<string> itemCodes)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var inventory = await _partInventoryService.GetByItemCode(itemCodes);

                return Ok(inventory);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet("GetPartsByDealerAndDateRange")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetPartsByDealerAndDateRange([FromQuery] InventoryFilterViewModel inventoryFilterViewModel)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authotized");

                var inventory = await _partInventoryService.GetPartsByDealerAndDateRange(inventoryFilterViewModel);

                return Ok(inventory);
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>Returns item movements and running balances for the authenticated dealer scope.</summary>
        [HttpGet("GetItemLedger")]
        [ProducesResponseType(typeof(IReadOnlyList<ItemLedgerEntryViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetItemLedger(
            [FromQuery] ItemLedgerFilterViewModel filter,
            CancellationToken cancellationToken)
        {
            if (filter.FromDate is null || filter.ToDate is null)
                return BadRequest("From date and to date are required.");

            if (filter.FromDate.Value.Date > filter.ToDate.Value.Date)
                return BadRequest("From date must be on or before to date.");

            var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            var effectiveDealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, filter.DealerCode);
            var allowedDealerCodes = GetUserInfoFromToken.SplitCodes(effectiveDealerCode);
            if (!isAdmin && allowedDealerCodes.Count == 0)
                return Forbid();
            if (!isAdmin &&
                !string.IsNullOrWhiteSpace(filter.LocationDealerCode) &&
                !allowedDealerCodes.Contains(filter.LocationDealerCode, StringComparer.OrdinalIgnoreCase))
                return Forbid();

            var scopedFilter = filter with { DealerCode = effectiveDealerCode };
            var entries = await _partInventoryService.GetItemLedger(scopedFilter, cancellationToken);
            return Ok(entries);
        }

        /// <summary>Returns every item ledger movement within the authenticated dealer scope for export.</summary>
        [HttpGet("GetItemLedgerExport")]
        [ProducesResponseType(typeof(IReadOnlyList<ItemLedgerEntryViewModel>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> GetItemLedgerExport(
            [FromQuery] string? dealerCode,
            CancellationToken cancellationToken)
        {
            var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            var effectiveDealerCode = GetUserInfoFromToken.ScopeDealerCode(HttpContext, dealerCode);
            var allowedDealerCodes = GetUserInfoFromToken.SplitCodes(effectiveDealerCode);
            if (!isAdmin && allowedDealerCodes.Count == 0)
                return Forbid();

            var exportFilter = new ItemLedgerFilterViewModel { DealerCode = effectiveDealerCode };
            var entries = await _partInventoryService.GetItemLedger(exportFilter, cancellationToken);
            return Ok(entries);
        }
    }
}
