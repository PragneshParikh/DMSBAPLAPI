using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.WarrantyOrderRepo
{
    public class WarrantyOrderRepo : IWarrantyOrderRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly JobCardScannerDbContext _jobCardScannerContext;

        public WarrantyOrderRepo(BapldmsvadContext context, JobCardScannerDbContext jobCardScannerContext)
        {
            _context = context;
            _jobCardScannerContext = jobCardScannerContext;
        }

        public async Task<int> InsertWarrantyOrder(WarrantyOrderViewModel model, string userId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var header = new WarrantyOrder
                {
                    DealerCode = model.DealerCode,
                    DateFrom = model.DateFrom!.Value,
                    DateTo = model.DateTo!.Value,
                    BatchNo = model.BatchNo!,
                    BatchDate = model.BatchDate!.Value,
                    OrderNo = model.OrderNo!,
                    OrderDate = model.OrderDate!.Value,
                    Location = model.Location!,
                    ClaimType = model.ClaimType!,
                    SupplierId = model.SupplierId!.Value,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now,
                    IsActive = true,
                    IsApproved = model.IsApproved
                };

                _context.WarrantyOrders.Add(header);
                await _context.SaveChangesAsync();

                if (model.WarrantyClaimIds != null && model.WarrantyClaimIds.Any())
                {
                    var details = model.WarrantyClaimIds.Select(claimId => new WarrantyOrderDetail
                    {
                        WarrantyOrderHeaderId = header.Id,
                        WarrantyJcclaimId = claimId,
                        IsApproved = model.ClaimApprovals?.FirstOrDefault(a => a.ClaimId == claimId)?.IsApproved ?? false,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now
                    }).ToList();

                    _context.WarrantyOrderDetails.AddRange(details);
                    await _context.SaveChangesAsync();

                    foreach (var claimId in model.WarrantyClaimIds)
                    {
                        List<int>? approvedDetailIds = null;
                        if (model.Claims != null)
                        {
                            var claimModel = model.Claims.FirstOrDefault(c => c.Id == claimId);
                            if (claimModel?.Details != null)
                            {
                                approvedDetailIds = claimModel.Details
                                    .Where(d => d.IsApproved)
                                    .Select(d => d.Id)
                                    .ToList();
                            }
                        }

                        await SnapshotClaimGridRows(header.Id, claimId, approvedDetailIds, userId);
                    }
                    await _context.SaveChangesAsync();
                }

                await transaction.CommitAsync();
                return header.Id;
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<bool> UpdateWarrantyOrder(WarrantyOrderViewModel model, string userId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var header = await _context.WarrantyOrders
                    .Include(x => x.WarrantyOrderDetails)
                    .FirstOrDefaultAsync(x => x.Id == model.Id && x.IsActive);

                if (header == null)
                    return false;

                // Update Warranty Order Header
                header.DateFrom = model.DateFrom!.Value;
                header.DateTo = model.DateTo!.Value;
                header.BatchNo = model.BatchNo!;
                header.BatchDate = model.BatchDate!.Value;
                header.OrderNo = model.OrderNo!;
                header.OrderDate = model.OrderDate!.Value;
                header.Location = model.Location!;
                header.ClaimType = model.ClaimType!;
                header.SupplierId = model.SupplierId!.Value;
                header.IsApproved = model.IsApproved;
                header.UpdatedBy = userId;
                header.UpdatedDate = DateTime.Now;

                // ---------------------------------------------------------
                // Update WarrantyOrderDetails
                // ---------------------------------------------------------
                _context.WarrantyOrderDetails.RemoveRange(header.WarrantyOrderDetails);

                if (model.WarrantyClaimIds != null && model.WarrantyClaimIds.Any())
                {
                    var newDetails = model.WarrantyClaimIds
                        .Select(claimId => new WarrantyOrderDetail
                        {
                            WarrantyOrderHeaderId = header.Id,
                            WarrantyJcclaimId = claimId,
                            IsApproved = model.ClaimApprovals?
                                .FirstOrDefault(a => a.ClaimId == claimId)?
                                .IsApproved ?? false,
                            CreatedBy = userId,
                            CreatedDate = DateTime.Now
                        })
                        .ToList();

                    await _context.WarrantyOrderDetails.AddRangeAsync(newDetails);
                    await _context.SaveChangesAsync();

                    // -----------------------------------------------------
                    // IMPORTANT:
                    // Do NOT RemoveRange() existing WarrantyOrderGridDetails
                    // because PackingSlipDetails may reference them.
                    // -----------------------------------------------------

                    var existingGridRows = await _context.WarrantyOrderGridDetails
                        .Where(g => g.WarrantyOrderHeaderId == header.Id)
                        .ToListAsync();

                    // Claims currently selected in the update
                    var selectedClaimIds = model.WarrantyClaimIds
                        .Distinct()
                        .ToHashSet();

                    // Delete only grid rows belonging to claims
                    // that are no longer part of the order AND are
                    // not referenced by a packing slip.
                    foreach (var existingRow in existingGridRows)
                    {
                        if (!selectedClaimIds.Contains(existingRow.WarrantyJcclaimId))
                        {
                            var isUsedInPackingSlip =
                                await _context.WarrantyPackingSlipDetails
                                    .AnyAsync(x =>
                                        x.WarrantyOrderGridDetailId == existingRow.Id);

                            if (!isUsedInPackingSlip)
                            {
                                _context.WarrantyOrderGridDetails.Remove(existingRow);
                            }
                        }
                    }

                    await _context.SaveChangesAsync();

                    // -----------------------------------------------------
                    // Snapshot only claims that are not already present.
                    // This prevents unnecessary delete/recreate operations.
                    // -----------------------------------------------------
                    foreach (var claimId in selectedClaimIds)
                    {
                        var claimAlreadyExists = existingGridRows
                            .Any(g => g.WarrantyJcclaimId == claimId);

                        if (!claimAlreadyExists)
                        {
                            List<int>? approvedDetailIds = null;
                            if (model.Claims != null)
                            {
                                var claimModel = model.Claims.FirstOrDefault(c => c.Id == claimId);
                                if (claimModel?.Details != null)
                                {
                                    approvedDetailIds = claimModel.Details
                                        .Where(d => d.IsApproved)
                                        .Select(d => d.Id)
                                        .ToList();
                                }
                            }

                            await SnapshotClaimGridRows(
                                header.Id,
                                claimId,
                                approvedDetailIds,
                                userId);
                        }
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return true;
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        //public async Task<bool> UpdateWarrantyOrder(WarrantyOrderViewModel model, string userId)
        //{
        //    using var transaction = await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        var header = await _context.WarrantyOrders
        //            .Include(x => x.WarrantyOrderDetails)
        //            .FirstOrDefaultAsync(x => x.Id == model.Id && x.IsActive);

        //        if (header == null)
        //            return false;

        //        header.DateFrom = model.DateFrom!.Value;
        //        header.DateTo = model.DateTo!.Value;
        //        header.BatchNo = model.BatchNo!;
        //        header.BatchDate = model.BatchDate!.Value;
        //        header.OrderNo = model.OrderNo!;
        //        header.OrderDate = model.OrderDate!.Value;
        //        header.Location = model.Location!;
        //        header.ClaimType = model.ClaimType!;
        //        header.SupplierId = model.SupplierId!.Value;
        //        header.IsApproved = model.IsApproved;
        //        header.UpdatedBy = userId;
        //        header.UpdatedDate = DateTime.Now;
        //        _context.WarrantyOrderDetails.RemoveRange(header.WarrantyOrderDetails);
        //        var oldGridRows = await _context.WarrantyOrderGridDetails
        //            .Where(g => g.WarrantyOrderHeaderId == header.Id)
        //            .ToListAsync();
        //        _context.WarrantyOrderGridDetails.RemoveRange(oldGridRows);

        //        if (model.WarrantyClaimIds != null && model.WarrantyClaimIds.Any())
        //        {
        //            var newDetails = model.WarrantyClaimIds.Select(claimId => new WarrantyOrderDetail
        //            {
        //                WarrantyOrderHeaderId = header.Id,
        //                WarrantyJcclaimId = claimId,
        //                IsApproved = model.ClaimApprovals?.FirstOrDefault(a => a.ClaimId == claimId)?.IsApproved ?? false,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now
        //            }).ToList();

        //            await _context.WarrantyOrderDetails.AddRangeAsync(newDetails);
        //            await _context.SaveChangesAsync();

        //            foreach (var claimId in model.WarrantyClaimIds)
        //            {
        //                await SnapshotClaimGridRows(header.Id, claimId, userId);
        //            }
        //        }

        //        await _context.SaveChangesAsync();
        //        await transaction.CommitAsync();
        //        return true;
        //    }
        //    catch (Exception)
        //    {
        //        await transaction.RollbackAsync();
        //        throw;
        //    }
        //}

        //public async Task<bool> DeleteWarrantyOrder(int id, string userId)
        //{
        //    var header = await _context.WarrantyOrders
        //        .FirstOrDefaultAsync(x => x.Id == id && x.IsActive);

        //    if (header == null)
        //        return false;
        //    header.IsActive = false;
        //    header.UpdatedBy = userId;
        //    header.UpdatedDate = DateTime.Now;

        //    await _context.SaveChangesAsync();
        //    return true;
        //}

        public async Task<bool> DeleteWarrantyOrder(int id, string userId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var header = await _context.WarrantyOrders
                    .FirstOrDefaultAsync(x => x.Id == id && x.IsActive);

                if (header == null)
                {
                    await transaction.RollbackAsync();
                    return false;
                }

                // Invoice madhe already jodlela asel tar delete karu naye
                var usedInInvoice = await _context.WarrantyInvoiceDetails
                    .AnyAsync(d => d.WarrantyOrderHeaderId == id &&
                        _context.WarrantyInvoices.Any(i => i.Id == d.WarrantyInvoiceHeaderId && i.IsActive));
                if (usedInInvoice)
                    throw new InvalidOperationException("This order is already used in a Warranty Invoice.");

                // Packing slip madhe vaparlela grid rows kaadhu naye
                var gridRows = await _context.WarrantyOrderGridDetails
                    .Where(g => g.WarrantyOrderHeaderId == id)
                    .ToListAsync();

                var gridIds = gridRows.Select(g => g.Id).ToList();
                var usedInPacking = await _context.WarrantyPackingSlipDetails
                    .AnyAsync(p => gridIds.Contains(p.WarrantyOrderGridDetailId));
                if (usedInPacking)
                    throw new InvalidOperationException("This order is already used in a Packing Slip.");

                // Links saaf kar, mhanje claim parat "available" hoto
                var links = await _context.WarrantyOrderDetails
                    .Where(d => d.WarrantyOrderHeaderId == id)
                    .ToListAsync();
                _context.WarrantyOrderDetails.RemoveRange(links);
                _context.WarrantyOrderGridDetails.RemoveRange(gridRows);

                header.IsActive = false;
                header.UpdatedBy = userId;
                header.UpdatedDate = DateTime.Now;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        //public async Task<WarrantyOrderViewModel?> GetWarrantyOrderById(int id)
        //{
        //    var header = await _context.WarrantyOrders
        //        .Include(x => x.WarrantyOrderDetails)
        //        .FirstOrDefaultAsync(x => x.Id == id);

        //    if (header == null)
        //        return null;
        //    var gridRows = await _context.WarrantyOrderGridDetails
        //        .Where(g => g.WarrantyOrderHeaderId == id)
        //        .ToListAsync();
        //    var approvalByClaimId = header.WarrantyOrderDetails
        //        .ToDictionary(d => d.WarrantyJcclaimId, d => d.IsApproved);

        //    var claims = gridRows
        //        .GroupBy(g => g.WarrantyJcclaimId)
        //        .Select(grp =>
        //        {
        //            var first = grp.First();
        //            return new WarrantyJCClaimFullViewModel
        //            {
        //                Id = grp.Key,
        //                ClaimPrefix = first.ClaimNo,
        //                ClaimNo = null,
        //                ClaimDate = first.ClaimDate,
        //                JobCardNo = first.JobCardNo,
        //                JobCardDate = first.JobCardDate,
        //                InvoiceNo = first.InvoiceNo,
        //                InvoiceDate = first.InvoiceDate,
        //                ServiceHead = first.ServiceHead,
        //                Kms = first.Kms,
        //                LocationName = first.LocationName,
        //                ChassisNo = first.ChassisNo,
        //                MotorNo = first.MotorNo,
        //                PartyName = first.PartyName,
        //                IsApproved = approvalByClaimId.TryGetValue(grp.Key, out var approved) && approved,
        //                Details = grp
        //                    .Where(g => g.ItemType != null) 
        //                    .Select(g => new WarrantyJCClaimDetailLineViewModel
        //                    {
        //                        ItemType = g.ItemType,
        //                        PartCode = g.PartCode,
        //                        PartName = g.PartName,
        //                        PartDescription = g.PartDescription,
        //                        LabourCode = g.LabourCode,
        //                        LabourDescription = g.LabourDescription,
        //                        Quantity = g.Quantity ?? 0,
        //                        CgstPercent = g.CgstPercent ?? 0,
        //                        CgstAmount = g.CgstAmount ?? 0,
        //                        SgstPercent = g.SgstPercent ?? 0,
        //                        SgstAmount = g.SgstAmount ?? 0,
        //                        IgstPercent = g.IgstPercent ?? 0,
        //                        IgstAmount = g.IgstAmount ?? 0,
        //                        TotalAmount = g.TotalAmount ?? 0,
        //                        Mrp = g.Mrp,
        //                        Rate = g.Mrp
        //                    }).ToList()
        //            };
        //        })
        //        .ToList();

        //    var headerLocationName = !string.IsNullOrWhiteSpace(header.Location)
        //        ? await _context.LocationMasters
        //            .Where(l => l.Loccode == header.Location)
        //            .Select(l => l.Locname)
        //            .FirstOrDefaultAsync()
        //        : null;

        //    return new WarrantyOrderViewModel
        //    {
        //        Id = header.Id,
        //        DealerCode = header.DealerCode,
        //        DateFrom = header.DateFrom,
        //        DateTo = header.DateTo,
        //        BatchNo = header.BatchNo,
        //        BatchDate = header.BatchDate,
        //        OrderNo = header.OrderNo,
        //        OrderDate = header.OrderDate,
        //        Location = header.Location,
        //        LocationName = headerLocationName,
        //        ClaimType = header.ClaimType,
        //        SupplierId = header.SupplierId,
        //        IsApproved = header.IsApproved,
        //        IsActive = header.IsActive,
        //        WarrantyClaimIds = header.WarrantyOrderDetails.Select(d => d.WarrantyJcclaimId).ToList(),
        //        Claims = claims
        //    };
        //}
        public async Task<WarrantyOrderViewModel?> GetWarrantyOrderById(int id)
        {
            var header = await _context.WarrantyOrders
                .Include(x => x.WarrantyOrderDetails)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (header == null)
                return null;

            var gridRows = await _context.WarrantyOrderGridDetails
                .Where(g => g.WarrantyOrderHeaderId == id)
                .ToListAsync();

            var claimIds = gridRows.Select(g => g.WarrantyJcclaimId).Distinct().ToList();
            var recordTypeByClaimId = await (
                from claim in _context.WarrantyJcclaims
                join bill in _context.RepairBillHeaders
                    on claim.RepairBillHeaderId equals bill.Id into bills
                from bill in bills.DefaultIfEmpty()
                join ffirHeader in _context.Ffirheaders
                    on claim.Ffirid equals ffirHeader.Id into ffirHeaders
                from ffirHeader in ffirHeaders.DefaultIfEmpty()
                where claimIds.Contains(claim.Id)
                select new
                {
                    claim.Id,
                    RecordType = (bill != null
                            && (bill.B2BJobCardId.HasValue
                                || (bill.B2BJobCardNumber != null && bill.B2BJobCardNumber != "")))
                        || (ffirHeader != null && ffirHeader.B2BJobCardId.HasValue)
                        ? "B2B"
                        : "B2C"
                })
                .ToDictionaryAsync(x => x.Id, x => x.RecordType);

           
            var approvalByClaimId = header.WarrantyOrderDetails
                .ToDictionary(d => d.WarrantyJcclaimId, d => d.IsApproved);

            var claims = gridRows
                .GroupBy(g => g.WarrantyJcclaimId)
                .Select(grp =>
                {
                    var first = grp.First();
                    return new WarrantyJCClaimFullViewModel
                    {
                        Id = grp.Key,
                        ClaimPrefix = first.ClaimNo,
                        ClaimNo = null,
                        ClaimDate = first.ClaimDate,
                        JobCardNo = first.JobCardNo,
                        JobCardDate = first.JobCardDate,
                        RecordType = recordTypeByClaimId.TryGetValue(grp.Key, out var recordType) ? recordType : null,
                        InvoiceNo = first.InvoiceNo,
                        InvoiceDate = first.InvoiceDate,
                        ServiceHead = first.ServiceHead,
                        Kms = first.Kms,
                        LocationName = first.LocationName,
                        ChassisNo = first.ChassisNo,
                        MotorNo = first.MotorNo,
                        PartyName = first.PartyName,
                        IsApproved = approvalByClaimId.TryGetValue(grp.Key, out var approved) && approved,
                        Details = grp
                            .Where(g => g.ItemType != null)
                            .Select(g => new WarrantyJCClaimDetailLineViewModel
                            {
                                ItemType = g.ItemType,
                                PartCode = g.PartCode,
                                PartName = g.PartName,
                                PartDescription = g.PartDescription,
                                LabourCode = g.LabourCode,
                                LabourDescription = g.LabourDescription,
                                Quantity = g.Quantity ?? 0,
                                CgstPercent = g.CgstPercent ?? 0,
                                CgstAmount = g.CgstAmount ?? 0,
                                SgstPercent = g.SgstPercent ?? 0,
                                SgstAmount = g.SgstAmount ?? 0,
                                IgstPercent = g.IgstPercent ?? 0,
                                IgstAmount = g.IgstAmount ?? 0,
                                TotalAmount = g.TotalAmount ?? 0,
                                Mrp = g.Mrp,
                                Rate = g.Mrp,
                               
                                IsApproved = true
                            }).ToList()
                    };
                })
                .ToList();

            var headerLocationName = !string.IsNullOrWhiteSpace(header.Location)
                ? await _context.LocationMasters
                    .Where(l => l.Loccode == header.Location)
                    .Select(l => l.Locname)
                    .FirstOrDefaultAsync()
                : null;

            return new WarrantyOrderViewModel
            {
                Id = header.Id,
                DealerCode = header.DealerCode,
                DateFrom = header.DateFrom,
                DateTo = header.DateTo,
                BatchNo = header.BatchNo,
                BatchDate = header.BatchDate,
                OrderNo = header.OrderNo,
                OrderDate = header.OrderDate,
                Location = header.Location,
                LocationName = headerLocationName,
                ClaimType = header.ClaimType,
                SupplierId = header.SupplierId,
                IsApproved = header.IsApproved,
                IsActive = header.IsActive,
                WarrantyClaimIds = header.WarrantyOrderDetails.Select(d => d.WarrantyJcclaimId).ToList(),
                Claims = claims
            };
        }

        public async Task<WarrantyOrderSearchResultViewModel> SearchWarrantyOrders(WarrantyOrderSearchViewModel filter)
        {
            var query = _context.WarrantyOrders
                .Include(x => x.WarrantyOrderDetails)
                .AsQueryable();

            var dealerCodes = (filter.DealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (dealerCodes.Length > 0)
                query = query.Where(x => dealerCodes.Contains(x.DealerCode!));

            if (!filter.IncludeInactive)
                query = query.Where(x => x.IsActive);

            if (filter.DateFrom.HasValue)
                query = query.Where(x => x.OrderDate >= filter.DateFrom.Value);

            if (filter.DateTo.HasValue)
                query = query.Where(x => x.OrderDate <= filter.DateTo.Value);

            if (!string.IsNullOrWhiteSpace(filter.BatchNo))
                query = query.Where(x => x.BatchNo.Contains(filter.BatchNo));

            if (filter.BatchDate.HasValue)
                query = query.Where(x => x.BatchDate.Date == filter.BatchDate.Value.Date);

            if (!string.IsNullOrWhiteSpace(filter.OrderNo))
                query = query.Where(x => x.OrderNo.Contains(filter.OrderNo));

            if (filter.OrderDate.HasValue)
                query = query.Where(x => x.OrderDate.Date == filter.OrderDate.Value.Date);

            if (!string.IsNullOrWhiteSpace(filter.Location))
                query = query.Where(x => x.Location == filter.Location);

            if (!string.IsNullOrWhiteSpace(filter.ClaimType))
                query = query.Where(x => x.ClaimType == filter.ClaimType);

            if (filter.SupplierId.HasValue)
                query = query.Where(x => x.SupplierId == filter.SupplierId.Value);

            if (filter.IsApproved.HasValue)
                query = query.Where(x => x.IsApproved == filter.IsApproved.Value);

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.OrderDate)
                .ThenByDescending(x => x.Id)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(x => new WarrantyOrderListViewModel
                {
                    Id = x.Id,
                    BatchNo = x.BatchNo,
                    BatchDate = x.BatchDate,
                    OrderNo = x.OrderNo,
                    OrderDate = x.OrderDate,
                    Location = x.Location,
                    ClaimType = x.ClaimType,
                    SupplierId = x.SupplierId,
                    TotalClaims = x.WarrantyOrderDetails.Count,
                    TotalMrp = _context.WarrantyOrderGridDetails
                        .Where(g => g.WarrantyOrderHeaderId == x.Id)
                        .Sum(g => (decimal?)g.Mrp) ?? 0,
                    IsApproved = x.IsApproved,
                    IsActive = x.IsActive
                })
                .ToListAsync();
            return new WarrantyOrderSearchResultViewModel
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = filter.PageNumber,
                PageSize = filter.PageSize
            };
        }

        public async Task<NextOrderNumberViewModel> GetNextOrderNumbers(string dealerCode)
        {
            var today = DateTime.Now;
            int fyStartYear = today.Month >= 4 ? today.Year : today.Year - 1;
            int fyEndYear = fyStartYear + 1;
            string fySuffix = $"{fyStartYear % 100:D2}-{fyEndYear % 100:D2}";

            string batchPrefix = $"BT/{fySuffix}/";

            var existingBatchNos = await _context.WarrantyOrders
                .Where(x => x.DealerCode == dealerCode && x.BatchNo.StartsWith(batchPrefix))
                .Select(x => x.BatchNo)
                .ToListAsync();

            int maxBatchSeq = 0;
            foreach (var b in existingBatchNos)
            {
                var parts = b.Split('/');
                var numPart = parts.Length > 0 ? parts[parts.Length - 1] : null;
                if (int.TryParse(numPart, out int seq) && seq > maxBatchSeq)
                    maxBatchSeq = seq;
            }

            string nextBatchNo = $"{batchPrefix}{maxBatchSeq + 1}";

            // Order No now carries a prefix too - "WO/{fy}/{seq}" instead of a bare
            // number - per explicit request. Matching/sequencing mirrors BatchNo's
            // own logic exactly: existing order numbers for this dealer+FY are
            // matched via StartsWith on the prefix, and the running sequence is
            // parsed from the LAST segment.
            //
            // ASSUMPTION: like Batch No, the sequence resets to 1 each financial
            // year (only order numbers already carrying THIS FY's "WO/{fy}/" prefix
            // count toward the max - older plain-number OrderNos, e.g. "45", are
            // ignored since they don't match the prefix). Flag if you actually want
            // one continuously-incrementing number across years/formats instead.
            string orderPrefix = $"WO/{fySuffix}/";

            var existingOrderNos = await _context.WarrantyOrders
                .Where(x => x.DealerCode == dealerCode && x.OrderNo.StartsWith(orderPrefix))
                .Select(x => x.OrderNo)
                .ToListAsync();

            int maxOrderSeq = 0;
            foreach (var o in existingOrderNos)
            {
                var parts = o.Split('/');
                var numPart = parts.Length > 0 ? parts[parts.Length - 1] : null;
                if (int.TryParse(numPart, out int seq) && seq > maxOrderSeq)
                    maxOrderSeq = seq;
            }
            string nextOrderNo = $"{orderPrefix}{maxOrderSeq + 1}";

            return new NextOrderNumberViewModel
            {
                BatchNo = nextBatchNo,
                OrderNo = nextOrderNo
            };
        }

        public async Task<WarrantyJCClaimFullViewModel?> GetWarrantyJCClaimById(int id)
        {
            return await BuildClaimFullViewModel(id);
        }

        private async Task<WarrantyJCClaimFullViewModel?> BuildClaimFullViewModel(int id)
        {
            var claim = await _context.WarrantyJcclaims
                .Include(x => x.Supplier)
                .Include(x => x.JobCardHeader)
                    .ThenInclude(jc => jc.ServiceheadNavigation)
                .Include(x => x.RepairBillHeader)
                .Include(x => x.WarrantyJcclaimDetails)
                    .ThenInclude(d => d.RepairBillDetail)
                        .ThenInclude(rb => rb.PartItem)
                .Include(x => x.WarrantyJcclaimDetails)
                    .ThenInclude(d => d.RepairBillDetail)
                        .ThenInclude(rb => rb.LabourMaster)
                .Include(x => x.WarrantyJcclaimDetails)
                    .ThenInclude(d => d.RepairBillDetail)
                        .ThenInclude(rb => rb.PartWiseLabour)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (claim == null)
                return null;
            var motorNo = await _context.ChassisBatteryDetails
                .Where(x => x.ChassisNo == claim.ChassisNo)
                .OrderByDescending(x => x.CreatedDate)
                .Select(x => x.MotorNo)
                .FirstOrDefaultAsync();

            var b2bJobCardId = claim.RepairBillHeader?.B2BJobCardId;
            if (!b2bJobCardId.HasValue && claim.Ffirid.HasValue)
            {
                b2bJobCardId = await _context.Ffirheaders
                    .AsNoTracking()
                    .Where(x => x.Id == claim.Ffirid.Value)
                    .Select(x => x.B2BJobCardId)
                    .FirstOrDefaultAsync();
            }

            var b2bJobCard = b2bJobCardId is Guid linkedB2bJobCardId
                ? await _jobCardScannerContext.JobCards
                    .AsNoTracking()
                    .Where(x => x.Id == linkedB2bJobCardId)
                    .Select(x => new
                    {
                        x.JobCardNumber,
                        x.CreatedAt,
                        x.BaplServiceHeadName,
                        x.BaplServiceLocationCode,
                        x.OdometerAtCheckIn,
                        SaleDate = x.Vehicle == null ? null : x.Vehicle.PurchaseDate,
                        MotorNo = x.Vehicle == null ? null : x.Vehicle.MotorNo
                    })
                    .FirstOrDefaultAsync()
                : null;

            if (b2bJobCard == null && !string.IsNullOrWhiteSpace(claim.RepairBillHeader?.B2BJobCardNumber))
            {
                var b2bJobCardNumber = claim.RepairBillHeader.B2BJobCardNumber.Trim();
                b2bJobCard = await _jobCardScannerContext.JobCards
                    .AsNoTracking()
                    .Where(x => x.JobCardNumber == b2bJobCardNumber)
                    .Select(x => new
                    {
                        x.JobCardNumber,
                        x.CreatedAt,
                        x.BaplServiceHeadName,
                        x.BaplServiceLocationCode,
                        x.OdometerAtCheckIn,
                        SaleDate = x.Vehicle == null ? null : x.Vehicle.PurchaseDate,
                        MotorNo = x.Vehicle == null ? null : x.Vehicle.MotorNo
                    })
                    .FirstOrDefaultAsync();
            }

            var jobCardHeader = claim.JobCardHeader;
            if (jobCardHeader == null
                && !b2bJobCardId.HasValue
                && claim.RepairBillHeader?.JobId is int dmsJobCardId)
            {
                jobCardHeader = await _context.JobCardHeaders
                    .AsNoTracking()
                    .Include(x => x.ServiceheadNavigation)
                    .FirstOrDefaultAsync(x => x.Id == dmsJobCardId);
            }

            var locationCode = b2bJobCard?.BaplServiceLocationCode
                ?? jobCardHeader?.Serviceloc
                ?? claim.LocationCode
                ?? claim.RepairBillHeader?.LocationCode;
            var locationQuery = _context.LocationMasters
                .Where(location => location.Loccode == locationCode);
            if (!string.IsNullOrWhiteSpace(claim.DealerCode))
                locationQuery = locationQuery.Where(location => location.Dealercode == claim.DealerCode);
            var locationName = !string.IsNullOrWhiteSpace(locationCode)
                ? await locationQuery.Select(location => location.Locname).FirstOrDefaultAsync()
                : null;
            locationName ??= claim.LocationName;

            DateTime? saleDate = b2bJobCard?.SaleDate?.ToDateTime(TimeOnly.MinValue);
            if (!saleDate.HasValue && jobCardHeader != null)
            {
                saleDate = await _context.JobCardCustomers
                    .AsNoTracking()
                    .Where(customer => customer.JobCardHeaderId == jobCardHeader.Id)
                    .OrderByDescending(customer => customer.CreatedDate)
                    .Select(customer => customer.SaleDate)
                    .FirstOrDefaultAsync();
            }

            if (!saleDate.HasValue && !string.IsNullOrWhiteSpace(claim.ChassisNo))
            {
                saleDate = await _context.ChassisDetails
                    .AsNoTracking()
                    .Where(chassis => chassis.ChassisNo == claim.ChassisNo)
                    .Select(chassis => chassis.SaleDate)
                    .FirstOrDefaultAsync();
            }

            return new WarrantyJCClaimFullViewModel
            {
                Id = claim.Id,
                ClaimPrefix = claim.ClaimPrefix,
                ClaimNo = claim.ClaimNo,
                ClaimDate = claim.ClaimDate,
                ChassisNo = claim.ChassisNo,
                RecordType = b2bJobCardId.HasValue
                    || !string.IsNullOrWhiteSpace(claim.RepairBillHeader?.B2BJobCardNumber)
                    ? "B2B"
                    : "B2C",

                JobCardNo = b2bJobCard?.JobCardNumber
                    ?? claim.RepairBillHeader?.B2BJobCardNumber
                    ?? (jobCardHeader == null
                        ? null
                        : $"{jobCardHeader.Jobprefix}{jobCardHeader.JobNo ?? jobCardHeader.ManualjobNo}"),
                JobCardDate = b2bJobCard?.CreatedAt
                    ?? jobCardHeader?.JobinDate?.ToDateTime(TimeOnly.MinValue)
                    ?? jobCardHeader?.CreatedDate,
                SaleDate = saleDate,

                InvoiceNo = claim.RepairBillHeader != null
                    ? $"{claim.RepairBillHeader.Prefix}{claim.RepairBillHeader.BillNo}"
                    : null,
                InvoiceDate = claim.RepairBillHeader?.CreatedDate,

                ServiceHead = b2bJobCard?.BaplServiceHeadName
                    ?? jobCardHeader?.ServiceheadNavigation?.ServiceHeadName,
                Kms = b2bJobCard == null
                    ? (decimal?)jobCardHeader?.Vehiclekms
                    : Convert.ToDecimal(b2bJobCard.OdometerAtCheckIn),

                MotorNo = b2bJobCard?.MotorNo ?? motorNo,
                PartyName = claim.Supplier?.LedgerName,

                SupplierId = claim.SupplierId,
                ServiceLocation = locationCode,
                LocationName = locationName,

                Details = claim.WarrantyJcclaimDetails.Select(d =>
                {
                    bool isLabour = d.ItemType == "Labour";
                    var rbd = d.RepairBillDetail;

                    return new WarrantyJCClaimDetailLineViewModel
                    {
                        Id = d.Id,
                        ItemType = d.ItemType,
                        PartCode = !isLabour ? rbd?.PartItem?.Itemcode : null,
                        PartName = !isLabour ? rbd?.PartItem?.Itemname : null,
                        PartDescription = !isLabour ? rbd?.PartItem?.Itemdesc : null,

                        LabourCode = isLabour
                            ? (rbd?.LabourMaster?.LabourCode ?? rbd?.PartWiseLabour?.LabourCode)
                            : null,
                        LabourDescription = isLabour
                            ? (rbd?.LabourMaster?.LabourDescription ?? rbd?.PartWiseLabour?.LabourName)
                            : null,

                        Quantity = d.Qty ?? 0,
                        CgstPercent = isLabour
                            ? (rbd?.LabourMaster?.Cgst ?? rbd?.PartWiseLabour?.Cgst ?? 0)
                            : (rbd?.PartItem?.Cgst ?? 0),
                        CgstAmount = rbd?.Cgstamount ?? 0,
                        SgstPercent = isLabour
                            ? (rbd?.LabourMaster?.Sgst ?? rbd?.PartWiseLabour?.Sgst ?? 0)
                            : (rbd?.PartItem?.Sgst ?? 0),
                        SgstAmount = rbd?.Sgstamount ?? 0,
                        IgstPercent = isLabour
                            ? (rbd?.LabourMaster?.Igst ?? rbd?.PartWiseLabour?.Igst ?? 0)
                            : (rbd?.PartItem?.Igst ?? 0),
                        IgstAmount = (rbd?.Igstamount ?? 0) > 0
                                    ? rbd.Igstamount.Value
                                    : ((rbd?.Cgstamount ?? 0) + (rbd?.Sgstamount ?? 0)),
                        TotalAmount = d.TotalAmount ?? 0,
                        Rate = d.Rate ?? 0,
                        Mrp = d.Mrp ?? 0,

                        DealerObservation = d.DealerObservation,
                        RootCauseAnalysis = d.RootCauseAnalysis
                    };
                }).ToList()
            };
        }


        //private async Task SnapshotClaimGridRows(int orderHeaderId, int claimId, string userId)
        //{
        //    var claim = await BuildClaimFullViewModel(claimId);
        //    if (claim == null)
        //        return;

        //    var claimNoDisplay = $"{claim.ClaimPrefix}{claim.ClaimNo}";

        //    if (claim.Details == null || !claim.Details.Any())
        //    {
        //        _context.WarrantyOrderGridDetails.Add(new WarrantyOrderGridDetail
        //        {
        //            WarrantyOrderHeaderId = orderHeaderId,
        //            WarrantyJcclaimId = claimId,
        //            ClaimNo = claimNoDisplay,
        //            ClaimDate = claim.ClaimDate,
        //            JobCardNo = claim.JobCardNo,
        //            JobCardDate = claim.JobCardDate,
        //            InvoiceNo = claim.InvoiceNo,
        //            InvoiceDate = claim.InvoiceDate,
        //            ServiceHead = claim.ServiceHead,
        //            Kms = claim.Kms,
        //            LocationName = claim.LocationName,
        //            ChassisNo = claim.ChassisNo,
        //            MotorNo = claim.MotorNo,
        //            PartyName = claim.PartyName,
        //            ItemType = null, 
        //            CreatedBy = userId,
        //            CreatedDate = DateTime.Now
        //        });
        //        return;
        //    }

        //    foreach (var line in claim.Details)
        //    {
        //        _context.WarrantyOrderGridDetails.Add(new WarrantyOrderGridDetail
        //        {
        //            WarrantyOrderHeaderId = orderHeaderId,
        //            WarrantyJcclaimId = claimId,
        //            ClaimNo = claimNoDisplay,
        //            ClaimDate = claim.ClaimDate,
        //            JobCardNo = claim.JobCardNo,
        //            JobCardDate = claim.JobCardDate,
        //            InvoiceNo = claim.InvoiceNo,
        //            InvoiceDate = claim.InvoiceDate,
        //            ServiceHead = claim.ServiceHead,
        //            Kms = claim.Kms,
        //            LocationName = claim.LocationName,
        //            ChassisNo = claim.ChassisNo,
        //            MotorNo = claim.MotorNo,
        //            PartyName = claim.PartyName,
        //            ItemType = line.ItemType,
        //            PartName = line.PartName,
        //            PartDescription = line.PartDescription,
        //            PartCode = line.PartCode,
        //            LabourCode = line.LabourCode,
        //            LabourDescription = line.LabourDescription,
        //            Quantity = line.Quantity,
        //            CgstPercent = line.CgstPercent,
        //            CgstAmount = line.CgstAmount,
        //            SgstPercent = line.SgstPercent,
        //            SgstAmount = line.SgstAmount,
        //            IgstPercent = line.IgstPercent,
        //            IgstAmount = line.IgstAmount,
        //            TotalAmount = line.TotalAmount,
        //            Mrp = line.Mrp,
        //            CreatedBy = userId,
        //            CreatedDate = DateTime.Now
        //        });
        //    }
        //}

        // WarrantyOrderRepo.cs madhli SnapshotClaimGridRows methodashi update:
        private async Task SnapshotClaimGridRows(int orderHeaderId, int claimId, List<int>? approvedDetailIds, string userId)
        {
            var claim = await BuildClaimFullViewModel(claimId);
            if (claim == null)
                return;

            var claimNoDisplay = $"{claim.ClaimPrefix}{claim.ClaimNo}";

            // Fakt approved/selected details filter kara
            var linesToSnapshot = (approvedDetailIds != null && approvedDetailIds.Any())
                ? claim.Details.Where(d => approvedDetailIds.Contains(d.Id)).ToList()
                : claim.Details;

            if (linesToSnapshot == null || !linesToSnapshot.Any())
            {
                return;
            }

            foreach (var line in linesToSnapshot)
            {
                _context.WarrantyOrderGridDetails.Add(new WarrantyOrderGridDetail
                {
                    WarrantyOrderHeaderId = orderHeaderId,
                    WarrantyJcclaimId = claimId,
                    ClaimNo = claimNoDisplay,
                    ClaimDate = claim.ClaimDate,
                    JobCardNo = claim.JobCardNo,
                    JobCardDate = claim.JobCardDate,
                    InvoiceNo = claim.InvoiceNo,
                    InvoiceDate = claim.InvoiceDate,
                    ServiceHead = claim.ServiceHead,
                    Kms = claim.Kms,
                    LocationName = claim.LocationName,
                    ChassisNo = claim.ChassisNo,
                    MotorNo = claim.MotorNo,
                    PartyName = claim.PartyName,
                    ItemType = line.ItemType,
                    PartName = line.PartName,
                    PartDescription = line.PartDescription,
                    PartCode = line.PartCode,
                    LabourCode = line.LabourCode,
                    LabourDescription = line.LabourDescription,
                    Quantity = line.Quantity,
                    CgstPercent = line.CgstPercent,
                    CgstAmount = line.CgstAmount,
                    SgstPercent = line.SgstPercent,
                    SgstAmount = line.SgstAmount,
                    IgstPercent = line.IgstPercent,
                    IgstAmount = line.IgstAmount,
                    TotalAmount = line.TotalAmount,
                    Mrp = line.Mrp,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                });
            }
        }

        public async Task<byte[]> GenerateWarrantyOrderPdf(int id)
        {
            var order = await GetWarrantyOrderById(id);
            if (order == null)
                throw new InvalidOperationException($"Warranty Order with Id {id} not found.");

            var claims = order.Claims ?? new List<WarrantyJCClaimFullViewModel>();

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(7));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("Warranty Order").FontSize(14).Bold();
                        col.Item().PaddingTop(5).Row(row =>
                        {
                            row.RelativeItem().Text($"Batch No: {order.BatchNo}");
                            row.RelativeItem().Text($"Batch Date: {order.BatchDate:dd-MM-yyyy}");
                            row.RelativeItem().Text($"Order No: {order.OrderNo}");
                            row.RelativeItem().Text($"Order Date: {order.OrderDate:dd-MM-yyyy}");
                        });
                        col.Item().PaddingTop(2).Row(row =>
                        {
                            row.RelativeItem().Text($"Date From: {order.DateFrom:dd-MM-yyyy}");
                            row.RelativeItem().Text($"Date To: {order.DateTo:dd-MM-yyyy}");
                            row.RelativeItem().Text($"Location: {order.Location}");
                            row.RelativeItem().Text($"Claim Type: {order.ClaimType}");
                        });
                    });

                    page.Content().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(20);   // Sr.No
                            columns.RelativeColumn(1.3f); // Claim No/Date
                            columns.RelativeColumn(1.3f); // JobCard No/Date
                            columns.RelativeColumn(1.3f); // Invoice No/Date
                            columns.RelativeColumn(1.1f); // Service Head/KMS
                            columns.RelativeColumn(1.2f); // Location Name
                            columns.RelativeColumn(1.3f); // Chassis No
                            columns.RelativeColumn(1.1f); // Motor No
                            columns.RelativeColumn(1.4f); // Party
                            columns.RelativeColumn(1.1f); // Part Name
                            columns.RelativeColumn(1.3f); // Part Description
                            columns.RelativeColumn(0.9f); // Part Code
                            columns.RelativeColumn(0.9f); // Labor Code
                            columns.RelativeColumn(1.2f); // Labor Description
                            columns.ConstantColumn(30);   // Qty
                            columns.RelativeColumn(0.9f); // CGST
                            columns.RelativeColumn(0.9f); // SGST
                            columns.RelativeColumn(0.9f); // IGST
                            columns.RelativeColumn(1.0f); // Total
                        });

                        void HeaderCell(QuestPDF.Infrastructure.IContainer c, string text) =>
                            c.Background(Colors.Grey.Lighten2).Padding(2).Text(text).Bold();

                        table.Header(header =>
                        {
                            HeaderCell(header.Cell(), "Sr.No");
                            HeaderCell(header.Cell(), "Claim No / Date");
                            HeaderCell(header.Cell(), "JobCard No / Date");
                            HeaderCell(header.Cell(), "Invoice No / Date");
                            HeaderCell(header.Cell(), "Service Head / KMS");
                            HeaderCell(header.Cell(), "Location Name");
                            HeaderCell(header.Cell(), "Chassis No");
                            HeaderCell(header.Cell(), "Motor No");
                            HeaderCell(header.Cell(), "Party");
                            HeaderCell(header.Cell(), "Part Name");
                            HeaderCell(header.Cell(), "Part Description");
                            HeaderCell(header.Cell(), "Part Code");
                            HeaderCell(header.Cell(), "Labor Code");
                            HeaderCell(header.Cell(), "Labor Description");
                            HeaderCell(header.Cell(), "Qty");
                            HeaderCell(header.Cell(), "CGST");
                            HeaderCell(header.Cell(), "SGST");
                            HeaderCell(header.Cell(), "IGST");
                            HeaderCell(header.Cell(), "Total Amount");
                        });

                        int srNo = 1;
                        decimal grandTotal = 0;

                        foreach (var claim in claims)
                        {
                            var lines = (claim.Details != null && claim.Details.Any())
                                ? claim.Details
                                : new List<WarrantyJCClaimDetailLineViewModel> { new WarrantyJCClaimDetailLineViewModel() };

                            foreach (var line in lines)
                            {
                                grandTotal += line.TotalAmount;

                                table.Cell().Padding(2).Text(srNo++.ToString());
                                table.Cell().Padding(2).Text($"{claim.ClaimPrefix}{claim.ClaimNo}\n{claim.ClaimDate:dd-MM-yyyy}");
                                table.Cell().Padding(2).Text($"{claim.JobCardNo}\n{claim.JobCardDate:dd-MM-yyyy}");
                                table.Cell().Padding(2).Text($"{claim.InvoiceNo}\n{claim.InvoiceDate:dd-MM-yyyy}");
                                table.Cell().Padding(2).Text($"{claim.ServiceHead}\n{claim.Kms} km");
                                table.Cell().Padding(2).Text(claim.LocationName);
                                table.Cell().Padding(2).Text(claim.ChassisNo);
                                table.Cell().Padding(2).Text(claim.MotorNo);
                                table.Cell().Padding(2).Text(claim.PartyName);
                                table.Cell().Padding(2).Text(line.PartName);
                                table.Cell().Padding(2).Text(line.PartDescription);
                                table.Cell().Padding(2).Text(line.PartCode);
                                table.Cell().Padding(2).Text(line.LabourCode);
                                table.Cell().Padding(2).Text(line.LabourDescription);
                                table.Cell().Padding(2).AlignRight().Text(line.Quantity.ToString());
                                table.Cell().Padding(2).AlignRight().Text($"{line.CgstPercent}%\n{line.CgstAmount:0.00}");
                                table.Cell().Padding(2).AlignRight().Text($"{line.SgstPercent}%\n{line.SgstAmount:0.00}");
                                table.Cell().Padding(2).AlignRight().Text($"{line.IgstPercent}%\n{line.IgstAmount:0.00}");
                                table.Cell().Padding(2).AlignRight().Text(line.TotalAmount.ToString("0.00"));
                            }
                        }

                        // Grand total row
                        table.Cell().ColumnSpan(18).Padding(2).AlignRight().Text("Grand Total:").Bold();
                        table.Cell().Padding(2).AlignRight().Text(grandTotal.ToString("0.00")).Bold();
                    });

                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                        x.Span(" of ");
                        x.TotalPages();
                    });
                });
            });

            return document.GeneratePdf();
        }

   

        public async Task<List<string>> SearchBatchNos(string dealerCode, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText))
                return new List<string>();

            var dealerCodes = (dealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (dealerCodes.Length == 0)
                return new List<string>();

            return await _context.WarrantyOrders
                .Where(x => dealerCodes.Contains(x.DealerCode!) && x.BatchNo.Contains(searchText))
                .Select(x => x.BatchNo)
                .Distinct()
                .OrderByDescending(b => b)
                .Take(20)
                .ToListAsync();
        }

        public async Task<List<string>> SearchOrderNos(string dealerCode, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText))
                return new List<string>();

            var dealerCodes = (dealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (dealerCodes.Length == 0)
                return new List<string>();

            return await _context.WarrantyOrders
                .Where(x => dealerCodes.Contains(x.DealerCode!) && x.OrderNo.Contains(searchText))
                .Select(x => x.OrderNo)
                .Distinct()
                .OrderByDescending(o => o)
                .Take(20)
                .ToListAsync();
        }
        public async Task<List<LocationDropdownItemViewModel>> GetDistinctOrderLocations(string dealerCode)
        {
            var dealerCodes = (dealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (dealerCodes.Length == 0)
                return new List<LocationDropdownItemViewModel>();

            var distinctCodes = await _context.WarrantyOrders
                .Where(x => dealerCodes.Contains(x.DealerCode!) && x.IsActive && !string.IsNullOrWhiteSpace(x.Location))
                .Select(x => x.Location)
                .Distinct()
                .ToListAsync();

            if (distinctCodes.Count == 0)
                return new List<LocationDropdownItemViewModel>();

            var names = await _context.LocationMasters
                .Where(l => dealerCodes.Contains(l.Dealercode!) && distinctCodes.Contains(l.Loccode))
                .Select(l => new { l.Loccode, l.Locname })
                .ToListAsync();


            var nameByCode = names.ToDictionary(n => n.Loccode, n => n.Locname);

            return distinctCodes
                .Select(code => new LocationDropdownItemViewModel
                {
                    Loccode = code,
                    Locname = nameByCode.TryGetValue(code, out var name) ? name : code
                })
                .OrderBy(l => l.Locname)
                .ToList();
        }
    }
}