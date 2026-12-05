using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.FreeServiceClaimRepo;
using DMS_BAPL_Utils.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.FreeServiceClaimService
{
    public partial class FreeServiceClaimService : IFreeServiceClaimService
    {
        private readonly IFreeServiceClaimRepo _freeServiceClaimRepo;
        private readonly BapldmsvadContext _context;

        public FreeServiceClaimService(IFreeServiceClaimRepo freeServiceClaimRepo, BapldmsvadContext context)
        {
            _freeServiceClaimRepo = freeServiceClaimRepo;
            _context = context;
        }

        Task<IEnumerable<FreeServiceClaimHeader>> IFreeServiceClaimService.Get() => _freeServiceClaimRepo.Get();
        public async Task<bool> Insert(FreeServiceClaimViewModel freeServiceClaimViewModel)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var freeServiceClaim = new FreeServiceClaimHeader
                {
                    ClaimPrefix = freeServiceClaimViewModel.ClaimPrefix,
                    ClaimNo = freeServiceClaimViewModel.ClaimNo,
                    ClaimDate = freeServiceClaimViewModel.ClaimDate,
                    LocationCode = freeServiceClaimViewModel.LocationCode,
                    DealerCode = freeServiceClaimViewModel.DealerCode,
                    CreatedBy = freeServiceClaimViewModel.CreatedBy,
                    CreatedDate = freeServiceClaimViewModel.CreatedDate
                };

                _context.FreeServiceClaimHeaders.Add(freeServiceClaim);
                await _context.SaveChangesAsync();

                var details = freeServiceClaimViewModel.ItemDetails
                    .Select(x => new FreeServiceClaimDetail
                    {
                        HeaderClaimId = freeServiceClaim.Id,
                        JobId = x.jobCardId,
                        CreatedBy = x.CreatedBy,
                        CreatedDate = x.CreatedDate
                    })
                    .ToList();

                _context.FreeServiceClaimDetails.AddRange(details);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        Task<IEnumerable<PendingApprovalJobCardViewModel>> IFreeServiceClaimService.GetPendingApprovalJobCard(string? dealerCode) => _freeServiceClaimRepo.GetPendingApprovalJobCard(dealerCode);
        Task<PagedResponse<FreeServiceClaimHeaderViewModel>> IFreeServiceClaimService.GetWarrantyClaimByDealerCode(string dealerCode, int pageSize, int pageIndex, DateTime? fromDate, DateTime? toDate) => _freeServiceClaimRepo.GetWarrantyClaimByDealerCode(dealerCode, pageSize, pageIndex, fromDate, toDate);
        Task<object?> IFreeServiceClaimService.GetClaimById(int Id) => _freeServiceClaimRepo.GetClaimById(Id);
        public async Task<bool> Update(FreeServiceClaimViewModel freeServiceClaimViewModel)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var details = freeServiceClaimViewModel.ItemDetails
                    .Select(x => new FreeServiceClaimDetail
                    {
                        Id = x.Id,
                        JobId = x.jobCardId,
                        HeaderClaimId = x.HeaderClaimId,
                        IsApproved = x.IsApproved,
                        ApprovedRejectBy = x.ApprovedRejectBy,
                        ApprovedRejectDate = x.ApprovedRejectDate,
                        RejectReason = x.RejectReason,
                        CreatedBy = x.CreatedBy,
                        CreatedDate = x.CreatedDate,
                        UpdatedBy = x.UpdatedBy,
                        UpdatedDate = x.UpdatedDate,
                    })
                    .ToList();

                _context.FreeServiceClaimDetails.UpdateRange(details);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<IEnumerable<object>> GetPendingApprovalClaims(string? dealerCode, DateTime? fromDate, DateTime? toDate, bool includeProcessed)
        {

            return await _freeServiceClaimRepo.GetPendingApprovalClaims(dealerCode, fromDate, toDate, includeProcessed);
        }

        public async Task<bool> ApproveRejectClaimDetails(List<ApproveRejectDetailViewModel> items, string userId)
        {
            return await _freeServiceClaimRepo.ApproveRejectClaimDetails(items, userId);
        }

        public async Task<string> GenerateInvoice(int id, string userId)
        {
            return await _freeServiceClaimRepo.GenerateInvoice(id, userId);
        }

        public Task<object> GetSavedClaimReport( string? dealerCode,string? locationCode,string? claimNo, string? chassisNo,string? status,DateTime? fromDate, DateTime? toDate, int pageIndex, int pageSize)
        {
            return _freeServiceClaimRepo.GetSavedClaimReport(dealerCode, locationCode, claimNo, chassisNo, status, fromDate, toDate, pageIndex, pageSize);
        }
        public Task<byte[]> ExportSavedClaimReport(
    string? dealerCode,
    string? locationCode,
    string? claimNo,
    string? chassisNo,
    string? status,
    DateTime? fromDate,
    DateTime? toDate) =>
    _freeServiceClaimRepo.ExportSavedClaimReport(
        dealerCode, locationCode, claimNo, chassisNo, status, fromDate, toDate);
    }
}
