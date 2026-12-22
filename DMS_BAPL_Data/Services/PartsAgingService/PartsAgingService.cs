using DMS_BAPL_Data.Repositories.PartsAgingRepo;
using DMS_BAPL_Utils.ViewModels;

namespace DMS_BAPL_Data.Services.PartsAgingService
{
    public class PartsAgingService : IPartsAgingService
    {
        private readonly IPartsAgingRepo _repo;

        public PartsAgingService(IPartsAgingRepo repo)
        {
            _repo = repo;
        }

        public Task<List<StockAgingMovementItemViewModel>> GetStockAgingMovementAsync(PartsAgingFilterViewModel filter)
            => _repo.GetStockAgingMovementAsync(filter);

        public Task<List<FastSlowMovingPartItemViewModel>> GetFastSlowMovingPartsAsync(PartsAgingFilterViewModel filter)
            => _repo.GetFastSlowMovingPartsAsync(filter);
    }
}