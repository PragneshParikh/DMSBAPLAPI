using DMS_BAPL_Utils.ViewModels;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.PartsDispatchService
{
    public interface IPartsDispatchService
    {
        Task<PartsDispatchReportResponse> GetReportAsync(PartsDispatchReportFilter filter);
    }
}