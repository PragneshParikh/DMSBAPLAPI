using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.JobCardRepo
{
    public interface IJobCardRepo
    {
        Task<List<JobCardViewModel>> GetJobtype();
        Task<List<ServiceDataViewModel>> GetServiceDataByJobType(string jobTypeName);
        Task<List<ServiceHeadViewModel>> GetServiceHead(int jobTypeId);
        Task<List<ServiceTypeViewModel>> GetServiceType(int serviceHeadId);
        Task<List<JobSourceViewModel>> GetJobSource();
        Task<List<LotInspectionChassisVM>> GetAllInspectedLotChassisAsync(string dealerCode, int jobTypeId, bool useServiceHistoryVehicle = false, string? term = null, string? locationCode = null, string? searchBy = null);
        Task<List<PdichecklistMaster>> GetPdichecklist(int oemModelId);
        Task<List<JobCardlistDetailsViewModel>> GetJobCardListViewAsync(JobCardSearchVM search);
        Task<int> InsertJobCardinfoDetails(JobCardDetailsViewModel jobCardDetails, string userId);
        Task<int> UpdateJobCardinfoDetails(UpdateJobCardVM updateJobCardDetails);
        Task<PagedResponse<object>> GetFilterdJobCardDetails(DateTime? fromDate, DateTime? toDate, int? jobNo, int? manualJobNo, int pageIndex, int pageSize, string? dealerCode);
        Task<int> UpdateSaleDetails(UpdateSaleDetailsVM updateSale);
        Task<int> DeleteJobCard(int jobId, string role);
        Task<List<JobCardlistDetailsViewModel>> SearchJobCards(JobCardSearchModel model);
        //Task<JobCardHeader> GetJobCardById(int Id);
        Task<JsonResult> GetJobCardById(int Id);
        Task<List<ServiceHistoryViewModel>> GetServiceHistoryViewModellist(string chassisNo, int? jobCardId);
        Task<CIRJobcardViewModel?> GetCIRJobCardDetails(int id);
        Task<int> GetNextJobNumber(string dealerCode);
        /// <summary>02.01.2027 next Job No. of the dealer for this Job Prefix (each prefix starts at 1)</summary>
        Task<int> GetNextJobNumber(string dealerCode, string? jobPrefix);
        Task<List<MaterialedJobCardListVM>> GetMaterialedJobCardList(int? jobId, string? dealerCode);
        Task<bool> UpdateMaterialTransferStatus(int jobId, bool status);
        Task<InspectedChassisListVM> GetInspectedChassisListDropdown(string dealerCode);
        Task<List<JobCardlistDetailsViewModel>> GetJobCardListRepairBill(JobCardSearchVM search);
        Task<PagedResponse<object>> GetJobCardByStatus(DateTime? fromDate, DateTime? toDate, int? jobNo, int? manualJobNo, bool isClosed, int pageIndex, int pageSize, string? dealerCode);

        Task<List<IssueTypebasedJobDetails>> GetIssueTypebasedJobDetail(string? dealerCode, int? jobNo, string? serviceloc, DateTime? fromDate, DateTime? toDate, string? b2bJobNo = null);
        Task<JobCardPrintVM?> GetJobCardForPrint(int jobId);
        Task<bool> GetJobCardStatusById(int Id);

        Task<List<LabourCodeDetails>> GetLabourCodesByPartAndJob(string partCode, int jobId);

        Task<List<LabourCodeDetails>> GetFreeServiceLabour(int jobId, string? dealerCode);

        Task MarkJobCardAsDeleted(int jobId, string updatedBy);
        Task<VehicleSalesChassisSearchVM> SearchVehicleSalesChassis(
            string searchText,
            int pageIndex,
            IReadOnlyCollection<string>? dealerCodes,
            bool searchRegistrationNo = false);
    }
}