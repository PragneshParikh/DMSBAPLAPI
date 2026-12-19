using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.InventoryService;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.Office2010.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using DMS_BAPL_Data.Helpers;
using System.Globalization;
using System.IO.Hashing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.PartInwardRepo
{
    public partial class PartInwardRepo : IPartInwardRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly IPartInventoryService _partInventoryService;

        public PartInwardRepo(BapldmsvadContext context, IPartInventoryService partInventoryService)
        {
            _context = context;
            _partInventoryService = partInventoryService;
        }

        async Task<IEnumerable<PartsInward>> IPartInwardRepo.Get()
        {
            return await Task.FromResult(_context.PartsInwards.ToList());
        }

        //async Task<IEnumerable<PartsInward>> IPartInwardRepo.GetPartInwardByDealerAsync(string dealerCode)
        //{
        //    return await Task.FromResult(
        //        _context.PartsInwards
        //            .Where(p => p.DealerCode == dealerCode
        //                     && p.IsAccepted == false
        //                     && (p.PartNo == null || !p.PartNo.Contains("EW")))
        //            .ToList());
        //}

        //async Task<IEnumerable<PartsInward>> IPartInwardRepo.GetEbwPartInwardByDealerAsync(string dealerCode)
        //{
        //    return await Task.FromResult(
        //        _context.PartsInwards
        //            .Where(p => p.DealerCode == dealerCode
        //                     && p.IsAccepted == false
        //                     && p.PartNo != null
        //                     && p.PartNo.Contains("EW"))
        //            .ToList());
        //}

        async Task<IEnumerable<PartsInward>> IPartInwardRepo.GetPartInwardByDealerAsync(string dealerCode)
        {
            var isAdminOrAll = string.IsNullOrWhiteSpace(dealerCode)
                || dealerCode.Trim().StartsWith("EMP", StringComparison.OrdinalIgnoreCase);

            return await Task.FromResult(
                _context.PartsInwards
                    .Where(p => (isAdminOrAll || p.DealerCode == dealerCode)
                             && p.IsAccepted == false
                             && p.IsDeleted != true
                             && (p.PartNo == null || !p.PartNo.Contains("EW")))
                    .ToList());
        }

        async Task<IEnumerable<PartsInward>> IPartInwardRepo.GetEbwPartInwardByDealerAsync(string dealerCode)
        {
            var isAdminOrAll = string.IsNullOrWhiteSpace(dealerCode)
                || dealerCode.Trim().StartsWith("EMP", StringComparison.OrdinalIgnoreCase);

            return await Task.FromResult(
                _context.PartsInwards
                    .Where(p => (isAdminOrAll || p.DealerCode == dealerCode)
                             && p.IsAccepted == false
                             && p.IsDeleted != true
                             && p.PartNo != null
                             && p.PartNo.Contains("EW"))
                    .ToList());
        }

        public async Task<PartsInward?> GetLatestByPartNoAsync(string partNo)
        {
            try
            {
                return await _context.PartsInwards
                    .Where(x => x.PartNo == partNo)
                    .OrderByDescending(x => x.InvoiceDate)
                    .FirstOrDefaultAsync();
            }
            catch { throw; }
        }

        async Task<bool> IPartInwardRepo.UpdateByInvoice(PartsInwardDetailsViewModel partsInwardDetailsViewModel)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var partsListByInvoice = await _context.PartsInwards
                    .Where(x => x.InvoiceNo == partsInwardDetailsViewModel.InvoiceNo)
                    .AsNoTracking()
                    .ToListAsync();

                if (!partsListByInvoice.Any())
                    return false;

                var inventoryList = partsListByInvoice
                    .GroupBy(x => x.PartNo)
                    .Select(g => new PartsInventory
                    {
                        TransId = Guid.NewGuid().ToString(),
                        ItemCode = g.Key,

                        VoucherNo = partsInwardDetailsViewModel.InvoiceNo,
                        TransType = "P",
                        BatchNo = "Batch 1",

                        BatchTransQty = g.Sum(x => x.ItemQty),

                        BatchOpeningQty = 0,
                        BatchClosingQty = 0,

                        TransDate = DateOnly.FromDateTime(DateTime.Now),

                        DealerLocation = partsInwardDetailsViewModel.selectedLocation,
                        VendorCode = g.First().DealerCode,

                        TotalRate = g.Sum(x => x.ItemRate * x.ItemQty),
                        PurchaseRate = g.First().ItemRate,

                        Potype = $"PARTS_INWARD:{partsInwardDetailsViewModel.POType}",
                        PostTransaction = 0,

                        CreatedBy = partsInwardDetailsViewModel.UpdatedBy,
                        CreatedDate = partsInwardDetailsViewModel.UpdatedDate
                    })
                    .ToList();

                foreach (var vehicle in inventoryList)
                {
                    await _partInventoryService.UpdateIncoming(vehicle);
                }

                var affectedRows = await _context.PartsInwards
                        .Where(x => x.InvoiceNo == partsInwardDetailsViewModel.InvoiceNo)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(x => x.IsAccepted, true)
                            .SetProperty(x => x.ReceiptDate, partsInwardDetailsViewModel.ReceiptDate)
                            .SetProperty(x => x.PrefixNo, partsInwardDetailsViewModel.PrefixNo)
                            .SetProperty(x => x.DocumentNo, partsInwardDetailsViewModel.DocumentNo)
                            .SetProperty(x => x.PartyName, partsInwardDetailsViewModel.PartyCode)
                            .SetProperty(x => x.SourceType, partsInwardDetailsViewModel.SourceType)
                            .SetProperty(x => x.UpdatedBy, partsInwardDetailsViewModel.UpdatedBy)
                            .SetProperty(x => x.UpdatedDate, partsInwardDetailsViewModel.UpdatedDate)
                        );

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return affectedRows > 0;
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                throw;
            }

        }

        public async Task<PartsInward> CreateFromDispatchAsync(DmsPartDispatch dispatch, string userId, bool isAccepted)
        {
            var inward = new PartsInward
            {
                InvoiceNo = dispatch.InvoiceNo,
                InvoiceDate = dispatch.InvoiceDate ?? DateTime.UtcNow,
                PartNo = dispatch.PartNo,
                ItemHsncode = dispatch.ItemHsncode,
                ItemRate = dispatch.ItemRate ?? 0,
                ItemMrp = dispatch.ItemMrp ?? 0,
                ItemQty = dispatch.ItemQty ?? 0,
                ItemDisc = dispatch.ItemDisc ?? 0,
                DiscountType = dispatch.DiscountType,
                Cgst = dispatch.Cgst ?? 0,
                Sgst = dispatch.Sgst ?? 0,
                Igst = dispatch.Igst ?? 0,
                LocCode = dispatch.LocCode,
                DealerCode = dispatch.DealerCode,
                IsAccepted = isAccepted,

                SourceType = "DMS",

                CreatedBy = userId,
                CreatedDate = DateTime.UtcNow
            };

            _context.PartsInwards.Add(inward);
            await _context.SaveChangesAsync();

            return inward;
        }

        async Task<object> IPartInwardRepo.PartsInward(PartsInwardViewModel partsInwardViewModel)
        {
            var exist = await _context.PartsInwards
                .FirstOrDefaultAsync(x =>
                    x.InvoiceNo == partsInwardViewModel.invoice_no &&
                    x.PartNo == partsInwardViewModel.part_no);

            if (exist != null)
            {
                return new
                {
                    Success = false,
                    Message = "Part No and Invoice No already exist. Duplicate entry."
                };
            }

            var isWorkshopLoc = await _context.LocationMasters
                .AnyAsync(l => l.Loccode == partsInwardViewModel.loc_code
                && l.Dealercode == partsInwardViewModel.dealer_code
                && l.Locareaidno == 2);

            if (!isWorkshopLoc)
            {
                return new
                {
                    Success = false,
                    Message = $"Location {partsInwardViewModel.loc_code} is not a workshop location for dealer {partsInwardViewModel.dealer_code}. Please send a workshop location code (e.g. {partsInwardViewModel.dealer_code}W1)."
                };
            }

            var entity = new PartsInward
            {
                DealerCode = partsInwardViewModel.dealer_code,
                LocCode = partsInwardViewModel.loc_code,
                InvoiceNo = partsInwardViewModel.invoice_no,
                PartNo = partsInwardViewModel.part_no,
                ItemQty = partsInwardViewModel.item_qty,
                ItemRate = partsInwardViewModel.item_rate,
                IsAccepted = false,   // NOTE — partsInwardViewModel.is_accepted exists on the incoming
                                      // payload but is never read here. Confirm with the ERP integration
                                      // owner whether this should flow through instead of always false.
                InvoiceDate = DateTime.ParseExact(partsInwardViewModel.invoice_date, "dd/MM/yyyy", CultureInfo.InvariantCulture),
                ItemIdno = partsInwardViewModel.item_idno,
                ItemHsncode = partsInwardViewModel.item_hsncode,
                ItemMrp = partsInwardViewModel.item_mrp,
                Sgst = partsInwardViewModel.sgst,
                Cgst = partsInwardViewModel.cgst,
                Igst = partsInwardViewModel.igst,
                ItemDisc = partsInwardViewModel.item_disc,
                DiscountType = partsInwardViewModel.discount_type,
                SourceType = "ERP",
                CreatedBy = "ERP_INTEGRATION",
                CreatedDate = DateTime.UtcNow
            };

            await _context.PartsInwards.AddAsync(entity);

            var result = await _context.SaveChangesAsync();

            return new
            {
                Success = result > 0,
                Message = result > 0 ? "Part inward saved successfully." : "Failed to save part inward."
            };
        }

        async Task<IEnumerable<PartsInward>> IPartInwardRepo.GetPendingPartInwardDetailByLocation(string locationCode)
        {
            return await _context.PartsInwards
                .AsNoTracking()
                .Where(x => x.LocCode == locationCode && x.IsAccepted == false && x.IsDeleted != true)
                .ToListAsync();
        }

        async Task<object> IPartInwardRepo.GetInwardPartDetailsByInvoiceNo(string invoiceNo)
        {
            if (string.IsNullOrWhiteSpace(invoiceNo))
                return null!;

            invoiceNo = invoiceNo.Trim();

            var partInwards = await (
                from pi in _context.PartsInwards

                join im in _context.ItemMasters
                    on pi.PartNo equals im.Itemcode into itemGroup

                from im in itemGroup.DefaultIfEmpty()

                where pi.InvoiceNo == invoiceNo

                let taxRate = pi.Igst > 0 ? pi.Igst : (pi.Cgst + pi.Sgst)
                let baseAmount = pi.ItemRate * pi.ItemQty

                select new
                {
                    pi.InvoiceDate,
                    pi.InvoiceNo,
                    pi.PartNo,
                    pi.ItemHsncode,
                    pi.ItemRate,

                    ItemAmount = baseAmount + (baseAmount * taxRate / 100m),

                    // FIXED: MRP comes from ItemMaster.Custprice (the master data
                    // rate, confirmed 709.00 for this part) — not from
                    // PartsInward.ItemMrp, which was showing 500.56, identical to
                    // ItemRate. That means the incoming payload's own "item_mrp"
                    // field is carrying the rate instead of the customer price for
                    // this transaction — a data-quality issue upstream of this
                    // query, not something this fix can correct at the source.
                    // Falls back to the stored pi.ItemMrp only if the part has no
                    // matching ItemMaster row at all (im is null via the left join).
                    ItemMrp = im != null ? im.Custprice : pi.ItemMrp,

                    pi.ItemQty,
                    pi.Sgst,
                    pi.Cgst,
                    pi.Igst,
                    pi.ItemDisc,
                    pi.DiscountType,
                    pi.LocCode,
                    pi.DealerCode,
                    pi.IsAccepted,
                    pi.DocumentNo,
                    pi.ReceiptDate,
                    pi.PartyName,
                    pi.SourceType,

                    Itemtype = im != null ? im.Itemtype.ToString() : null,
                    Itemname = im != null ? im.Itemname : null,
                    Itemdesc = im != null ? im.Itemdesc : null
                }
            ).ToListAsync();

            if (!partInwards.Any())
            {
                return null;
            }

            var firstPart = partInwards.First();
            var dealerCode = firstPart.DealerCode;

            var sequence = await _context.NumberSequences
                .FirstOrDefaultAsync(x =>
                    x.DealerCode == dealerCode &&
                    x.SequenceName == "part_inward");

            string? prefixNo = null;
            string? purchaseNo = null;

            if (sequence != null && !string.IsNullOrWhiteSpace(sequence.SequenceCode))
            {
                int digitCount = sequence.SequenceCode.Count(c => c == '#');
                string runningPlaceholder = new string('#', digitCount);
                int placeholderIndex = digitCount > 0
                    ? sequence.SequenceCode.IndexOf(runningPlaceholder)
                    : -1;

                string rawNo = sequence.NextNo.ToString();

                if (placeholderIndex >= 0)
                {
                    prefixNo = sequence.SequenceCode.Substring(0, placeholderIndex);
                    purchaseNo = rawNo;
                }
                else
                {
                    string formattedNo = sequence.NextNo.ToString().PadLeft(Math.Max(digitCount, 1), '0');
                    prefixNo = sequence.SequenceCode.Replace(runningPlaceholder, formattedNo);
                    purchaseNo = rawNo;
                }
            }

            return new
            {
                IsAccepted = firstPart.IsAccepted,
                DocumentNo = firstPart.DocumentNo,
                PrefixNo = prefixNo,
                PurchaseNo = purchaseNo,
                InvoiceDate = firstPart.InvoiceDate,
                LocationCode = firstPart.LocCode,
                InvoiceNo = firstPart.InvoiceNo,
                ReceiptDate = firstPart.ReceiptDate,
                PartyCode = firstPart.PartyName,

                SourceType = string.IsNullOrWhiteSpace(firstPart.SourceType)
                    ? "DMS"
                    : firstPart.SourceType,

                PartInwards = partInwards
            };
        }

        async Task<object> IPartInwardRepo.GetPartsInwardDetailsByDealer(int pageIndex, int pageSize, DateTime fromDate, DateTime toDate, string? dealerCode)
        {
            var query = from p in _context.PartsInwards
                        join l in _context.LedgerMasters
                            on p.PartyName equals l.LedgerCode into ledgerGroup
                        from l in ledgerGroup.DefaultIfEmpty()

                        join lm in _context.LocationMasters
                            on p.LocCode equals lm.Loccode into locationGroup
                        from lm in locationGroup.DefaultIfEmpty()
                        select new
                        {
                            Part = p,
                            PartyName = l.LedgerName,
                            lm.Locname
                        };

            if (!string.IsNullOrWhiteSpace(dealerCode))
            {
                query = query.Where(x => x.Part.DealerCode == dealerCode);
            }

            query = query.Where(x => x.Part.InvoiceDate >= fromDate.Date && x.Part.InvoiceDate <= toDate.Date);

            var result = await query
                .GroupBy(x => new
                {
                    x.Part.InvoiceNo,
                    x.Part.InvoiceDate,
                    x.Part.DealerCode,
                    x.PartyName,
                })
                .Select(g => new
                {
                    g.Key.InvoiceNo,
                    g.Key.InvoiceDate,
                    g.Key.DealerCode,
                    g.Key.PartyName,

                    LocationCode = g.First().Part.LocCode,
                    LocationName = g.First().Locname,

                    TotalQty = g.Sum(x => x.Part.ItemQty),
                    TotalAmount = g.Sum(x => x.Part.ItemQty * x.Part.ItemRate),

                    TotalItems = g.Count(),

                    CreatedDate = g.Max(x => x.Part.CreatedDate),
                    CreatedBy = g.Max(x => x.Part.CreatedBy),

                    IsAccepted = g.All(x => x.Part.IsAccepted.Value == true) ? "Received" : "Pending",

                    GST = g.First().Part.Igst == 0m
                        ? g.First().Part.Cgst + g.First().Part.Sgst
                        : g.First().Part.Igst
                })
                .OrderBy(x => x.InvoiceDate)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var invoiceNos = result
                .Select(x => x.InvoiceNo)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            var invoiceParts = invoiceNos.Any()
                ? await _context.PartsInwards
                    .Where(p => invoiceNos.Contains(p.InvoiceNo!) && p.PartNo != null)
                    .Select(p => new { p.InvoiceNo, p.PartNo, p.InvoiceDate })
                    .ToListAsync()
                : new[] { new { InvoiceNo = (string?)null, PartNo = (string?)null, InvoiceDate = DateTime.MinValue } }.Take(0).ToList();

            var allPartNos = invoiceParts
                .Where(x => !string.IsNullOrWhiteSpace(x.PartNo))
                .Select(x => x.PartNo!.Trim())
                .Distinct()
                .ToList();

            var soldCounterParts = allPartNos.Any()
                ? await _context.CounterBillDetails
                    .Where(cb => cb.PartCode != null && allPartNos.Contains(cb.PartCode))
                    .Select(cb => new { cb.PartCode, CreatedDate = (DateTime?)cb.CreatedDate })
                    .ToListAsync()
                : new[] { new { PartCode = (string?)null, CreatedDate = (DateTime?)null } }.Take(0).ToList();

            var matchedItemIds = allPartNos.Any()
                ? await _context.ItemMasters
                    .Where(im => im.Itemcode != null && allPartNos.Contains(im.Itemcode) && im.Rrgitemidno > 0)
                    .Select(im => new { im.Itemcode, ItemId = im.Rrgitemidno })
                    .ToListAsync()
                : new[] { new { Itemcode = (string?)null, ItemId = 0 } }.Take(0).ToList();

            var allItemIds = matchedItemIds.Select(x => x.ItemId).Distinct().ToList();

            var usedRepairItemIds = allItemIds.Any()
                ? await _context.RepairBillDetails
                    .Where(rb => rb.PartItemId != null && allItemIds.Contains(rb.PartItemId.Value))
                    .Select(rb => rb.PartItemId!.Value)
                    .Distinct()
                    .ToListAsync()
                : new List<int>();

            var usedRepairPartCodes = matchedItemIds
                .Where(m => usedRepairItemIds.Contains(m.ItemId))
                .Select(m => m.Itemcode!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var data = result.Select((x, index) =>
            {
                var partsForInvoice = invoiceParts.Where(p => p.InvoiceNo == x.InvoiceNo).ToList();
                var isSold = partsForInvoice.Any(p =>
                    soldCounterParts.Any(cb =>
                        string.Equals(cb.PartCode, p.PartNo, StringComparison.OrdinalIgnoreCase) &&
                        (cb.CreatedDate == null || cb.CreatedDate >= p.InvoiceDate))
                    || (!string.IsNullOrWhiteSpace(p.PartNo) && usedRepairPartCodes.Contains(p.PartNo!)));

                return new
                {
                    SrNo = ((pageIndex - 1) * pageSize) + index + 1,

                    x.InvoiceNo,
                    x.InvoiceDate,
                    x.DealerCode,
                    x.PartyName,
                    x.LocationCode,
                    x.LocationName,

                    x.TotalItems,
                    x.TotalQty,
                    x.TotalAmount,

                    x.IsAccepted,
                    x.CreatedDate,
                    x.CreatedBy,

                    x.GST,

                    IsSold = isSold
                };
            });

            return data;
        }

        async Task<IEnumerable<object>> IPartInwardRepo.GetPartInwardExcelByDealer(DateTime fromDate, DateTime toDate, string? dealerCode)
        {
            var query = from p in _context.PartsInwards

                        join l in _context.LedgerMasters
                            on p.PartyName equals l.LedgerCode into ledgerGroup
                        from l in ledgerGroup.DefaultIfEmpty()

                        join lm in _context.LocationMasters
                            on p.LocCode equals lm.Loccode into locationGroup
                        from lm in locationGroup.DefaultIfEmpty()
                        select new
                        {
                            Part = p,
                            PartyName = l.LedgerName,
                            lm.Locname
                        };

            if (!string.IsNullOrWhiteSpace(dealerCode))
            {
                query = query.Where(x => x.Part.DealerCode == dealerCode);
            }

            query = query.Where(x => x.Part.InvoiceDate >= fromDate.Date && x.Part.InvoiceDate <= toDate.Date);

            var result = await query
                .GroupBy(x => new
                {
                    x.Part.InvoiceNo,
                    x.Part.InvoiceDate,
                    x.Part.DealerCode,
                    x.PartyName,
                })
                .Select(g => new
                {
                    g.Key.InvoiceNo,
                    g.Key.InvoiceDate,
                    g.Key.DealerCode,
                    g.Key.PartyName,

                    LocationCode = g.First().Part.LocCode,
                    LocationName = g.First().Locname,

                    TotalQty = g.Sum(x => x.Part.ItemQty),
                    TotalAmount = g.Sum(x => x.Part.ItemQty * x.Part.ItemRate),

                    TotalItems = g.Count(),

                    CreatedDate = g.Max(x => x.Part.CreatedDate),
                    CreatedBy = g.Max(x => x.Part.CreatedBy),

                    IsAccepted = g.All(x => x.Part.IsAccepted.Value == true) ? "Received" : "Pending",

                    GST = g.First().Part.Igst == 0m
                        ? g.First().Part.Cgst + g.First().Part.Sgst
                        : g.First().Part.Igst
                })
                .OrderBy(x => x.InvoiceDate)
                .ToListAsync();

            var data = result.Select((x, index) => new
            {
                x.InvoiceNo,
                x.InvoiceDate,
                x.DealerCode,
                x.PartyName,
                x.LocationCode,
                x.LocationName,

                x.TotalItems,
                x.TotalQty,
                x.TotalAmount,

                x.IsAccepted,
                x.CreatedDate,
                x.CreatedBy,

                x.GST
            });

            return data;
        }


        //public async Task<object> DeleteInvoiceAsync(string invoiceNo, string userId)
        //{
        //    invoiceNo = invoiceNo.Trim();

        //    var invoiceRows = await _context.PartsInwards
        //        .Where(x => x.InvoiceNo == invoiceNo)
        //        .ToListAsync();

        //    if (!invoiceRows.Any())
        //    {
        //        return new
        //        {
        //            valid = false,
        //            description = $"Invoice '{invoiceNo}' not found in Parts Inward."
        //        };
        //    }

        //    var partNos = invoiceRows
        //        .Where(x => !string.IsNullOrWhiteSpace(x.PartNo))
        //        .Select(x => x.PartNo!.Trim())
        //        .Distinct()
        //        .ToList();

        //    var minInvoiceDate = invoiceRows.Min(x => x.InvoiceDate);

        //    bool soldInCounterBill = partNos.Any() && await _context.CounterBillDetails
        //        .AnyAsync(cb => cb.PartCode != null
        //                     && partNos.Contains(cb.PartCode)
        //                     && (cb.CreatedDate == null || cb.CreatedDate >= minInvoiceDate));

        //    var matchedItemIds = await _context.ItemMasters
        //        .Where(im => im.Itemcode != null && partNos.Contains(im.Itemcode))
        //        .Select(im => im.Rrgitemidno)
        //        .Where(id => id != null && id > 0)
        //        .Distinct()
        //        .ToListAsync();

        //    bool usedInRepairBill = matchedItemIds.Any() && await _context.RepairBillDetails
        //        .AnyAsync(rb => rb.PartItemId != null && matchedItemIds.Contains(rb.PartItemId.Value));

        //    if (soldInCounterBill || usedInRepairBill)
        //    {
        //        return new
        //        {
        //            valid = false,
        //            description = "Part already sold for this invoice. Cannot delete."
        //        };
        //    }

        //    await _context.PartsInwards
        //        .Where(x => x.InvoiceNo == invoiceNo)
        //        .ExecuteUpdateAsync(setters => setters
        //            .SetProperty(x => x.IsAccepted, false)
        //            .SetProperty(x => x.ReceiptDate, (DateTime?)null)
        //            .SetProperty(x => x.PrefixNo, (string?)null)
        //            .SetProperty(x => x.DocumentNo, (string?)null)
        //            .SetProperty(x => x.UpdatedBy, userId)
        //            .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
        //        );

        //    return new
        //    {
        //        valid = true,
        //        description = $"Invoice '{invoiceNo}' reverted successfully and moved back to Part Invoice notifications."
        //    };
        //}

        //public async Task<object> DeleteSelectedInvoicesAsync(List<string> invoiceNos, string userId, bool fromNotification = false)
        //{
        //    var selectedInvoices = (invoiceNos ?? new List<string>())
        //        .Where(x => !string.IsNullOrWhiteSpace(x))
        //        .Select(x => x.Trim())
        //        .Distinct(StringComparer.OrdinalIgnoreCase)
        //        .ToList();

        //    if (!selectedInvoices.Any())
        //    {
        //        return new { valid = false, description = "Please select at least one invoice to delete." };
        //    }

        //    var invoiceRows = await _context.PartsInwards
        //        .Where(x => selectedInvoices.Contains(x.InvoiceNo!))
        //        .ToListAsync();

        //    if (!invoiceRows.Any())
        //    {
        //        return new { valid = false, description = "Selected invoice(s) not found in Parts Inward." };
        //    }

        //    var partNos = invoiceRows
        //        .Where(x => !string.IsNullOrWhiteSpace(x.PartNo))
        //        .Select(x => x.PartNo!.Trim())
        //        .Distinct()
        //        .ToList();

        //    var minInvoiceDate = invoiceRows.Min(x => x.InvoiceDate);

        //    bool soldInCounterBill = partNos.Any() && await _context.CounterBillDetails
        //        .AnyAsync(cb => cb.PartCode != null
        //                     && partNos.Contains(cb.PartCode)
        //                     && (cb.CreatedDate == null || cb.CreatedDate >= minInvoiceDate));

        //    var matchedItemIds = await _context.ItemMasters
        //        .Where(im => im.Itemcode != null && partNos.Contains(im.Itemcode) && im.Rrgitemidno > 0)
        //        .Select(im => im.Rrgitemidno)
        //        .Distinct()
        //        .ToListAsync();

        //    bool usedInRepairBill = matchedItemIds.Any() && await _context.RepairBillDetails
        //        .AnyAsync(rb => rb.PartItemId != null && matchedItemIds.Contains(rb.PartItemId.Value));

        //    if (soldInCounterBill || usedInRepairBill)
        //    {
        //        return new
        //        {
        //            valid = false,
        //            description = "Part already sold for this invoice. Cannot delete."
        //        };
        //    }

        //    //if (fromNotification)
        //    //{
        //    //    var deletedCount = await _context.PartsInwards
        //    //        .Where(x => selectedInvoices.Contains(x.InvoiceNo!))
        //    //        .ExecuteDeleteAsync();

        //    //    return new
        //    //    {
        //    //        valid = true,
        //    //        description = $"{selectedInvoices.Count} invoice(s) deleted permanently from DB ({deletedCount} record(s) removed)."
        //    //    };
        //    //}

        //    //await _context.PartsInwards
        //    //    .Where(x => selectedInvoices.Contains(x.InvoiceNo!))
        //    //    .ExecuteUpdateAsync(setters => setters
        //    //        .SetProperty(x => x.IsAccepted, false)
        //    //        .SetProperty(x => x.ReceiptDate, (DateTime?)null)
        //    //        .SetProperty(x => x.PrefixNo, (string?)null)
        //    //        .SetProperty(x => x.DocumentNo, (string?)null)
        //    //        .SetProperty(x => x.UpdatedBy, userId)
        //    //        .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
        //    //    );

        //    //return new
        //    //{
        //    //    valid = true,
        //    //    description = $"{selectedInvoices.Count} invoice(s) moved to Part Invoice notification for final delete."
        //    //};

        //    if (fromNotification)
        //    {
        //        var rowsToDelete = await _context.PartsInwards
        //            .Where(x => selectedInvoices.Contains(x.InvoiceNo!) && x.IsDeleted != true)
        //            .AsNoTracking()
        //            .ToListAsync();

        //        if (!rowsToDelete.Any())
        //        {
        //            return new
        //            {
        //                valid = false,
        //                description = "Selected invoice(s) already deleted or not found."
        //            };
        //        }

        //        var moduleType = rowsToDelete.Any(r =>
        //                !string.IsNullOrWhiteSpace(r.PartNo) &&
        //                r.PartNo.Contains("EW", StringComparison.OrdinalIgnoreCase))
        //            ? "Part EBW"
        //            : "Part Invoice";

        //        await DeletedInvoiceAuditHelper.LogDeletedAsync(
        //            _context,
        //            moduleType: moduleType,
        //            rows: rowsToDelete,
        //            deletedBy: userId,
        //            deletedFrom: "Notification"
        //        );

        //        var updatedCount = await _context.PartsInwards
        //            .Where(x => selectedInvoices.Contains(x.InvoiceNo!) && x.IsDeleted != true)
        //            .ExecuteUpdateAsync(setters => setters
        //                .SetProperty(x => x.IsDeleted, true)
        //                .SetProperty(x => x.UpdatedBy, userId)
        //                .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
        //            );

        //        return new
        //        {
        //            valid = true,
        //            description = $"{selectedInvoices.Count} invoice(s) marked deleted ({updatedCount} record(s) hidden)."
        //        };
        //    }

        //    await DeletedInvoiceAuditHelper.LogDeletedAsync(
        //        _context,
        //        moduleType: "Part Invoice",
        //        rows: invoiceRows,
        //        deletedBy: userId,
        //        deletedFrom: "Inward Grid"
        //    );

        //    await _context.PartsInwards
        //        .Where(x => selectedInvoices.Contains(x.InvoiceNo!))
        //        .ExecuteUpdateAsync(setters => setters
        //            .SetProperty(x => x.IsAccepted, false)
        //            .SetProperty(x => x.ReceiptDate, (DateTime?)null)
        //            .SetProperty(x => x.PrefixNo, (string?)null)
        //            .SetProperty(x => x.DocumentNo, (string?)null)
        //            .SetProperty(x => x.UpdatedBy, userId)
        //            .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
        //        );

        //    return new
        //    {
        //        valid = true,
        //        description = $"{selectedInvoices.Count} invoice(s) moved to Part Invoice notification for final delete."
        //    };
        //}


        public async Task<object> DeleteSelectedInvoicesAsync(List<string> invoiceNos, string userId, bool fromNotification = false)
        {
            var selectedInvoices = (invoiceNos ?? new List<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!selectedInvoices.Any())
            {
                return new { valid = false, description = "Please select at least one invoice to delete." };
            }

            var invoiceRows = await _context.PartsInwards
                .Where(x => x.InvoiceNo != null && selectedInvoices.Contains(x.InvoiceNo) && x.IsDeleted != true)
                .ToListAsync();

            if (!invoiceRows.Any())
            {
                return new { valid = false, description = "Selected invoice(s) not found or already deleted in Parts Inward." };
            }

            var partNos = invoiceRows
                .Where(x => !string.IsNullOrWhiteSpace(x.PartNo))
                .Select(x => x.PartNo!.Trim())
                .Distinct()
                .ToList();

            var minInvoiceDate = invoiceRows.Min(x => x.InvoiceDate);

            bool soldInCounterBill = partNos.Any() && await _context.CounterBillDetails
                .AnyAsync(cb => cb.PartCode != null
                             && partNos.Contains(cb.PartCode)
                             && (cb.CreatedDate == null || cb.CreatedDate >= minInvoiceDate));

            var matchedItemIds = await _context.ItemMasters
                .Where(im => im.Itemcode != null && partNos.Contains(im.Itemcode) && im.Rrgitemidno > 0)
                .Select(im => im.Rrgitemidno)
                .Distinct()
                .ToListAsync();

            bool usedInRepairBill = matchedItemIds.Any() && await _context.RepairBillDetails
                .AnyAsync(rb => rb.PartItemId != null && matchedItemIds.Contains(rb.PartItemId.Value));

            if (soldInCounterBill || usedInRepairBill)
            {
                return new
                {
                    valid = false,
                    description = "Part already sold for this invoice. Cannot delete."
                };
            }

            if (fromNotification)
            {
                var rowsToDelete = invoiceRows
                    .AsQueryable()
                    .ToList();

                var moduleType = rowsToDelete.Any(r =>
                        !string.IsNullOrWhiteSpace(r.PartNo) &&
                        r.PartNo.Contains("EW", StringComparison.OrdinalIgnoreCase))
                    ? "Part EBW"
                    : "Part Invoice";

                await DeletedInvoiceAuditHelper.LogDeletedAsync(
                    _context,
                    moduleType: moduleType,
                    rows: rowsToDelete,
                    deletedBy: userId,
                    deletedFrom: "Notification"
                );

                var updatedCount = await _context.PartsInwards
                    .Where(x => x.InvoiceNo != null && selectedInvoices.Contains(x.InvoiceNo) && x.IsDeleted != true)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.IsDeleted, true)
                        .SetProperty(x => x.UpdatedBy, userId)
                        .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
                    );

                return new
                {
                    valid = true,
                    description = $"{selectedInvoices.Count} invoice(s) marked deleted ({updatedCount} record(s) hidden)."
                };
            }

            await _context.PartsInwards
                .Where(x => x.InvoiceNo != null && selectedInvoices.Contains(x.InvoiceNo) && x.IsDeleted != true)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsAccepted, false)
                    .SetProperty(x => x.ReceiptDate, (DateTime?)null)
                    .SetProperty(x => x.PrefixNo, (string?)null)
                    .SetProperty(x => x.DocumentNo, (string?)null)
                    .SetProperty(x => x.UpdatedBy, userId)
                    .SetProperty(x => x.UpdatedDate, DateTime.UtcNow)
                );

            return new
            {
                valid = true,
                description = $"{selectedInvoices.Count} invoice(s) moved to Part Invoice notification for final delete."
            };
        }
    }

}