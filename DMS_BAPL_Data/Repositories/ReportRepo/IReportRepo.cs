using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.ReportRepo
{
    public interface IReportRepo
    {
        // ── STOCK REPORT ──────────────────────────────────────────────
        Task<List<StockReportViewModel>> GetDealerWiseStockReportAsync(string? dealerCode = null, DateTime? fromDate = null, DateTime? toDate = null);
        Task<List<StockReportViewModel>> GetColourWiseStockReportAsync();
        Task DeleteStockAdjustmentAsync(int id);
        Task<StockAdjustmentEditViewModel> GetStockAdjustmentByIdAsync(int id);
        Task<ItemMaster?> GetByPartNoAsync(string partNo);
        // ── JOB REPORT ────────────────────────────────────────────────
        Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportAsync(JobReportFilterModel filter);
        Task<List<DealerWiseJobReportSummary>> GetDealerWiseJobReportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate);
        Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportByDealerAsync(string dealerCode, int pageIndex, int pageSize, DateTime? fromDate, DateTime? toDate);
        Task<JobReportPagedResponse<JobReportViewModel>> GetFilteredJobReportAsync(JobReportFilterModel filter);
        Task<List<JobReportViewModel>> GetJobReportForExportAsync(string dealerCode, DateTime? fromDate, DateTime? toDate);

        // ── VEHICLE SALE REPORT ───────────────────────────────────────
        Task<List<VehicleSaleReportViewModel>> GetVehicleSaleReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode);

        // ── TOTAL SALE REPORT (DEALER-WISE MAPPING) ────────────────────
        Task<TotalSaleReportDealerWiseResponse> GetTotalSaleReportDealerWiseAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode);

        // ── MODEL WISE SALE REPORT (COUNT-WISE) — pivoted Dealer x Model ──
        Task<ModelWiseSalePivotResponse> GetModelWiseSaleCountReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode);

        // ── CURRENT STOCK REPORT ──────────────────────────────────────
        Task<PagedResponse<CurrentStockReportViewModel>> GetCurrentStockReportAsync(CurrentStockFilterModel filter);

        // ── MODEL-WISE CURRENT STOCK (COUNT-WISE) — pivoted Dealer x Model ──
        Task<ModelWiseStockPivotResponse> GetModelWiseStockCountReportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate);

        // ── PO TRACKING REPORT ────────────────────────────────────────
        Task<PagedResponse<POTrackingReportViewModel>> GetPOTrackingReportAsync(POTrackingFilterModel filter);
        Task<List<string>> GetPOTypeDropdownAsync();
        Task<List<string>> GetPOStatusDropdownAsync();

        // ── PARTS DISPATCH REPORT ─────────────────────────────────────
        Task<List<PartsDispatchReportViewModel>> GetPartsDispatchReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode);

        // ── DROPDOWNS / LOOKUPS ───────────────────────────────────────
        Task<List<object>> GetDealerListAsync();
        Task<List<object>> GetModelListAsync();
        Task<List<object>> GetModelListByDealerAsync(string dealerCode);
        Task<List<string>> GetChassisListAsync();

        // ── PART DISPATCH KIT REPORT ──────────────────────────────────
        Task<List<PartDispatchKitReportViewModel>> GetPartDispatchKitReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode);
        Task<List<string>> GetPartDispatchKitPOTypeDropdownAsync();

        // ── FORM 22 ───────────────────────────────────────────────────
        Task<Form22SlipViewModel> GenerateForm22Report(string chassisNo);

        // ── VEHICLE SALE BILL REPORT ──────────────────────────────────
        Task<VehicleSaleBillReportResponse> GetVehicleSaleBillReportAsync(VehicleSaleBillReportFilterModel filter);
        Task<List<VehicleSaleBillReportViewModel>> GetVehicleSaleBillReportForExportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate);
        Task<List<string>> GetSaleTypeDropdownAsync();
        Task<List<string>> GetSaleBillStatusDropdownAsync();
        Task<CounterBillPrintViewModel?> GetCounterBillPrintById(int id);
        Task<VehicleSaleBillReportResponse> GetVehicleSaleBillOnlyReportAsync(VehicleSaleBillReportFilterModel filter);

        // ── VEHICLE INWARD REPORT ── present in the ReportRepo.cs you shared ──
        Task<VehicleInwardReportResponse> GetVehicleInwardReportAsync(VehicleInwardReportFilterModel filter);

        Task<ModelWiseVariantStockPivotResponse> GetModelWiseVariantStockCountReportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate);
        Task<D2DReportResponse> GetD2DReportAsync(D2DReportFilterModel filter);

        Task<List<D2DReportViewModel>> GetD2DReportForExportAsync(D2DReportFilterModel filter);

        // ── MATERIAL TRANSFER REPORT ──────────────────────────────────
        Task<MaterialTransferReportPagedResponse> GetMaterialTransferReportAsync(MaterialTransferReportFilterModel filter);
        Task<List<MaterialTransferReportRowViewModel>> GetMaterialTransferReportForExportAsync(MaterialTransferReportFilterModel filter);

        // ── REPAIR BILL REPORT ────────────────────────────────────────
        Task<RepairBillReportPagedResponse> GetRepairBillReportAsync(RepairBillReportFilterModel filter);
        Task<List<RepairBillReportRowViewModel>> GetRepairBillReportForExportAsync(RepairBillReportFilterModel filter);

        // ── COMPARISON REPORT (Performa vs Sale Bill creation tracking) ──
        Task<ComparisonReportPagedResponse> GetComparisonReportAsync(ComparisonReportFilterModel filter);
        Task<List<ComparisonReportRowViewModel>> GetComparisonReportForExportAsync(ComparisonReportFilterModel filter);
        Task<IEnumerable<Object>> GetPartsStockDetailsByDealer(int groupId, DateTime fromDate, DateTime toDate, string? dealerCode, string? locationCode, string? locationDealerCode);
        Task<List<PartBalanceStockViewModel>> GetPartBalanceStockForAdjustmentAsync(string dealerCode, string? locationCode);
        Task<List<StockAdjustmentPartViewModel>> SearchStockAdjustmentPartsAsync(string dealerCode,string? search,string? locationCode);
        Task<StockAdjustmentPartDetailsViewModel?> GetStockAdjustmentPartDetailsAsync(string dealerCode,string locationCode, string partNo);
        Task<List<StockAdjustmentLocationViewModel>> GetStockAdjustmentLocationsAsync(string dealerCode, bool includeAllLocations);
        Task<StockAdjustmentSaveResponseViewModel> SaveStockAdjustmentAsync(StockAdjustmentCreateViewModel request,string createdBy);
        Task<List<StockAdjustmentListViewModel>> GetStockAdjustmentListAsync( DateTime fromDate,DateTime toDate, string? locationCode);
        Task<WarrantyRegisterPagedResponse> GetWarrantyRegisterReportAsync(WarrantyRegisterFilterModel filter);
        Task<List<WarrantyRegisterViewModel>> GetWarrantyRegisterReportForExportAsync(WarrantyRegisterFilterModel filter);

        Task<List<StockAdjustmentReportViewModel>>GetStockAdjustmentReportAsync(DateTime fromDate, DateTime toDate,string? dealerCode, string? locationCode, string? locationDealerCode);
        // Task<object> ImportPartsStockDetailsExcelAsync(IFormFile file,string dealerCode, string? locationCode,string userId);
    }

}