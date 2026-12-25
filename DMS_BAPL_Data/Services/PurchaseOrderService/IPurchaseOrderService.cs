using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.PurchaseOrder
{
    public enum PartsPoApprovalActionResult
    {
        Updated,
        NotFound,
        Conflict
    }

    public interface IPurchaseOrderService
    {
        Task<bool> CreatePOAsync(PurchaseOrderViewModel model, string userId);
        Task<PurchaseOrderResponseViewModel> GetPOByNumberAsync(string poNumber);
        Task<PagedResponse<PurchaseOrderResponseViewModel>> GetPOListAsync(string? dealerCode, string orderType, int pageIndex, int pageSize, [FromQuery] PurchaseOrderSearchViewModel purchaseOrderSearchViewModel, CancellationToken cancellationToken = default);
        Task<PagedResponse<PurchaseOrderResponseViewModel>> GetPOApprovalQueueAsync(string userId, int pageIndex, int pageSize, string? status, DateTime? fromDate, DateTime? toDate, string? search, CancellationToken cancellationToken);
        Task<PartsPoApprovalActionResult> DecidePOApprovalAsync(string poNumber, string userId, string status, string? reason, CancellationToken cancellationToken);
        Task<bool> CreatePartsPOAsync(PurchaseOrderViewModel purchaseOrderViewModel);
        //Task<List<PartsPurchaseOrderResponseViewModel>> GetPartsPOListAsync();
        Task<object> ConvertPOToERPJsonAsync(object erpObject, CancellationToken cancellationToken = default);
        Task<bool> UpdatePOAsync(PurchaseOrderViewModel model, string dealerCode);
        Task<bool> DeletePOItemsAsync(string poNumber);
        Task<decimal> GetSubsidyValueAsync();
        Task<byte[]> DownloadPurchaseOrderExcel(PurchaseOrderSearchViewModel filter);
        Task<bool> UpdatePOStatusAsync(UpdatePOStatusViewModel updatePOStatusViewModel);
        Task<object> GetOrderDetailsByItemCode(string itemCode, string dealerCode);
    }

    public sealed class PartsPoApprovalForbiddenException(string message) : Exception(message);

    public sealed class PartsPoApprovalValidationException(string message) : Exception(message);

    public sealed class PartsPoApprovalRequiredException(string message) : Exception(message);
}
