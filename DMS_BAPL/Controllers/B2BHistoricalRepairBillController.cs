using System.Security.Claims;
using System.Linq.Expressions;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/b2b-historical-repair-bill")]
    [ApiController]
    public class B2BHistoricalRepairBillController : ControllerBase
    {
        private readonly BapldmsvadContext _context;
        private readonly ILogger<B2BHistoricalRepairBillController> _logger;
        private readonly IDealerDataScope _dealerDataScope;
        private Task<Guid[]>? _allowedDealerIdsTask;

        public B2BHistoricalRepairBillController(
            BapldmsvadContext context,
            ILogger<B2BHistoricalRepairBillController> logger,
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

            var codeSuffix = value.StartsWith("CUS", StringComparison.OrdinalIgnoreCase)
                ? value.Substring(3).TrimStart('0')
                : value;

            var resolvedGuid = await _context.B2BHistoricalRepairBillDocs
                .AsNoTracking()
                .Where(h => h.DealerId != Guid.Empty &&
                    ((h.Location != null && h.Location.StartsWith(value)) ||
                     (!string.IsNullOrEmpty(codeSuffix) && h.BillNumber.Contains("/" + codeSuffix + "/"))))
                .Select(h => (Guid?)h.DealerId)
                .FirstOrDefaultAsync();

            return (resolvedGuid, true);
        }

        private Task<Guid[]> GetAllowedDealerIdsAsync() =>
            _allowedDealerIdsTask ??= LoadAllowedDealerIdsAsync();

        private async Task<Guid[]> LoadAllowedDealerIdsAsync()
        {
            if (!_dealerDataScope.IsRestricted || _dealerDataScope.DealerCodes.Count == 0)
                return Array.Empty<Guid>();

            var document = Expression.Parameter(typeof(B2BHistoricalRepairBillDoc), "document");
            Expression matches = Expression.Constant(false);
            foreach (var code in _dealerDataScope.DealerCodes.Where(code => !string.IsNullOrWhiteSpace(code)))
            {
                var location = Expression.Property(document, nameof(B2BHistoricalRepairBillDoc.Location));
                var billNumber = Expression.Property(document, nameof(B2BHistoricalRepairBillDoc.BillNumber));
                var locationMatch = Expression.AndAlso(
                    Expression.NotEqual(location, Expression.Constant(null, typeof(string))),
                    Expression.Call(location, nameof(string.StartsWith), Type.EmptyTypes, Expression.Constant(code)));
                var codeSuffix = code.StartsWith("CUS", StringComparison.OrdinalIgnoreCase)
                    ? code.Substring(3).TrimStart('0')
                    : code;
                Expression billMatch = Expression.Constant(false);
                if (!string.IsNullOrEmpty(codeSuffix))
                {
                    billMatch = Expression.AndAlso(
                        Expression.NotEqual(billNumber, Expression.Constant(null, typeof(string))),
                        Expression.Call(
                            billNumber,
                            nameof(string.Contains),
                            Type.EmptyTypes,
                            Expression.Constant($"/{codeSuffix}/")));
                }

                matches = Expression.OrElse(matches, Expression.OrElse(locationMatch, billMatch));
            }

            var predicate = Expression.Lambda<Func<B2BHistoricalRepairBillDoc, bool>>(matches, document);
            return await _context.B2BHistoricalRepairBillDocs
                .AsNoTracking()
                .Where(doc => doc.DealerId != Guid.Empty)
                .Where(predicate)
                .Select(doc => doc.DealerId)
                .Distinct()
                .ToArrayAsync();
        }


        [HttpGet("list")]
        public async Task<IActionResult> List(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerId = null,
            [FromQuery] string? searchText = null,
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

                DateOnly? from = fromDate.HasValue ? DateOnly.FromDateTime(fromDate.Value) : null;
                DateOnly? to = toDate.HasValue ? DateOnly.FromDateTime(toDate.Value) : null;

                var query = _context.B2BHistoricalRepairBillDocs
                    .AsNoTracking()
                    .Where(h => !h.IsDeleted);
                var allowedDealerIds = await GetAllowedDealerIdsAsync();
                if (_dealerDataScope.IsRestricted)
                    query = query.Where(doc => allowedDealerIds.Contains(doc.DealerId));

                if (from.HasValue)
                    query = query.Where(h => h.BillDate >= from.Value);
                if (to.HasValue)
                    query = query.Where(h => h.BillDate <= to.Value);
                if (resolvedDealerId.HasValue && resolvedDealerId.Value != Guid.Empty)
                    query = query.Where(h => h.DealerId == resolvedDealerId.Value);

                if (!string.IsNullOrWhiteSpace(searchText))
                {
                    var term = searchText.Trim();
                    query = query.Where(h =>
                        h.BillNumber.Contains(term) ||
                        h.PartyName.Contains(term) ||
                        (h.RegNo != null && h.RegNo.Contains(term)) ||
                        (h.ChassisNo != null && h.ChassisNo.Contains(term)) ||
                        _context.B2BHistoricalRepairBillDocItems.Any(i =>
                            i.RepairBillDocId == h.Id &&
                            (i.ItemCode.Contains(term) || i.ItemDescription.Contains(term))
                        )
                    );
                }

                var totalRecords = await query.CountAsync();

                var data = await query
                    .OrderByDescending(h => h.BillDate)
                    .ThenByDescending(h => h.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Select(h => new
                    {
                        h.Id,
                        h.BillNumber,
                        h.DealerId,
                        h.JobCardId,
                        h.CustomerId,
                        h.VehicleId,
                        h.PartyName,
                        h.RegNo,
                        h.ChassisNo,
                        h.Location,
                        h.BillType,
                        h.IssueType,
                        h.Status,
                        h.TaxableAmount,
                        h.CgstAmount,
                        h.SgstAmount,
                        h.IgstAmount,
                        h.TotalAmount,
                        h.Remarks,
                        h.CreatedById,
                        h.CreatedAt,
                        h.BillDate,
                        h.InsuranceCompanyName,
                        h.InsuranceDescription,
                        h.SurveyorName,
                        h.SurveyorContactNumber,
                        h.PolicyNo,
                        h.InsuranceValidTill,
                        h.ZeroDepreciation,
                        h.TotalDiscount,
                        h.AmountReceived,
                        h.IsDeleted,
                        h.UpdatedById,
                        h.UpdatedAt
                    })
                    .ToListAsync();

                return Ok(new { totalRecords, pageIndex, pageSize, data });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading B2B historical repair bills");
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpPost("details-by-bills")]
        public async Task<IActionResult> GetDetailsByBills([FromBody] Guid[] docIds)
        {
            try
            {
                if (docIds == null || docIds.Length == 0)
                    return Ok(new { items = new List<object>() });

                var accessibleDocIds = docIds.AsQueryable();
                if (_dealerDataScope.IsRestricted)
                {
                    var allowedDealerIds = await GetAllowedDealerIdsAsync();
                    accessibleDocIds = _context.B2BHistoricalRepairBillDocs
                        .AsNoTracking()
                        .Where(doc => allowedDealerIds.Contains(doc.DealerId) &&
                                      docIds.Contains(doc.Id))
                        .Select(doc => doc.Id);
                }

                var accessibleIds = await accessibleDocIds.ToArrayAsync();
                var items = await _context.B2BHistoricalRepairBillDocItems
                    .AsNoTracking()
                    .Where(i => accessibleIds.Contains(i.RepairBillDocId))
                    .Select(i => new
                    {
                        i.Id,
                        i.RepairBillDocId,
                        i.ItemType,
                        i.ItemCode,
                        i.ItemDescription,
                        i.HsnCode,
                        i.Qty,
                        i.Rate,
                        i.CgstPct,
                        i.SgstPct,
                        i.IgstPct,
                        i.TaxableAmount,
                        i.CgstAmount,
                        i.SgstAmount,
                        i.IgstAmount,
                        i.TotalAmount,
                        i.DiscountType,
                        i.DiscountValue,
                        i.IssueType,
                        i.ExtendedBatteryWarrantySchemeId,
                        i.IsUnderExtendedWarranty
                    })
                    .ToListAsync();

                return Ok(new { items });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading B2B historical repair bill items");
                return StatusCode(500, new { message = ex.Message });
            }
        }

        [HttpGet("export-excel")]
        public async Task<IActionResult> ExportExcel(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? dealerId = null,
            [FromQuery] string? searchText = null)
        {
            try
            {
                var (resolvedDealerId, isValidDealer) = await ResolveDealerAsync(dealerId);

                if (!IsAdmin() && !isValidDealer)
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "DealerId is required." });

                if (!IsAdmin() && !resolvedDealerId.HasValue)
                    return Ok(Array.Empty<object>());

                DateOnly? from = fromDate.HasValue ? DateOnly.FromDateTime(fromDate.Value) : null;
                DateOnly? to = toDate.HasValue ? DateOnly.FromDateTime(toDate.Value) : null;

                var docQuery = _context.B2BHistoricalRepairBillDocs
                    .AsNoTracking()
                    .Where(h => !h.IsDeleted);
                var allowedDealerIds = await GetAllowedDealerIdsAsync();
                if (_dealerDataScope.IsRestricted)
                    docQuery = docQuery.Where(doc => allowedDealerIds.Contains(doc.DealerId));

                if (from.HasValue)
                    docQuery = docQuery.Where(h => h.BillDate >= from.Value);
                if (to.HasValue)
                    docQuery = docQuery.Where(h => h.BillDate <= to.Value);
                if (resolvedDealerId.HasValue && resolvedDealerId.Value != Guid.Empty)
                    docQuery = docQuery.Where(h => h.DealerId == resolvedDealerId.Value);

                if (!string.IsNullOrWhiteSpace(searchText))
                {
                    var term = searchText.Trim();
                    docQuery = docQuery.Where(h =>
                        h.BillNumber.Contains(term) ||
                        h.PartyName.Contains(term) ||
                        (h.RegNo != null && h.RegNo.Contains(term)) ||
                        (h.ChassisNo != null && h.ChassisNo.Contains(term)) ||
                        _context.B2BHistoricalRepairBillDocItems.Any(i =>
                            i.RepairBillDocId == h.Id &&
                            (i.ItemCode.Contains(term) || i.ItemDescription.Contains(term))
                        )
                    );
                }

                var exportData = await (
                    from d in docQuery
                    join i in _context.B2BHistoricalRepairBillDocItems.AsNoTracking()
                        on d.Id equals i.RepairBillDocId into itemGroup
                    from item in itemGroup.DefaultIfEmpty()
                    orderby d.BillDate descending, d.Id
                    select new
                    {
                        d.Id,
                        d.BillNumber,
                        d.DealerId,
                        d.JobCardId,
                        d.CustomerId,
                        d.VehicleId,
                        d.PartyName,
                        d.RegNo,
                        d.ChassisNo,
                        d.Location,
                        d.BillType,
                        DocIssueType = d.IssueType,
                        d.Status,
                        DocTaxableAmount = d.TaxableAmount,
                        DocCgstAmount = d.CgstAmount,
                        DocSgstAmount = d.SgstAmount,
                        DocIgstAmount = d.IgstAmount,
                        DocTotalAmount = d.TotalAmount,
                        d.Remarks,
                        d.CreatedById,
                        d.CreatedAt,
                        d.BillDate,
                        d.InsuranceCompanyName,
                        d.InsuranceDescription,
                        d.SurveyorName,
                        d.SurveyorContactNumber,
                        d.PolicyNo,
                        d.InsuranceValidTill,
                        d.ZeroDepreciation,
                        d.TotalDiscount,
                        d.AmountReceived,
                        d.IsDeleted,
                        d.UpdatedById,
                        d.UpdatedAt,
                        ItemId = item != null ? (Guid?)item.Id : null,
                        RepairBillDocId = item != null ? (Guid?)item.RepairBillDocId : null,
                        item.ItemType,
                        item.ItemCode,
                        item.ItemDescription,
                        item.HsnCode,
                        item.Qty,
                        item.Rate,
                        item.CgstPct,
                        item.SgstPct,
                        item.IgstPct,
                        ItemTaxableAmount = item != null ? (decimal?)item.TaxableAmount : null,
                        ItemCgstAmount = item != null ? (decimal?)item.CgstAmount : null,
                        ItemSgstAmount = item != null ? (decimal?)item.SgstAmount : null,
                        ItemIgstAmount = item != null ? (decimal?)item.IgstAmount : null,
                        ItemTotalAmount = item != null ? (decimal?)item.TotalAmount : null,
                        item.DiscountType,
                        item.DiscountValue,
                        ItemIssueType = item != null ? item.IssueType : null,
                        item.ExtendedBatteryWarrantySchemeId,
                        item.IsUnderExtendedWarranty
                    }
                ).ToListAsync();

                return Ok(exportData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting B2B historical repair bills");
                return StatusCode(500, new { message = ex.Message });
            }
        }
    }
}