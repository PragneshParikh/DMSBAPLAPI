using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.PartsDispatchRepo
{
    public class PartsDispatchRepo : IPartsDispatchRepo
    {
        private readonly BapldmsvadContext _context;

        public PartsDispatchRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        //public async Task<PartsDispatchReportResponse> GetReportAsync(PartsDispatchReportFilter filter)
        //{
        //    filter ??= new PartsDispatchReportFilter();
        //    var pageIndex = filter.PageIndex < 1 ? 1 : filter.PageIndex;
        //    var pageSize = filter.PageSize < 1 ? 100 : filter.PageSize;

        //    var baseQuery =
        //         from p in _context.PartsInwards.AsNoTracking()
        //         join d in _context.DealerMasters.AsNoTracking()
        //             on p.DealerCode equals d.Dealercode into dGroup
        //         from d in dGroup.DefaultIfEmpty()
        //         join lm in _context.LocationMasters.AsNoTracking()
        //             on p.LocCode equals lm.Loccode into lGroup
        //         from lm in lGroup.DefaultIfEmpty()
        //         join im in _context.ItemMasters.AsNoTracking()
        //             on p.PartNo equals im.Itemcode into iGroup
        //         from im in iGroup.DefaultIfEmpty()
        //         join lg in _context.LedgerMasters.AsNoTracking()
        //             on p.PartyName equals lg.LedgerCode into lgGroup
        //         from lg in lgGroup.DefaultIfEmpty()
        //         select new
        //         {
        //             Part = p,
        //             DealerName = d != null ? d.Compname : null,
        //             DealerCity = d != null ? d.City : null,
        //             DealerState = d != null ? d.State : null,
        //             LocationName = lm != null ? lm.Locname : null,
        //             ItemName = im != null ? im.Itemname : null,
        //             ItemMasterId = im != null ? im.Rrgitemidno : 0,
        //             PartyName = lg != null ? lg.LedgerName : p.PartyName
        //         };

        //    if (!string.IsNullOrWhiteSpace(filter.DealerCode) && !filter.DealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        //    {
        //        var dc = filter.DealerCode.Trim();
        //        baseQuery = baseQuery.Where(x => x.Part.DealerCode == dc);
        //    }

        //    if (filter.FromDate.HasValue)
        //    {
        //        var from = filter.FromDate.Value.Date;
        //        baseQuery = baseQuery.Where(x => x.Part.InvoiceDate >= from);
        //    }

        //    if (filter.ToDate.HasValue)
        //    {
        //        var to = filter.ToDate.Value.Date;
        //        baseQuery = baseQuery.Where(x => x.Part.InvoiceDate <= to);
        //    }

        //    if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
        //    {
        //        var inv = filter.InvoiceNo.Trim().ToLower();
        //        baseQuery = baseQuery.Where(x => x.Part.InvoiceNo != null && x.Part.InvoiceNo.ToLower().Contains(inv));
        //    }

        //    if (!string.IsNullOrWhiteSpace(filter.PartNo))
        //    {
        //        var pn = filter.PartNo.Trim().ToLower();
        //        baseQuery = baseQuery.Where(x => x.Part.PartNo != null && x.Part.PartNo.ToLower().Contains(pn));
        //    }

        //    if (!string.IsNullOrWhiteSpace(filter.Status))
        //    {
        //        var st = filter.Status.Trim().ToLower();
        //        if (st is "accepted" or "received")
        //            baseQuery = baseQuery.Where(x => x.Part.IsAccepted == true);
        //        else if (st == "pending")
        //            baseQuery = baseQuery.Where(x => x.Part.IsAccepted != true);
        //    }

        //    if (!string.IsNullOrWhiteSpace(filter.Source))
        //    {
        //        var src = filter.Source.Trim().ToLower();
        //        baseQuery = baseQuery.Where(x => (x.Part.SourceType ?? "DMS").ToLower().Contains(src));
        //    }

        //    if (!string.IsNullOrWhiteSpace(filter.Search))
        //    {
        //        var q = filter.Search.Trim().ToLower();
        //        baseQuery = baseQuery.Where(x =>
        //            (x.Part.InvoiceNo != null && x.Part.InvoiceNo.ToLower().Contains(q)) ||
        //            (x.Part.PartNo != null && x.Part.PartNo.ToLower().Contains(q)) ||
        //            (x.Part.DealerCode != null && x.Part.DealerCode.ToLower().Contains(q)) ||
        //            (x.DealerName != null && x.DealerName.ToLower().Contains(q)) ||
        //            (x.ItemName != null && x.ItemName.ToLower().Contains(q)));
        //    }

        //    var rawRows = await baseQuery
        //        .OrderByDescending(x => x.Part.InvoiceDate)
        //        .ThenByDescending(x => x.Part.Id)
        //        .ToListAsync();

        //    var partNos = rawRows
        //        .Where(x => !string.IsNullOrWhiteSpace(x.Part.PartNo))
        //        .Select(x => x.Part.PartNo!.Trim())
        //        .Distinct(StringComparer.OrdinalIgnoreCase)
        //        .ToList();

        //    var soldCounterParts = partNos.Any()
        //        ? await _context.CounterBillDetails.AsNoTracking()
        //            .Where(cb => cb.PartCode != null && partNos.Contains(cb.PartCode))
        //            .Select(cb => new { cb.PartCode, CreatedDate = (DateTime?)cb.CreatedDate })
        //            .ToListAsync()
        //        : new[] { new { PartCode = (string?)null, CreatedDate = (DateTime?)null } }.Take(0).ToList();

        //    var matchedItemIds = rawRows
        //        .Where(x => x.ItemMasterId > 0 && !string.IsNullOrWhiteSpace(x.Part.PartNo))
        //        .Select(x => new { PartNo = x.Part.PartNo!.Trim(), ItemId = x.ItemMasterId })
        //        .Distinct()
        //        .ToList();

        //    var allItemIds = matchedItemIds.Select(x => x.ItemId).Distinct().ToList();

        //    var usedRepairItemIds = allItemIds.Any()
        //        ? (await _context.RepairBillDetails.AsNoTracking()
        //            .Where(rb => rb.PartItemId != null && allItemIds.Contains(rb.PartItemId.Value))
        //            .Select(rb => rb.PartItemId!.Value)
        //            .Distinct()
        //            .ToListAsync()).ToHashSet()
        //        : new HashSet<int>();

        //    var usedRepairPartCodes = matchedItemIds
        //        .Where(m => usedRepairItemIds.Contains(m.ItemId))
        //        .Select(m => m.PartNo)
        //        .ToHashSet(StringComparer.OrdinalIgnoreCase);

        //    var allMapped = rawRows.Select(x =>
        //    {
        //        var p = x.Part;
        //        var partCode = (p.PartNo ?? "").Trim();
        //        var isSold = !string.IsNullOrWhiteSpace(partCode) && (
        //            soldCounterParts.Any(cb =>
        //                string.Equals(cb.PartCode, partCode, StringComparison.OrdinalIgnoreCase) &&
        //                (cb.CreatedDate == null || cb.CreatedDate >= p.InvoiceDate))
        //            || usedRepairPartCodes.Contains(partCode)
        //        );

        //        var qty = (decimal)p.ItemQty;
        //        var amount = qty * p.ItemRate;
        //        var gst = p.Igst == 0m ? (p.Cgst + p.Sgst) : p.Igst;

        //        return new PartsDispatchReportRow
        //        {
        //            Id = p.Id,
        //            InvoiceDate = p.InvoiceDate,
        //            InvoiceNo = p.InvoiceNo,
        //            DealerCode = p.DealerCode,
        //            DealerName = x.DealerName,
        //            DealerCity = x.DealerCity,
        //            DealerState = x.DealerState,
        //            LocCode = p.LocCode,
        //            LocationName = x.LocationName,
        //            PartNo = p.PartNo,
        //            ItemName = x.ItemName,
        //            ItemHsnCode = p.ItemHsncode,
        //            ItemQty = qty,
        //            ItemRate = p.ItemRate,
        //            ItemMrp = p.ItemMrp,
        //            Amount = amount,
        //            GstPercent = gst,
        //            PartyName = x.PartyName,
        //            PoNumber = p.PoType,
        //            IsAccepted = p.IsAccepted,
        //            ReceiptDate = p.ReceiptDate,
        //            PrefixNo = p.PrefixNo,
        //            DocumentNo = p.DocumentNo,
        //            Source = string.IsNullOrWhiteSpace(p.SourceType) ? "DMS" : p.SourceType,
        //            IsSold = isSold,
        //            CreatedDate = p.CreatedDate
        //        };
        //    });

        //    if (!string.IsNullOrWhiteSpace(filter.SaleStatus))
        //    {
        //        var ss = filter.SaleStatus.Trim().ToLower();
        //        if (ss == "sold")
        //            allMapped = allMapped.Where(r => r.IsSold);
        //        else if (ss is "unsold" or "notsold" or "not_sold")
        //            allMapped = allMapped.Where(r => !r.IsSold);
        //    }

        //    var filteredList = allMapped.ToList();
        //    var paged = filteredList
        //        .Skip((pageIndex - 1) * pageSize)
        //        .Take(pageSize)
        //        .Select((r, idx) =>
        //        {
        //            r.SrNo = ((pageIndex - 1) * pageSize) + idx + 1;
        //            return r;
        //        })
        //        .ToList();

        //    return new PartsDispatchReportResponse
        //    {
        //        Data = paged,
        //        TotalRecords = filteredList.Count,
        //        PageIndex = pageIndex,
        //        PageSize = pageSize,
        //        TotalAccepted = filteredList.Count(r => r.IsAccepted == true),
        //        TotalPending = filteredList.Count(r => r.IsAccepted != true),
        //        TotalSold = filteredList.Count(r => r.IsSold),
        //        TotalUnsold = filteredList.Count(r => !r.IsSold),
        //        TotalDealers = filteredList.Where(r => !string.IsNullOrWhiteSpace(r.DealerCode)).Select(r => r.DealerCode!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
        //        TotalInvoices = filteredList.Where(r => !string.IsNullOrWhiteSpace(r.InvoiceNo)).Select(r => r.InvoiceNo!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
        //        TotalQty = filteredList.Sum(r => r.ItemQty),
        //        TotalAmount = filteredList.Sum(r => r.Amount)
        //    };
        //}


        public async Task<PartsDispatchReportResponse> GetReportAsync(PartsDispatchReportFilter filter)
        {
            filter ??= new PartsDispatchReportFilter();
            var pageIndex = filter.PageIndex < 1 ? 1 : filter.PageIndex;
            var pageSize = filter.PageSize < 1 ? 100 : filter.PageSize;

            var partsQuery = _context.PartsInwards.AsNoTracking().AsQueryable();

            var deletedPartInvoices = _context.DeletedInvoicesLog
                .AsNoTracking()
                .Where(d => d.DeletedFrom == "Notification"
                         && (d.ModuleType == "Part Invoice" || d.ModuleType == "Part EBW")
                         && d.InvoiceNo != null)
                .Select(d => d.InvoiceNo.Trim());

            partsQuery = partsQuery.Where(p => p.InvoiceNo == null || !deletedPartInvoices.Contains(p.InvoiceNo.Trim()));

            if (!string.IsNullOrWhiteSpace(filter.DealerCode) && !filter.DealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var dc = filter.DealerCode.Trim();
                partsQuery = partsQuery.Where(p => p.DealerCode == dc);
            }

            DateOnly? fromDateOnly = filter.FromDate.HasValue ? DateOnly.FromDateTime(filter.FromDate.Value) : null;
            DateOnly? toDateOnly = filter.ToDate.HasValue ? DateOnly.FromDateTime(filter.ToDate.Value) : null;

            if (filter.FromDate.HasValue)
            {
                var from = filter.FromDate.Value.Date;
                partsQuery = partsQuery.Where(p => p.InvoiceDate >= from);
            }

            if (filter.ToDate.HasValue)
            {
                var to = filter.ToDate.Value.Date.AddDays(1).AddTicks(-1);
                partsQuery = partsQuery.Where(p => p.InvoiceDate <= to);
            }

            if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
            {
                var inv = filter.InvoiceNo.Trim().ToLower();
                partsQuery = partsQuery.Where(p => p.InvoiceNo != null && p.InvoiceNo.ToLower().Contains(inv));
            }

            if (!string.IsNullOrWhiteSpace(filter.PartNo))
            {
                var pn = filter.PartNo.Trim().ToLower();
                partsQuery = partsQuery.Where(p => p.PartNo != null && p.PartNo.ToLower().Contains(pn));
            }

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                var st = filter.Status.Trim().ToLower();
                if (st is "accepted" or "received")
                    partsQuery = partsQuery.Where(p => p.IsAccepted == true);
                else if (st == "pending")
                    partsQuery = partsQuery.Where(p => p.IsAccepted != true);
            }

            if (!string.IsNullOrWhiteSpace(filter.Source))
            {
                var src = filter.Source.Trim().ToLower();
                partsQuery = partsQuery.Where(p => (p.SourceType ?? "DMS").ToLower().Contains(src));
            }

            var baseQuery =
                from p in partsQuery
                join d in _context.DealerMasters.AsNoTracking()
                    on p.DealerCode equals d.Dealercode into dGroup
                from d in dGroup.DefaultIfEmpty()
                join lm in _context.LocationMasters.AsNoTracking()
                    on p.LocCode equals lm.Loccode into lGroup
                from lm in lGroup.DefaultIfEmpty()
                join im in _context.ItemMasters.AsNoTracking()
                    on p.PartNo equals im.Itemcode into iGroup
                from im in iGroup.DefaultIfEmpty()
                join lg in _context.LedgerMasters.AsNoTracking()
                    on p.PartyName equals lg.LedgerCode into lgGroup
                from lg in lgGroup.DefaultIfEmpty()
                select new
                {
                    Part = p,
                    DealerName = d != null ? d.Compname : null,
                    DealerCity = d != null ? d.City : null,
                    DealerState = d != null ? d.State : null,
                    LocationName = lm != null ? lm.Locname : null,
                    ItemName = im != null ? im.Itemname : null,
                    ItemMasterId = im != null ? im.Rrgitemidno : 0,
                    PartyName = lg != null ? lg.LedgerName : p.PartyName
                };

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var q = filter.Search.Trim().ToLower();
                baseQuery = baseQuery.Where(x =>
                    (x.Part.InvoiceNo != null && x.Part.InvoiceNo.ToLower().Contains(q)) ||
                    (x.Part.PartNo != null && x.Part.PartNo.ToLower().Contains(q)) ||
                    (x.Part.DealerCode != null && x.Part.DealerCode.ToLower().Contains(q)) ||
                    (x.DealerName != null && x.DealerName.ToLower().Contains(q)) ||
                    (x.ItemName != null && x.ItemName.ToLower().Contains(q)));
            }

            var rawRows = await baseQuery
                .OrderByDescending(x => x.Part.InvoiceDate)
                .ThenByDescending(x => x.Part.Id)
                .ToListAsync();

            var partNos = rawRows
                .Where(x => !string.IsNullOrWhiteSpace(x.Part.PartNo))
                .Select(x => x.Part.PartNo!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var soldCounterParts = partNos.Any()
                 ? await _context.CounterBillDetails.AsNoTracking()
                     .Where(cb => cb.PartCode != null && partNos.Contains(cb.PartCode))
                     .Select(cb => new { cb.PartCode, CreatedDate = (DateTime?)cb.CreatedDate })
                     .ToListAsync()
                 : new[] { new { PartCode = (string?)null, CreatedDate = (DateTime?)null } }.Take(0).ToList();

            var matchedItemIds = rawRows
                .Where(x => x.ItemMasterId > 0 && !string.IsNullOrWhiteSpace(x.Part.PartNo))
                .Select(x => new { PartNo = x.Part.PartNo!.Trim(), ItemId = x.ItemMasterId })
                .Distinct()
                .ToList();

            var allItemIds = matchedItemIds.Select(x => x.ItemId).Distinct().ToList();

            var usedRepairItemIds = allItemIds.Any()
                ? (await _context.RepairBillDetails.AsNoTracking()
                    .Where(rb => rb.PartItemId != null && allItemIds.Contains(rb.PartItemId.Value))
                    .Select(rb => rb.PartItemId!.Value)
                    .Distinct()
                    .ToListAsync()).ToHashSet()
                : new HashSet<int>();

            var usedRepairPartCodes = matchedItemIds
                .Where(m => usedRepairItemIds.Contains(m.ItemId))
                .Select(m => m.PartNo)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var allMapped = rawRows.Select(x =>
            {
                var p = x.Part;
                var partCode = (p.PartNo ?? "").Trim();
                var invoiceDateAsDateTime = p.InvoiceDate;

                var isSold = !string.IsNullOrWhiteSpace(partCode) && (
                    soldCounterParts.Any(cb =>
                        string.Equals(cb.PartCode, partCode, StringComparison.OrdinalIgnoreCase) &&
                        (cb.CreatedDate == null || cb.CreatedDate >= invoiceDateAsDateTime))
                    || usedRepairPartCodes.Contains(partCode)
                );

                var qty = (decimal)p.ItemQty;
                var amount = qty * p.ItemRate;
                var gst = p.Igst == 0m ? (p.Cgst + p.Sgst) : p.Igst;

                return new PartsDispatchReportRow
                {
                    Id = p.Id,
                    InvoiceDate = invoiceDateAsDateTime,
                    InvoiceNo = p.InvoiceNo,
                    DealerCode = p.DealerCode,
                    DealerName = x.DealerName,
                    DealerCity = x.DealerCity,
                    DealerState = x.DealerState,
                    LocCode = p.LocCode,
                    LocationName = x.LocationName,
                    PartNo = p.PartNo,
                    ItemName = x.ItemName,
                    ItemHsnCode = p.ItemHsncode,
                    ItemQty = qty,
                    ItemRate = p.ItemRate,
                    ItemMrp = p.ItemMrp,
                    Amount = amount,
                    GstPercent = gst,
                    PartyName = x.PartyName,
                    PoNumber = p.PoType,
                    IsAccepted = p.IsAccepted,
                    ReceiptDate = p.ReceiptDate,
                    PrefixNo = p.PrefixNo,
                    DocumentNo = p.DocumentNo,
                    Source = string.IsNullOrWhiteSpace(p.SourceType) ? "DMS" : p.SourceType,
                    IsSold = isSold,
                    CreatedDate = p.CreatedDate
                };
            });

            if (!string.IsNullOrWhiteSpace(filter.SaleStatus))
            {
                var ss = filter.SaleStatus.Trim().ToLower();
                if (ss == "sold")
                    allMapped = allMapped.Where(r => r.IsSold);
                else if (ss is "unsold" or "notsold" or "not_sold")
                    allMapped = allMapped.Where(r => !r.IsSold);
            }

            var filteredList = allMapped.ToList();
            var paged = filteredList
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .Select((r, idx) =>
                {
                    r.SrNo = ((pageIndex - 1) * pageSize) + idx + 1;
                    return r;
                })
                .ToList();

            return new PartsDispatchReportResponse
            {
                Data = paged,
                TotalRecords = filteredList.Count,
                PageIndex = pageIndex,
                PageSize = pageSize,
                TotalAccepted = filteredList.Count(r => r.IsAccepted == true),
                TotalPending = filteredList.Count(r => r.IsAccepted != true),
                TotalSold = filteredList.Count(r => r.IsSold),
                TotalUnsold = filteredList.Count(r => !r.IsSold),
                TotalDealers = filteredList.Where(r => !string.IsNullOrWhiteSpace(r.DealerCode)).Select(r => r.DealerCode!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                TotalInvoices = filteredList.Where(r => !string.IsNullOrWhiteSpace(r.InvoiceNo)).Select(r => r.InvoiceNo!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                TotalQty = filteredList.Sum(r => r.ItemQty),
                TotalAmount = filteredList.Sum(r => r.Amount)
            };
        }
    }
}