using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.PrefixRepo;
using DMS_BAPL_Data.Services.ExcelServices;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.PrefixService
{
    public partial class PrefixService : IPrefixService
    {
        private readonly IPrefixRepo _prefixRepo;
        private readonly IExcelService _excelService;

        public PrefixService(IPrefixRepo prefixRep, IExcelService excelService)
        {
            _prefixRepo = prefixRep;
            _excelService = excelService;
        }

        Task<IEnumerable<NumberSequence>> IPrefixService.Get() => _prefixRepo.Get();
        Task<PagedResponse<NumberSequence>> IPrefixService.GetPrefixByPagedAsync(string? searchTerms, int pageIndex, int pageSize) => _prefixRepo.GetPrefixByPagedAsync(searchTerms, pageIndex, pageSize);
        Task<IEnumerable<NumberSequence>> IPrefixService.GetPrefixByDealerCode(String dealerCode) => _prefixRepo.GetPrefixByDealerCode(dealerCode);
        Task<NumberSequence> IPrefixService.GetPrefixByDealerCodeModuleName(string dealerCode, string moduleName) => _prefixRepo.GetPrefixByDealerCodeModuleName(dealerCode, moduleName);
        Task<NumberSequence?> IPrefixService.GetNextAvailableCounterBillSequence(string dealerCode, string moduleName) => _prefixRepo.GetNextAvailableCounterBillSequence(dealerCode, moduleName);
        Task<int> IPrefixService.InsertPrefix(NumberSequenceViewModel numberSequenceViewModel) => _prefixRepo.InsertPrefix(numberSequenceViewModel);
        Task<int> IPrefixService.AddPrefixForDealers(NumberSequenceViewModel numberSequenceViewModel) => _prefixRepo.AddPrefixForDealers(numberSequenceViewModel);
        Task<int> IPrefixService.UpdateNextNumberByDealerByModule(string dealerCode, string moduleName) => _prefixRepo.UpdateNextNumberByDealerByModule(dealerCode, moduleName);
        Task<NumberSequence?> IPrefixService.GetById(int id) => _prefixRepo.GetById(id);
        Task<int> IPrefixService.UpdatePrefix(int id, NumberSequenceViewModel numberSequenceViewModel) => _prefixRepo.UpdatePrefix(id, numberSequenceViewModel);
        Task<bool> IPrefixService.DeletePrefix(int id) => _prefixRepo.DeletePrefix(id);
        Task<bool> IPrefixService.CheckDuplicate(string dealerCode, string moduleName, string year, string prefix, int? billingType, int? excludeId)
            => _prefixRepo.CheckDuplicate(dealerCode, moduleName, year, prefix, billingType, excludeId);
        //Task<bool> IPrefixService.CheckDuplicate(string dealerCode, string moduleName, string year, string prefix, int? excludeId)
        //    => _prefixRepo.CheckDuplicate(dealerCode, moduleName, year, prefix, excludeId);
        Task<NumberSequence?> IPrefixService.GetPrefixByDealerCodeModuleNameBillingType(string dealerCode, string moduleName, int? billingType)
            => _prefixRepo.GetPrefixByDealerCodeModuleNameBillingType(dealerCode, moduleName, billingType);

        Task<int> IPrefixService.UpdateNextNumberByDealerByModuleBillingType(string dealerCode, string moduleName, int? billingType)
            => _prefixRepo.UpdateNextNumberByDealerByModuleBillingType(dealerCode, moduleName, billingType);

        Task<NumberSequence?> IPrefixService.GetActiveSequenceByDealerAndModule(string dealerCode, string moduleName)
            => _prefixRepo.GetActiveSequenceByDealerAndModule(dealerCode, moduleName);
        public async Task<byte[]> DownloadExcel()
        {
            try
            {
                var data = await _prefixRepo.Get();

                // Get all DTO properties for columns
                var properties = typeof(PrefixExcelViewModel)
                    .GetProperties()
                    .ToList();

                var columns = properties.Select(p => p.Name).ToList();

                var rows = data.Select(d =>
                {
                    var dict = new Dictionary<string, object>();

                    foreach (var prop in properties)
                    {
                        var entityProp = d.GetType().GetProperty(prop.Name);

                        if (entityProp != null)
                            dict[prop.Name] = entityProp.GetValue(d);
                        else
                            dict[prop.Name] = null;
                    }

                    return dict;
                }).ToList();

                var model = new ExcelExportViewModel
                {
                    SheetName = "Prefix",
                    Columns = columns,
                    Rows = rows
                };

                return await _excelService.GenerateExcel(model);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
                throw;
            }
        }
        Task<PagedResponse<NumberSequence>> IPrefixService.GetPrefixByPagedByDealer(int pageIndex, int pageSize, string? searchTerms, string? dealerCode) => _prefixRepo.GetPrefixByPagedByDealer(pageIndex, pageSize, searchTerms, dealerCode);
    }
}
