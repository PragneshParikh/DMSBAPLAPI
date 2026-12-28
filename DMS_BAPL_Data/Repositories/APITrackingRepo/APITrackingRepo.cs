using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.APITracking
{
    public class APITrackingRepo : IAPITrackingRepo
    {
        private readonly BapldmsvadContext _context;

        public APITrackingRepo(BapldmsvadContext context)
        {
            _context = context;
        }
        Task<List<Apitracking>> IAPITrackingRepo.GetAPITracking()
        {
            return Task.FromResult(_context.Apitrackings.ToList());
        }

        async Task<List<Apitracking>> IAPITrackingRepo.GetFilterRecords(DateTime startDate, DateTime endDate, string endPoint, string searchCriteria, string status)
        {

            var from = startDate.Date;
            var toExclusive = endDate.Date.AddDays(1);
            var query = _context.Apitrackings
                    .Where(a => a.Dateofhit >= from && a.Dateofhit < toExclusive);

            if (!string.IsNullOrEmpty(endPoint))
            {
                var normalizedEndpoint = endPoint.Trim().ToLowerInvariant();
                query = query.Where(a =>
                    a.Endpoint.ToLower().StartsWith(normalizedEndpoint));
            }

            if (!string.IsNullOrEmpty(status))
            {
                var normalizedStatus = status.Trim().ToLowerInvariant();
                query = normalizedStatus switch
                {
                    "success" => query.Where(a =>
                        (a.Status != null && a.Status.StartsWith("2")) ||
                        (a.Status != null && a.Status.ToLower() == "success")),
                    "failed" => query.Where(a =>
                        a.Status == null ||
                        (!a.Status.StartsWith("2") &&
                         a.Status.ToLower() != "success")),
                    _ => query.Where(a => a.Status != null &&
                        a.Status.ToLower() == normalizedStatus)
                };
            }

            if (!string.IsNullOrEmpty(searchCriteria))
            {
                query = query.Where(a => a.Payload.Contains(searchCriteria));
            }

            return await query
                .OrderByDescending(a => a.Dateofhit)
                .ToListAsync();
        }
    }
}
