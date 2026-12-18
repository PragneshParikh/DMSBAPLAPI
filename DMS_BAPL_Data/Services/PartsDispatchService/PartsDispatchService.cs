using DMS_BAPL_Data.Repositories.PartsDispatchRepo;
using DMS_BAPL_Utils.ViewModels;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.PartsDispatchService
{
    public class PartsDispatchService : IPartsDispatchService
    {
        private readonly IPartsDispatchRepo _repo;

        public PartsDispatchService(IPartsDispatchRepo repo)
        {
            _repo = repo;
        }

        public Task<PartsDispatchReportResponse> GetReportAsync(PartsDispatchReportFilter filter)
            => _repo.GetReportAsync(filter);
    }
}