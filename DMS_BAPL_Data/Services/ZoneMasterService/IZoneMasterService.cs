using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace DMS_BAPL_Data.Services.ZoneMasterService
{
    public interface IZoneMasterService
    {
        Task<IEnumerable<ZoneViewModel>> GetAllZonesAsync();
        Task<IEnumerable<HierarchyZoneOptionViewModel>> GetHierarchyZoneOptionsAsync(CancellationToken cancellationToken);
        Task<IReadOnlyList<string>> GetZonesByDealerCodeAsync(string dealerCode);
        Task<IEnumerable<ZoneDealerViewModel>> GetDealersByZoneAsync(string zone);
        Task<IEnumerable<ZoneDealerViewModel>> GetAllDealersForMappingAsync();
        Task<ZoneDealerCountResponse> GetZoneDealerCountsAsync();
        Task<ZoneMasterViewModel> GetZoneByIdAsync(int id);
        Task<ZoneMasterViewModel> CreateZoneAsync(ZoneMasterViewModel model);
        Task<bool> UpdateZoneAsync(ZoneMasterViewModel model);
        Task<bool> DeleteZoneAsync(int id);
    }
}