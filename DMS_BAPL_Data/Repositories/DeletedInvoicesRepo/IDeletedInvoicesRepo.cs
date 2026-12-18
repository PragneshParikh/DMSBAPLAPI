using DMS_BAPL_Utils.ViewModels;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.DeletedInvoicesRepo
{
    public interface IDeletedInvoicesRepo
    {
        Task<DeletedInvoicesReportResponse> GetReportAsync(DeletedInvoicesReportFilter filter);
    }
}