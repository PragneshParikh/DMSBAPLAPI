using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.DeletedInvoicesRepo
{
    public class DeletedInvoicesRepo : IDeletedInvoicesRepo
    {
        private readonly BapldmsvadContext _context;

        public DeletedInvoicesRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        public async Task<DeletedInvoicesReportResponse> GetReportAsync(DeletedInvoicesReportFilter filter)
        {
            filter ??= new DeletedInvoicesReportFilter();
            var pageIndex = filter.PageIndex < 1 ? 1 : filter.PageIndex;
            var pageSize = filter.PageSize < 1 ? 100 : filter.PageSize;

            var query =
                from log in _context.DeletedInvoicesLog.AsNoTracking()
                join d in _context.DealerMasters.AsNoTracking()
                    on log.DealerCode equals d.Dealercode into dGroup
                from d in dGroup.DefaultIfEmpty()
                select new
                {
                    Log = log,
                    DealerName = d != null ? d.Compname : null
                };

            if (!string.IsNullOrWhiteSpace(filter.ModuleType) && !filter.ModuleType.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var mt = filter.ModuleType.Trim();
                query = query.Where(x => x.Log.ModuleType == mt);
            }

            //if (!string.IsNullOrWhiteSpace(filter.DeletedFrom) && !filter.DeletedFrom.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            //{
            //    var df = filter.DeletedFrom.Trim();
            //    query = query.Where(x => x.Log.DeletedFrom == df);
            //}

            if (!string.IsNullOrWhiteSpace(filter.DealerCode) && !filter.DealerCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var dc = filter.DealerCode.Trim();
                query = query.Where(x => x.Log.DealerCode == dc);
            }

            if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
            {
                var inv = filter.InvoiceNo.Trim().ToLower();
                query = query.Where(x => x.Log.InvoiceNo.ToLower().Contains(inv));
            }

            if (filter.FromDate.HasValue)
            {
                var from = filter.FromDate.Value.Date;
                query = query.Where(x => x.Log.DeletedDate >= from);
            }

            if (filter.ToDate.HasValue)
            {
                var toExclusive = filter.ToDate.Value.Date.AddDays(1);
                query = query.Where(x => x.Log.DeletedDate < toExclusive);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var q = filter.Search.Trim().ToLower();
                query = query.Where(x =>
                    x.Log.InvoiceNo.ToLower().Contains(q) ||
                    x.Log.ModuleType.ToLower().Contains(q) ||
                   // x.Log.DeletedFrom.ToLower().Contains(q) ||
                    (x.Log.DealerCode != null && x.Log.DealerCode.ToLower().Contains(q)) ||
                    (x.DealerName != null && x.DealerName.ToLower().Contains(q)) ||
                    (x.Log.DeletedBy != null && x.Log.DeletedBy.ToLower().Contains(q)));
            }

            var ordered = await query
                .OrderByDescending(x => x.Log.DeletedDate)
                .ThenByDescending(x => x.Log.Id)
                .ToListAsync();

            var paged = ordered
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .Select((x, idx) => new DeletedInvoicesReportRow
                {
                    SrNo = ((pageIndex - 1) * pageSize) + idx + 1,
                    Id = x.Log.Id,
                    ModuleType = x.Log.ModuleType,
                  //  DeletedFrom = x.Log.DeletedFrom,
                    InvoiceNo = x.Log.InvoiceNo,
                    InvoiceDate = x.Log.InvoiceDate,
                    DealerCode = x.Log.DealerCode,
                    DealerName = x.DealerName,
                    LocCode = x.Log.LocCode,
                    ItemCount = x.Log.ItemCount,
                    TotalAmount = x.Log.TotalAmount,
                    RawDetailsJson = x.Log.RawDetailsJson,
                    DeletedBy = x.Log.DeletedBy,
                    DeletedDate = x.Log.DeletedDate
                })
                .ToList();

            return new DeletedInvoicesReportResponse
            {
                Data = paged,
                TotalRecords = ordered.Count,
                PageIndex = pageIndex,
                PageSize = pageSize,
                TotalInvoices = ordered.Select(x => x.Log.InvoiceNo.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                TotalItems = ordered.Sum(x => x.Log.ItemCount),
                TotalAmount = ordered.Sum(x => x.Log.TotalAmount ?? 0m)
            };
        }
    }
}