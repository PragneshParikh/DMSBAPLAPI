using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.VehicleSaleBillRepo
{
    public interface IVehicleSaleBillRepo
    {
        Task<int> CreateWithJobUpdateAsync(VehicleSaleBillHeader header);
        // Task<int> CreateAsync(VehicleSaleBillHeader entity);
        Task<VehicleSaleBillResponseViewModel?> GetVehicleWithMotorDetailsByIdAsync(int id);
        Task<VehicleSaleBillHeader?> GetByIdAsync(int id);
        Task<List<VehicleSaleBillHeader>> GetAllAsync();
        /// <summary>01.12.2026 - list filtered in SQL (dealer / date / status / search) instead of loading every bill</summary>
        Task<List<VehicleSaleBillHeader>> GetFilteredAsync(IReadOnlyCollection<string>? dealerCodes, string? search, DateTime? dateFrom, DateTime? dateTo, string? status);
        /// <summary>01.12.2026 - LedgerName of just these ledger ids</summary>
        Task<Dictionary<int, string>> GetLedgerNamesAsync(IEnumerable<int> ledgerIds);
        Task UpdateAsync(VehicleSaleBillHeader entity);
        Task DeleteAsync(int id);
        Task<string?> GetLastSaleBillNo();

        Task<List<PdiOkVehicleChassisViewModel>> GetPdiRawDataAsync(string dealerCode);
        Task<int> UpdateERPStatus(int id);
        Task UpdateWithJobUpdateAsync(VehicleSaleBillHeader header, List<UpdateSaleDetailsVM>? jobUpdates,List<string> deletedChassisList);
        Task<int> ConfirmInvoiceAndReserveChassis(string saleBillNo);
        Task<VehicleSaleBillHeader> UpdateRegistrationAndReserveChassis(string? saleBillNo, List<UpdateSaleDetailsVM> updateSaleDetails);
       

        Task<IEnumerable<string>> GetPolicyNo(string chassisNo);
        Task<List<ChassisListWithPDIStatus>> GetAllChassissListWithPDISatatus(string? dealerCode);
        Task<VehicleSaleExportViewModel?> GetExportDetails(string dealerCode, int id);

        Task<Form22PdfModel?> GetForm22DataAsync(int id);

        Task<ProformaInvoicePdfModel?> GetProformaInvoiceDataAsync(int id);
        Task<List<VehicleSaleBillDeletionChecksViewModel>> GetVehicleDeletionPreRequisiteCheck(int saleBillId);

        // Cogxim (old DMS) sale register Excel import
        List<ImportFieldViewModel> GetCogximImportFields();
        VehicleSaleImportPreviewResponse PreviewCogximImport(System.IO.Stream excel, string fileName, string? sheetName, int headerRow);
        Task<VehicleSaleImportResult> ImportCogximSalesAsync(System.IO.Stream excel, string fileName, VehicleSaleImportOptions options, string userId);
    }
}
