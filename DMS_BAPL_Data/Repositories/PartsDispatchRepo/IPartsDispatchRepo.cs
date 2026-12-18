using DMS_BAPL_Utils.ViewModels;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.PartsDispatchRepo
{
    public interface IPartsDispatchRepo
    {
        Task<PartsDispatchReportResponse> GetReportAsync(PartsDispatchReportFilter filter);
    }
}