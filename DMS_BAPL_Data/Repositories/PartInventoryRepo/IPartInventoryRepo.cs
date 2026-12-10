using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.PartInventoryRepo
{
    public interface IPartInventoryRepo
    {
        Task<int> GetCurrentStockByItem(string itemCode, string? dealerCode, string? dealerLocation);
        Task UpdateStock(PartsInventory partsInventory);
        Task<IEnumerable<object>> Get();
        Task<IEnumerable<object>> GetByItemCode(List<string> itemCode);
        Task<IEnumerable<object>> GetPartsByDealerAndDateRange(InventoryFilterViewModel inventoryFilterViewModel);
        Task<IReadOnlyList<ItemLedgerEntryViewModel>> GetItemLedger(
            ItemLedgerFilterViewModel filter,
            CancellationToken cancellationToken);

    }
}
