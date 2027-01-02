using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.EstimateRepo
{
    public interface IEstimateRepo
    {
        Task<int> CreateAsync(EstimateHeader entity);
        Task<EstimateHeader?> GetByIdAsync(int id);
        Task<EstimatePagedResponse> GetAllAsync(EstimateFilterModel filter);
        Task UpdateAsync(EstimateHeader entity);
        /// <summary>02.01.2027 deletes estimate lines removed on screen (removing them from the collection only broke the save)</summary>
        void RemoveDetails(IEnumerable<EstimateDetail> details);
        Task<bool> DeleteAsync(int id);
        Task<string?> GetLastEstimationNoAsync();
        Task<List<JobTypeDropdownItem>> GetJobTypesAsync();
        Task<string?> GetJobTypeNameAsync(int? jobTypeId);
        Task<List<string>> GetEstimationNumbersAsync(string? dealerCode);
        Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults = 20);
        Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults = 20);
        // 01.01.2027 parts from the Spares Item Master, labour from the Labour Rate Master (model-wise + part-wise);
        // GST = CGST+SGST (same state) or IGST (other state) from the dealer's and customer's state
        Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults, string? dealerCode, string? customerState);
        // 02.01.2027 labour only for the vehicle's model
        Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults, string? dealerCode, string? customerState, int? oemModelId, string? modelName);
        Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults, string? dealerCode, string? customerState, int? oemModelId, string? modelName);
        Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults, string? dealerCode, string? customerState);

        Task<EstimatePrintViewModel?> GetEstimatePrintDataAsync(int id);
    }
}