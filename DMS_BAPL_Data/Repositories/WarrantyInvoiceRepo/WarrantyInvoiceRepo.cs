using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using DMS_BAPL_Utils.Helpers;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using DocumentFormat.OpenXml.Office2010.Excel;
using Microsoft.Extensions.Logging;

namespace DMS_BAPL_Data.Repositories.WarrantyInvoiceRepo
{


    public class WarrantyInvoiceRepo : IWarrantyInvoiceRepo
    {
        private readonly BapldmsvadContext _context;
    

        public WarrantyInvoiceRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        // --- Insert ---------------------------------------------------------
        public async Task<string?> GetErpUniqueId(int invoiceId)
        {
            return await _context.WarrantyInvoices
                .Where(x => x.Id == invoiceId)
                .Select(x => x.ErpUniqueId)
                .FirstOrDefaultAsync();
        }

        public async Task SetErpUniqueId(int invoiceId, string uniqueId)
        {
            var header = await _context.WarrantyInvoices.FirstOrDefaultAsync(x => x.Id == invoiceId);
            if (header == null)
                return;

            header.ErpUniqueId = uniqueId;
            header.ErpSubmittedDate = DateTime.Now;
            await _context.SaveChangesAsync();
        }
        //public async Task<int> InsertWarrantyInvoice(WarrantyInvoiceViewModel model, string userId)
        //{
        //    var header = new WarrantyInvoice
        //    {
        //        DealerCode = model.DealerCode!,
        //        DateFrom = model.DateFrom!.Value,
        //        DateTo = model.DateTo!.Value,
        //        BatchNo = model.BatchNo,
        //        BatchDate = model.BatchDate,
        //        InvoicePrefix = model.InvoicePrefix,
        //        InvoiceNo = model.InvoiceNo,
        //        InvoiceDate = model.InvoiceDate,
        //        ClaimType = model.ClaimType,
        //        SupplierId = model.SupplierId,
        //        IsApproved = model.IsApproved,
        //        IsActive = true,
        //        CreatedBy = userId,
        //        CreatedDate = DateTime.Now
        //    };

        //    _context.WarrantyInvoices.Add(header);
        //    await _context.SaveChangesAsync();

        //    await InsertOrderLinksAndSnapshot(header.Id, model, userId);

        //    return header.Id;
        //}


        //public async Task<int> InsertWarrantyInvoice(WarrantyInvoiceViewModel model, string userId)
        //{
        //    var itemTypes = await _context.WarrantyOrderGridDetails
        //        .Where(g => model.WarrantyOrderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null)
        //        .Select(g => g.ItemType)
        //        .Distinct()
        //        .ToListAsync();

        //    bool hasLabour = itemTypes.Contains("Labour");
        //    bool hasPart = itemTypes.Contains("Part");

        //    int baseNo = int.TryParse(model.InvoiceNo, out var n) ? n : 1;
        //    if (baseNo % 2 == 0) baseNo++;          

        //    int? firstId = null;

        //    if (hasLabour)
        //        firstId = await InsertOneInvoice(model, userId, baseNo.ToString());          // odd

        //    if (hasPart)
        //    {
        //        var partId = await InsertOneInvoice(model, userId, (baseNo + 1).ToString()); // even
        //        firstId ??= partId;
        //    }

        //    
        //    firstId ??= await InsertOneInvoice(model, userId, model.InvoiceNo ?? baseNo.ToString());

        //    return firstId.Value;
        //}
        //public async Task<int> InsertWarrantyInvoice(WarrantyInvoiceViewModel model, string userId)
        //{
        //    var alreadyInvoiced = await _context.WarrantyInvoiceDetails
        //        .Where(d => model.WarrantyOrderIds.Contains(d.WarrantyOrderHeaderId)
        //                 && _context.WarrantyInvoices.Any(h => h.Id == d.WarrantyInvoiceHeaderId && h.IsActive))
        //        .AnyAsync();
        //    if (alreadyInvoiced)
        //        throw new InvalidOperationException("One or more selected orders are already invoiced.");

        //    var itemTypes = await _context.WarrantyOrderGridDetails
        //        .Where(g => model.WarrantyOrderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null)
        //        .Select(g => g.ItemType).Distinct().ToListAsync();

        //    bool hasLabour = itemTypes.Contains("Labour");
        //    bool hasPart = itemTypes.Contains("Part");

        //    var existingNos = await _context.WarrantyInvoices
        //        .Where(x => x.DealerCode == model.DealerCode && x.InvoicePrefix == model.InvoicePrefix)
        //        .Select(x => x.InvoiceNo).ToListAsync();

        //    int maxNo = 0;
        //    foreach (var n in existingNos)
        //        if (int.TryParse(n, out int v) && v > maxNo) maxNo = v;

        //    int labourNo = (maxNo % 2 == 0) ? maxNo + 1 : maxNo + 2;
        //    int? firstId = null;

        //    if (hasLabour)
        //    {
        //        firstId = await InsertOneInvoice(model, userId, labourNo.ToString());
        //        if (hasPart)
        //            await InsertOneInvoice(model, userId, (labourNo + 1).ToString());
        //    }
        //    else if (hasPart)
        //    {
        //        int partNo = (maxNo % 2 == 0) ? maxNo + 2 : maxNo + 1;   // nehmi even
        //        firstId = await InsertOneInvoice(model, userId, partNo.ToString());
        //    }
        //    else
        //    {
        //        firstId = await InsertOneInvoice(model, userId, labourNo.ToString());
        //    }
        //    return firstId.Value;
        //}
        //private async Task<int> InsertOneInvoice(WarrantyInvoiceViewModel model, string userId, string invoiceNo)
        //{
        //    var header = new WarrantyInvoice
        //    {
        //        DealerCode = model.DealerCode!,
        //        DateFrom = model.DateFrom!.Value,
        //        DateTo = model.DateTo!.Value,
        //        BatchNo = model.BatchNo,
        //        BatchDate = model.BatchDate,
        //        InvoicePrefix = model.InvoicePrefix,
        //        InvoiceNo = invoiceNo,
        //        InvoiceDate = model.InvoiceDate,
        //        ClaimType = model.ClaimType,
        //        SupplierId = model.SupplierId,
        //        IsApproved = model.IsApproved,
        //        IsActive = true,
        //        CreatedBy = userId,
        //        CreatedDate = DateTime.Now
        //    };

        //    _context.WarrantyInvoices.Add(header);
        //    await _context.SaveChangesAsync();

        //    await InsertOrderLinksAndSnapshot(header.Id, model, userId);
        //    return header.Id;
        //}


        // --- Insert ---------------------------------------------------------
        public async Task<int> InsertWarrantyInvoice(WarrantyInvoiceViewModel model, string userId)
        {
            var orderIds = (model.WarrantyOrderIds ?? new List<int>())
                .Distinct()
                .ToList();

            if (orderIds.Count == 0)
                throw new InvalidOperationException("At least one Warranty Order must be selected.");

            var alreadyInvoiced = await _context.WarrantyInvoiceDetails
                .Where(d => orderIds.Contains(d.WarrantyOrderHeaderId)
                         && _context.WarrantyInvoices.Any(h => h.Id == d.WarrantyInvoiceHeaderId && h.IsActive))
                .AnyAsync();

            if (alreadyInvoiced)
                throw new InvalidOperationException("One or more selected orders are already invoiced.");

            var selectedGridIds = (model.SelectedGridDetailIds ?? new List<int>())
                .Distinct()
                .ToList();

            var gridQuery = _context.WarrantyOrderGridDetails
                .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null);

            if (selectedGridIds.Count > 0)
                gridQuery = gridQuery.Where(g => selectedGridIds.Contains(g.Id));

            var itemTypes = await gridQuery
                .Select(g => g.ItemType!)
                .Distinct()
                .ToListAsync();

            bool hasLabour = itemTypes.Any(t => t.Trim().Equals("Labour", StringComparison.OrdinalIgnoreCase));
            bool hasPart = itemTypes.Any(t => t.Trim().Equals("Part", StringComparison.OrdinalIgnoreCase));

            var existingNos = await _context.WarrantyInvoices
                .Where(x => x.DealerCode == model.DealerCode && x.InvoicePrefix == model.InvoicePrefix)
                .Select(x => x.InvoiceNo)
                .ToListAsync();

            int maxNo = 0;
            foreach (var n in existingNos)
            {
                if (int.TryParse(n, out int v) && v > maxNo)
                    maxNo = v;
            }

            int labourNo = (maxNo % 2 == 0) ? maxNo + 1 : maxNo + 2;
            int? firstId = null;

            if (hasLabour)
            {
                firstId = await InsertOneInvoice(model, orderIds, selectedGridIds, userId, labourNo.ToString());
                if (hasPart)
                    await InsertOneInvoice(model, orderIds, selectedGridIds, userId, (labourNo + 1).ToString());
            }
            else if (hasPart)
            {
                int partNo = (maxNo % 2 == 0) ? maxNo + 2 : maxNo + 1; // नेहमी even
                firstId = await InsertOneInvoice(model, orderIds, selectedGridIds, userId, partNo.ToString());
            }
            else
            {
                firstId = await InsertOneInvoice(model, orderIds, selectedGridIds, userId, labourNo.ToString());
            }

            return firstId!.Value;
        }

        private async Task<int> InsertOneInvoice(
            WarrantyInvoiceViewModel model,
            List<int> orderIds,
            List<int> selectedGridIds,
            string userId,
            string invoiceNo)
        {
            var header = new WarrantyInvoice
            {
                DealerCode = model.DealerCode!,
                DateFrom = model.DateFrom!.Value,
                DateTo = model.DateTo!.Value,
                BatchNo = model.BatchNo,
                BatchDate = model.BatchDate,
                InvoicePrefix = model.InvoicePrefix,
                InvoiceNo = invoiceNo,
                InvoiceDate = model.InvoiceDate,
                ClaimType = model.ClaimType,
                SupplierId = model.SupplierId,
                IsApproved = model.IsApproved,
                IsActive = true,
                CreatedBy = userId,
                CreatedDate = DateTime.Now
            };

            _context.WarrantyInvoices.Add(header);
            await _context.SaveChangesAsync();

            await InsertOrderLinksAndSnapshot(header.Id, model, orderIds, selectedGridIds, userId);
            return header.Id;
        }

        // Shared by Insert and Update - creates the WarrantyInvoiceDetail link
        // rows and snapshots each linked order's resolved data into
        // WarrantyInvoiceGridDetail.
        private async Task InsertOrderLinksAndSnapshot(
            int invoiceHeaderId,
            WarrantyInvoiceViewModel model,
            string userId)
        {
            var orderIds = (model.WarrantyOrderIds ?? new List<int>()).Distinct().ToList();
            var selectedGridIds = (model.SelectedGridDetailIds ?? new List<int>()).Distinct().ToList();
            await InsertOrderLinksAndSnapshot(invoiceHeaderId, model, orderIds, selectedGridIds, userId);
        }

        private async Task InsertOrderLinksAndSnapshot(
            int invoiceHeaderId,
            WarrantyInvoiceViewModel model,
            List<int> orderIds,
            List<int> selectedGridIds,
            string userId)
        {
            var approvalByOrderId = model.OrderApprovals?
                .GroupBy(a => a.OrderId)
                .ToDictionary(g => g.Key, g => g.Last().IsApproved)
                ?? new Dictionary<int, bool>();

            var selectedGridSet = selectedGridIds.ToHashSet();

            var ordersWithSelectedLines = selectedGridSet.Count > 0
                ? (await _context.WarrantyOrderGridDetails
                    .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && selectedGridSet.Contains(g.Id))
                    .Select(g => g.WarrantyOrderHeaderId)
                    .Distinct()
                    .ToListAsync())
                    .ToHashSet()
                : new HashSet<int>();

            foreach (var orderId in orderIds)
            {
                bool isApproved =
                    (approvalByOrderId.TryGetValue(orderId, out var approved) && approved)
                    || ordersWithSelectedLines.Contains(orderId);

                _context.WarrantyInvoiceDetails.Add(new WarrantyInvoiceDetail
                {
                    WarrantyInvoiceHeaderId = invoiceHeaderId,
                    WarrantyOrderHeaderId = orderId,
                    IsApproved = isApproved,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                });

                await SnapshotOrderGridRow(invoiceHeaderId, orderId);
            }

            await _context.SaveChangesAsync();
        }

        private async Task SnapshotOrderGridRow(int invoiceHeaderId, int orderId)
        {
            var order = await _context.WarrantyOrders
                .Include(o => o.WarrantyOrderDetails)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
                return;

            var locationName = !string.IsNullOrWhiteSpace(order.Location)
                ? await _context.LocationMasters
                    .Where(l => l.Loccode == order.Location)
                    .Select(l => l.Locname)
                    .FirstOrDefaultAsync()
                : null;

            var partyName = order.SupplierId > 0
                ? await _context.LedgerMasters
                    .Where(l => l.Id == order.SupplierId)
                    .Select(l => l.LedgerName)
                    .FirstOrDefaultAsync()
                : null;

            var totalAmount = await _context.WarrantyOrderGridDetails
                .Where(g => g.WarrantyOrderHeaderId == orderId)
                .SumAsync(g => (decimal?)g.TotalAmount) ?? 0;

            var totalMrp = await _context.WarrantyOrderGridDetails
                .Where(g => g.WarrantyOrderHeaderId == orderId)
                .SumAsync(g => (decimal?)g.Mrp) ?? 0;

            _context.WarrantyInvoiceGridDetails.Add(new WarrantyInvoiceGridDetail
            {
                WarrantyInvoiceHeaderId = invoiceHeaderId,
                WarrantyOrderHeaderId = orderId,
                OrderNo = order.OrderNo,
                OrderDate = order.OrderDate,
                BatchNo = order.BatchNo,
                BatchDate = order.BatchDate,
                Location = order.Location,
                LocationName = locationName,
                ClaimType = order.ClaimType,
                SupplierId = order.SupplierId,
                PartyName = partyName,
                TotalClaims = order.WarrantyOrderDetails.Count,
                TotalAmount = totalAmount,
                TotalMrp = totalMrp
            });
        }

        // --- Update -----------------------------------------------------------
        // Wholesale-replaces WarrantyInvoiceDetail AND WarrantyInvoiceGridDetail,
        // same pattern as UpdateWarrantyOrder - simpler and less error-prone
        // than diffing which orders were added/removed.

        public async Task<bool> UpdateWarrantyInvoice(WarrantyInvoiceViewModel model, string userId)
        {
            var header = await _context.WarrantyInvoices
                .FirstOrDefaultAsync(x => x.Id == model.Id && x.IsActive);

            if (header == null)
                return false;

            header.DateFrom = model.DateFrom!.Value;
            header.DateTo = model.DateTo!.Value;
            header.BatchNo = model.BatchNo;
            header.BatchDate = model.BatchDate;
            header.InvoicePrefix = model.InvoicePrefix;
            header.InvoiceNo = model.InvoiceNo;
            header.InvoiceDate = model.InvoiceDate;
            header.ClaimType = model.ClaimType;
            header.SupplierId = model.SupplierId;
            header.IsApproved = model.IsApproved;
            header.UpdatedBy = userId;
            header.UpdatedDate = DateTime.Now;

            //var oldDetails = await _context.WarrantyInvoiceDetails
            //    .Where(d => d.WarrantyInvoiceHeaderId == header.Id)
            //    .ToListAsync();
            //_context.WarrantyInvoiceDetails.RemoveRange(oldDetails);

            //var oldGridRows = await _context.WarrantyInvoiceGridDetails
            //    .Where(g => g.WarrantyInvoiceHeaderId == header.Id)
            //    .ToListAsync();
            //_context.WarrantyInvoiceGridDetails.RemoveRange(oldGridRows);

            //await _context.SaveChangesAsync();

            //await InsertOrderLinksAndSnapshot(header.Id, model, userId);

            //return true;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                await _context.WarrantyInvoiceDetails
                    .Where(d => d.WarrantyInvoiceHeaderId == header.Id)
                    .ExecuteDeleteAsync();

                await _context.WarrantyInvoiceGridDetails
                    .Where(g => g.WarrantyInvoiceHeaderId == header.Id)
                    .ExecuteDeleteAsync();

                await _context.SaveChangesAsync();

                await InsertOrderLinksAndSnapshot(
                    header.Id, model, userId);

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
            return true;

        }

        // Shared by Insert and Update - creates the WarrantyInvoiceDetail link
        // rows and snapshots each linked order's resolved data into
        // WarrantyInvoiceGridDetail.
        //private async Task InsertOrderLinksAndSnapshot(int invoiceHeaderId, WarrantyInvoiceViewModel model, string userId)
        //{
        //    var approvalByOrderId = model.OrderApprovals?.ToDictionary(a => a.OrderId, a => a.IsApproved)
        //        ?? new Dictionary<int, bool>();

        //    foreach (var orderId in model.WarrantyOrderIds)
        //    {
        //        var isApproved = approvalByOrderId.TryGetValue(orderId, out var approved) && approved;

        //        _context.WarrantyInvoiceDetails.Add(new WarrantyInvoiceDetail
        //        {
        //            WarrantyInvoiceHeaderId = invoiceHeaderId,
        //            WarrantyOrderHeaderId = orderId,
        //            IsApproved = isApproved,
        //            CreatedBy = userId,
        //            CreatedDate = DateTime.Now
        //        });

        //        await SnapshotOrderGridRow(invoiceHeaderId, orderId);
        //    }

        //    await _context.SaveChangesAsync();
        //}
        //private async Task SnapshotOrderGridRow(int invoiceHeaderId, int orderId)
        //{
        //    var order = await _context.WarrantyOrders
        //        .Include(o => o.WarrantyOrderDetails)
        //        .FirstOrDefaultAsync(o => o.Id == orderId);

        //    if (order == null)
        //        return;

        //    var locationName = !string.IsNullOrWhiteSpace(order.Location)
        //        ? await _context.LocationMasters
        //            .Where(l => l.Loccode == order.Location)
        //            .Select(l => l.Locname)
        //            .FirstOrDefaultAsync()
        //        : null;
        //    var partyName = order.SupplierId > 0
        //        ? await _context.LedgerMasters
        //            .Where(l => l.Id == order.SupplierId)
        //            .Select(l => l.LedgerName)
        //            .FirstOrDefaultAsync()
        //        : null;

        //    var totalAmount = await _context.WarrantyOrderGridDetails
        //        .Where(g => g.WarrantyOrderHeaderId == orderId)
        //        .SumAsync(g => (decimal?)g.TotalAmount) ?? 0;

        //    var totalMrp = await _context.WarrantyOrderGridDetails
        //        .Where(g => g.WarrantyOrderHeaderId == orderId)
        //        .SumAsync(g => (decimal?)g.Mrp) ?? 0;

        //    _context.WarrantyInvoiceGridDetails.Add(new WarrantyInvoiceGridDetail
        //    {
        //        WarrantyInvoiceHeaderId = invoiceHeaderId,
        //        WarrantyOrderHeaderId = orderId,
        //        OrderNo = order.OrderNo,
        //        OrderDate = order.OrderDate,
        //        BatchNo = order.BatchNo,
        //        BatchDate = order.BatchDate,
        //        Location = order.Location,
        //        LocationName = locationName,
        //        ClaimType = order.ClaimType,
        //        SupplierId = order.SupplierId,
        //        PartyName = partyName,
        //        TotalClaims = order.WarrantyOrderDetails.Count,
        //        TotalAmount = totalAmount,
        //        TotalMrp = totalMrp
        //    });
        //}


        public async Task<bool> DeleteWarrantyInvoice(int id, string userId)
        {
            var header = await _context.WarrantyInvoices
                .FirstOrDefaultAsync(x => x.Id == id && x.IsActive);

            if (header == null)
                return false;

            header.IsActive = false;
            header.UpdatedBy = userId;
            header.UpdatedDate = DateTime.Now;

            await _context.SaveChangesAsync();
            return true;
        }


        public async Task<WarrantyInvoiceViewModel?> GetWarrantyInvoiceById(int id)
        {
            var header = await _context.WarrantyInvoices
                .FirstOrDefaultAsync(x => x.Id == id);

            if (header == null)
                return null;

            var approvalByOrderId = await _context.WarrantyInvoiceDetails
                .Where(d => d.WarrantyInvoiceHeaderId == id)
                .ToDictionaryAsync(d => d.WarrantyOrderHeaderId, d => d.IsApproved);

            var gridRows = await _context.WarrantyInvoiceGridDetails
                .Where(g => g.WarrantyInvoiceHeaderId == id)
                .ToListAsync();

            var kind = await ResolveInvoiceKind(header.Id, header.InvoiceNo, header.BatchNo, header.DealerCode);

            var orders = new List<WarrantyOrderSummaryViewModel>();
            foreach (var g in gridRows)
            {
                orders.Add(new WarrantyOrderSummaryViewModel
                {
                    Id = g.WarrantyOrderHeaderId,
                    OrderNo = g.OrderNo,
                    OrderDate = g.OrderDate,
                    BatchNo = g.BatchNo,
                    BatchDate = g.BatchDate,
                    Location = g.Location,
                    LocationName = g.LocationName,
                    ClaimType = g.ClaimType,
                    SupplierId = g.SupplierId,
                    PartyName = g.PartyName,
                    TotalClaims = g.TotalClaims,
                    TotalAmount = g.TotalAmount,
                    TotalMrp = g.TotalMrp,
                    IsApproved = approvalByOrderId.TryGetValue(g.WarrantyOrderHeaderId, out var approved) && approved,
                    InvoicePrefix = header.InvoicePrefix,
                    InvoiceNo = header.InvoiceNo,
                    InvoiceBatchNo = header.BatchNo,
                    //Claims = await GetClaimsForOrder(g.WarrantyOrderHeaderId)
                    Claims = await GetClaimsForOrder(g.WarrantyOrderHeaderId, kind)
                });
            }

            return new WarrantyInvoiceViewModel
            {
                Id = header.Id,
                DealerCode = header.DealerCode,
                DateFrom = header.DateFrom,
                DateTo = header.DateTo,
                BatchNo = header.BatchNo,
                BatchDate = header.BatchDate,
                InvoicePrefix = header.InvoicePrefix,
                InvoiceNo = header.InvoiceNo,
                InvoiceDate = header.InvoiceDate,
                ClaimType = header.ClaimType,
                SupplierId = header.SupplierId,
                IsApproved = header.IsApproved,
                IsActive = header.IsActive,
                WarrantyOrderIds = orders.Select(o => o.Id).ToList(),
                Orders = orders
            };
        }
        //private async Task<List<WarrantyJCClaimFullViewModel>> GetClaimsForOrder(int orderId)
        //{
        //    var orderGridRows = await _context.WarrantyOrderGridDetails
        //        .Where(g => g.WarrantyOrderHeaderId == orderId)
        //        .ToListAsync();
        private async Task<List<WarrantyJCClaimFullViewModel>> GetClaimsForOrder(int orderId, string? kind = null)
        {
            var orderGridRows = await _context.WarrantyOrderGridDetails
                .Where(g => g.WarrantyOrderHeaderId == orderId
                         && (kind == null || g.ItemType == kind))
                .ToListAsync();

            var approvalByClaimId = await _context.WarrantyOrderDetails
                .Where(d => d.WarrantyOrderHeaderId == orderId)
                .ToDictionaryAsync(d => d.WarrantyJcclaimId, d => d.IsApproved);

            var claimIds = orderGridRows.Select(row => row.WarrantyJcclaimId).Distinct().ToArray();
            var claimLinks = await _context.WarrantyJcclaims
                .AsNoTracking()
                .Where(claim => claimIds.Contains(claim.Id))
                .Select(claim => new { claim.Id, claim.RepairBillHeaderId, claim.Ffirid })
                .ToListAsync();
            var repairBillIds = claimLinks
                .Where(claim => claim.RepairBillHeaderId.HasValue)
                .Select(claim => claim.RepairBillHeaderId!.Value)
                .Distinct()
                .ToArray();
            var b2bRepairBillIds = await _context.RepairBillHeaders
                .AsNoTracking()
                .Where(bill => repairBillIds.Contains(bill.Id)
                    && (bill.B2BJobCardId.HasValue || !string.IsNullOrWhiteSpace(bill.B2BJobCardNumber)))
                .Select(bill => bill.Id)
                .ToListAsync();
            var ffirIds = claimLinks
                .Where(claim => claim.Ffirid.HasValue)
                .Select(claim => claim.Ffirid!.Value)
                .Distinct()
                .ToArray();
            var b2bFfirIds = await _context.Ffirheaders
                .AsNoTracking()
                .Where(ffir => ffirIds.Contains(ffir.Id) && ffir.B2BJobCardId.HasValue)
                .Select(ffir => ffir.Id)
                .ToListAsync();
            var b2bClaimIds = claimLinks
                .Where(claim => (claim.RepairBillHeaderId.HasValue
                        && b2bRepairBillIds.Contains(claim.RepairBillHeaderId.Value))
                    || (claim.Ffirid.HasValue && b2bFfirIds.Contains(claim.Ffirid.Value)))
                .Select(claim => claim.Id)
                .ToHashSet();

            return orderGridRows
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
                        RecordType = b2bClaimIds.Contains(grp.Key) ? "B2B" : "B2C",
                        JobCardNo = first.JobCardNo,
                        JobCardDate = first.JobCardDate,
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
                                Id = g.Id,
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
                                Mrp = g.Mrp

                            }).ToList()
                    };
                }).ToList();
        }




        public async Task<List<WarrantyOrderSummaryViewModel>> GetPendingOrders(string dealerCode)
{
    var orders = await _context.WarrantyOrders
        .Where(o => o.DealerCode == dealerCode && o.IsActive
            && !_context.WarrantyInvoiceDetails.Any(d =>
                d.WarrantyOrderHeaderId == o.Id &&
                _context.WarrantyInvoices.Any(i => i.Id == d.WarrantyInvoiceHeaderId && i.IsActive)))
        .OrderBy(o => o.Id)
        .ToListAsync();

    var result = new List<WarrantyOrderSummaryViewModel>();
    foreach (var o in orders)
    {
        var locName = !string.IsNullOrWhiteSpace(o.Location)
            ? await _context.LocationMasters.Where(l => l.Loccode == o.Location)
                .Select(l => l.Locname).FirstOrDefaultAsync()
            : null;

        var claims = await GetClaimsForOrder(o.Id);

        result.Add(new WarrantyOrderSummaryViewModel
        {
            Id = o.Id,
            OrderNo = o.OrderNo,
            OrderDate = o.OrderDate,
            BatchNo = o.BatchNo,
            BatchDate = o.BatchDate,
            Location = o.Location,
            LocationName = locName,
            ClaimType = o.ClaimType,
            SupplierId = o.SupplierId,
            TotalClaims = claims.Count,
            IsApproved = true,
            Claims = claims
        });
    }
    return result;
}

        // --- Search / List ----------------------------------------------------

        public async Task<WarrantyInvoiceSearchResultViewModel> SearchWarrantyInvoices(WarrantyInvoiceSearchViewModel filter)
        {
            var query = _context.WarrantyInvoices.AsQueryable();


           
            // Scopes results to the requesting dealer - this was missing
            // entirely before, so SearchWarrantyInvoices was returning every
            // dealer's invoices globally rather than just the caller's own.
            if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                query = query.Where(x => x.DealerCode == filter.DealerCode);

            if (filter.DateFrom.HasValue)
                query = query.Where(x => x.InvoiceDate >= filter.DateFrom.Value);

            if (filter.DateTo.HasValue)
                query = query.Where(x => x.InvoiceDate <= filter.DateTo.Value);

            if (!string.IsNullOrWhiteSpace(filter.BatchNo))
                query = query.Where(x => x.BatchNo == filter.BatchNo);

            // Single InvoiceNo check, matched against InvoicePrefix+InvoiceNo
            // concatenated - the same value shown in the list grid and returned
            // by the typeahead (e.g. "WR/26-27/1") - not InvoiceNo alone.
            if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
                query = query.Where(x => (x.InvoicePrefix + x.InvoiceNo) == filter.InvoiceNo);

            if (!string.IsNullOrWhiteSpace(filter.ClaimType))
                query = query.Where(x => x.ClaimType == filter.ClaimType);

            if (filter.SupplierId.HasValue)
                query = query.Where(x => x.SupplierId == filter.SupplierId.Value);

            if (!string.IsNullOrWhiteSpace(filter.Location))
                query = query.Where(x => _context.WarrantyInvoiceGridDetails
                    .Any(g => g.WarrantyInvoiceHeaderId == x.Id && g.Location == filter.Location));

            if (filter.IsApproved.HasValue)
                query = query.Where(x => x.IsApproved == filter.IsApproved.Value);

            if (!string.IsNullOrWhiteSpace(filter.ClaimInvoiceNo))
                query = query.Where(x => _context.WarrantyInvoiceDetails
                    .Any(d => d.WarrantyInvoiceHeaderId == x.Id &&
                         _context.WarrantyOrderGridDetails.Any(g =>
                             g.WarrantyOrderHeaderId == d.WarrantyOrderHeaderId && g.InvoiceNo == filter.ClaimInvoiceNo)));

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.InvoiceDate)
                .ThenByDescending(x => x.Id)
                .Skip((filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .Select(x => new WarrantyInvoiceListViewModel
                {
                    Id = x.Id,
                    BatchNo = x.BatchNo,
                    BatchDate = x.BatchDate,
                    InvoicePrefix = x.InvoicePrefix,
                    InvoiceNo = x.InvoiceNo,
                    InvoiceDate = x.InvoiceDate,
                    ClaimType = x.ClaimType,
                    SupplierId = x.SupplierId,
                    TotalOrders = x.WarrantyInvoiceDetails.Count,
                    IsApproved = x.IsApproved,
                    IsActive = x.IsActive,
                    DateFrom = x.DateFrom,
                    DateTo = x.DateTo,
                    ErpInvoiceNo = x.ErpUniqueId
                })
                .ToListAsync();

            //foreach (var item in items)
            //{
            //    var itemTypes = await (
            //        from d in _context.WarrantyInvoiceDetails
            //        join g in _context.WarrantyOrderGridDetails
            //            on d.WarrantyOrderHeaderId equals g.WarrantyOrderHeaderId
            //        where d.WarrantyInvoiceHeaderId == item.Id && g.ItemType != null
            //        select g.ItemType
            //    ).Distinct().ToListAsync();

            //    item.ClaimSubType = itemTypes.Count switch
            //    {
            //        0 => null,
            //        1 => $"Warranty -{(itemTypes[0] == "Labour" ? "Labour" : "Parts")}",
            //        _ => "Warranty -Mixed"
            //    };

            //    item.LocationName = await _context.WarrantyInvoiceGridDetails
            //        .Where(g => g.WarrantyInvoiceHeaderId == item.Id)
            //        .OrderBy(g => g.Id)
            //        .Select(g => g.LocationName)
            ////        .FirstOrDefaultAsync();

            foreach (var item in items)
            {
                var itemTypes = await (
                    from d in _context.WarrantyInvoiceDetails
                    join g in _context.WarrantyOrderGridDetails
                        on d.WarrantyOrderHeaderId equals g.WarrantyOrderHeaderId
                    where d.WarrantyInvoiceHeaderId == item.Id && g.ItemType != null
                    select g.ItemType
                ).Distinct().ToListAsync();

                if (itemTypes.Count > 1)
                {
                    var self = await _context.WarrantyInvoices
                        .Where(h => h.Id == item.Id)
                        .Select(h => new { h.DealerCode, h.BatchNo })
                        .FirstAsync();

                    bool hasSibling = await _context.WarrantyInvoices.AnyAsync(x =>
                        x.Id != item.Id && x.IsActive &&
                        x.DealerCode == self.DealerCode && x.BatchNo == self.BatchNo);

                    if (hasSibling && int.TryParse(item.InvoiceNo, out int no))
                        item.ClaimSubType = no % 2 == 1 ? "Warranty -Labour" : "Warranty -Parts";
                    else
                        item.ClaimSubType = "Warranty -Mixed";
                }
                else
                {
                    item.ClaimSubType = itemTypes.Count == 0
                        ? null
                        : $"Warranty -{(itemTypes[0] == "Labour" ? "Labour" : "Parts")}";
                }

                    item.LocationName = await _context.WarrantyInvoiceGridDetails
                    .Where(g => g.WarrantyInvoiceHeaderId == item.Id)
                    .OrderBy(g => g.Id)
                    .Select(g => g.LocationName)
                    .FirstOrDefaultAsync();
            
            }

            return new WarrantyInvoiceSearchResultViewModel
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = filter.PageNumber,
                PageSize = filter.PageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)filter.PageSize)
            };
        }

        //public async Task<(string BatchNo, string InvoicePrefix, string InvoiceNo)> GetNextInvoiceNumbers(string dealerCode)
        //{
        //    var today = DateTime.Now;
        //    var financialYearSuffix = GetFinancialYearSuffix(today);
        //    var batchPrefix = $"BT/{financialYearSuffix}/";

        //    var existingBatchNos = await _context.WarrantyInvoices
        //        .Where(x => x.DealerCode == dealerCode && x.BatchNo.StartsWith(batchPrefix))
        //        .Select(x => x.BatchNo)
        //        .ToListAsync();

        //    int maxBatchSeq = 0;
        //    foreach (var b in existingBatchNos)
        //    {
        //        var parts = b.Split('/');
        //        var numPart = parts.Length > 0 ? parts[parts.Length - 1] : null;
        //        if (int.TryParse(numPart, out int seq) && seq > maxBatchSeq)
        //            maxBatchSeq = seq;
        //    }

        //    var batchNo = $"{batchPrefix}{maxBatchSeq + 1}";
        //    var invoicePrefix = $"WR/{financialYearSuffix}/";
        //    var invoiceNo = $"{maxBatchSeq + 1}";

        //    return (batchNo, invoicePrefix, invoiceNo);
        //}
        public async Task<(string BatchNo, string InvoicePrefix, string InvoiceNo)> GetNextInvoiceNumbers(string dealerCode)
        {
            var today = DateTime.Now;
            var fy = GetFinancialYearSuffix(today);
            var batchPrefix = $"BT/{fy}/";
            var invoicePrefix = $"WR/{fy}/";

            // Invoice No: ODD number (Labour). Parts = Labour + 1 (EVEN).
            var existingNos = await _context.WarrantyInvoices
                .Where(x => x.DealerCode == dealerCode && x.InvoicePrefix == invoicePrefix)
                .Select(x => x.InvoiceNo)
                .ToListAsync();

            int maxNo = 0;
            foreach (var n in existingNos)
                if (int.TryParse(n, out int v) && v > maxNo) maxNo = v;

            int labourNo = (maxNo % 2 == 0) ? maxNo + 1 : maxNo + 2;

           
            var existingBatchNos = await _context.WarrantyInvoices
                .Where(x => x.DealerCode == dealerCode && x.BatchNo.StartsWith(batchPrefix))
                .Select(x => x.BatchNo)
                .ToListAsync();

            int maxBatchSeq = 0;
            foreach (var b in existingBatchNos)
            {
                var last = b.Split('/').LastOrDefault();
                if (int.TryParse(last, out int seq) && seq > maxBatchSeq)
                    maxBatchSeq = seq;
            }

            return ($"{batchPrefix}{maxBatchSeq + 1}", invoicePrefix, labourNo.ToString());
        }
        private static string GetFinancialYearSuffix(DateTime date)
        {
            int startYear = date.Month >= 4 ? date.Year : date.Year - 1;
            int endYear = startYear + 1;
            return $"{startYear % 100:D2}-{endYear % 100:D2}";
        }



        private async Task<string?> ResolveInvoiceKind(int invoiceId, string? invoiceNo, string? batchNo, string? dealerCode)
        {
            if (!int.TryParse(invoiceNo, out var no)) return null;

            bool hasSibling = await _context.WarrantyInvoices.AnyAsync(x =>
                x.Id != invoiceId && x.IsActive &&
                x.DealerCode == dealerCode && x.BatchNo == batchNo);

            if (!hasSibling) return null;

            return no % 2 == 1 ? "Labour" : "Part";
        }

        private class InvoicePdfLine
        {
            public string? ClaimNoDisplay { get; set; }
            public DateTime? ClaimDate { get; set; }
            public string? ChassisNo { get; set; }
            public string? ModelName { get; set; }
            public string? BatteryType { get; set; }
            public string? PartCode { get; set; }
            public string? PartDescription { get; set; }
            public string? LabourCode { get; set; }
            public string? LabourDescription { get; set; }
            public string? Hsn { get; set; }
            public decimal Qty { get; set; }
            public decimal Rate { get; set; }
            public decimal IgstPercent { get; set; }
            public decimal IgstAmount { get; set; }
            public decimal TotalAmount { get; set; }
            public string? DealerCode { get; set; }
            public string? JobCardNo { get; set; }
            public DateTime? SaleDate { get; set; }
            public DateTime? FailureDate { get; set; }
            public int? Kms { get; set; }
        }

        private class InvoicePdfData
        {
            public WarrantyInvoice Header { get; set; } = null!;
            public DealerMaster? Dealer { get; set; }
            public LedgerMaster? Supplier { get; set; }
            public string? SupplierCityName { get; set; }
            public string? SupplierStateName { get; set; }
            public List<InvoicePdfLine> PartLines { get; set; } = new();
            public List<InvoicePdfLine> LabourLines { get; set; } = new();
        }

        private async Task<InvoicePdfData?> BuildInvoicePdfData(int invoiceId)
        {
            var header = await _context.WarrantyInvoices.FirstOrDefaultAsync(x => x.Id == invoiceId);
            if (header == null)
                return null;

            var dealer = !string.IsNullOrWhiteSpace(header.DealerCode)
                ? await _context.DealerMasters.FirstOrDefaultAsync(d => d.Dealercode == header.DealerCode)
                : null;

            var supplier = header.SupplierId.HasValue
                ? await _context.LedgerMasters.FirstOrDefaultAsync(l => l.Id == header.SupplierId.Value)
                : null;

            string? supplierCityName = null;
            string? supplierStateName = null;
            if (supplier != null)
            {
                if (supplier.City.HasValue)
                    supplierCityName = await _context.Cities
                        .Where(c => c.CityId == supplier.City.Value)
                        .Select(c => c.CityName)
                        .FirstOrDefaultAsync();

                if (supplier.State.HasValue)
                    supplierStateName = await _context.States
                        .Where(s => s.StateId == supplier.State.Value)
                        .Select(s => s.StateName)
                        .FirstOrDefaultAsync();
            }

            var orderIds = await _context.WarrantyInvoiceDetails
                .Where(d => d.WarrantyInvoiceHeaderId == invoiceId)
                .Select(d => d.WarrantyOrderHeaderId)
                .ToListAsync();

            var kind = await ResolveInvoiceKind(header.Id, header.InvoiceNo, header.BatchNo, header.DealerCode);

            //var gridRows = await _context.WarrantyOrderGridDetails
            //    .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null)
            //    .ToListAsync();
            var gridRows = await _context.WarrantyOrderGridDetails
                .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null
                  && (kind == null || g.ItemType == kind))
                 .ToListAsync();

            var partLines = new List<InvoicePdfLine>();
            var labourLines = new List<InvoicePdfLine>();

            foreach (var g in gridRows)
            {
                var isLabour = g.ItemType == "Labour";

                string? modelName = null;
                var chassisDetail = !string.IsNullOrWhiteSpace(g.ChassisNo)
                    ? await _context.ChassisDetails.FirstOrDefaultAsync(c => c.ChassisNo == g.ChassisNo)
                    : null;

                // Battery chemistry ("Battery Type" on the reference layout) -
                // latest ChassisBatteryDetails row for this chassis, same
                // lookup pattern GenerateWarrantyJCClaimPdf already uses for
                // Motor/Battery/Charger numbers.
                string? batteryType = !string.IsNullOrWhiteSpace(g.ChassisNo)
                    ? await _context.ChassisBatteryDetails
                        .Where(x => x.ChassisNo == g.ChassisNo)
                        .OrderByDescending(x => x.CreatedDate)
                        .Select(x => x.BatteryChemical)
                        .FirstOrDefaultAsync()
                    : null;

                // Date of Failure - via this line's own claim -> FFIR
                // (WarrantyJcclaim.Ffirid -> Ffirheader.FailureDate).
                // WarrantyOrderGridDetail carries WarrantyJcclaimId (confirmed
                // real - already used to group claims in GetWarrantyOrderById),
                // so this resolves per-line correctly rather than assuming one
                // claim per invoice.
                DateTime? failureDate = null;
                var claimFfirId = await _context.WarrantyJcclaims
                    .Where(c => c.Id == g.WarrantyJcclaimId)
                    .Select(c => c.Ffirid)
                    .FirstOrDefaultAsync();
                if (claimFfirId.HasValue)
                {
                    failureDate = await _context.Ffirheaders
                        .Where(f => f.Id == claimFfirId.Value)
                        .Select(f => f.FailureDate)
                        .FirstOrDefaultAsync();
                }

                if (!string.IsNullOrWhiteSpace(chassisDetail?.ItemCode))
                {
                    var item = await _context.ItemMasters.FirstOrDefaultAsync(i => i.Itemcode == chassisDetail.ItemCode);
                    modelName = item?.Itemname ?? item?.Displayname;
                }

                string? hsn = null;

                if (isLabour)
                {
                    if (!string.IsNullOrWhiteSpace(g.LabourCode))
                    {
                        hsn = await _context.LabourMasters
                            .Where(l => l.LabourCode == g.LabourCode)
                            .Select(l => l.Hsncode)
                            .FirstOrDefaultAsync();

                        if (string.IsNullOrWhiteSpace(hsn))
                        {
                            hsn = await _context.PartWiseLabourMasters
                                .Where(l => l.LabourCode == g.LabourCode)
                                .Select(l => l.Hsncode)
                                .FirstOrDefaultAsync();
                        }
                    }
                }
                else
                {
                   
                    var partCodeClean = g.PartCode?.Trim();
                    var partNameClean = g.PartName?.Trim();

                    if (!string.IsNullOrWhiteSpace(partCodeClean))
                    {
                        hsn = await _context.ItemMasters
                            .Where(i => i.Itemcode.Trim() == partCodeClean)
                            .Select(i => i.Hsncode)
                            .FirstOrDefaultAsync();
                    }

                    if (string.IsNullOrWhiteSpace(hsn) && !string.IsNullOrWhiteSpace(partNameClean))
                    {
                        hsn = await _context.ItemMasters
                            .Where(i => i.Itemname.Trim() == partNameClean)
                            .Select(i => i.Hsncode)
                            .FirstOrDefaultAsync();
                    }
                }

               



                //string? hsn = null;
                //if (isLabour && !string.IsNullOrWhiteSpace(g.LabourCode))
                //{
                //    hsn = await _context.LabourMasters
                //        .Where(l => l.LabourCode == g.LabourCode)
                //        .Select(l => l.Hsncode)
                //        .FirstOrDefaultAsync();
                //}

                //if (string.IsNullOrWhiteSpace(hsn))
                //{
                //    hsn = await _context.PartWiseLabourMasters
                //        .Where(l => l.LabourCode == g.LabourCode)
                //        .Select(l => l.Hsncode)
                //        .FirstOrDefaultAsync();
                //}

                ////else if (!isLabour && !string.IsNullOrWhiteSpace(g.PartCode))
                ////{
                ////    hsn = await _context.ItemMasters
                ////        .Where(i => i.Itemcode == g.PartCode)
                ////        .Select(i => i.Hsncode)
                ////        .FirstOrDefaultAsync();
                ////}
                //else if (!isLabour)
                //{
                //    var partKey = !string.IsNullOrWhiteSpace(g.PartCode) ? g.PartCode : g.PartName;

                //    if (!string.IsNullOrWhiteSpace(partKey))
                //    {
                //        hsn = await _context.ItemMasters
                //            .Where(i => i.Itemcode == partKey || i.Itemname == partKey)
                //            .Select(i => i.Hsncode)
                //            .FirstOrDefaultAsync();
                //    }
                //}

                var line = new InvoicePdfLine
                {
                    ClaimNoDisplay = g.ClaimNo,
                    ClaimDate = g.ClaimDate,
                    ChassisNo = g.ChassisNo,
                    ModelName = modelName,
                    BatteryType = batteryType,
                    PartCode = g.PartCode,
                    PartDescription = g.PartDescription,
                    LabourCode = g.LabourCode,
                    LabourDescription = g.LabourDescription,
                    Hsn = hsn,
                    Qty = g.Quantity ?? 0,
                    Rate = g.TotalAmount.HasValue && (g.Quantity ?? 0) > 0
        ? Math.Round((g.TotalAmount.Value - (g.IgstAmount ?? 0)) / (g.Quantity ?? 1), 2)
        : 0,
                    IgstPercent = g.IgstPercent ?? 0,
                    IgstAmount = g.IgstAmount ?? 0,
                    TotalAmount = g.TotalAmount ?? 0,
                    DealerCode = header.DealerCode,
                    JobCardNo = g.JobCardNo,
                    SaleDate = chassisDetail?.SaleDate,
                    FailureDate = failureDate,
                    Kms = (int?)g.Kms,
                };

                if (isLabour) labourLines.Add(line);
                else partLines.Add(line);
            }

            return new InvoicePdfData
            {
                Header = header,
                Dealer = dealer,
                Supplier = supplier,
                SupplierCityName = supplierCityName,
                SupplierStateName = supplierStateName,
                PartLines = partLines,
                LabourLines = labourLines
            };
        }

        // Shared header block (dealer + receiver/consignee) - identical
        // structure across the Part and Labour PDFs, per the reference layout.
        private void RenderInvoiceHeader(QuestPDF.Infrastructure.IContainer container, InvoicePdfData data, string title)
        {
            container.Column(col =>
            {
                col.Item().AlignCenter().Text(data.Dealer?.Compname ?? data.Header.DealerCode ?? "").FontSize(14).Bold();
                col.Item().AlignCenter().Text(string.Join(", ", new[] {
                    data.Dealer?.Adress1, data.Dealer?.Adress2, data.Dealer?.City, data.Dealer?.State, data.Dealer?.Pin
                }.Where(s => !string.IsNullOrWhiteSpace(s)))).FontSize(8);
                col.Item().AlignCenter().Text($"Phone No. {data.Dealer?.PhoneOff} {data.Dealer?.Mobile}").FontSize(8);
                col.Item().AlignCenter().Text($"GSTIN No. :{data.Dealer?.CompgstinNo}").FontSize(8);
                col.Item().AlignCenter().Text($"PAN NO:- {data.Dealer?.Pan}").FontSize(8);

                col.Item().PaddingTop(6).AlignCenter().Text(title).FontSize(12).Bold();

                col.Item().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem().Text($"Invoice No : {data.Header.InvoicePrefix}{data.Header.InvoiceNo}");
                    row.RelativeItem().AlignRight().Text($"Invoice Date : {data.Header.InvoiceDate:dd-MM-yyyy}");
                });
                col.Item().Row(row =>
                {
                    row.RelativeItem().Text($"Batch No : {data.Header.BatchNo}");
                    row.RelativeItem().AlignRight().Text($"Batch Date : {data.Header.BatchDate:dd-MM-yyyy}");
                });

            
                col.Item().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Details of Receiver (Billed to)").Bold().Underline();
                        c.Item().Text($"Name : {data.Supplier?.LedgerName}");
                        c.Item().Text($"Address : {data.Supplier?.Address}");
                        c.Item().Text($"State : {data.SupplierStateName}");
                        c.Item().Text($"City : {data.SupplierCityName}");
                        c.Item().Text($"GSTIN : {data.Supplier?.Gstno}");
                    });
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Consignee Address").Bold().Underline();
                        c.Item().Text($"Name : {data.Supplier?.LedgerName}");
                        c.Item().Text($"Address : {data.Supplier?.Address}");
                        c.Item().Text($"State : {data.SupplierStateName}");
                        c.Item().Text($"City : {data.SupplierCityName}");
                        c.Item().Text($"GSTIN : {data.Supplier?.Gstno}");
                    });
                });
            });
        }

        private byte[] RenderLineItemInvoicePdf(InvoicePdfData data, List<InvoicePdfLine> lines, string title, bool isLabour)
        {
            decimal totalQty = lines.Sum(l => l.Qty);
            decimal totalRate = lines.Sum(l => l.Rate);
            decimal totalIgst = lines.Sum(l => l.IgstAmount);
            decimal totalAmount = lines.Sum(l => l.TotalAmount);
            decimal roundedAmount = Math.Round(totalAmount, MidpointRounding.AwayFromZero);
            decimal roundOff = roundedAmount - totalAmount;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(8));

                    page.Content().Column(col =>
                    {
                        col.Item().Element(c => RenderInvoiceHeader(c, data, "Warranty Invoice"));

                        // FIX: restructured from 11 columns to 10, matching the
                        // reference layout - Qty and Rate are merged into a
                        // single two-line cell, and Model Name now includes
                        // Battery Type on a second line beneath it.
                        col.Item().PaddingTop(8).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(25);    // Sr.No
                                columns.RelativeColumn(1.3f);  // Claim No/Date
                                columns.RelativeColumn(1.2f);  // Chassis No
                                columns.RelativeColumn(1.1f);  // Model Name / Battery Type
                                columns.RelativeColumn(2.0f);  // Part/Labour Number Description
                                columns.RelativeColumn(0.9f);  // Inward/Outward Serial
                                columns.RelativeColumn(0.8f);  // HSN/SAC
                                columns.RelativeColumn(0.9f);  // Qty / Rate (merged)
                                columns.RelativeColumn(0.9f);  // IGST
                                columns.RelativeColumn(0.9f);  // Amount
                            });

                            void HeaderCell(string text) => table.Cell().Border(1).Background(Colors.Grey.Lighten3).Padding(3).Text(text).Bold();

                            HeaderCell("Sr.No");
                            HeaderCell("Claim No\nClaim Date");
                            HeaderCell("Chassis No");
                            HeaderCell("Model Name\nBattery Type");
                            HeaderCell(isLabour ? "Labour Code\nDescription" : "Part Number\nDescription");
                            HeaderCell("Inward Serial\nOutward Serial");
                            HeaderCell("HSN/SAC Code");
                            HeaderCell("Qty\nRate");
                            HeaderCell("IGST");
                            HeaderCell("Amount");

                            int srNo = 1;
                            foreach (var line in lines)
                            {
                                table.Cell().Border(1).Padding(3).Text(srNo++.ToString());
                                table.Cell().Border(1).Padding(3).Text($"{line.ClaimNoDisplay}\n{line.ClaimDate:dd-MM-yyyy}");
                                table.Cell().Border(1).Padding(3).Text(line.ChassisNo ?? "");
                                table.Cell().Border(1).Padding(3).Text(
                                    string.IsNullOrWhiteSpace(line.BatteryType) ? (line.ModelName ?? "") : $"{line.ModelName}\n{line.BatteryType}");
                                table.Cell().Border(1).Padding(3).Text(
                                    isLabour ? $"{line.LabourCode}\n{line.LabourDescription}" : $"{line.PartCode}\n{line.PartDescription}");
                                // Inward/Outward Serial - GENUINELY UNCONFIRMED, left blank.
                                table.Cell().Border(1).Padding(3).Text("");
                                table.Cell().Border(1).Padding(3).Text(line.Hsn ?? "");
                                table.Cell().Border(1).AlignRight().Padding(3).Text($"{line.Qty:0.##}\n{line.Rate:0.00}");
                                table.Cell().Border(1).AlignRight().Padding(3).Text($"({line.IgstPercent:0.##})\n{line.IgstAmount:0.00}");
                                table.Cell().Border(1).AlignRight().Padding(3).Text(line.TotalAmount.ToString("0.00"));
                            }

                            table.Cell().ColumnSpan(7).Border(1).Padding(3).AlignRight().Text("TOTAL").Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text($"{totalQty:0.##}\n{totalRate:0.00}").Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(totalIgst.ToString("0.00")).Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(totalAmount.ToString("0.00")).Bold();

                            table.Cell().ColumnSpan(9).Border(1).Padding(3).AlignRight().Text("Round Off");
                            table.Cell().Border(1).AlignRight().Padding(3).Text(roundOff.ToString("0.00"));

                            table.Cell().ColumnSpan(9).Border(1).Padding(3).AlignRight().Text("Net Amount").Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(roundedAmount.ToString("0.00")).Bold();
                        });

                        // ---- Tax Summary HSN Wise ----
                        // Groups by HSN code. CGST/SGST always 0 - the
                        // confirmed data model only ever populates IGST for
                        // warranty claims (InsertWarrantyJCClaim only ever
                        // maps IgstAmount, never CGST/SGST separately).
                        col.Item().PaddingTop(8).Text("Tax Summary HSN Wise").Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(25);   // Sr.No
                                columns.RelativeColumn(1.2f); // HSN Code
                                columns.RelativeColumn(1.2f); // Taxable Value
                                columns.RelativeColumn(1.0f); // SGST Rate
                                columns.RelativeColumn(1.0f); // SGST Amount
                                columns.RelativeColumn(1.0f); // CGST Rate
                                columns.RelativeColumn(1.0f); // CGST Amount
                                columns.RelativeColumn(1.0f); // IGST Rate
                                columns.RelativeColumn(1.0f); // IGST Amount
                                columns.RelativeColumn(1.2f); // Total Tax Amount
                            });

                            void HHeader(string text) => table.Cell().Border(1).Background(Colors.Grey.Lighten3).Padding(3).Text(text).Bold();

                            HHeader("Sr.No"); HHeader("HSN Code"); HHeader("Taxable Value");
                            HHeader("SGST Rate%"); HHeader("SGST Amount");
                            HHeader("CGST Rate%"); HHeader("CGST Amount");
                            HHeader("IGST Rate%"); HHeader("IGST Amount");
                            HHeader("Total Tax Amount");

                            var hsnGroups = lines
                                .GroupBy(l => l.Hsn ?? "")
                                .Select(g => new
                                {
                                    Hsn = g.Key,
                                    TaxableValue = g.Sum(l => l.Rate * l.Qty),
                                    IgstPercent = g.First().IgstPercent,
                                    IgstAmount = g.Sum(l => l.IgstAmount)
                                })
                                .ToList();

                            int hsnSrNo = 1;
                            decimal hsnTaxableTotal = 0, hsnIgstTotal = 0;

                            foreach (var g in hsnGroups)
                            {
                                hsnTaxableTotal += g.TaxableValue;
                                hsnIgstTotal += g.IgstAmount;

                                table.Cell().Border(1).Padding(3).Text(hsnSrNo++.ToString());
                                table.Cell().Border(1).Padding(3).Text(g.Hsn);
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.TaxableValue.ToString("0.00"));
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0");
                                table.Cell().Border(1).AlignRight().Padding(3).Text($"{g.IgstPercent:0.##}%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.IgstAmount.ToString("0.00"));
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.IgstAmount.ToString("0.00"));
                            }

                            table.Cell().ColumnSpan(2).Border(1).Padding(3).Text("Total:").Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(hsnTaxableTotal.ToString("0.000")).Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text("0.000").Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text("0.000").Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text(hsnIgstTotal.ToString("0.000")).Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(hsnIgstTotal.ToString("0.000")).Bold();
                        });
                        col.Item().PaddingTop(8).Text("Tax Summary GST Wise").Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(25);   // Sr.No
                                columns.RelativeColumn(1.2f); // Taxable Value
                                columns.RelativeColumn(1.0f); // SGST Rate
                                columns.RelativeColumn(1.0f); // SGST Amount
                                columns.RelativeColumn(1.0f); // CGST Rate
                                columns.RelativeColumn(1.0f); // CGST Amount
                                columns.RelativeColumn(1.0f); // IGST Rate
                                columns.RelativeColumn(1.0f); // IGST Amount
                                columns.RelativeColumn(1.2f); // Total Tax Amount
                            });

                            void GHeader(string text) => table.Cell().Border(1).Background(Colors.Grey.Lighten3).Padding(3).Text(text).Bold();

                            GHeader("Sr.No"); GHeader("Taxable Value");
                            GHeader("SGST Rate%"); GHeader("SGST Amount");
                            GHeader("CGST Rate%"); GHeader("CGST Amount");
                            GHeader("IGST Rate%"); GHeader("IGST Amount");
                            GHeader("Total Tax Amount");

                            var gstGroups = lines
                                .GroupBy(l => l.IgstPercent)
                                .Select(g => new
                                {
                                    IgstPercent = g.Key,
                                    TaxableValue = g.Sum(l => l.Rate * l.Qty),
                                    IgstAmount = g.Sum(l => l.IgstAmount)
                                })
                                .ToList();

                            int gstSrNo = 1;
                            decimal gstTaxableTotal = 0, gstIgstTotal = 0;

                            foreach (var g in gstGroups)
                            {
                                gstTaxableTotal += g.TaxableValue;
                                gstIgstTotal += g.IgstAmount;

                                table.Cell().Border(1).Padding(3).Text(gstSrNo++.ToString());
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.TaxableValue.ToString("0.00"));
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text("0");
                                table.Cell().Border(1).AlignRight().Padding(3).Text($"{g.IgstPercent:0.##}%");
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.IgstAmount.ToString("0.00"));
                                table.Cell().Border(1).AlignRight().Padding(3).Text(g.IgstAmount.ToString("0.00"));
                            }

                            table.Cell().Border(1).Padding(3).Text("Total:").Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(gstTaxableTotal.ToString("0.000")).Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text("0.000").Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text("0.000").Bold();
                            table.Cell().ColumnSpan(2).Border(1).AlignRight().Padding(3).Text(gstIgstTotal.ToString("0.000")).Bold();
                            table.Cell().Border(1).AlignRight().Padding(3).Text(gstIgstTotal.ToString("0.000")).Bold();
                        });

                        col.Item().PaddingTop(6).Text($"Amount in words: {NumberToWordsHelper.Convert(roundedAmount)}");

                        col.Item().PaddingTop(10).AlignRight().Text($"For : {data.Dealer?.Compname}").Bold();
                        col.Item().PaddingTop(4).Text("This is system generated invoice signature and stamp is not required").FontSize(7).Italic();
                    });
                });
            });

            return document.GeneratePdf();
        }


        public async Task<byte[]> GenerateWarrantyInvoicePartPdf(int invoiceId)
        {
            var data = await BuildInvoicePdfData(invoiceId);
            if (data == null)
                throw new InvalidOperationException($"Warranty Invoice with Id {invoiceId} not found.");

            return RenderLineItemInvoicePdf(data, data.PartLines, "Warranty Invoice (Parts)", isLabour: false);
        }

        public async Task<byte[]> GenerateWarrantyInvoiceLabourPdf(int invoiceId)
        {
            var data = await BuildInvoicePdfData(invoiceId);
            if (data == null)
                throw new InvalidOperationException($"Warranty Invoice with Id {invoiceId} not found.");
            return RenderLineItemInvoicePdf(data, data.LabourLines, "Warranty Invoice (Labour)", isLabour: true);
        }
        public async Task<byte[]> GenerateWarrantyClaimTagPdf(int invoiceId)
        {
            var data = await BuildInvoicePdfData(invoiceId);
            if (data == null)
                throw new InvalidOperationException($"Warranty Invoice with Id {invoiceId} not found.");

            var document = Document.Create(container =>
            {

                var tagLines = data.PartLines.Count > 0
                    ? data.PartLines
                    : new List<InvoicePdfLine> { new InvoicePdfLine { DealerCode = data.Header.DealerCode } };

                foreach (var line in tagLines)
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A5);
                        page.Margin(20);
                        page.DefaultTextStyle(x => x.FontSize(9));

                        page.Content().Column(col =>
                        {
                            col.Item().Row(row =>
                            {
                                row.RelativeItem().Text("BGAUSS").FontSize(14).Bold();
                                row.RelativeItem().AlignRight().Text("WARRANTY CLAIM TAG").FontSize(12).Bold();
                            });

                            col.Item().PaddingTop(6).Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.RelativeColumn(1);
                                    columns.RelativeColumn(1);
                                    columns.RelativeColumn(1.3f);
                                });

                                void Row(string label1, string value1, string? label2 = null, string? value2 = null)
                                {
                                    table.Cell().Border(1).Padding(4).Text(label1).Bold();
                                    table.Cell().Border(1).Padding(4).Text(value1 ?? "");
                                    if (label2 != null)
                                        table.Cell().Border(1).Padding(4).Text($"{label2}: {value2}");
                                    else
                                        table.Cell().Border(1).Padding(4).Text("");
                                }

                                // FIX: Date of Sale, Date of Failure, and Failure
                                // Kms now use the values resolved onto the line
                                // in BuildInvoicePdfData, instead of staying
                                // permanently blank.
                                Row("WTY.CLAIM NO.", line.ClaimNoDisplay ?? "", "MODEL", line.ModelName ?? "");
                                Row("JOB CARD NO.", line.JobCardNo ?? "", "DATE OF FAILURE", line.FailureDate?.ToString("dd-MM-yyyy") ?? "");
                                Row("DATE OF SALE", line.SaleDate?.ToString("dd-MM-yyyy") ?? "", "FAILURE Kms", line.Kms?.ToString() ?? "");
                                Row("DATE OF REPAIR", line.ClaimDate?.ToString("dd-MM-yyyy") ?? "");
                                Row("VIN", line.ChassisNo ?? "");
                                Row("PART NO.", line.PartCode ?? "");
                                Row("DESCRIPTION", line.PartDescription ?? "");
                                Row("Inward Serial", ""); // GENUINELY UNCONFIRMED
                                Row("Outward Serial", ""); // GENUINELY UNCONFIRMED
                                Row("DEFECT", ""); // GENUINELY UNCONFIRMED
                                Row("DEALER CODE", line.DealerCode ?? "");
                                Row("DEALER NAME & LOCATION", data.Dealer?.Compname ?? "");
                            });
                        });
                    });
                }
            });

            return document.GeneratePdf();
        }



        public async Task<List<string>> SearchInvoiceBatchNos(string dealerCode, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText))
                return new List<string>();

            return await _context.WarrantyInvoices
                .Where(x => x.DealerCode == dealerCode && x.BatchNo.Contains(searchText))
                .Select(x => x.BatchNo)
                .Distinct()
                .OrderByDescending(b => b)
                .Take(20)
                .ToListAsync();
        }

        public async Task<List<string>> SearchInvoiceNos(string dealerCode, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText))
                return new List<string>();
            return await _context.WarrantyInvoices
                .Where(x => x.DealerCode == dealerCode && (x.InvoicePrefix + x.InvoiceNo).Contains(searchText))
                .Select(x => x.InvoicePrefix + x.InvoiceNo)
                .Distinct()
                .OrderByDescending(o => o)
                .Take(20)
                .ToListAsync();
        }

        public async Task<List<LocationDropdownItemViewModel>> GetDistinctInvoiceLocations(string dealerCode)
        {
            var distinctCodes = await (
                from g in _context.WarrantyInvoiceGridDetails
                join h in _context.WarrantyInvoices on g.WarrantyInvoiceHeaderId equals h.Id
                where h.DealerCode == dealerCode && h.IsActive && !string.IsNullOrWhiteSpace(g.Location)
                select g.Location
            ).Distinct().ToListAsync();

            if (distinctCodes.Count == 0)
                return new List<LocationDropdownItemViewModel>();

            var names = await _context.LocationMasters
                .Where(l => distinctCodes.Contains(l.Loccode))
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
        public async Task<List<string>> SearchClaimInvoiceNos(string dealerCode, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText))
                return new List<string>();

            return await (
                from d in _context.WarrantyInvoiceDetails
                join h in _context.WarrantyInvoices on d.WarrantyInvoiceHeaderId equals h.Id
                join g in _context.WarrantyOrderGridDetails on d.WarrantyOrderHeaderId equals g.WarrantyOrderHeaderId
                where h.DealerCode == dealerCode && g.InvoiceNo != null && g.InvoiceNo.Contains(searchText)
                select g.InvoiceNo
            )
            .Distinct()
            .OrderByDescending(c => c)
            .Take(20)
            .ToListAsync();
        }

        public async Task<List<ErpWarrantyClaimLineViewModel>> BuildErpWarrantyClaimPayload(int invoiceId)
        {
            var header = await _context.WarrantyInvoices.FirstOrDefaultAsync(x => x.Id == invoiceId);
            if (header == null)
                throw new InvalidOperationException($"Warranty Invoice with Id {invoiceId} not found.");

            var dealer = !string.IsNullOrWhiteSpace(header.DealerCode)
                ? await _context.DealerMasters.FirstOrDefaultAsync(d => d.Dealercode == header.DealerCode)
                : null;

            var orderIds = await _context.WarrantyInvoiceDetails
                .Where(d => d.WarrantyInvoiceHeaderId == invoiceId)
                .Select(d => d.WarrantyOrderHeaderId)
                .ToListAsync();

            var gridRows = await _context.WarrantyOrderGridDetails
                .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType != null)
                .ToListAsync();

            // Full WarrantyJcclaim data, batched once for every claim referenced by
            // these lines - per explicit request to send the claim's own full data,
            // not just the flattened WarrantyOrderGridDetail snapshot fields.
            // c.Ffir is a direct navigation, so FailureDate no longer needs a
            // separate per-row Ffirheaders query.
            var claimIds = gridRows.Select(g => g.WarrantyJcclaimId).Distinct().ToList();

            var claimsById = await _context.WarrantyJcclaims
                .Include(c => c.CustomerLedger)
                .Include(c => c.Ffir)
                .Where(c => claimIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id);

            var lines = new List<ErpWarrantyClaimLineViewModel>();
            int srNo = 1;

            foreach (var g in gridRows)
            {
                int currentLineNo = srNo;
                srNo++;

                var isLabour = g.ItemType == "Labour";

                var chassisDetail = !string.IsNullOrWhiteSpace(g.ChassisNo)
                    ? await _context.ChassisDetails.FirstOrDefaultAsync(c => c.ChassisNo == g.ChassisNo)
                    : null;

                string? modelName = null;
                if (!string.IsNullOrWhiteSpace(chassisDetail?.ItemCode))
                {
                    var item = await _context.ItemMasters.FirstOrDefaultAsync(i => i.Itemcode == chassisDetail.ItemCode);
                    modelName = item?.Itemname ?? item?.Displayname;
                }

                claimsById.TryGetValue(g.WarrantyJcclaimId, out var claim);

                DateTime? failureDate = claim?.Ffir?.FailureDate;

                string locationCity = "";

                var claimDetail = await _context.WarrantyJcclaimDetails
                    .Where(d => d.WarrantyJcclaimHeaderId == g.WarrantyJcclaimId && d.ItemType == g.ItemType)
                    .FirstOrDefaultAsync();

                decimal totalTax = (g.CgstAmount ?? 0) + (g.SgstAmount ?? 0) + (g.IgstAmount ?? 0);
                decimal qty = g.Quantity ?? 0;
                decimal rate = qty > 0 ? Math.Round(((g.TotalAmount ?? 0) - totalTax) / qty, 2) : 0;

                lines.Add(new ErpWarrantyClaimLineViewModel
                {
                    SlNo = currentLineNo,
                    DealerName = dealer?.Compname ?? "",
                    DealerCode = header.DealerCode ?? "",
                    Location = g.LocationName ?? "",
                    LocationCity = locationCity,
                    JobNo = g.JobCardNo ?? "",
                    JobDate = g.JobCardDate?.ToString("dd-MM-yyyy") ?? "",
                    ClaimNo = g.ClaimNo ?? "",
                    ClaimDate = g.ClaimDate?.ToString("dd-MM-yyyy") ?? "",
                    Kms = g.Kms?.ToString() ?? "",
                    VehicleSaleDate = chassisDetail?.SaleDate?.ToString("dd-MM-yyyy") ?? "",
                    PartFailureDate = failureDate?.ToString("dd-MM-yyyy") ?? "",
                    ServiceType = g.ServiceHead ?? "",
                    ChassisNo = g.ChassisNo ?? "",
                    ModelName = modelName ?? "",
                    Variants = "",
                    PartCode = (isLabour ? g.LabourCode : g.PartCode) ?? "",
                    PartName = (isLabour ? g.LabourDescription : g.PartName) ?? "",
                    Qty = qty,
                    Rate = rate,
                    CgstPercent = (g.CgstPercent ?? 0).ToString("0.##"),
                    CgstAmount = g.CgstAmount ?? 0,
                    SgstPercent = (g.SgstPercent ?? 0).ToString("0.##"),
                    SgstAmount = g.SgstAmount ?? 0,
                    IgstPercent = (g.IgstPercent ?? 0).ToString("0.##"),
                    IgstAmount = g.IgstAmount ?? 0,
                    Amount = g.TotalAmount ?? 0,
                    DealerObservation = claimDetail?.DealerObservation ?? "",
                    Rca = claimDetail?.RootCauseAnalysis ?? "",
                    InvoiceRefNo = "",
                    InvoiceNo = g.InvoiceNo ?? "",
                    InvoiceDate = g.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",
                    DocNo = $"{header.InvoicePrefix}{header.InvoiceNo}",
                    DocDate = header.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",
                    VendorPoNo = "",
                    VendorPoDate = "",
                    Total = g.TotalAmount ?? 0,
                    UniqueId = await GetNextErpUniqueIdAsync(),
                    //WarrantyClaimId = claim?.Id ?? 0,
                    //ClaimAccount = claim?.ClaimAccount ?? "",
                    //LocationCode = claim?.LocationCode ?? "",
                    //IsClaimApproved = claim?.IsWjcclaimApproved ?? false,
                    //ApprovedEmpCode = claim?.ApprovedEmpCode ?? "",
                    //JobCardHeaderId = claim?.JobCardHeaderId,
                    //RepairBillHeaderId = claim?.RepairBillHeaderId,
                    //CustomerLedgerId = claim?.CustomerLedgerId,
                    //CustomerName = claim?.CustomerLedger?.LedgerName ?? "",
                    //ClaimSupplierId = claim?.SupplierId,
                });
            }

            return lines;
        }

        private async Task<int> GetNextErpUniqueIdAsync()
        {
            var connection = _context.Database.GetDbConnection();
            var shouldClose = connection.State != System.Data.ConnectionState.Open;
            if (shouldClose)
                await connection.OpenAsync();

            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT NEXT VALUE FOR dbo.ErpUniqueIdSequence";
                var result = await cmd.ExecuteScalarAsync();
                return Convert.ToInt32(result);
            }
            finally
            {
                if (shouldClose)
                    await connection.CloseAsync();
            }
        }
    }
}
