using DMS_BAPL_Utils.ViewModels;

namespace DMS_BAPL_Data.Services.PartsAgingService
{
    public interface IPartsAgingService
    {
        Task<List<StockAgingMovementItemViewModel>> GetStockAgingMovementAsync(PartsAgingFilterViewModel filter);
        Task<List<FastSlowMovingPartItemViewModel>> GetFastSlowMovingPartsAsync(PartsAgingFilterViewModel filter);
    }
}