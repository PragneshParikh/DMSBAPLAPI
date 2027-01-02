using ClosedXML.Excel;
using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.ReportRepo;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.ReportService
{
    public class ReportService : IReportService
    {
        private readonly IReportRepo _reportRepo;
        private readonly ILogger<ReportService> _logger;

        private readonly BapldmsvadContext _context;

        public ReportService(
             BapldmsvadContext context,
            IReportRepo reportRepo,
            ILogger<ReportService> logger)
        {
            _context = context;
            _reportRepo = reportRepo;
            _logger = logger;
        }

        // =================================================================
        // STOCK REPORT
        // =================================================================

        public async Task<List<StockReportViewModel>> GetDealerWiseStockReportAsync(string? dealerCode)
        {
            return await _reportRepo.GetDealerWiseStockReportAsync(dealerCode);
        }

        public async Task<StockAdjustmentEditViewModel> GetStockAdjustmentByIdAsync(int id)
        {
            return await _reportRepo.GetStockAdjustmentByIdAsync(id);
        }
        public async Task DeleteStockAdjustmentAsync(int id)
        {
            await _reportRepo.DeleteStockAdjustmentAsync(id);
        }

        // =================================================================
        // JOB REPORT
        // =================================================================

        public async Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportAsync(
            JobReportFilterModel filter)
        {
            try
            {
                _logger.LogInformation("Fetching job report");
                return await _reportRepo.GetJobReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching job report");
                throw;
            }
        }
        public async Task<List<DealerWiseJobReportSummary>> GetDealerWiseJobReportAsync(
            string? dealerCode,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetDealerWiseJobReportAsync(dealerCode, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching dealer wise report");
                throw;
            }
        }
        public async Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportByDealerAsync(
            string dealerCode,
            int pageIndex,
            int pageSize,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetJobReportByDealerAsync(
                    dealerCode, pageIndex, pageSize, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching dealer report");
                throw;
            }
        }

        public async Task<JobReportPagedResponse<JobReportViewModel>> GetFilteredJobReportAsync(
            JobReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetFilteredJobReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching filtered report");
                throw;
            }
        }

        public async Task<List<JobReportViewModel>> GetJobReportForExportAsync(
            string dealerCode,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetJobReportForExportAsync(dealerCode, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting report");
                throw;
            }
        }

        public async Task<JobReportSummaryStats> GetReportSummaryStatsAsync(
           string? dealerCode,
           DateTime? fromDate,
           DateTime? toDate)
        {
            try
            {
                var filter = new JobReportFilterModel
                {
                    DealerCode = dealerCode,
                    FromDate = fromDate,
                    ToDate = toDate,
                    PageIndex = 1,
                    PageSize = 100000
                };

                var reportData = await _reportRepo.GetJobReportAsync(filter);
                var completedStatuses = new[] { "Closed", "Complete", "FFIR Closed" };
                var completedJobs = reportData.Data.Count(x => completedStatuses.Contains(x.JobStatus));
                var pendingJobs = reportData.TotalRecords - completedJobs;

                return new JobReportSummaryStats
                {
                    TotalJobs = reportData.TotalRecords,
                    CompletedJobs = completedJobs,
                    PendingJobs = pendingJobs
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching summary stats");
                throw;
            }
        }

        // =================================================================
        // VEHICLE SALE REPORT
        // =================================================================

        public async Task<List<VehicleSaleReportViewModel>> GetVehicleSaleReportAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? dealerCode)
        {
            return await _reportRepo.GetVehicleSaleReportAsync(fromDate, toDate, dealerCode);
        }

        // =================================================================
        // TOTAL SALE REPORT (DEALER-WISE MAPPING)
        // =================================================================
        public async Task<TotalSaleReportDealerWiseResponse> GetTotalSaleReportDealerWiseAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? dealerCode)
        {
            try
            {
                return await _reportRepo.GetTotalSaleReportDealerWiseAsync(fromDate, toDate, dealerCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching total sale report (dealer wise)");
                throw;
            }
        }

        // =================================================================
        // MODEL WISE SALE REPORT (COUNT-WISE)
        // =================================================================
        public async Task<ModelWiseSalePivotResponse> GetModelWiseSaleCountReportAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? dealerCode)
        {
            try
            {
                return await _reportRepo.GetModelWiseSaleCountReportAsync(fromDate, toDate, dealerCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model wise sale count report");
                throw;
            }
        }

        // =================================================================
        // MODEL-WISE CURRENT STOCK (COUNT-WISE)
        // =================================================================
        public async Task<ModelWiseStockPivotResponse> GetModelWiseStockCountReportAsync(
            string? dealerCode, DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetModelWiseStockCountReportAsync(dealerCode, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model-wise current stock count report");
                throw;
            }
        }

        public async Task<PagedResponse<CurrentStockReportViewModel>> GetCurrentStockReportAsync(
            CurrentStockFilterModel filter)
        {
            try
            {
                _logger.LogInformation("Fetching current stock report");
                return await _reportRepo.GetCurrentStockReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching current stock report");
                throw;
            }
        }

        public async Task<PagedResponse<POTrackingReportViewModel>> GetPOTrackingReportAsync(
            POTrackingFilterModel filter)
        {
            try
            {
                _logger.LogInformation("Fetching PO Tracking Report");
                return await _reportRepo.GetPOTrackingReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching PO Tracking Report");
                throw;
            }
        }

        public async Task<List<string>> GetPOTypeDropdownAsync()
        {
            try
            {
                return await _reportRepo.GetPOTypeDropdownAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching PO Type dropdown");
                throw;
            }
        }

        public async Task<List<string>> GetPOStatusDropdownAsync()
        {
            try
            {
                return await _reportRepo.GetPOStatusDropdownAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching PO Status dropdown");
                throw;
            }
        }

        public async Task<List<PartsDispatchReportViewModel>> GetPartsDispatchReportAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? dealerCode)
        {
            try
            {
                return await _reportRepo.GetPartsDispatchReportAsync(fromDate, toDate, dealerCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Parts Dispatch Report");
                throw;
            }
        }

        public async Task<List<object>> GetDealerListAsync()
        {
            return await _reportRepo.GetDealerListAsync();
        }

        public async Task<List<object>> GetModelListAsync()
        {
            return await _reportRepo.GetModelListAsync();
        }

        public async Task<List<object>> GetModelListByDealerAsync(string dealerCode)
        {
            return await _reportRepo.GetModelListByDealerAsync(dealerCode);
        }

        public async Task<List<string>> GetChassisListAsync()
        {
            return await _reportRepo.GetChassisListAsync();
        }

        public async Task<List<PartDispatchKitReportViewModel>> GetPartDispatchKitReportAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? dealerCode)
        {
            return await _reportRepo.GetPartDispatchKitReportAsync(fromDate, toDate, dealerCode);
        }

        public async Task<List<string>> GetPartDispatchKitPOTypeDropdownAsync()
        {
            return await _reportRepo.GetPartDispatchKitPOTypeDropdownAsync();
        }

        // FORM 22 REPORT FOR SALEBILL
        public async Task<Form22SlipViewModel> GenerateForm22Report(string chassisNo)
        {
            try
            {
                return await _reportRepo.GenerateForm22Report(chassisNo);
            }
            catch
            {
                throw;
            }
        }

        // =================================================================
        // VEHICLE SALE BILL REPORT
        // =================================================================

        public async Task<VehicleSaleBillReportResponse> GetVehicleSaleBillReportAsync(VehicleSaleBillReportFilterModel filter)
        {
            try
            {
                filter ??= new VehicleSaleBillReportFilterModel();
                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                return await _reportRepo.GetVehicleSaleBillReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle sale bill report");
                throw;
            }
        }

        public async Task<List<VehicleSaleBillReportViewModel>> GetVehicleSaleBillReportForExportAsync(
            string? dealerCode,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetVehicleSaleBillReportForExportAsync(
                    dealerCode, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting vehicle sale bill report");
                throw;
            }
        }

        public async Task<List<string>> GetSaleTypeDropdownAsync()
        {
            try
            {
                return await _reportRepo.GetSaleTypeDropdownAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching sale type dropdown");
                throw;
            }
        }

        public async Task<List<string>> GetSaleBillStatusDropdownAsync()
        {
            try
            {
                return await _reportRepo.GetSaleBillStatusDropdownAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching sale bill status dropdown");
                throw;
            }
        }

        public async Task<CounterBillPrintViewModel?> GetCounterBillPrintById(int id)
        {
            try
            {
                return await _reportRepo.GetCounterBillPrintById(id);
            }
            catch
            {
                throw;
            }
        }

        // ── NEW: was on ReportRepo/IReportRepo already, but never wrapped here —
        // added now so ReportService fully implements IReportService.
        public async Task<VehicleSaleBillReportResponse> GetVehicleSaleBillOnlyReportAsync(VehicleSaleBillReportFilterModel filter)
        {
            try
            {
                filter ??= new VehicleSaleBillReportFilterModel();
                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                return await _reportRepo.GetVehicleSaleBillOnlyReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle sale bill only report");
                throw;
            }
        }

        // =================================================================
        // VEHICLE INWARD REPORT
        // =================================================================

        public async Task<VehicleInwardReportResponse> GetVehicleInwardReportAsync(VehicleInwardReportFilterModel filter)
        {
            try
            {
                filter ??= new VehicleInwardReportFilterModel();
                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                return await _reportRepo.GetVehicleInwardReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching vehicle inward report");
                throw;
            }
        }

        // =================================================================
        // MODEL-WISE VARIANT STOCK (COUNT-WISE)
        // =================================================================
        public async Task<ModelWiseVariantStockPivotResponse> GetModelWiseVariantStockCountReportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                return await _reportRepo.GetModelWiseVariantStockCountReportAsync(dealerCode, fromDate, toDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching model-wise variant stock count report");
                throw;
            }
        }
        public async Task<D2DReportResponse> GetD2DReportAsync(D2DReportFilterModel filter)
            => await _reportRepo.GetD2DReportAsync(filter);

        public async Task<List<D2DReportViewModel>> GetD2DReportForExportAsync(D2DReportFilterModel filter)
            => await _reportRepo.GetD2DReportForExportAsync(filter);

        // =================================================================
        // MATERIAL TRANSFER REPORT
        // =================================================================
        public async Task<MaterialTransferReportPagedResponse> GetMaterialTransferReportAsync(MaterialTransferReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetMaterialTransferReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching material transfer report");
                throw;
            }
        }

        public async Task<List<MaterialTransferReportRowViewModel>> GetMaterialTransferReportForExportAsync(MaterialTransferReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetMaterialTransferReportForExportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting material transfer report");
                throw;
            }
        }

        // =================================================================
        // REPAIR BILL REPORT
        // =================================================================
        public async Task<RepairBillReportPagedResponse> GetRepairBillReportAsync(RepairBillReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetRepairBillReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching repair bill report");
                throw;
            }
        }

        public async Task<List<RepairBillReportRowViewModel>> GetRepairBillReportForExportAsync(RepairBillReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetRepairBillReportForExportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting repair bill report");
                throw;
            }
        }

        public async Task<byte[]> ExportStockAdjustmentExcelAsync(DateTime fromDate,DateTime toDate, string? locationCode)
        {
            var data = await GetStockAdjustmentListAsync(fromDate,toDate, locationCode);

            using var workbook = new XLWorkbook();

            var ws = workbook.Worksheets.Add("StockAdjustment_List");

            ws.Cell(1, 1).Value = "Sr.No";
        
            ws.Cell(1, 2).Value = "Prifix No";
            ws.Cell(1, 3).Value = "Date";
            ws.Cell(1, 4).Value = "Location";
            ws.Cell(1, 5).Value = "Part No";
            ws.Cell(1, 6).Value = "Description";
            ws.Cell(1, 7).Value = "Rate";
            ws.Cell(1, 8).Value = "Current Stock";
            ws.Cell(1, 9).Value = "Update Stock";
            ws.Cell(1, 10).Value = "Final Qty";

            int row = 2;
            int srNo = 1;

            foreach (var item in data)
            {
                ws.Cell(row, 1).Value = srNo++;
                ws.Cell(row, 2).Value = item.PrefixNo;
                ws.Cell(row, 3).Value = item.AdjustmentDate;
                ws.Cell(row, 4).Value = item.LocationCode;
                ws.Cell(row, 5).Value = item.PartNo;
                ws.Cell(row, 6).Value = item.Description;
                ws.Cell(row, 7).Value = item.Rate;
                ws.Cell(row, 8).Value = item.CurrentStock;
                ws.Cell(row, 9).Value = item.UpdateStock;
                ws.Cell(row, 10).Value = item.FinalQty;

                row++;
            }

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();

            workbook.SaveAs(stream);

            return stream.ToArray();
        }

        // =================================================================
        // COMPARISON REPORT
        // =================================================================
        public async Task<ComparisonReportPagedResponse> GetComparisonReportAsync(ComparisonReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetComparisonReportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching comparison report");
                throw;
            }
        }

        public async Task<List<ComparisonReportRowViewModel>> GetComparisonReportForExportAsync(ComparisonReportFilterModel filter)
        {
            try
            {
                return await _reportRepo.GetComparisonReportForExportAsync(filter);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting comparison report");
                throw;
            }
        }

        Task<IEnumerable<Object>> IReportService.GetPartsStockDetailsByDealer(int groupId, DateTime fromDate, DateTime toDate, string? dealerCode, string? locationCode, string? locationDealerCode) => _reportRepo.GetPartsStockDetailsByDealer(groupId, fromDate, toDate, dealerCode, locationCode, locationDealerCode);
     
        public Task<List<PartBalanceStockViewModel>> GetPartBalanceStockForAdjustmentAsync(string dealerCode, string? locationCode) =>
            _reportRepo.GetPartBalanceStockForAdjustmentAsync(dealerCode, locationCode);
        public Task<List<StockAdjustmentPartViewModel>> SearchStockAdjustmentPartsAsync(
            string dealerCode,
            string? search,
            string? locationCode) =>
            _reportRepo.SearchStockAdjustmentPartsAsync(dealerCode, search, locationCode);
        public Task<StockAdjustmentPartDetailsViewModel?> GetStockAdjustmentPartDetailsAsync(
            string dealerCode,
            string locationCode,
            string partNo) =>
            _reportRepo.GetStockAdjustmentPartDetailsAsync(dealerCode, locationCode, partNo);

        public Task<List<StockAdjustmentLocationViewModel>> GetStockAdjustmentLocationsAsync(
            string dealerCode,
            bool includeAllLocations) =>
            _reportRepo.GetStockAdjustmentLocationsAsync(dealerCode, includeAllLocations);

        public Task<List<StockAdjustmentListViewModel>> GetStockAdjustmentListAsync(
          DateTime fromDate,
          DateTime toDate,
          string? locationCode)
        {
            return _reportRepo.GetStockAdjustmentListAsync(
                fromDate,
                toDate,
                locationCode);
        }

        public async Task<StockAdjustmentSaveResponseViewModel> SaveStockAdjustmentAsync(
            StockAdjustmentCreateViewModel request,
            string createdBy)
        {
            try
            {
                return await _reportRepo.SaveStockAdjustmentAsync(request, createdBy);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving stock adjustment draft");
                throw;
            }
        }


        public async Task<List<StockAdjustmentItemResponseViewModel>>
        ImportStockAdjustmentExcelAsync(IFormFile file)
        {
            var result = new List<StockAdjustmentItemResponseViewModel>();

            using var stream = new MemoryStream();

            await file.CopyToAsync(stream);

            stream.Position = 0;

            using var workbook = new XLWorkbook(stream);

            var worksheet = workbook.Worksheet(1);

            int row = 2;

            while (!worksheet.Cell(row, 2).IsEmpty())
            {
                var partNo = worksheet.Cell(row, 2).GetString().Trim();
             

                var item = await _reportRepo
                      .GetByPartNoAsync(partNo);

                //var item = await _context.ItemMasters
                //    .FirstOrDefaultAsync(x => x.Itemcode == partNo);
                 var ratestock =
                     worksheet.Cell(row, 3).TryGetValue<int>(out var rs)
                        ? rs
                        : 0;

                var currentStock =
                    worksheet.Cell(row, 4).TryGetValue<int>(out var cs)
                        ? cs
                        : 0;

                var updateStock =
                    worksheet.Cell(row, 5).TryGetValue<int>(out var us)
                        ? us
                        : 0;

                var diff = updateStock - currentStock;

                result.Add(
                    new StockAdjustmentItemResponseViewModel
                    {
                        PartNo = partNo,

                        Description = item?.Itemdesc ?? "",
                        RateStock = ratestock,


                        CurrentStock = currentStock,
                       

                        UpdateStock = updateStock,

                        UpQuantityStg = diff,

                        FinalQty = updateStock
                    });

                row++;
            }

            return result;
        }

        public async Task<WarrantyRegisterPagedResponse> GetWarrantyRegisterReportAsync(WarrantyRegisterFilterModel filter)
        {
            try
            {
                filter ??= new WarrantyRegisterFilterModel();
                if (filter.PageIndex < 1) filter.PageIndex = 1;
                if (filter.PageSize < 1) filter.PageSize = 20;

                return await _reportRepo.GetWarrantyRegisterReportAsync(filter);
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error fetching warranty register report");
                throw;
            }
        }

        public async Task<List<WarrantyRegisterViewModel>> GetWarrantyRegisterReportForExportAsync(WarrantyRegisterFilterModel filter)
        {
            try
            {
                filter ??= new WarrantyRegisterFilterModel();
                return await _reportRepo.GetWarrantyRegisterReportForExportAsync(filter);
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error exporting warranty register report");
                throw;
            }
        }


        public async Task<List<StockAdjustmentReportViewModel>>GetStockAdjustmentReportAsync(DateTime fromDate,DateTime toDate,string? dealerCode, string? locationCode, string? locationDealerCode)
        {
            return await _reportRepo.GetStockAdjustmentReportAsync(fromDate, toDate, dealerCode, locationCode, locationDealerCode);
        }

        //public async Task<object> ImportPartsStockDetailsExcelAsync(
        //IFormFile file,
        //string dealerCode,
        //string? locationCode,
        //string userId)
        //{
        //    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        //    if (ext != ".xlsx" && ext != ".xls")
        //        throw new ArgumentException("Only .xlsx or .xls files are supported.");

        //    var parsedRows = new List<(string PartCode, string LocCode, decimal Qty)>();

        //    using var stream = new MemoryStream();
        //    await file.CopyToAsync(stream);
        //    stream.Position = 0;

        //    using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        //    var ws = workbook.Worksheets.First();
        //    var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;

        //    for (int row = 2; row <= lastRow; row++)
        //    {
        //        var partCode = ws.Cell(row, 1).GetString().Trim();
        //        var rowLoc = ws.Cell(row, 2).GetString().Trim();
        //        var effectiveLoc = !string.IsNullOrWhiteSpace(locationCode) ? locationCode : rowLoc;

        //        if (string.IsNullOrWhiteSpace(partCode) || string.IsNullOrWhiteSpace(effectiveLoc))
        //            continue;

        //        if (!decimal.TryParse(ws.Cell(row, 3).GetString().Trim(), out var qty) || qty < 0)
        //            throw new ArgumentException($"Invalid Bal.Qty at row {row} for Part Code '{partCode}'.");

        //        parsedRows.Add((partCode, effectiveLoc, qty));
        //    }

        //    if (parsedRows.Count == 0)
        //        throw new ArgumentException("No valid rows found in Excel.");

        //    var partCodes = parsedRows.Select(r => r.PartCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        //    var validParts = await _context.ItemMasters
        //        .AsNoTracking()
        //        .Where(im => partCodes.Contains(im.Itemcode))
        //        .Select(im => im.Itemcode)
        //        .ToListAsync();
        //    var validPartSet = validParts.ToHashSet(StringComparer.OrdinalIgnoreCase);

        //    var missingParts = partCodes.Where(p => !validPartSet.Contains(p)).ToList();
        //    if (missingParts.Count > 0)
        //        throw new ArgumentException($"Unknown Part Code(s): {string.Join(", ", missingParts.Take(10))}");

        //    await using var tx = await _context.Database.BeginTransactionAsync();

        //    int updated = 0;
        //    int inserted = 0;

        //    foreach (var grp in parsedRows.GroupBy(r => new { Part = r.PartCode.ToUpperInvariant(), Loc = r.LocCode.ToUpperInvariant() }))
        //    {
        //        var finalQty = grp.Last().Qty;
        //        var partCode = grp.First().PartCode;
        //        var locCode = grp.First().LocCode;
        //        int qtyInt = Convert.ToInt32(Math.Round(finalQty, MidpointRounding.AwayFromZero));

        //        var existing = await _context.PartsInventories
        //            .FirstOrDefaultAsync(pi =>
        //                pi.VendorCode == dealerCode &&
        //                pi.DealerLocation == locCode &&
        //                pi.ItemCode == partCode &&
        //                pi.FinalStockFlag == "Y");

        //        if (existing != null)
        //        {
        //            existing.BatchClosingQty = qtyInt;
        //            existing.TransDate = DateOnly.FromDateTime(DateTime.Today);
        //            existing.UpdatedBy = userId;
        //            existing.UpdatedDate = DateTime.Now;
        //            updated++;
        //        }
        //        else
        //        {
        //            _context.PartsInventories.Add(new PartsInventory
        //            {
        //                TransId = Guid.NewGuid().ToString(),
        //                ItemCode = partCode,
        //                VoucherNo = "IMP-" + DateTime.Now.ToString("yyyyMMddHHmmss"),
        //                TransType = "TI",
        //                Potype = "IMPORT",
        //                BatchOpeningQty = 0,
        //                BatchTransQty = qtyInt,
        //                BatchClosingQty = qtyInt,
        //                TransDate = DateOnly.FromDateTime(DateTime.Today),
        //                DealerLocation = locCode,
        //                VendorCode = dealerCode,
        //                FinalStockFlag = "Y",
        //                TotalRate = 0,
        //                PurchaseRate = 0,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now
        //            });
        //            inserted++;
        //        }
        //    }

        //    await _context.SaveChangesAsync();
        //    await tx.CommitAsync();

        //    return new
        //    {
        //        success = true,
        //        importedCount = updated + inserted,
        //        updatedCount = updated,
        //        insertedCount = inserted,
        //        message = $"Imported successfully ({updated} updated, {inserted} inserted)."
        //    };
        //}

        public async Task<object> ImportPartsStockDetailsExcelAsync(
               IFormFile file,
               string dealerCode,
               string? locationCode,
               string userId)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("Please select a valid Excel file.");

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".xls")
                throw new ArgumentException("Only .xlsx or .xls files are supported.");

            var normalizedDealerCode = dealerCode.Trim();
            if (string.IsNullOrWhiteSpace(normalizedDealerCode))
                throw new ArgumentException("Dealer code is required.");

            var normalizedSelectedLoc = string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim();

            var parsedRows = new List<(string PartCode, string LocCode, decimal Qty)>();

            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;

            using var workbook = new XLWorkbook(stream);
            var ws = workbook.Worksheets.FirstOrDefault()
                ?? throw new ArgumentException("Excel sheet is empty.");

            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
            if (lastRow < 2)
                throw new ArgumentException("Excel contains no data rows.");

            var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (int c = 1; c <= lastCol; c++)
            {
                var header = ws.Cell(1, c).GetString().Trim();
                if (!string.IsNullOrWhiteSpace(header) && !headerMap.ContainsKey(header))
                    headerMap[header] = c;
            }

            int partCol = headerMap.TryGetValue("Part Code", out var p) ? p : 1;
            int locCol = headerMap.TryGetValue("Location Code", out var l) ? l : 2;
            int qtyCol =
                headerMap.TryGetValue("Opening Qty", out var q0) ? q0
              : headerMap.TryGetValue("Opening Balance", out var q0b) ? q0b
              : headerMap.TryGetValue("Bal.Qty", out var q1) ? q1
              : headerMap.TryGetValue("Balance Qty", out var q2) ? q2
              : 3;

            for (int row = 2; row <= lastRow; row++)
            {
                var partCode = ws.Cell(row, partCol).GetString().Trim();
                var rowLoc = ws.Cell(row, locCol).GetString().Trim();
                var effectiveLoc = normalizedSelectedLoc ?? rowLoc;
                var qtyRaw = ws.Cell(row, qtyCol).GetString().Trim();

                if (string.IsNullOrWhiteSpace(partCode) &&
                    string.IsNullOrWhiteSpace(effectiveLoc) &&
                    string.IsNullOrWhiteSpace(qtyRaw))
                    continue;

                if (string.IsNullOrWhiteSpace(partCode))
                    throw new ArgumentException($"Part Code is missing at row {row}.");

                if (string.IsNullOrWhiteSpace(effectiveLoc))
                    throw new ArgumentException($"Location Code is missing at row {row} for Part Code '{partCode}'.");

                if ((!decimal.TryParse(qtyRaw, NumberStyles.Any, CultureInfo.InvariantCulture, out var qty) &&
                     !decimal.TryParse(qtyRaw, NumberStyles.Any, CultureInfo.CurrentCulture, out qty)) ||
                    qty < 0)
                {
                    throw new ArgumentException($"Invalid Opening/Balance Qty at row {row} for Part Code '{partCode}'.");
                }

                parsedRows.Add((partCode, effectiveLoc, qty));
            }

            if (parsedRows.Count == 0)
                throw new ArgumentException("No valid rows found in Excel.");

            var partCodes = parsedRows
                .Select(r => r.PartCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var itemMasters = await _context.ItemMasters
                .AsNoTracking()
                .Where(im => partCodes.Contains(im.Itemcode))
                .ToListAsync();

            var itemByCode = itemMasters
                .GroupBy(im => im.Itemcode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var missingParts = partCodes.Where(p => !itemByCode.ContainsKey(p)).ToList();
            if (missingParts.Count > 0)
                throw new ArgumentException($"Unknown Part Code(s): {string.Join(", ", missingParts.Take(10))}");

            var groupedRows = parsedRows
                .GroupBy(r => new
                {
                    Part = r.PartCode.ToUpperInvariant(),
                    Loc = r.LocCode.ToUpperInvariant()
                })
                .ToList();

            var distinctLocs = groupedRows.Select(g => g.Key.Loc).Distinct().ToList();

            var existingInventories = await _context.PartsInventories
                .Where(pi =>
                    pi.VendorCode == normalizedDealerCode &&
                    pi.DealerLocation != null &&
                    distinctLocs.Contains(pi.DealerLocation) &&
                    pi.ItemCode != null &&
                    partCodes.Contains(pi.ItemCode) &&
                    pi.FinalStockFlag == "Y")
                .ToListAsync();

            var openingHeaders = await _context.PartStockAdjustments
                .Include(pa => pa.Details)
                .Where(pa =>
                    pa.DealerCode == normalizedDealerCode &&
                    distinctLocs.Contains(pa.LocationCode) &&
                    pa.Remarks == "OPENING BALANCE")
                .ToListAsync();

            await using var tx = await _context.Database.BeginTransactionAsync();

            int updated = 0;
            int inserted = 0;
            var batchStamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            int seq = 0;

            foreach (var grp in groupedRows)
            {
                seq++;
                var partCode = grp.First().PartCode;
                var locCode = grp.First().LocCode;
                //var finalQty = grp.Last().Qty;
                var finalQty = grp.Sum(x => x.Qty);
                int qtyInt = Convert.ToInt32(Math.Round(finalQty, MidpointRounding.AwayFromZero));

                var item = itemByCode[partCode];
                var todayOnly = DateOnly.FromDateTime(DateTime.Today);
                var now = DateTime.Now;

                // 1. PartsInventories update / insert
                var existingInv = existingInventories.FirstOrDefault(pi =>
                    string.Equals(pi.VendorCode, normalizedDealerCode, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(pi.DealerLocation, locCode, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(pi.ItemCode, partCode, StringComparison.OrdinalIgnoreCase));

                if (existingInv != null)
                {
                    existingInv.BatchClosingQty = qtyInt;
                    existingInv.TransDate = todayOnly;
                    existingInv.UpdatedBy = userId;
                    existingInv.UpdatedDate = now;
                    updated++;
                }
                else
                {
                    _context.PartsInventories.Add(new PartsInventory
                    {
                        TransId = Guid.NewGuid().ToString(),
                        ItemCode = partCode,
                        VoucherNo = $"IMP-{batchStamp}-{seq}",
                        TransType = "TI",
                        Potype = "IMPORT",
                        BatchOpeningQty = qtyInt,
                        BatchTransQty = qtyInt,
                        BatchClosingQty = qtyInt,
                        TransDate = todayOnly,
                        DealerLocation = locCode,
                        VendorCode = normalizedDealerCode,
                        FinalStockFlag = "Y",
                        TotalRate = 0,
                        PurchaseRate = item.Dlrprice,
                        CreatedBy = userId,
                        CreatedDate = now
                    });
                    inserted++;
                }

                // 2. PartStockAdjustments (OPENING BALANCE) upsert so GetPartsStockDetailsByDealer reflects it
                var obHeader = openingHeaders.FirstOrDefault(pa =>
                    string.Equals(pa.LocationCode, locCode, StringComparison.OrdinalIgnoreCase));

                if (obHeader == null)
                {
                    obHeader = new PartStockAdjustment
                    {
                        AdjustmentDate = DateTime.Today,
                        PrefixNo = "OB-IMP",
                        SrNo = 0,
                        DealerCode = normalizedDealerCode,
                        LocationCode = locCode,
                        Remarks = "OPENING BALANCE",
                        Status = "Approved",
                        CreatedBy = userId,
                        CreatedDate = now,
                        Details = new List<PartStockAdjustmentDetail>
                        {
                            new PartStockAdjustmentDetail
                            {
                                PartNo = partCode,
                                Description = item.Itemdesc ?? item.Itemname ?? partCode,
                                RateStock = item.Custprice,
                                CurrentStock = 0,
                                UpdateStock = qtyInt,
                                UpQuantityStg = qtyInt,
                                FinalQty = qtyInt,
                                CreatedBy = userId,
                                CreatedDate = now
                            }
                        }
                    };
                    openingHeaders.Add(obHeader);
                    _context.PartStockAdjustments.Add(obHeader);
                }
                else
                {
                    obHeader.AdjustmentDate = DateTime.Today;
                    var obDetail = obHeader.Details.FirstOrDefault(d =>
                        string.Equals(d.PartNo, partCode, StringComparison.OrdinalIgnoreCase));

                    if (obDetail == null)
                    {
                        obHeader.Details.Add(new PartStockAdjustmentDetail
                        {
                            AdjustmentId = obHeader.Id,
                            PartNo = partCode,
                            Description = item.Itemdesc ?? item.Itemname ?? partCode,
                            RateStock = item.Custprice,
                            CurrentStock = 0,
                            UpdateStock = qtyInt,
                            UpQuantityStg = qtyInt,
                            FinalQty = qtyInt,
                            CreatedBy = userId,
                            CreatedDate = now
                        });
                    }
                    else
                    {
                        obDetail.UpdateStock = qtyInt;
                        obDetail.UpQuantityStg = qtyInt;
                        obDetail.FinalQty = qtyInt;
                    }
                }
            }

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return new
            {
                success = true,
                importedCount = updated + inserted,
                updatedCount = updated,
                insertedCount = inserted,
                message = $"Imported successfully ({updated} updated, {inserted} inserted)."
            };
        }
    }

}