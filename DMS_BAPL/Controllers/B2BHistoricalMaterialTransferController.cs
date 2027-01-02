using System.Security.Claims;
using System.Linq.Expressions;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/b2b-historical-material-transfer")]
    [ApiController]
    public class B2BHistoricalMaterialTransferController : ControllerBase
    {
        private readonly BapldmsvadContext _context;
        private readonly ILogger<B2BHistoricalMaterialTransferController> _logger;
        private readonly IDealerDataScope _dealerDataScope;
        private Task<Guid[]>? _allowedDealerIdsTask;

        public B2BHistoricalMaterialTransferController(
            BapldmsvadContext context,
            ILogger<B2BHistoricalMaterialTransferController> logger,
            IDealerDataScope dealerDataScope)
        {
            _context = context;
            _logger = logger;
            _dealerDataScope = dealerDataScope;
        }

        private bool IsAdmin()
        {
            var adminRoles = new[] { "superadmin", "admin", "administrator" };
            return User?.Claims.Any(c => c.Type == ClaimTypes.Role &&
                       adminRoles.Contains(c.Value.Trim().ToLower())) == true;
        }

        private async Task<(Guid? DealerId, bool IsValidDealer)> ResolveDealerAsync(string? dealerId)
        {
            if (string.IsNullOrWhiteSpace(dealerId))
                return (null, false);

            var value = dealerId.Trim();
            var allowedDealerIds = await GetAllowedDealerIdsAsync();
            if (_dealerDataScope.IsRestricted &&
                (Guid.TryParse(value, out var requestedGuid)
                    ? !allowedDealerIds.Contains(requestedGuid)
                    : !_dealerDataScope.DealerCodes.Contains(value, StringComparer.OrdinalIgnoreCase)))
            {
                return (null, false);
            }

            if (Guid.TryParse(value, out var parsedGuid))
                return parsedGuid == Guid.Empty ? (null, false) : (parsedGuid, true);

            var dealerExists = await _context.DealerMasters
                .AsNoTracking()
                .AnyAsync(d => d.Compcode == value || d.Dealercode == value);

            if (!dealerExists)
                return (null, false);

            var transferPrefix = "MT-" + value + "-";

            var resolvedGuid = await _context.B2BMaterialTransferDocs
                .AsNoTracking()
                .Where(h => h.DealerId.HasValue && h.DealerId.Value != Guid.Empty &&
                    ((h.Location != null && h.Location.StartsWith(value)) ||
                     (h.TransferNumber != null && h.TransferNumber.StartsWith(transferPrefix))))
                .Select(h => h.DealerId)
                .FirstOrDefaultAsync();

            return (resolvedGuid, true);
        }

        private Task<Guid[]> GetAllowedDealerIdsAsync() =>
            _allowedDealerIdsTask ??= LoadAllowedDealerIdsAsync();

        private async Task<Guid[]> LoadAllowedDealerIdsAsync()
        {
            if (!_dealerDataScope.IsRestricted || _dealerDataScope.DealerCodes.Count == 0)
                return Array.Empty<Guid>();

            var document = Expression.Parameter(typeof(B2BMaterialTransferDoc), "document");
            Expression matches = Expression.Constant(false);
            foreach (var code in _dealerDataScope.DealerCodes.Where(code => !string.IsNullOrWhiteSpace(code)))
            {
                var location = Expression.Property(document, nameof(B2BMaterialTransferDoc.Location));
                var transferNumber = Expression.Property(document, nameof(B2BMaterialTransferDoc.TransferNumber));
                var locationMatch = Expression.AndAlso(
                    Expression.NotEqual(location, Expression.Constant(null, typeof(string))),
                    Expression.Call(location, nameof(string.StartsWith), Type.EmptyTypes, Expression.Constant(code)));
                var prefix = Expression.Constant($"MT-{code}-");
                var transferMatch = Expression.AndAlso(
                    Expression.NotEqual(transferNumber, Expression.Constant(null, typeof(string))),
                    Expression.Call(transferNumber, nameof(string.StartsWith), Type.EmptyTypes, prefix));
                matches = Expression.OrElse(matches, Expression.OrElse(locationMatch, transferMatch));
            }

            var predicate = Expression.Lambda<Func<B2BMaterialTransferDoc, bool>>(matches, document);
            return await _context.B2BMaterialTransferDocs
                .AsNoTracking()
                .Where(doc => doc.DealerId.HasValue)
                .Where(predicate)
                .Select(doc => doc.DealerId!.Value)
                .Distinct()
                .ToArrayAsync();
        }

        [HttpGet("list")]
        public async Task<IActionResult> List(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerId = null,
            [FromQuery] string? itemDescription = null,
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 100)
        {
            try
            {
                var (resolvedDealerId, isValidDealer) = await ResolveDealerAsync(dealerId);

                if (!IsAdmin() && !isValidDealer)
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "DealerId is required." });

                if (!IsAdmin() && !resolvedDealerId.HasValue)
                    return Ok(new { totalRecords = 0, pageIndex, pageSize, data = Array.Empty<object>() });

                pageIndex = Math.Max(1, pageIndex);
                pageSize = Math.Clamp(pageSize, 10, 500);

                DateTime? from = fromDate?.Date;
                DateTime? toExclusive = toDate?.Date.AddDays(1);

                var query = _context.B2BMaterialTransferDocs.AsNoTracking();
                var allowedDealerIds = await GetAllowedDealerIdsAsync();
                if (_dealerDataScope.IsRestricted)
                    query = query.Where(doc => allowedDealerIds.Contains(doc.DealerId ?? Guid.Empty));

                if (from.HasValue)
                    query = query.Where(h => h.TransferDate >= from.Value);
                if (toExclusive.HasValue)
                    query = query.Where(h => h.TransferDate < toExclusive.Value);
                if (resolvedDealerId.HasValue && resolvedDealerId.Value != Guid.Empty)
                    query = query.Where(h => h.DealerId == resolvedDealerId.Value);

                if (!string.IsNullOrWhiteSpace(itemDescription))
                {
                    var search = itemDescription.Trim();
                    query = query.Where(h => _context.B2BMaterialTransferDocItems.Any(i =>
                        i.MaterialTransferDocId == h.Id &&
                        ((i.ItemCode != null && i.ItemCode.Contains(search)) ||
                         (i.ItemDescription != null && i.ItemDescription.Contains(search)))
                    ));
                }

                var totalRecords = await query.CountAsync();

                var data = await query
                    .OrderByDescending(h => h.TransferDate)
                    .ThenByDescending(h => h.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Select(h => new
                    {
                        h.Id,
                        h.TransferNumber,
                        h.DealerId,
                        h.JobCardId,
                        h.Location,
                        h.TransferType,
                        h.IssueType,
                        h.PartyName,
                        h.Status,
                        h.TotalAmount,
                        h.Remarks,
                        h.CreatedById,
                        h.CreatedAt,
                        h.TransferDate,
                        h.TechnicianId,
                        h.UpdatedAt
                    })
                    .ToListAsync();

                return Ok(new { totalRecords, pageIndex, pageSize, data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading B2B historical material transfers");
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpPost("details-by-transfers")]
        public async Task<IActionResult> GetDetailsByTransfers([FromBody] Guid[] docIds)
        {
            try
            {
                if (docIds == null || docIds.Length == 0)
                    return Ok(new { items = new List<object>() });

                var accessibleDocIds = docIds.AsQueryable();
                if (_dealerDataScope.IsRestricted)
                {
                    var allowedDealerIds = await GetAllowedDealerIdsAsync();
                    accessibleDocIds = _context.B2BMaterialTransferDocs
                        .AsNoTracking()
                        .Where(doc => allowedDealerIds.Contains(doc.DealerId ?? Guid.Empty) &&
                                      docIds.Contains(doc.Id))
                        .Select(doc => doc.Id);
                }

                var accessibleIds = await accessibleDocIds.ToArrayAsync();
                var items = await _context.B2BMaterialTransferDocItems
                    .AsNoTracking()
                    .Where(i => accessibleIds.Contains(i.MaterialTransferDocId))
                    .Select(i => new
                    {
                        i.Id,
                        i.MaterialTransferDocId,
                        i.PartId,
                        i.ItemCode,
                        i.ItemDescription,
                        i.Qty,
                        i.Rate,
                        i.Amount,
                        i.RackNo,
                        i.Bin,
                        i.SerialNo,
                        i.Mrp,
                        i.ValidDays,
                        i.ItemReceived,
                        i.IssueType,
                        i.HsnCode,
                        i.DiscountType,
                        i.DiscountValue,
                        i.ItemType,
                        i.TechnicianId
                    })
                    .ToListAsync();

                return Ok(new { items });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading B2B historical material transfer items");
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpGet("export-excel")]
        public async Task<IActionResult> ExportExcel(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerId = null,
            [FromQuery] string? itemDescription = null)
        {
            try
            {
                var (resolvedDealerId, isValidDealer) = await ResolveDealerAsync(dealerId);

                if (!IsAdmin() && !isValidDealer)
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "DealerId is required." });

                if (!IsAdmin() && !resolvedDealerId.HasValue)
                    return Ok(Array.Empty<object>());

                DateTime? from = fromDate?.Date;
                DateTime? toExclusive = toDate?.Date.AddDays(1);

                var docQuery = _context.B2BMaterialTransferDocs.AsNoTracking();
                var allowedDealerIds = await GetAllowedDealerIdsAsync();
                if (_dealerDataScope.IsRestricted)
                    docQuery = docQuery.Where(doc => allowedDealerIds.Contains(doc.DealerId ?? Guid.Empty));

                if (from.HasValue)
                    docQuery = docQuery.Where(h => h.TransferDate >= from.Value);
                if (toExclusive.HasValue)
                    docQuery = docQuery.Where(h => h.TransferDate < toExclusive.Value);
                if (resolvedDealerId.HasValue && resolvedDealerId.Value != Guid.Empty)
                    docQuery = docQuery.Where(h => h.DealerId == resolvedDealerId.Value);

                if (!string.IsNullOrWhiteSpace(itemDescription))
                {
                    var search = itemDescription.Trim();
                    docQuery = docQuery.Where(h => _context.B2BMaterialTransferDocItems.Any(i =>
                        i.MaterialTransferDocId == h.Id &&
                        ((i.ItemCode != null && i.ItemCode.Contains(search)) ||
                         (i.ItemDescription != null && i.ItemDescription.Contains(search)))
                    ));
                }

                var exportData = await (
                    from d in docQuery
                    join i in _context.B2BMaterialTransferDocItems.AsNoTracking()
                        on d.Id equals i.MaterialTransferDocId into itemGroup
                    from item in itemGroup.DefaultIfEmpty()
                    orderby d.TransferDate descending, d.Id, item != null ? item.Id : Guid.Empty
                    select new
                    {
                        d.Id,
                        d.TransferNumber,
                        d.DealerId,
                        d.JobCardId,
                        d.Location,
                        d.TransferType,
                        DocIssueType = d.IssueType,
                        d.PartyName,
                        d.Status,
                        d.TotalAmount,
                        d.Remarks,
                        d.CreatedById,
                        d.CreatedAt,
                        d.TransferDate,
                        DocTechnicianId = d.TechnicianId,
                        d.UpdatedAt,
                        ItemId = item != null ? (Guid?)item.Id : null,
                        item.MaterialTransferDocId,
                        item.PartId,
                        item.ItemCode,
                        item.ItemDescription,
                        item.Qty,
                        item.Rate,
                        item.Amount,
                        item.RackNo,
                        item.Bin,
                        item.SerialNo,
                        item.Mrp,
                        item.ValidDays,
                        item.ItemReceived,
                        ItemIssueType = item != null ? item.IssueType : null,
                        item.HsnCode,
                        item.DiscountType,
                        item.DiscountValue,
                        item.ItemType,
                        ItemTechnicianId = item != null ? item.TechnicianId : null
                    }
                ).ToListAsync();

                return Ok(exportData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting B2B historical material transfers");
                return StatusCode(500, new { message = ex.Message });
            }
        }
    }
}