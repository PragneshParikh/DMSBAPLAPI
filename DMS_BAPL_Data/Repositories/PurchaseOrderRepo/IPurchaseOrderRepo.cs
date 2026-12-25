using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;

namespace DMS_BAPL_Data.Repositories.PurchaseOrderRepo
{
    public enum PurchaseOrderApprovalUpdateResult
    {
        Updated,
        NotFound,
        Conflict
    }

    public interface IPurchaseOrderRepo
    {
        Task AddPODetailAsync(PurchaseOrderDetail detail);
        Task BeginTransactionAsync();
        Task CommitTransactionAsync();
        Task RollbackTransactionAsync();
        Task AddPOAsync(PurchaseOrder po);
        Task AddTaxAsync(TaxDetail tax);
        Task UpdatePOHeaderAsync(PurchaseOrder po);
        Task UpdatePOAmountAsync(string poNumber, decimal amount);
        Task<ItemMaster> GetItemAsync(string itemCode);
        Task<HsncodeMaster> GetHSNByCodeAsync(string? hsnCode);
        Task<HsnwiseTaxCode> GetHSNTaxAsync(string hsnCode);
        Task<List<AggregateTaxCode>> GetAggregateTaxesAsync(string aTaxCode);
        Task<TaxCodeMaster> GetTaxMasterAsync(string taxCode);
        Task<HsnwiseTaxCode> GetHSNTaxWithFallbackAsync(string hsnCode, string preferredFlag, DateTime poDate);
        Task<PurchaseOrderResponseViewModel> GetPOByNumberAsync(string poNumber);
        Task<PagedResponse<PurchaseOrderResponseViewModel>> GetPOListAsync(string? dealerCode, string orderType, int pageIndex, int pageSize, PurchaseOrderSearchViewModel purchaseOrderSearchViewModel, CancellationToken cancellationToken = default, IEnumerable<string>? customerCodes = null);
        Task<PartsPurchaseOrderResponseViewModel> GetPartsPOByNumberAsync(string poNumber);
        Task<List<PartsPurchaseOrderResponseViewModel>> GetPartsPOListAsync();
        Task<decimal> GetSubsidyValue();
        Task UpdateStatus(string PoNumber);
        Task<List<PurchaseOrderDetail>> GetPODetails(string poNumber);
        Task DeletePODetailAsync(PurchaseOrderDetail detail);
        Task DeleteTaxByItemAsync(string poNumber, string itemCode);
        Task DeleteTaxesByPOAsync(string poNumber);
        Task DeleteDetailsByPOAsync(string poNumber);
        Task<bool> UpdatePOStatusAsync(UpdatePOStatusViewModel updatePOStatusViewModel);
        /// <summary>02.12.2026 - is the PO already submitted to ERP (Status = 1)? and its ERP SO no</summary>
        Task<(bool Exists, bool Submitted, string? ReferenceNo)> GetSubmitStateAsync(string poNumber, CancellationToken cancellationToken = default);
        Task<(bool Exists, bool RequiresApproval, string? ApprovalStatus)> GetPOApprovalStateAsync(string poNumber, CancellationToken cancellationToken = default);
        Task<PurchaseOrderApprovalUpdateResult> DecidePOApprovalAsync(string poNumber, string status, string? reason, string userId, string reviewerName, DateTime reviewedAt, CancellationToken cancellationToken = default);
        Task<object> GetOrderDetailsByItemCode(string itemCode, string dealerCode);

        Task<TaxCodeMaster> GetTaxMasterAsync(string taxCode, DateTime effectiveAsOf);

        Task<ErpPurchaseOrderRequest> BuildErpPurchaseOrderPayload(string poNumber);
        //Task SaveErpPurchaseOrderResultAsync(string poNumber, string? erpPoNumber, DateTime? erpPoDate);
        Task LogApiTrackingAsync(string endpoint, string? payload, string? status, string? response);
    }
}