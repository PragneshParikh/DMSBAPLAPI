using DMS_BAPL_Utils.ViewModels;

namespace DMS_BAPL_Data.Repositories.PartsAgingRepo
{
    public interface IPartsAgingRepo
    {
        Task<List<StockAgingMovementItemViewModel>> GetStockAgingMovementAsync(PartsAgingFilterViewModel filter);
        Task<List<FastSlowMovingPartItemViewModel>> GetFastSlowMovingPartsAsync(PartsAgingFilterViewModel filter);
    }
}