using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Math;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.DealerMasterRepository
{
    public interface IDealerMasterRepo
    {
        Task<DealerMaster> AddDealerAsync(DealerMasterViewModel dealer, string userId);
        Task<List<DealerMaster>> GetAllDealersAsync(string? search);
        Task<DealerMaster> GetDealerById(int id);
        //Task<DealerMaster?> UpdateDealerAsync(int id, DealerMaster dealer);
        Task<DealerMaster?> UpdateDealerAsync(int id, DealerMasterViewModel dealerDto, string userId);
        Task<List<DealerDropdownViewModel>> GetDealerDropdown(string? dealerCode);
        Task<DealerMaster> GetDealerByCode(string? dealerCode);
        Task<DealerMaster?> UpdateErpPartyCode(string dealerCode, string? erpPartyCode, string userId);
        Task AddDealerToLedgerAsync(DealerMasterViewModel dealer, string userId);
        Task<bool> DealerLedgerExistsAsync(string dealerCode);
        Task BeginTransactionAsync();
        Task CommitTransactionAsync();
        Task RollbackTransactionAsync();
        Task SaveAsync();
        Task<DealerMaster> EditTradeCertificate(string dealerCode, string tradeCertificate);
        Task<object> UpdateByDealerCode(string userId, DealerMasterViewModel dealerMasterViewModel);
        Task<PagedResponse<DealerMaster>> GetDealerByPaged(string? searchTerm, int pageIndex, int pageSize, string? dealerCode, string? status = null, string? city = null, string? state = null);
        // 26.11.2026 Dealer Master filters: dealer / city / state / status lists
        Task<List<DealerFilterOptionViewModel>> GetDealerFilterOptions(string? dealerCode);
        Task<DealerMaster> GetDealerByEmail(string email);
    }
}
