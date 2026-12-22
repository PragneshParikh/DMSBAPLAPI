using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Data.Repositories.PartsAgingRepo
{
    public class PartsAgingRepo : IPartsAgingRepo
    {
        private readonly BapldmsvadContext _context;

        public PartsAgingRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        private sealed record PartSaleRow(string PartCode, decimal Qty, DateTime? SaleDate);

        public async Task<List<StockAgingMovementItemViewModel>> GetStockAgingMovementAsync(PartsAgingFilterViewModel filter)
        {
            var asOnDate = (filter.AsOnDate ?? filter.ToDate ?? DateTime.Today).Date;

            var inwardQuery = _context.PartsInwards
                .AsNoTracking()
                .Where(p => p.IsDeleted != true && p.PartNo != null);

            if (!string.IsNullOrWhiteSpace(filter.DealerCode) &&
                !filter.DealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var dealerCodes = filter.DealerCode
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                inwardQuery = inwardQuery.Where(p => p.DealerCode != null && dealerCodes.Contains(p.DealerCode));
            }

            if (!string.IsNullOrWhiteSpace(filter.LocCode))
                inwardQuery = inwardQuery.Where(p => p.LocCode == filter.LocCode.Trim());

            if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
                inwardQuery = inwardQuery.Where(p => p.InvoiceNo != null && p.InvoiceNo.Contains(filter.InvoiceNo.Trim()));

            if (!string.IsNullOrWhiteSpace(filter.PartCode))
                inwardQuery = inwardQuery.Where(p => p.PartNo != null && p.PartNo.Contains(filter.PartCode.Trim()));

            if (filter.FromDate.HasValue)
                inwardQuery = inwardQuery.Where(p => p.InvoiceDate >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                inwardQuery = inwardQuery.Where(p => p.InvoiceDate <= filter.ToDate.Value.Date.AddDays(1).AddTicks(-1));

            var inwards = await inwardQuery
                .OrderByDescending(p => p.InvoiceDate)
                .ToListAsync();

            if (!inwards.Any())
                return new List<StockAgingMovementItemViewModel>();

            var partCodes = inwards
                .Select(p => p.PartNo!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var dealerCodesDistinct = inwards
                .Where(p => !string.IsNullOrWhiteSpace(p.DealerCode))
                .Select(p => p.DealerCode!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var itemMasters = await _context.ItemMasters
                .AsNoTracking()
                .Where(im => im.Itemcode != null && partCodes.Contains(im.Itemcode))
                .Select(im => new { im.Itemcode, im.Itemname, im.Rrgitemidno })
                .ToListAsync();

            var itemNameMap = itemMasters
                .GroupBy(x => x.Itemcode!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Itemname ?? g.Key, StringComparer.OrdinalIgnoreCase);

            var itemIdToCode = itemMasters
                .Where(x => x.Rrgitemidno > 0 && !string.IsNullOrWhiteSpace(x.Itemcode))
                .GroupBy(x => x.Rrgitemidno)
                .ToDictionary(g => g.Key, g => g.First().Itemcode!);

            var dealerMap = await _context.DealerMasters
                .AsNoTracking()
                .Where(d => d.Dealercode != null && dealerCodesDistinct.Contains(d.Dealercode))
                .GroupBy(d => d.Dealercode!)
                .ToDictionaryAsync(g => g.Key, g => g.First().Compname ?? g.Key, StringComparer.OrdinalIgnoreCase);

            var locationMap = await _context.LocationMasters
                .AsNoTracking()
                .Where(l => l.Loccode != null)
                .GroupBy(l => l.Loccode!)
                .ToDictionaryAsync(g => g.Key, g => g.First().Locname ?? g.Key, StringComparer.OrdinalIgnoreCase);

            var counterSales = await _context.CounterBillDetails
                .AsNoTracking()
                .Where(cb => cb.PartCode != null && partCodes.Contains(cb.PartCode))
                .Select(cb => new PartSaleRow(
                    cb.PartCode!,
                    (decimal)cb.Qty,
                    (DateTime?)cb.CreatedDate))
                .ToListAsync();

            var repairSales = new List<PartSaleRow>();
            var repairItemIds = itemIdToCode.Keys.ToList();
            if (repairItemIds.Any())
            {
                var repairSalesRaw = await _context.RepairBillDetails
                    .AsNoTracking()
                    .Where(rb => rb.PartItemId != null && repairItemIds.Contains(rb.PartItemId.Value))
                    .Select(rb => new
                    {
                        PartItemId = rb.PartItemId!.Value,
                        Qty = (decimal)rb.PartQty,
                        SaleDate = (DateTime?)rb.CreatedDate
                    })
                    .ToListAsync();

                repairSales = repairSalesRaw
                    .Where(r => itemIdToCode.ContainsKey(r.PartItemId))
                    .Select(r => new PartSaleRow(itemIdToCode[r.PartItemId], r.Qty, r.SaleDate))
                    .ToList();
            }

            List<PartSaleRow> allSales = counterSales
                .Concat(repairSales)
                .ToList();

            var rows = inwards.Select(p =>
            {
                var partCode = p.PartNo!.Trim();
                var inwardQty = (decimal)p.ItemQty;
                var rate = (decimal)p.ItemRate;
                var sgstRate = (decimal)p.Sgst;
                var cgstRate = (decimal)p.Cgst;
                var igstRate = (decimal)p.Igst;

                var taxable = inwardQty * rate;
                var sgstAmt = taxable * (sgstRate / 100m);
                var cgstAmt = taxable * (cgstRate / 100m);
                var igstAmt = taxable * (igstRate / 100m);
                var netAmt = taxable + sgstAmt + cgstAmt + igstAmt;

                var partSales = allSales
                    .Where(s => string.Equals(s.PartCode, partCode, StringComparison.OrdinalIgnoreCase)
                             && (!s.SaleDate.HasValue || s.SaleDate.Value.Date >= p.InvoiceDate.Date))
                    .ToList();

                var soldQty = partSales.Sum(s => s.Qty);
                var saleDates = partSales
                    .Where(s => s.SaleDate.HasValue)
                    .Select(s => s.SaleDate!.Value)
                    .ToList();

                DateTime? finalFirstSaleDate = saleDates.Any() ? saleDates.Min() : null;
                DateTime? finalLastSaleDate = saleDates.Any() ? saleDates.Max() : null;

                var daysSinceInward = Math.Max(0, (asOnDate - p.InvoiceDate.Date).Days);
                int? initialNoMove = finalFirstSaleDate.HasValue
                    ? Math.Max(0, (finalFirstSaleDate.Value.Date - p.InvoiceDate.Date).Days)
                    : null;
                int? daysSinceLastSale = finalLastSaleDate.HasValue
                    ? Math.Max(0, (asOnDate - finalLastSaleDate.Value.Date).Days)
                    : null;

                var bucket = ResolveMovementBucket(daysSinceInward, daysSinceLastSale, soldQty);

                return new StockAgingMovementItemViewModel
                {
                    DealerCode = p.DealerCode ?? string.Empty,
                    DealerName = !string.IsNullOrWhiteSpace(p.DealerCode) && dealerMap.TryGetValue(p.DealerCode, out var dName)
                        ? dName : (p.DealerCode ?? string.Empty),
                    LocCode = p.LocCode ?? string.Empty,
                    LocationName = !string.IsNullOrWhiteSpace(p.LocCode) && locationMap.TryGetValue(p.LocCode, out var lName)
                        ? lName : (p.LocCode ?? string.Empty),
                    InvoiceNo = p.InvoiceNo ?? string.Empty,
                    PartCode = partCode,
                    PartName = itemNameMap.TryGetValue(partCode, out var iName) ? iName : partCode,
                    InwardDate = p.InvoiceDate,
                    InwardQty = inwardQty,
                    PurchaseRate = rate,
                    Sgst = sgstRate,
                    Cgst = cgstRate,
                    Igst = igstRate,
                    TaxableAmount = taxable,
                    NetAmount = netAmt,
                    TotalSoldQty = soldQty,
                    FirstSaleDate = finalFirstSaleDate,
                    LastSaleDate = finalLastSaleDate,
                    DaysSinceInward = daysSinceInward,
                    InitialNoMovementDays = initialNoMove,
                    DaysSinceLastSale = daysSinceLastSale,
                    MovementBucket = bucket
                };
            }).ToList();

            if (!string.IsNullOrWhiteSpace(filter.MovementBucket) &&
                !filter.MovementBucket.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                rows = rows
                    .Where(r => string.Equals(r.MovementBucket, filter.MovementBucket.Trim(), StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return rows;
        }

        public async Task<List<FastSlowMovingPartItemViewModel>> GetFastSlowMovingPartsAsync(PartsAgingFilterViewModel filter)
        {
            var agingRows = await GetStockAgingMovementAsync(filter);

            return agingRows.Select(r => new FastSlowMovingPartItemViewModel
            {
                DealerCode = r.DealerCode,
                DealerName = r.DealerName,
                LocCode = r.LocCode,
                LocationName = r.LocationName,
                InvoiceNo = r.InvoiceNo,
                PartCode = r.PartCode,
                PartName = r.PartName,
                InwardQty = r.InwardQty,
                TotalSoldQty = r.TotalSoldQty,
                LastSaleDate = r.LastSaleDate,
                DaysSinceInward = r.DaysSinceInward,
                DaysSinceLastSale = r.DaysSinceLastSale,
                MovementBucket = r.MovementBucket
            }).ToList();
        }

        private static string ResolveMovementBucket(int daysSinceInward, int? daysSinceLastSale, decimal soldQty)
        {
            var refDays = daysSinceLastSale ?? daysSinceInward;
            if (soldQty > 0 && refDays <= 30) return "Fast";
            if (refDays <= 90) return "Medium";
            return "Slow";
        }
    }
}