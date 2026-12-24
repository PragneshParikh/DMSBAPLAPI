using DMS_BAPL_Data.Repositories.ZoneMasterRepo;
using DMS_BAPL_Utils.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace DMS_BAPL_Data.Services.ZoneMasterService
{
    public class ZoneMasterService : IZoneMasterService
    {
        private readonly IZoneMasterRepo _repo;

        public ZoneMasterService(IZoneMasterRepo repo)
            => _repo = repo;

        public Task<IEnumerable<ZoneViewModel>>
            GetAllZonesAsync()
                => _repo.GetAllZonesAsync();

        public Task<IEnumerable<HierarchyZoneOptionViewModel>> GetHierarchyZoneOptionsAsync(
            CancellationToken cancellationToken)
                => _repo.GetHierarchyZoneOptionsAsync(cancellationToken);

        public Task<IReadOnlyList<string>> GetZonesByDealerCodeAsync(string dealerCode)
            => _repo.GetZonesByDealerCodeAsync(dealerCode);

        public Task<IEnumerable<ZoneDealerViewModel>>
            GetDealersByZoneAsync(string zone)
                => _repo.GetDealersByZoneAsync(zone);

        public Task<IEnumerable<ZoneDealerViewModel>>
            GetAllDealersForMappingAsync()
                => _repo.GetAllDealersForMappingAsync();

        // 26.11.2026
        public Task<ZoneDealerCountResponse> GetZoneDealerCountsAsync()
            => _repo.GetZoneDealerCountsAsync();

        public Task<ZoneMasterViewModel>
            GetZoneByIdAsync(int id)
                => _repo.GetZoneByIdAsync(id);

        public Task<ZoneMasterViewModel>
            CreateZoneAsync(ZoneMasterViewModel model)
                => _repo.CreateZoneAsync(model);

        public Task<bool>
            UpdateZoneAsync(ZoneMasterViewModel model)
                => _repo.UpdateZoneAsync(model);

        public Task<bool>
            DeleteZoneAsync(int id)
                => _repo.DeleteZoneAsync(id);
    }
}