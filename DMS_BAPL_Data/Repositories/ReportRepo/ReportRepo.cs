using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.PrefixRepo;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Data;
using System.Text.RegularExpressions;

namespace DMS_BAPL_Data.Repositories.ReportRepo
{
    public class ReportRepo : IReportRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly IPrefixRepo _prefixRepo;

        private readonly ILogger<ReportRepo> _logger;
        public ReportRepo(
         BapldmsvadContext context,
         IPrefixRepo prefixRepo,
         ILogger<ReportRepo> logger)
        {
            _context = context;
            _prefixRepo = prefixRepo;
            _logger = logger;
        }
        private async Task<Dictionary<int, string>> GetFinancierNameLookupAsync()
        {
            var financiers = await _context.LedgerMasters
                .AsNoTracking()
                .Where(x => x.LedgerType != null && x.LedgerType.ToLower() == "financier")
                .ToListAsync();

            return financiers
                .GroupBy(f => f.Id)
                .ToDictionary(g => g.Key, g => g.First().LedgerName);
        }

        /// <summary>Reads "Tag: value" written into VehicleSaleBillDetails.Narration by the Cogxim import
        /// (Motor / HSN / Financier / City / State / Occupation that have no column of their own).</summary>
        private static string? SaleNarrTag(string? narration, string tag)
        {
            if (string.IsNullOrWhiteSpace(narration)) return null;
            foreach (var part in narration.Split('|'))
            {
                var p = part.Trim();
                if (p.Length > tag.Length + 1 && p.StartsWith(tag + ":", StringComparison.OrdinalIgnoreCase))
                {
                    var v = p[(tag.Length + 1)..].Trim();
                    return v.Length == 0 ? null : v;
                }
            }
            return null;
        }

        /// <summary>
        /// 26.11.2026 - a dealer filter may hold several codes ("CUS0288,CUS0316") for a BG employee
        /// mapped to more than one dealer. Used as DealerList(x).Contains(row.DealerCode) - EF turns it into IN (...).
        /// </summary>
        private static List<string> DealerList(string? dealerCode) =>
            (dealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static bool HasDealerFilter(string? dealerCode) =>
                !string.IsNullOrWhiteSpace(dealerCode)
                && !dealerCode.Equals("undefined", StringComparison.OrdinalIgnoreCase)
                && !dealerCode.Equals("null", StringComparison.OrdinalIgnoreCase);

        private static int SafeParseInvoiceNo(string? documentNo)
        {
            if (string.IsNullOrWhiteSpace(documentNo))
                return 0;

            if (int.TryParse(documentNo, out var direct))
                return direct;

            var digitsOnly = new string(documentNo.Where(char.IsDigit).ToArray());
            return int.TryParse(digitsOnly, out var parsed) ? parsed : 0;
        }
        // ═════════════════════════════════════════════════════════════════════
        // NORMALIZED NAME MATCHING 
        // ═════════════════════════════════════════════════════════════════════
        private static string NormalizeForMatch(string value) =>
            Regex.Replace(value.Trim(), @"\s+", " ").ToUpperInvariant();

        private static Dictionary<string, string> BuildNormalizedLookup(IEnumerable<string> canonicalNames)
        {
            return canonicalNames
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .GroupBy(n => NormalizeForMatch(n))
                .ToDictionary(g => g.Key, g => g.First());
        }

        private static string? ResolveCanonicalName(string? rawName, Dictionary<string, string> normalizedLookup)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return null;

            return normalizedLookup.TryGetValue(NormalizeForMatch(rawName), out var canonical)
                ? canonical
                : null;
        }

        private async Task<Dictionary<string, ChassisDetailsD2dhistory>> GetLatestD2dHistoryByChassisAsync(IEnumerable<string?> chassisNos)
        {
            var codes = chassisNos.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
            if (codes.Count == 0) return new Dictionary<string, ChassisDetailsD2dhistory>();

            var allHistories = await _context.ChassisDetailsD2dhistories
                .AsNoTracking()
                .Where(h => codes.Contains(h.ChassisNo))
                .ToListAsync();

            return allHistories
                .GroupBy(h => h.ChassisNo)
                .Select(g => g.OrderByDescending(x => x.CreatedDate).First())
                .Where(latest => !latest.IsDeleted)
                .ToDictionary(x => x.ChassisNo, x => x);
        }

        private async Task<Dictionary<string, DealerMaster>> GetDealerLookupAsync()
        {
            var dealers = await _context.DealerMasters.AsNoTracking().ToListAsync();
            return dealers
                .Where(d => d.Dealercode != null)
                .GroupBy(d => d.Dealercode!)
                .ToDictionary(g => g.Key, g => g.First());
        }

        public async Task<List<object>> GetUnmappedModelDiagnosticsAsync(
            DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            var allCanonical = await _context.OemmodelMasters
                .Select(x => new { x.ModelName, x.IsActive })
                .ToListAsync();

            var activeNormalizedSet = allCanonical
                .Where(x => x.IsActive && !string.IsNullOrWhiteSpace(x.ModelName))
                .Select(x => NormalizeForMatch(x.ModelName))
                .ToHashSet();
            var inactiveNormalizedSet = allCanonical
                .Where(x => !x.IsActive && !string.IsNullOrWhiteSpace(x.ModelName))
                .Select(x => NormalizeForMatch(x.ModelName))
                .ToHashSet();

            var query =
                from d in _context.VehicleSaleBillDetails
                join h in _context.VehicleSaleBillHeaders on d.VehicleSaleBillId equals h.Id
                join im in _context.ItemMasters on d.ItemCode equals im.Itemcode into imJoin
                from im in imJoin.DefaultIfEmpty()
                where
                    (!fromDate.HasValue || h.SaleDate.Date >= fromDate.Value.Date)
                    && (!toDate.HasValue || h.SaleDate.Date <= toDate.Value.Date)
                    && (!HasDealerFilter(dealerCode) || h.DealerCode == dealerCode)
                select new
                {
                    h.DealerCode,
                    d.ChassisNo,
                    d.ItemCode,
                    ItemFound = im != null,
                    RawOemModelName = im != null ? im.Oemmodelname : null
                };

            var rows = await query.ToListAsync();

            return rows
                .Select(x =>
                {
                    string reason;

                    if (!x.ItemFound)
                    {
                        reason = "ItemCode has no matching row in ItemMasters";
                    }
                    else if (string.IsNullOrWhiteSpace(x.RawOemModelName))
                    {
                        reason = "ItemMasters.Oemmodelname is blank";
                    }
                    else
                    {
                        var normalized = NormalizeForMatch(x.RawOemModelName);

                        if (activeNormalizedSet.Contains(normalized))
                            reason = "MATCHED"; // not actually unmapped — filtered out below
                        else if (inactiveNormalizedSet.Contains(normalized))
                            reason = "Matches an OemmodelMasters row, but that row has IsActive = false";
                        else
                            reason = "Oemmodelname has no corresponding row in OemmodelMasters at all — needs a new master record, or a spelling fix in ItemMasters";
                    }

                    return new
                    {
                        x.DealerCode,
                        x.ChassisNo,
                        x.ItemCode,
                        x.RawOemModelName,
                        Reason = reason
                    };
                })
                .Where(x => x.Reason != "MATCHED")
                .Cast<object>()
                .ToList();
        }

        private async Task<Dictionary<string, VehicleInward>> GetLatestVehicleInwardByChassisAsync(IEnumerable<string?> chassisNos)
        {
            var codes = chassisNos.Where(c => !string.IsNullOrEmpty(c)).Cast<string>().Distinct().ToList();
            if (codes.Count == 0) return new Dictionary<string, VehicleInward>();

            var inwards = await _context.VehicleInwards
                .AsNoTracking()
                .Where(vi => vi.ChasisNo != null && codes.Contains(vi.ChasisNo))
                .ToListAsync();

            return inwards
                .GroupBy(vi => vi.ChasisNo!)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.Id).First());
        }


        private async Task<Dictionary<string, LocationMaster>> GetLocationLookupAsync()
        {
            var locations = await _context.LocationMasters.AsNoTracking().ToListAsync();
            return locations.Where(l => l.Loccode != null)
                .GroupBy(l => l.Loccode!)
                .ToDictionary(g => g.Key, g => g.First());
        }

        private async Task<Dictionary<string, ColorMaster>> GetColorLookupAsync()
        {
            var colors = await _context.ColorMasters.AsNoTracking().ToListAsync();
            return colors.Where(c => c.Colorcode != null)
                .GroupBy(c => c.Colorcode!)
                .ToDictionary(g => g.Key, g => g.First());
        }


        // ═════════════════════════════════════════════════════════════════════
        // STOCK REPORT
        // ═════════════════════════════════════════════════════════════════════

        private async Task<HashSet<string>> GetInvoicedChassisSetAsync(IEnumerable<string?> chassisNos)
        {
            var codes = chassisNos.Where(c => !string.IsNullOrEmpty(c)).Cast<string>().Distinct().ToList();
            if (codes.Count == 0) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var saleDetails = await _context.VehicleSaleBillDetails
                .AsNoTracking()
                .Where(d => d.ChassisNo != null && codes.Contains(d.ChassisNo))
                .ToListAsync();

            var saleBillIds = saleDetails.Select(d => d.VehicleSaleBillId).Distinct().ToList();

            var saleHeaders = await _context.VehicleSaleBillHeaders
                .AsNoTracking()
                .Where(h => saleBillIds.Contains(h.Id))
                .ToListAsync();

            var invoicedHeaderIds = saleHeaders
                .Where(h => h.Status == "Invoiced")
                .Select(h => h.Id)
                .ToHashSet();

            return saleDetails
                .Where(d => d.ChassisNo != null && invoicedHeaderIds.Contains(d.VehicleSaleBillId))
                .Select(d => d.ChassisNo!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<List<StockReportViewModel>> GetDealerWiseStockReportAsync(
            string? dealerCode = null,
            DateTime? fromDate = null,
            DateTime? toDate = null)
        {
            try
            {
                var fromDateOnly = fromDate.HasValue ? DateOnly.FromDateTime(fromDate.Value.Date) : (DateOnly?)null;
                var toDateOnly = toDate.HasValue ? DateOnly.FromDateTime(toDate.Value.Date) : (DateOnly?)null;

                var vehicleInwards = await _context.VehicleInwards
                    .AsNoTracking()
                    .Where(vi =>
                        vi.DealerCode != null &&
                        (!HasDealerFilter(dealerCode) || DealerList(dealerCode).Contains(vi.DealerCode)) &&
                        (!fromDateOnly.HasValue || (vi.InvoiceDate.HasValue && vi.InvoiceDate.Value >= fromDateOnly.Value)) &&
                        (!toDateOnly.HasValue || (vi.InvoiceDate.HasValue && vi.InvoiceDate.Value <= toDateOnly.Value)))
                    .ToListAsync();

                var invoicedChassisSet = await GetInvoicedChassisSetAsync(vehicleInwards.Select(vi => vi.ChasisNo));

                vehicleInwards = vehicleInwards
                    .Where(vi => vi.ChasisNo == null || !invoicedChassisSet.Contains(vi.ChasisNo))
                    .ToList();

                var dealers = await _context.DealerMasters
                    .AsNoTracking()
                    .ToListAsync();

                var items = await _context.ItemMasters
                    .AsNoTracking()
                    .ToListAsync();

                var colors = await _context.ColorMasters
                    .AsNoTracking()
                    .ToListAsync();

                var result = (
                    from vi in vehicleInwards
                    join dm in dealers
                        on vi.DealerCode equals dm.Dealercode into dealerGroup
                    from dm in dealerGroup.DefaultIfEmpty()
                    join im in items
                        on vi.ItemCode equals im.Itemcode into itemGroup
                    from im in itemGroup.DefaultIfEmpty()
                    join cm in colors
                        on vi.ColrCode equals cm.Colorcode into colorGroup
                    from cm in colorGroup.DefaultIfEmpty()
                    group new { vi, dm, im, cm }
                        by new
                        {
                            DealerCode = vi.DealerCode ?? "Unknown",
                            DealerName = dm != null ? dm.Compname : (vi.DealerCode ?? "Unknown"),
                            Model = im != null ? (im.Oemmodelname ?? im.Itemcode ?? "Unknown")
                                                    : (vi.ItemCode ?? "Unknown"),
                            Colour = cm != null ? cm.Colorname
                                                    : (vi.ColrCode ?? "Unknown")
                        }
                    into g
                    orderby g.Key.DealerName, g.Key.Model, g.Key.Colour
                    select new StockReportViewModel
                    {
                        DealerCode = g.Key.DealerCode,
                        DealerName = g.Key.DealerName,
                        Model = g.Key.Model,
                        Colour = g.Key.Colour,
                        TotalQty = g.Count()
                    }
                ).ToList();

                return result;
            }
            catch (Exception ex)
            {
                throw new Exception("Error in GetDealerWiseStockReportAsync: " + ex.Message, ex);
            }
        }

        public async Task<List<StockReportViewModel>> GetColourWiseStockReportAsync()
        {
            try
            {
                var vehicleInwards = await _context.VehicleInwards
                    .AsNoTracking()
                    .Where(vi => vi.DealerCode != null)
                    .ToListAsync();

                var invoicedChassisSet = await GetInvoicedChassisSetAsync(vehicleInwards.Select(vi => vi.ChasisNo));

                vehicleInwards = vehicleInwards
                    .Where(vi => vi.ChasisNo == null || !invoicedChassisSet.Contains(vi.ChasisNo))
                    .ToList();

                var dealers = await _context.DealerMasters
                    .AsNoTracking()
                    .ToListAsync();

                var items = await _context.ItemMasters
                    .AsNoTracking()
                    .ToListAsync();

                var colors = await _context.ColorMasters
                    .AsNoTracking()
                    .ToListAsync();

                var result = (
                    from vi in vehicleInwards
                    join dm in dealers
                        on vi.DealerCode equals dm.Dealercode into dealerGroup
                    from dm in dealerGroup.DefaultIfEmpty()
                    join im in items
                        on vi.ItemCode equals im.Itemcode into itemGroup
                    from im in itemGroup.DefaultIfEmpty()
                    join cm in colors
                        on vi.ColrCode equals cm.Colorcode into colorGroup
                    from cm in colorGroup.DefaultIfEmpty()
                    group new { vi, dm, im, cm }
                        by new
                        {
                            DealerCode = vi.DealerCode ?? "Unknown",
                            DealerName = dm != null ? dm.Compname : (vi.DealerCode ?? "Unknown"),
                            Model = im != null ? (im.Oemmodelname ?? im.Itemcode ?? "Unknown")
                                                    : (vi.ItemCode ?? "Unknown"),
                            Colour = cm != null ? cm.Colorname
                                                    : (vi.ColrCode ?? "Unknown")
                        }
                    into g
                    orderby g.Key.Colour, g.Key.DealerName, g.Key.Model
                    select new StockReportViewModel
                    {
                        DealerCode = g.Key.DealerCode,
                        DealerName = g.Key.DealerName,
                        Model = g.Key.Model,
                        Colour = g.Key.Colour,
                        TotalQty = g.Count()
                    }
                ).ToList();

                return result;
            }
            catch (Exception ex)
            {
                throw new Exception("Error in GetColourWiseStockReportAsync: " + ex.Message, ex);
            }
        }


        // ═════════════════════════════════════════════════════════════════════
        // JOB REPORT  (unchanged from JobReportRepo)
        // ═════════════════════════════════════════════════════════════════════

        public async Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportAsync(
    JobReportFilterModel filter)
        {
            try
            {
                var baseQuery = from jh in _context.JobCardHeaders
                                join jc in _context.JobCardCustomers
                                    on jh.Id equals jc.JobCardHeaderId
                                join jt in _context.JobTypes
                                    on jh.Jobtype equals jt.Id
                                join sh in _context.ServiceHeads
                                    on jh.Servicehead equals sh.Id
                                join st in _context.ServiceTypes
                                    on jh.Servicetype equals st.Id
                                join dm in _context.DealerMasters
                                    on jh.DealerCode equals dm.Dealercode into dmGroup
                                from dm in dmGroup.DefaultIfEmpty()
                                join loc in _context.LocationMasters
                                    on jh.Serviceloc equals loc.Loccode into locGroup
                                from loc in locGroup.DefaultIfEmpty()
                                join js in _context.JobSources
                                    on jh.JobSource equals js.Id into jsGroup
                                from js in jsGroup.DefaultIfEmpty()
                                select new { jh, jc, jt, sh, st, dm, loc, js };

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                    baseQuery = baseQuery.Where(x => DealerList(filter.DealerCode).Contains(x.jh.DealerCode));

                if (filter.FromDate.HasValue)
                {
                    var from = DateOnly.FromDateTime(filter.FromDate.Value.Date);
                    baseQuery = baseQuery.Where(x => x.jh.JobinDate >= from);
                }

                if (filter.ToDate.HasValue)
                {
                    var to = DateOnly.FromDateTime(filter.ToDate.Value.Date);
                    baseQuery = baseQuery.Where(x => x.jh.JobinDate <= to);
                }

                if (!string.IsNullOrWhiteSpace(filter.ServiceLocation))
                    baseQuery = baseQuery.Where(x => x.jh.Serviceloc == filter.ServiceLocation);

                if (filter.JobNo.HasValue)
                    baseQuery = baseQuery.Where(x => x.jh.JobNo == filter.JobNo.Value);

                if (!string.IsNullOrWhiteSpace(filter.PartyName))
                    baseQuery = baseQuery.Where(x => x.jc.CustomerName.Contains(filter.PartyName));

                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    baseQuery = baseQuery.Where(x => x.jh.Chassisno.Contains(filter.ChassisNo));

                if (!string.IsNullOrWhiteSpace(filter.RegNo))
                    baseQuery = baseQuery.Where(x => x.jc.RegisterNo.Contains(filter.RegNo));

                var totalRecords = await baseQuery.CountAsync();

                var pagedRows = await baseQuery
                    .OrderByDescending(x => x.jh.JobinDate)
                    .ThenByDescending(x => x.jh.JobNo)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync();

                var headerIds = pagedRows.Select(r => r.jh.Id).ToList();
                var chassisNos = pagedRows.Select(r => r.jh.Chassisno).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();

                var batteryRows = await _context.JobCardBatteryDetails
                    .Where(b => headerIds.Contains(b.JobCardHeaderId))
                    .ToListAsync();
                var batteryLookup = batteryRows
                    .GroupBy(b => b.JobCardHeaderId)
                    .ToDictionary(g => g.Key, g => g.First().ChargerNo);

                var complaintRows = await _context.JobCardComplaints
                    .Where(c => headerIds.Contains(c.JobCardHeaderId))
                    .ToListAsync();
                var complaintLookup = complaintRows
                    .GroupBy(c => c.JobCardHeaderId)
                    .ToDictionary(g => g.Key, g => g.ToList());

                var repairBillRows = await _context.RepairBillHeaders
                    .Where(r => r.JobId.HasValue && headerIds.Contains(r.JobId.Value) && r.IsDelete != true)
                    .ToListAsync();

                var repairBillLookup = repairBillRows
                    .GroupBy(r => r.JobId!.Value)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedDate).First());

                var ffirRows = await _context.Ffirheaders
                    .Where(f => chassisNos.Contains(f.FfirchassisNo))
                    .ToListAsync();
                var ffirLookup = ffirRows
                    .GroupBy(f => f.FfirchassisNo)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.CreatedDate).First());

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                var data = pagedRows.Select(r =>
                {
                    var complaints = complaintLookup.TryGetValue(r.jh.Id, out var cList) ? cList : new List<JobCardComplaint>();
                    var rb = repairBillLookup.TryGetValue(r.jh.Id, out var rbVal) ? rbVal : null;
                    var fr = r.jh.Chassisno != null && ffirLookup.TryGetValue(r.jh.Chassisno, out var frVal) ? frVal : null;

                    string jobStatus =
                        rb != null && rb.RepairbillStatus == "Billed" ? "Closed"
                        : rb != null && rb.TotalNetAmount > 0 ? "Complete"
                        : r.jh.IsMaterialTransfer == true ? "Material Transfer"
                        : fr != null && fr.Ffirstatus == "Closed" ? "FFIR Closed"
                        : fr != null ? "FFIR Created"
                        : "Open";

                    return new JobReportViewModel
                    {
                        SrNo = srNo++,
                        JobNo = r.jh.JobNo ?? 0,
                        PartyName = r.jc.CustomerName,
                        PartyMobileNo = r.jc.CustomerMobile,
                        RegNo = r.jc.RegisterNo,
                        MechanicName = r.jh.Technician,
                        JobType = r.jt.JobTypeName,
                        ServiceHead = r.sh.ServiceHeadName,
                        ServiceType = r.st.ServiceTypeName,
                        ChassisNo = r.jh.Chassisno,
                        DealerCode = r.jh.DealerCode,
                        ServiceLocation = r.jh.Serviceloc,
                        JobInDate = r.jh.JobinDate.HasValue
                            ? r.jh.JobinDate.Value.ToDateTime(TimeOnly.MinValue) : null,
                        EstimatedDeliveryDate = r.jh.EstdelDate.HasValue
                            ? r.jh.EstdelDate.Value.ToDateTime(TimeOnly.MinValue) : null,

                        DealerName = r.dm != null ? r.dm.Compname : null,
                        DealerLocation = r.loc != null ? r.loc.Locname : r.jh.Serviceloc,
                        City = r.dm != null ? r.dm.City : null,
                        State = r.dm != null ? r.dm.State : null,
                        Kms = r.jh.Vehiclekms,
                        MotorNo = r.jc.MotorNo,
                        BatteryNo = r.jc.BatteryNo,
                        ChargerNo = batteryLookup.TryGetValue(r.jh.Id, out var chargerNo) ? chargerNo : null,
                        CustomerVoice = complaints.Any()
                            ? string.Join(", ", complaints.Select(c => c.CustomerVoice).Where(v => !string.IsNullOrWhiteSpace(v)))
                            : null,
                        CustomerCode = complaints.Any()
                            ? string.Join(", ", complaints.Select(c => c.ComplaintCode).Where(v => !string.IsNullOrWhiteSpace(v)))
                            : null,
                        Observation = r.jh.Observation,
                        SupervisorComment = r.jh.SupervisorComment,
                        JobStatus = jobStatus,
                        ClosedDate = rb != null && rb.RepairbillStatus == "Billed"
                                            ? (DateTime?)(rb.UpdatedDate ?? rb.CreatedDate)
                                            : null,
                        SaleDate = r.jc.SaleDate,
                        SupervisorName = r.jh.Supervisor,
                        JobCreationSource = r.js != null ? r.js.JobSourceName : null
                    };
                }).ToList();

                return new JobReportPagedResponse<JobReportViewModel>
                {
                    Data = data,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching job report: " + ex.Message, ex);
            }
        }

        public async Task<List<DealerWiseJobReportSummary>> GetDealerWiseJobReportAsync(
            string? dealerCode,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                var allData = await BuildJobReportQueryAsync();

                IEnumerable<JobReportViewModel> query = allData;

                if (!string.IsNullOrWhiteSpace(dealerCode))
                    query = query.Where(x => DealerList(dealerCode).Contains(x.DealerCode));

                if (fromDate.HasValue)
                    query = query.Where(x => x.JobInDate >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(x => x.JobInDate <= toDate.Value.Date.AddDays(1));

                var data = query.ToList();

                return data
                    .GroupBy(x => x.DealerCode)
                    .Select(g => new DealerWiseJobReportSummary
                    {
                        DealerCode = g.Key,
                        DealerName = g.First().DealerName,
                        TotalJobs = g.Count(),
                        JobDetails = g.ToList()
                    })
                    .OrderByDescending(x => x.TotalJobs)
                    .ToList();
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching dealer wise job report: " + ex.Message, ex);
            }
        }

        // ── RESTORED — pure wrapper, unchanged from the original file ──
        public async Task<JobReportPagedResponse<JobReportViewModel>> GetJobReportByDealerAsync(
            string dealerCode,
            int pageIndex,
            int pageSize,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var filter = new JobReportFilterModel
            {
                DealerCode = dealerCode,
                PageIndex = pageIndex,
                PageSize = pageSize,
                FromDate = fromDate,
                ToDate = toDate
            };

            return await GetJobReportAsync(filter);
        }

        // ── RESTORED — pure wrapper, unchanged from the original file ──
        public async Task<JobReportPagedResponse<JobReportViewModel>> GetFilteredJobReportAsync(
            JobReportFilterModel filter)
        {
            return await GetJobReportAsync(filter);
        }

        public async Task<List<JobReportViewModel>> GetJobReportForExportAsync(
            string dealerCode,
            DateTime? fromDate,
            DateTime? toDate)
        {
            try
            {
                var allData = await BuildJobReportQueryAsync();

                IEnumerable<JobReportViewModel> query = allData;

                if (!string.IsNullOrWhiteSpace(dealerCode))
                    query = query.Where(x => DealerList(dealerCode).Contains(x.DealerCode));

                if (fromDate.HasValue)
                    query = query.Where(x => x.JobInDate >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(x => x.JobInDate <= toDate.Value.Date.AddDays(1));

                return query
                    .OrderByDescending(x => x.JobInDate)
                    .ThenByDescending(x => x.JobNo)
                    .ToList();
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting report: " + ex.Message, ex);
            }
        }

        private async Task<List<JobReportViewModel>> BuildJobReportQueryAsync()
        {
            var query =
                from jh in _context.JobCardHeaders
                join jc in _context.JobCardCustomers
                    on jh.Id equals jc.JobCardHeaderId
                join jt in _context.JobTypes
                    on jh.Jobtype equals jt.Id
                join sh in _context.ServiceHeads
                    on jh.Servicehead equals sh.Id
                join st in _context.ServiceTypes
                    on jh.Servicetype equals st.Id
                join dm in _context.DealerMasters
                    on jh.DealerCode equals dm.Dealercode into dmGroup
                from dm in dmGroup.DefaultIfEmpty()
                join loc in _context.LocationMasters
                    on jh.Serviceloc equals loc.Loccode into locGroup
                from loc in locGroup.DefaultIfEmpty()
                join js in _context.JobSources
                    on jh.JobSource equals js.Id into jsGroup
                from js in jsGroup.DefaultIfEmpty()
                select new { jh, jc, jt, sh, st, dm, loc, js };

            var rows = await query.ToListAsync();

            var headerIds = rows.Select(r => r.jh.Id).ToList();
            var chassisNos = rows.Select(r => r.jh.Chassisno).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();

            var batteryRows = await _context.JobCardBatteryDetails
                .Where(b => headerIds.Contains(b.JobCardHeaderId))
                .ToListAsync();
            var batteryLookup = batteryRows
                .GroupBy(b => b.JobCardHeaderId)
                .ToDictionary(g => g.Key, g => g.First().ChargerNo);

            var complaintRows = await _context.JobCardComplaints
                .Where(c => headerIds.Contains(c.JobCardHeaderId))
                .ToListAsync();
            var complaintLookup = complaintRows
                .GroupBy(c => c.JobCardHeaderId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var repairBillRows = await _context.RepairBillHeaders
                .Where(r => r.JobId.HasValue && headerIds.Contains(r.JobId.Value))
                .ToListAsync();
            var repairBillLookup = repairBillRows
                .GroupBy(r => r.JobId!.Value)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedDate).First());

            var ffirRows = await _context.Ffirheaders
                .Where(f => chassisNos.Contains(f.FfirchassisNo))
                .ToListAsync();
            var ffirLookup = ffirRows
                .GroupBy(f => f.FfirchassisNo)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.CreatedDate).First());

            var result = rows.Select(x =>
            {
                var complaints = complaintLookup.TryGetValue(x.jh.Id, out var cList) ? cList : new List<JobCardComplaint>();
                var rb = repairBillLookup.TryGetValue(x.jh.Id, out var rbVal) ? rbVal : null;
                var fr = x.jh.Chassisno != null && ffirLookup.TryGetValue(x.jh.Chassisno, out var frVal) ? frVal : null;

                string jobStatus =
                    rb != null && rb.RepairbillStatus == "Billed" ? "Closed"
                    : rb != null && rb.TotalNetAmount > 0 ? "Complete"
                    : x.jh.IsMaterialTransfer == true ? "Material Transfer"
                    : fr != null && fr.Ffirstatus == "Closed" ? "FFIR Closed"
                    : fr != null ? "FFIR Created"
                    : "Open";

                return new JobReportViewModel
                {
                    SrNo = x.jh.Id,
                    JobNo = x.jh.JobNo ?? 0,
                    PartyName = x.jc.CustomerName,
                    PartyMobileNo = x.jc.CustomerMobile,
                    RegNo = x.jc.RegisterNo,
                    MechanicName = x.jh.Technician,
                    JobType = x.jt.JobTypeName,
                    ServiceHead = x.sh.ServiceHeadName,
                    ServiceType = x.st.ServiceTypeName,
                    ChassisNo = x.jh.Chassisno,
                    DealerCode = x.jh.DealerCode,
                    ServiceLocation = x.jh.Serviceloc,
                    JobInDate = x.jh.JobinDate.HasValue
                        ? x.jh.JobinDate.Value.ToDateTime(TimeOnly.MinValue) : null,
                    EstimatedDeliveryDate = x.jh.EstdelDate.HasValue
                        ? x.jh.EstdelDate.Value.ToDateTime(TimeOnly.MinValue) : null,

                    DealerName = x.dm != null ? x.dm.Compname : null,
                    DealerLocation = x.loc != null ? x.loc.Locname : x.jh.Serviceloc,
                    City = x.dm != null ? x.dm.City : null,
                    State = x.dm != null ? x.dm.State : null,
                    Kms = x.jh.Vehiclekms,
                    MotorNo = x.jc.MotorNo,
                    BatteryNo = x.jc.BatteryNo,
                    ChargerNo = batteryLookup.TryGetValue(x.jh.Id, out var chargerNo) ? chargerNo : null,
                    CustomerVoice = complaints.Any()
                        ? string.Join(", ", complaints.Select(c => c.CustomerVoice).Where(v => !string.IsNullOrWhiteSpace(v)))
                        : null,
                    CustomerCode = complaints.Any()
                        ? string.Join(", ", complaints.Select(c => c.ComplaintCode).Where(v => !string.IsNullOrWhiteSpace(v)))
                        : null,
                    Observation = x.jh.Observation,
                    SupervisorComment = x.jh.SupervisorComment,
                    JobStatus = jobStatus,
                    ClosedDate = rb != null && rb.RepairbillStatus == "Billed"
                                        ? (DateTime?)(rb.UpdatedDate ?? rb.CreatedDate)
                                        : null,
                    SaleDate = x.jc.SaleDate,
                    SupervisorName = x.jh.Supervisor,
                    JobCreationSource = x.js != null ? x.js.JobSourceName : null
                };
            }).ToList();

            return result;
        }

        // ═════════════════════════════════════════════════════════════════════
        // VEHICLE SALE REPORT
        // ═════════════════════════════════════════════════════════════════════

        public async Task<List<VehicleSaleReportViewModel>> GetVehicleSaleReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            var baseQuery =
                from h in _context.VehicleSaleBillHeaders

                join d in _context.VehicleSaleBillDetails
                    on h.Id equals d.VehicleSaleBillId

                join im in _context.ItemMasters
                    on d.ItemCode equals im.Itemcode into imJoin
                from im in imJoin.DefaultIfEmpty()

                join dm in _context.DealerMasters
                    on h.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()

                join lm in _context.LedgerMasters
                    on h.LedgerId equals lm.Id into lmJoin
                from lm in lmJoin.DefaultIfEmpty()

                join city in _context.Cities
                    on lm.City equals city.CityId into cityJoin
                from city in cityJoin.DefaultIfEmpty()

                join state in _context.States
                    on lm.State equals state.StateId into stateJoin
                from state in stateJoin.DefaultIfEmpty()

                join om in _context.OccupationMasters
                    on lm.OccupationId equals om.Id into omJoin
                from om in omJoin.DefaultIfEmpty()

                where
                    (!fromDate.HasValue || h.SaleDate.Date >= fromDate.Value.Date)
                    && (!toDate.HasValue || h.SaleDate.Date <= toDate.Value.Date)
                    && (!HasDealerFilter(dealerCode) || DealerList(dealerCode).Contains(h.DealerCode))

                select new { h, d, im, dm, lm, city, state, om };

            var rawRows = await baseQuery.ToListAsync();

            var chassisNos = rawRows.Select(x => x.d.ChassisNo).ToList();
            var inwardLookup = await GetLatestVehicleInwardByChassisAsync(chassisNos);
            var locationLookup = await GetLocationLookupAsync();
            var colorLookup = await GetColorLookupAsync();
            var financierLookup = await GetFinancierNameLookupAsync();

            var rows = rawRows.Select(x =>
            {
                var vi = x.d.ChassisNo != null && inwardLookup.TryGetValue(x.d.ChassisNo, out var vinw) ? vinw : null;
                var clr = (vi?.ColrCode != null && colorLookup.TryGetValue(vi.ColrCode, out var c) ? c : null)
                        ?? (x.d.Colour != null && colorLookup.TryGetValue(x.d.Colour, out var c2) ? c2 : null);   // imported bills: colour code on the bill
                var locM = (vi?.LocCode != null && locationLookup.TryGetValue(vi.LocCode, out var l) ? l : null)
                        ?? (x.h.Location != null && locationLookup.TryGetValue(x.h.Location, out var l2) ? l2 : null);   // no inward (imported bills): bill's Loccode

                return new VehicleSaleReportViewModel
                {
                    SrNo = x.d.Id,
                    ModelCode = x.im?.Itemcode,
                    ModelDescription = x.im?.Itemname,
                    OemModelName = x.im?.Oemmodelname,
                    VehicleGroup = x.im?.Itemdesc,
                    ColorCode = clr?.Colorcode,
                    Colour = clr?.Colorname ?? x.d.Colour,
                    ChasisNo = x.d.ChassisNo,
                    RegNo = x.d.RegNo,
                    BillingName = x.h.BillingName,
                    Hsn = x.im?.Hsncode ?? SaleNarrTag(x.d.Narration, "HSN"),
                    MfgYear = x.d.MfgYear ?? vi?.MfgYear,
                    SaleType = x.h.SaleType,
                    Status = x.h.Status,
                    DealerCode = x.dm?.Dealercode,
                    DealerName = x.dm?.Compname,
                    DealerCity = x.dm?.City,
                    DealerState = x.dm?.State,
                    Location = locM != null ? locM.Locname : x.h.Location,
                    LocCode = vi?.LocCode ?? locM?.Loccode,
                    LocCity = locM != null ? locM.City : x.dm?.City,
                    Name = x.h.CustomerName,
                    Address1 = x.lm?.Address,
                    Address2 = x.lm?.Address2 ?? "",
                    CustomerState = x.state?.StateName ?? SaleNarrTag(x.d.Narration, "State"),
                    CustomerCity = x.city?.CityName ?? SaleNarrTag(x.d.Narration, "City"),
                    Pin = x.lm?.Pin,
                    Email = x.lm?.EMail,
                    MobileNo = x.lm?.MobileNumber,
                    Type = x.h.CustomerType,
                    BookingId = x.h.BookingId,
                    DispatchDate = vi != null && vi.InvoiceDate.HasValue
                        ? vi.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
                        : null,
                    SaleDate = x.h.SaleDate,
                    InvoiceNo = x.h.InvoiceNo ?? x.h.SaleBillNo,   // Cogxim imports keep the old DMS invoice no
                    SaleBillNo = x.h.SaleBillNo,
                    BillType = x.h.BillType,
                    FinancierId = x.h.Financier,
                    FinanceBy = x.h.Financier.HasValue && financierLookup.TryGetValue(x.h.Financier.Value, out var finName)
                        ? finName : SaleNarrTag(x.d.Narration, "Financier"),
                    FinancerCode = "",
                    FinancerCategory = "",
                    ExecutiveName = x.h.SalesExecutive,
                    ProspectName = x.h.RefName,
                    ProspectMobNo = "",
                    MotorNumber = vi?.MotorNo ?? SaleNarrTag(x.d.Narration, "Motor"),
                    BatteryNo = vi?.BatteryNo ?? x.d.Battery,
                    ChargerNo = vi?.ChargerNo ?? x.d.ChargerNo,
                    ControllerNo = vi?.ControllerNo ?? x.d.ControllerNo,
                    BatteryNo2 = vi?.BatteryNo2,
                    BatteryNo3 = vi?.BatteryNo3,
                    BatteryNo4 = vi?.BatteryNo4,
                    BatteryNo5 = vi?.BatteryNo5,
                    BatteryNo6 = vi?.BatteryNo6,
                    BatteryCapacity = vi?.BatteryCapacity ?? x.d.BatteryCapacity,
                    SubsidyAmount = x.im?.Fame2amount,
                    FameIIRequired = x.im?.Fame2amount > 0,
                    TotalAmount = x.h.TotalAmount,
                    BillDate = x.h.CreatedDate,
                    ItemRate = x.d.ItemRate,
                    PreGstDiscount = x.d.PreGstDiscount ?? 0,
                    TaxableAmount = x.d.ItemRate - (x.d.PreGstDiscount ?? 0),
                    SgstPer = x.d.Sgstper ?? 0,
                    SgstAmount = x.d.Sgstamnt ?? 0,
                    CgstPer = x.d.Cgstper ?? 0,
                    CgstAmount = x.d.Cgstamnt ?? 0,
                    IgstPer = x.d.Igstper ?? 0,
                    IgstAmount = x.d.Igstamnt ?? 0,
                    TotalGstAmount = (x.d.Sgstamnt ?? 0) + (x.d.Cgstamnt ?? 0) + (x.d.Igstamnt ?? 0),
                    FinalAmount = x.d.FinalAmount,
                    FameIIDiscount = x.d.FameIi ?? 0,
                    RegAmount = x.d.RegAmount ?? 0,
                    InsuranceAmount = x.d.InsuranceAmount ?? 0,
                    PostGstDiscount = x.d.PostGstDisc ?? 0,
                    Vcu = x.d.Vcu,

                    Gender = x.lm?.Gender,
                    Dob = x.lm != null && x.lm.DateOfBirth.HasValue
                        ? x.lm.DateOfBirth.Value.ToDateTime(TimeOnly.MinValue)
                        : null,
                    AccountType = x.lm?.LedgerType,
                    PartyEmail = x.lm?.EMail,
                    Occupation = x.om != null ? x.om.OccupationName : SaleNarrTag(x.d.Narration, "Occupation"),
                    ItemCode = x.d.ItemCode,
                    Battery = x.d.Battery,
                    BatteryMake = vi?.BatteryMake ?? x.d.BatteryMake,
                    BatteryType = vi?.BatteryChemistry ?? x.d.BatteryChemical
                };
            })
            .OrderByDescending(x => x.BillDate)
            .ToList();

            return rows;
        }

        // ═════════════════════════════════════════════════════════════════════
        // TOTAL SALE REPORT (DEALER-WISE MAPPING)
        // ═════════════════════════════════════════════════════════════════════
        public async Task<TotalSaleReportDealerWiseResponse> GetTotalSaleReportDealerWiseAsync(
            DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            try
            {
                var query =
                    from d in _context.VehicleSaleBillDetails

                    join h in _context.VehicleSaleBillHeaders
                        on d.VehicleSaleBillId equals h.Id

                    join dm in _context.DealerMasters
                        on h.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()

                    where
                        (!fromDate.HasValue || h.SaleDate.Date >= fromDate.Value.Date)
                        && (!toDate.HasValue || h.SaleDate.Date <= toDate.Value.Date)
                        && (string.IsNullOrEmpty(dealerCode) || DealerList(dealerCode).Contains(h.DealerCode))

                    select new
                    {
                        DealerCode = h.DealerCode ?? "Unknown",
                        DealerName = dm != null ? dm.Compname : (h.DealerCode ?? "Unknown"),
                        DealerCity = dm != null ? dm.City : null,
                        DealerState = dm != null ? dm.State : null,
                        h.SaleType,
                        d.ItemRate,
                        PreGstDiscount = d.PreGstDiscount ?? 0,
                        TaxableAmount = d.ItemRate - (d.PreGstDiscount ?? 0),
                        SgstAmount = d.Sgstamnt ?? 0,
                        CgstAmount = d.Cgstamnt ?? 0,
                        IgstAmount = d.Igstamnt ?? 0,
                        FameIIDiscount = d.FameIi ?? 0,
                        RegAmount = d.RegAmount ?? 0,
                        InsuranceAmount = d.InsuranceAmount ?? 0,
                        PostGstDiscount = d.PostGstDisc ?? 0,
                        FinalAmount = d.FinalAmount,
                        TotalAmount = h.TotalAmount ?? 0
                    };

                var rawRows = await query.ToListAsync();

                var rows = rawRows
                    .GroupBy(x => new { x.DealerCode, x.DealerName, x.DealerCity, x.DealerState })
                    .Select(g => new TotalSaleReportDealerWiseViewModel
                    {
                        DealerCode = g.Key.DealerCode,
                        DealerName = g.Key.DealerName,
                        DealerCity = g.Key.DealerCity,
                        DealerState = g.Key.DealerState,
                        TotalUnitsSold = g.Count(),
                        CashCount = g.Count(x => string.Equals(x.SaleType, "Cash", StringComparison.OrdinalIgnoreCase)),
                        CreditCount = g.Count(x => string.Equals(x.SaleType, "Credit", StringComparison.OrdinalIgnoreCase)),
                        TotalItemRate = g.Sum(x => x.ItemRate),
                        TotalPreGstDiscount = g.Sum(x => x.PreGstDiscount),
                        TotalTaxableAmount = g.Sum(x => x.TaxableAmount),
                        TotalSgstAmount = g.Sum(x => x.SgstAmount),
                        TotalCgstAmount = g.Sum(x => x.CgstAmount),
                        TotalIgstAmount = g.Sum(x => x.IgstAmount),
                        TotalFameIIDiscount = g.Sum(x => x.FameIIDiscount),
                        TotalRegAmount = g.Sum(x => x.RegAmount),
                        TotalInsuranceAmount = g.Sum(x => x.InsuranceAmount),
                        TotalPostGstDiscount = g.Sum(x => x.PostGstDiscount),
                        TotalFinalAmount = g.Sum(x => x.FinalAmount),
                        TotalAmount = g.Sum(x => x.TotalAmount)
                    })
                    .OrderByDescending(x => x.TotalFinalAmount)
                    .ToList();

                var grandTotal = new TotalSaleReportDealerWiseViewModel
                {
                    DealerCode = "",
                    DealerName = "Grand Total",
                    TotalUnitsSold = rows.Sum(x => x.TotalUnitsSold),
                    CashCount = rows.Sum(x => x.CashCount),
                    CreditCount = rows.Sum(x => x.CreditCount),
                    TotalItemRate = rows.Sum(x => x.TotalItemRate),
                    TotalPreGstDiscount = rows.Sum(x => x.TotalPreGstDiscount),
                    TotalTaxableAmount = rows.Sum(x => x.TotalTaxableAmount),
                    TotalSgstAmount = rows.Sum(x => x.TotalSgstAmount),
                    TotalCgstAmount = rows.Sum(x => x.TotalCgstAmount),
                    TotalIgstAmount = rows.Sum(x => x.TotalIgstAmount),
                    TotalFameIIDiscount = rows.Sum(x => x.TotalFameIIDiscount),
                    TotalRegAmount = rows.Sum(x => x.TotalRegAmount),
                    TotalInsuranceAmount = rows.Sum(x => x.TotalInsuranceAmount),
                    TotalPostGstDiscount = rows.Sum(x => x.TotalPostGstDiscount),
                    TotalFinalAmount = rows.Sum(x => x.TotalFinalAmount),
                    TotalAmount = rows.Sum(x => x.TotalAmount)
                };

                return new TotalSaleReportDealerWiseResponse
                {
                    Rows = rows,
                    GrandTotal = grandTotal
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching total sale report (dealer wise): " + ex.Message, ex);
            }
        }

        // ═════════════════════════════════════════════════════════════════════
        // MODEL WISE SALE REPORT (COUNT-WISE) 
        // ═════════════════════════════════════════════════════════════════════
        public async Task<ModelWiseSalePivotResponse> GetModelWiseSaleCountReportAsync(
     DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            try
            {
                var canonicalModels = await _context.OemmodelMasters
                    .Where(x => x.IsActive)
                    .Select(x => x.ModelName)
                    .OrderBy(m => m)
                    .ToListAsync();

                var canonicalLookup = BuildNormalizedLookup(canonicalModels);

                var query =
                    from d in _context.VehicleSaleBillDetails

                    join h in _context.VehicleSaleBillHeaders
                        on d.VehicleSaleBillId equals h.Id

                    join im in _context.ItemMasters
                        on d.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()

                    join dm in _context.DealerMasters
                        on h.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()

                    where
                        (!fromDate.HasValue || h.SaleDate.Date >= fromDate.Value.Date)
                        && (!toDate.HasValue || h.SaleDate.Date <= toDate.Value.Date)
                        && (!HasDealerFilter(dealerCode) || DealerList(dealerCode).Contains(h.DealerCode))
                        && h.Status != null && h.Status.Trim().ToLower() == "invoiced"

                    select new
                    {
                        DealerCode = h.DealerCode ?? "Unknown",
                        DealerName = dm != null ? dm.Compname : (h.DealerCode ?? "Unknown"),
                        OemModelName = im != null ? im.Oemmodelname : null
                    };

                var rawRows = await query.ToListAsync();

                const string UnmappedModel = "Unmapped";

                var mapped = rawRows
                    .Select(x => new
                    {
                        x.DealerCode,
                        x.DealerName,
                        ModelName = ResolveCanonicalName(x.OemModelName, canonicalLookup) ?? UnmappedModel
                    })
                    .ToList();

                var actualModels = mapped.Select(x => x.ModelName).Distinct().ToList();
                bool hasUnmapped = actualModels.Contains(UnmappedModel);

                var modelNames = HasDealerFilter(dealerCode)
                    ? actualModels
                        .Where(m => m != UnmappedModel)
                        .OrderBy(m => m)
                        .Concat(hasUnmapped ? new[] { UnmappedModel } : Array.Empty<string>())
                        .ToList()
                    : canonicalModels
                        .Concat(hasUnmapped ? new[] { UnmappedModel } : Array.Empty<string>())
                        .ToList();

                var rows = mapped
                    .GroupBy(x => new { x.DealerCode, x.DealerName })
                    .Select(g => new ModelWiseSalePivotRow
                    {
                        DealerCode = g.Key.DealerCode,
                        DealerName = g.Key.DealerName,
                        ModelCounts = modelNames.ToDictionary(
                            m => m,
                            m => g.Count(x => x.ModelName == m)),
                        Total = g.Count()
                    })
                    .OrderByDescending(x => x.Total)
                    .ToList();

                var columnTotals = modelNames.ToDictionary(
                    m => m,
                    m => rows.Sum(r => r.ModelCounts.TryGetValue(m, out var c) ? c : 0));

                return new ModelWiseSalePivotResponse
                {
                    ModelNames = modelNames,
                    Rows = rows,
                    ColumnTotals = columnTotals,
                    GrandTotal = rows.Sum(r => r.Total)
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching model wise sale count report: " + ex.Message, ex);
            }
        }

        private class LiveSaleMatch
        {
            public VehicleSaleBillHeader Header { get; set; } = null!;
            public VehicleSaleBillDetail Detail { get; set; } = null!;
        }

        private async Task<Dictionary<string, LiveSaleMatch>> GetLatestLiveSaleByChassisAsync(IEnumerable<string?> chassisNos)
        {
            var codes = chassisNos
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c!.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            if (codes.Count == 0) return new Dictionary<string, LiveSaleMatch>();

            var saleRows = await (
              from vsd in _context.VehicleSaleBillDetails.AsNoTracking()
              where vsd.ChassisNo != null && codes.Contains(vsd.ChassisNo.Trim().ToUpper())
              join vsh in _context.VehicleSaleBillHeaders.AsNoTracking().Where(h => !h.IsDeleted)
                  on vsd.VehicleSaleBillId equals vsh.Id
              select new { vsd, vsh }
             ).ToListAsync();

            return saleRows
                .GroupBy(x => x.vsd.ChassisNo!.Trim().ToUpperInvariant())
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var latest = g.OrderByDescending(x => x.vsh.CreatedDate).First();
                        return new LiveSaleMatch { Header = latest.vsh, Detail = latest.vsd };
                    });
        }
        //public async Task<PagedResponse<CurrentStockReportViewModel>> GetCurrentStockReportAsync(CurrentStockFilterModel filter)
        //{
        //    try
        //    {
        //        var query =
        //            from vi in _context.VehicleInwards.AsNoTracking()
        //            join dm in _context.DealerMasters.AsNoTracking()
        //                on vi.DealerCode equals dm.Dealercode into dmJoin
        //            from dm in dmJoin.DefaultIfEmpty()
        //            join im in _context.ItemMasters.AsNoTracking()
        //                on vi.ItemCode equals im.Itemcode into imJoin
        //            from im in imJoin.DefaultIfEmpty()
        //            join cm in _context.ColorMasters.AsNoTracking()
        //                on vi.ColrCode equals cm.Colorcode into cmJoin
        //            from cm in cmJoin.DefaultIfEmpty()
        //            join lm in _context.LocationMasters.AsNoTracking()
        //                on vi.LocCode equals lm.Loccode into lmJoin
        //            from lm in lmJoin.DefaultIfEmpty()
        //            select new { Vehicle = vi, Dealer = dm, Item = im, Color = cm, LocationMaster = lm };

        //        if (!string.IsNullOrWhiteSpace(filter.DealerCode))
        //            query = query.Where(x => x.Vehicle.DealerCode == filter.DealerCode);
        //        if (!string.IsNullOrWhiteSpace(filter.ModelCode))
        //            query = query.Where(x => x.Vehicle.ItemCode == filter.ModelCode);
        //        if (!string.IsNullOrWhiteSpace(filter.ColorCode))
        //            query = query.Where(x => x.Vehicle.ColrCode == filter.ColorCode);
        //        if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
        //            query = query.Where(x =>
        //                x.Vehicle.ChasisNo != null &&
        //                x.Vehicle.ChasisNo.Contains(filter.ChassisNo));

        //        var rawData = await query.ToListAsync();


        //        rawData = rawData
        //               .GroupBy(x => string.IsNullOrWhiteSpace(x.Vehicle.ChasisNo)
        //                   ? null
        //                   : x.Vehicle.ChasisNo.Trim().ToUpperInvariant())
        //               .SelectMany(g =>
        //                   g.Key == null
        //                       ? g
        //                       : g.OrderByDescending(x => x.Vehicle.InvoiceDate)
        //                          .ThenByDescending(x => x.Vehicle.Id)
        //                          .Take(1))
        //               .ToList();

        //        var saleLookup = await GetLatestLiveSaleByChassisAsync(rawData.Select(x => x.Vehicle.ChasisNo));

        //        var mappedRows = rawData.Select((x, index) =>
        //        {
        //            DateTime? invoiceDate = x.Vehicle.InvoiceDate.HasValue
        //                ? x.Vehicle.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
        //                : null;

        //            LiveSaleMatch? match = !string.IsNullOrWhiteSpace(x.Vehicle.ChasisNo)
        //                && saleLookup.TryGetValue(x.Vehicle.ChasisNo.Trim().ToUpperInvariant(), out var m)
        //                ? m
        //                : null;

        //            // Invoiced (sold) -> Allocated; anything else -> Available. Allocated
        //            // vehicles always show in this report — sale status never removes a
        //            // row; only the dedupe step above (i.e. D2D) does.
        //            bool isInvoiced = match?.Header.Status == "Invoiced";
        //            string vehicleStatus = isInvoiced ? "Allocated" : "Available";

        //            return new CurrentStockReportViewModel
        //            {
        //                SrNo = index + 1,
        //                DealerCode = x.Vehicle.DealerCode,
        //                DealerName = x.Dealer != null ? x.Dealer.Compname : "",
        //                ModelCode = x.Vehicle.ItemCode,
        //                ModelName = x.Item != null ? x.Item.Itemname : "",
        //                OEMModelName = x.Item != null ? x.Item.Oemmodelname : "",
        //                ColorCode = x.Vehicle.ColrCode,
        //                ColorName = x.Color != null ? x.Color.Colorname : "",
        //                ChassisNo = x.Vehicle.ChasisNo,
        //                MotorNo = x.Vehicle.MotorNo,
        //                BatteryNo = x.Vehicle.BatteryNo,
        //                BatteryNo2 = x.Vehicle.BatteryNo2,
        //                BatteryNo3 = x.Vehicle.BatteryNo3,
        //                BatteryNo4 = x.Vehicle.BatteryNo4,
        //                BatteryNo5 = x.Vehicle.BatteryNo5,
        //                BatteryNo6 = x.Vehicle.BatteryNo6,
        //                ChargerNo = x.Vehicle.ChargerNo,
        //                ControllerNo = x.Vehicle.ControllerNo,
        //                RegisterNo = match?.Detail.RegNo ?? "",
        //                InvoiceNo = x.Vehicle.InvoiceNo,
        //                DispatchDate = invoiceDate,
        //                ReceiveDate = invoiceDate,
        //                VehicleStatus = vehicleStatus,
        //                StockStatus = vehicleStatus,
        //                LocationCode = x.Vehicle.LocCode,
        //                LocationName = x.LocationMaster != null ? x.LocationMaster.Locname : "",
        //                CurrentLocation = x.LocationMaster != null ? x.LocationMaster.Locname : x.Vehicle.LocCode,
        //                PurchaseRate = 0,
        //                EstimatedSaleRate = 0,
        //                IsBilled = isInvoiced,
        //                DaysInStock = invoiceDate.HasValue ? (DateTime.Now - invoiceDate.Value).Days : 0
        //            };
        //        }).ToList();

        //        IEnumerable<CurrentStockReportViewModel> result = mappedRows;

        //        if (!string.IsNullOrWhiteSpace(filter.StockStatus))
        //            result = result.Where(x => x.VehicleStatus == filter.StockStatus);
        //        if (filter.FromDate.HasValue)
        //            result = result.Where(x =>
        //                x.ReceiveDate.HasValue &&
        //                x.ReceiveDate.Value.Date >= filter.FromDate.Value.Date);
        //        if (filter.ToDate.HasValue)
        //            result = result.Where(x =>
        //                x.ReceiveDate.HasValue &&
        //                x.ReceiveDate.Value.Date <= filter.ToDate.Value.Date);

        //        var resultList = result.ToList();
        //        var totalRecords = resultList.Count;

        //        var data = resultList
        //            .OrderByDescending(x => x.ReceiveDate)
        //            .ThenBy(x => x.DealerName)
        //            .Skip((filter.PageIndex - 1) * filter.PageSize)
        //            .Take(filter.PageSize)
        //            .ToList();

        //        return new PagedResponse<CurrentStockReportViewModel>
        //        {
        //            Data = data,
        //            TotalRecords = totalRecords
        //        };
        //    }
        //    catch (Exception ex)
        //    {
        //        throw new Exception("Error fetching current stock report: " + ex.Message, ex);
        //    }
        //}
        private async Task<HashSet<string>> GetInspectedChassisSetAsync()
        {
            var inspectedChassisNos = await (
                from d in _context.LotinspectionDetails.AsNoTracking()
                join h in _context.LotinspectionHeaders.AsNoTracking()
                    on d.LotHeaderId equals h.Id
                where h.IsLotInspected == true
                select d.ChassisNo
            ).ToListAsync();

            return inspectedChassisNos
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c!.Trim().ToUpperInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<PagedResponse<CurrentStockReportViewModel>> GetCurrentStockReportAsync(CurrentStockFilterModel filter)
        {
            try
            {
                var query =
                    from vi in _context.VehicleInwards.AsNoTracking()
                    join dm in _context.DealerMasters.AsNoTracking()
                        on vi.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()
                    join im in _context.ItemMasters.AsNoTracking()
                        on vi.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()
                    join cm in _context.ColorMasters.AsNoTracking()
                        on vi.ColrCode equals cm.Colorcode into cmJoin
                    from cm in cmJoin.DefaultIfEmpty()
                    join lm in _context.LocationMasters.AsNoTracking()
                        on vi.LocCode equals lm.Loccode into lmJoin
                    from lm in lmJoin.DefaultIfEmpty()
                    select new { Vehicle = vi, Dealer = dm, Item = im, Color = cm, LocationMaster = lm };

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                    query = query.Where(x => DealerList(filter.DealerCode).Contains(x.Vehicle.DealerCode));
                if (!string.IsNullOrWhiteSpace(filter.ModelCode))
                    query = query.Where(x => x.Vehicle.ItemCode == filter.ModelCode);
                if (!string.IsNullOrWhiteSpace(filter.ColorCode))
                    query = query.Where(x => x.Vehicle.ColrCode == filter.ColorCode);
                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    query = query.Where(x =>
                        x.Vehicle.ChasisNo != null &&
                        x.Vehicle.ChasisNo.Contains(filter.ChassisNo));

                var rawData = await query.ToListAsync();

                // FIXED: exclude vehicles whose lot inspection isn't completed
                // yet, before the chassis-dedup step below (no point grouping
                // rows we're about to discard anyway).
                var inspectedChassisSet = await GetInspectedChassisSetAsync();

                rawData = rawData
                    .Where(x => !string.IsNullOrWhiteSpace(x.Vehicle.ChasisNo)
                             && inspectedChassisSet.Contains(x.Vehicle.ChasisNo!.Trim().ToUpperInvariant()))
                    .ToList();

                rawData = rawData
                       .GroupBy(x => string.IsNullOrWhiteSpace(x.Vehicle.ChasisNo)
                           ? null
                           : x.Vehicle.ChasisNo.Trim().ToUpperInvariant())
                       .SelectMany(g =>
                           g.Key == null
                               ? g
                               : g.OrderByDescending(x => x.Vehicle.InvoiceDate)
                                  .ThenByDescending(x => x.Vehicle.Id)
                                  .Take(1))
                       .ToList();

                var saleLookup = await GetLatestLiveSaleByChassisAsync(rawData.Select(x => x.Vehicle.ChasisNo));

                var mappedRows = rawData.Select((x, index) =>
                {
                    DateTime? invoiceDate = x.Vehicle.InvoiceDate.HasValue
                        ? x.Vehicle.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
                        : null;

                    LiveSaleMatch? match = !string.IsNullOrWhiteSpace(x.Vehicle.ChasisNo)
                        && saleLookup.TryGetValue(x.Vehicle.ChasisNo.Trim().ToUpperInvariant(), out var m)
                        ? m
                        : null;

                    bool isInvoiced = match?.Header.Status == "Invoiced";

                    // FIXED: Allocated used to require the sale to be fully
                    // Invoiced. But GetLatestLiveSaleByChassisAsync already
                    // matches ANY live (non-deleted) VehicleSaleBillHeader for
                    // the chassis, regardless of BillType — including a
                    // Performa (BillType == 1) created before the final Sale
                    // Bill exists. A chassis with only a Performa is already
                    // earmarked for a customer and shouldn't still read
                    // "Available" just because it hasn't been invoiced yet.
                    //
                    // IsBilled below is intentionally left tied to isInvoiced
                    // specifically — "actually invoiced" is a narrower, still
                    // useful, separate concept from "Allocated".
                    bool isAllocated = match != null;
                    string vehicleStatus = isAllocated ? "Allocated" : "Available";

                    return new CurrentStockReportViewModel
                    {
                        SrNo = index + 1,
                        DealerCode = x.Vehicle.DealerCode,
                        DealerName = x.Dealer != null ? x.Dealer.Compname : "",
                        ModelCode = x.Vehicle.ItemCode,
                        ModelName = x.Item != null ? x.Item.Itemname : "",
                        OEMModelName = x.Item != null ? x.Item.Oemmodelname : "",
                        ColorCode = x.Vehicle.ColrCode,
                        ColorName = x.Color != null ? x.Color.Colorname : "",
                        ChassisNo = x.Vehicle.ChasisNo,
                        MotorNo = x.Vehicle.MotorNo,
                        BatteryNo = x.Vehicle.BatteryNo,
                        BatteryNo2 = x.Vehicle.BatteryNo2,
                        BatteryNo3 = x.Vehicle.BatteryNo3,
                        BatteryNo4 = x.Vehicle.BatteryNo4,
                        BatteryNo5 = x.Vehicle.BatteryNo5,
                        BatteryNo6 = x.Vehicle.BatteryNo6,
                        ChargerNo = x.Vehicle.ChargerNo,
                        ControllerNo = x.Vehicle.ControllerNo,
                        RegisterNo = match?.Detail.RegNo ?? "",
                        InvoiceNo = x.Vehicle.InvoiceNo,
                        DispatchDate = invoiceDate,
                        ReceiveDate = invoiceDate,
                        VehicleStatus = vehicleStatus,
                        StockStatus = vehicleStatus,
                        LocationCode = x.Vehicle.LocCode,
                        LocationName = x.LocationMaster != null ? x.LocationMaster.Locname : "",
                        CurrentLocation = x.LocationMaster != null ? x.LocationMaster.Locname : x.Vehicle.LocCode,
                        PurchaseRate = 0,
                        EstimatedSaleRate = 0,
                        IsBilled = isInvoiced,
                        DaysInStock = invoiceDate.HasValue ? (DateTime.Now - invoiceDate.Value).Days : 0
                    };
                }).ToList();

                IEnumerable<CurrentStockReportViewModel> result = mappedRows;

                if (!string.IsNullOrWhiteSpace(filter.StockStatus))
                    result = result.Where(x => x.VehicleStatus == filter.StockStatus);
                if (filter.FromDate.HasValue)
                    result = result.Where(x =>
                        x.ReceiveDate.HasValue &&
                        x.ReceiveDate.Value.Date >= filter.FromDate.Value.Date);
                if (filter.ToDate.HasValue)
                    result = result.Where(x =>
                        x.ReceiveDate.HasValue &&
                        x.ReceiveDate.Value.Date <= filter.ToDate.Value.Date);

                var resultList = result.ToList();
                var totalRecords = resultList.Count;

                var data = resultList
                    .OrderByDescending(x => x.ReceiveDate)
                    .ThenBy(x => x.DealerName)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

                return new PagedResponse<CurrentStockReportViewModel>
                {
                    Data = data,
                    TotalRecords = totalRecords
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching current stock report: " + ex.Message, ex);
            }
        }


        // ═════════════════════════════════════════════════════════════════════
        // MODEL-WISE CURRENT STOCK (COUNT-WISE)
        // ═════════════════════════════════════════════════════════════════════
        public async Task<ModelWiseStockPivotResponse> GetModelWiseStockCountReportAsync(
                 string? dealerCode, DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                static bool IsInvoiced(VehicleSaleBillHeader hdr) =>
                    hdr != null && hdr.Status == "Invoiced";

                var canonicalModels = await _context.OemmodelMasters
                    .Where(x => x.IsActive)
                    .Select(x => x.ModelName)
                    .OrderBy(m => m)
                    .ToListAsync();

                var canonicalLookup = BuildNormalizedLookup(canonicalModels);

                var query =
                    from vi in _context.VehicleInwards.AsNoTracking()

                    join dm in _context.DealerMasters.AsNoTracking()
                        on vi.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()

                    join im in _context.ItemMasters.AsNoTracking()
                        on vi.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()

                    join vsd in _context.VehicleSaleBillDetails.AsNoTracking()
                        on vi.ChasisNo equals vsd.ChassisNo into saleDetailJoin
                    from vsd in saleDetailJoin.DefaultIfEmpty()

                    join vsh in _context.VehicleSaleBillHeaders.AsNoTracking()
                        on vsd.VehicleSaleBillId equals vsh.Id into saleHeaderJoin
                    from vsh in saleHeaderJoin.DefaultIfEmpty()

                    select new { Vehicle = vi, Dealer = dm, Item = im, SaleHdr = vsh };

                if (HasDealerFilter(dealerCode))
                    query = query.Where(x => DealerList(dealerCode).Contains(x.Vehicle.DealerCode));

                if (fromDate.HasValue)
                {
                    var fromDateOnly = DateOnly.FromDateTime(fromDate.Value.Date);
                    query = query.Where(x =>
                        x.Vehicle.InvoiceDate.HasValue &&
                        x.Vehicle.InvoiceDate.Value >= fromDateOnly);
                }

                if (toDate.HasValue)
                {
                    var toDateOnly = DateOnly.FromDateTime(toDate.Value.Date);
                    query = query.Where(x =>
                        x.Vehicle.InvoiceDate.HasValue &&
                        x.Vehicle.InvoiceDate.Value <= toDateOnly);
                }

                var rawRows = await query.ToListAsync();

                rawRows = rawRows.Where(x => !IsInvoiced(x.SaleHdr)).ToList();

                var mapped = rawRows
                    .Where(x => x.Item != null && !string.IsNullOrWhiteSpace(x.Item.Oemmodelname))
                    .Select(x => new
                    {
                        DealerCode = x.Vehicle.DealerCode ?? "Unknown",
                        DealerName = x.Dealer != null ? x.Dealer.Compname : (x.Vehicle.DealerCode ?? "Unknown"),
                        ModelName = ResolveCanonicalName(x.Item!.Oemmodelname, canonicalLookup)
                    })
                    .Where(x => x.ModelName != null)
                    .Select(x => new { x.DealerCode, x.DealerName, ModelName = x.ModelName! })
                    .ToList();

                var modelNames = HasDealerFilter(dealerCode)
                               ? mapped.Select(x => x.ModelName).Distinct().OrderBy(m => m).ToList()
                               : canonicalModels;

                var rows = mapped
                    .GroupBy(x => new { x.DealerCode, x.DealerName })
                    .Select(g => new ModelWiseStockPivotRow
                    {
                        DealerCode = g.Key.DealerCode,
                        DealerName = g.Key.DealerName,
                        ModelCounts = modelNames.ToDictionary(
                            m => m,
                            m => g.Count(x => x.ModelName == m)),
                        Total = g.Count()
                    })
                    .OrderByDescending(x => x.Total)
                    .ToList();

                var columnTotals = modelNames.ToDictionary(
                    m => m,
                    m => rows.Sum(r => r.ModelCounts.TryGetValue(m, out var c) ? c : 0));

                return new ModelWiseStockPivotResponse
                {
                    ModelNames = modelNames,
                    Rows = rows,
                    ColumnTotals = columnTotals,
                    GrandTotal = rows.Sum(r => r.Total)
                };
            }
            catch (Exception ex)
            {
                throw new Exception(
                    "Error fetching model-wise current stock count report: "
                    + ex.Message,
                    ex);
            }
        }


        public async Task<PagedResponse<POTrackingReportViewModel>> GetPOTrackingReportAsync(POTrackingFilterModel filter)
        {
            try
            {
                var query =
                    from po in _context.PurchaseOrders

                    join dealer in _context.DealerMasters
                        on po.CustomerCode equals dealer.Dealercode
                        into dealerGroup

                    from dealer in dealerGroup.DefaultIfEmpty()

                    join loc in _context.LocationMasters
                        on po.LocCode equals loc.Loccode
                        into locationGroup

                    from loc in locationGroup.DefaultIfEmpty()

                    select new
                    {
                        po,
                        dealer,
                        loc
                    };

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                {
                    query = query.Where(x => DealerList(filter.DealerCode).Contains(x.po.CustomerCode));
                }

                if (filter.FromDate.HasValue)
                {
                    query = query.Where(x => x.po.PurchaseDate >= filter.FromDate.Value);
                }

                if (filter.ToDate.HasValue)
                {
                    query = query.Where(x => x.po.PurchaseDate <= filter.ToDate.Value);
                }

                if (!string.IsNullOrWhiteSpace(filter.POType))
                {
                    query = query.Where(x => x.po.OrderType == filter.POType);
                }

                if (!string.IsNullOrWhiteSpace(filter.POStatus))
                {
                    bool isActive = filter.POStatus == "Active";
                    query = query.Where(x => x.po.Status == isActive);
                }

                var totalRecords = await query.CountAsync();

                var rawData = await query
                    .OrderByDescending(x => x.po.PurchaseDate)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync();

                int srNo = ((filter.PageIndex - 1) * filter.PageSize) + 1;

                var result = rawData.Select(x =>
                {
                    var poDetails = _context.PurchaseOrderDetails
                        .Where(d => d.Ponumber == x.po.Ponumber)
                        .ToList();

                    decimal poQty = poDetails.Sum(d => d.Qty ?? 0);
                    decimal poPrice = poDetails.Sum(d => d.LineAmount ?? 0);
                    decimal billedQty = 0;
                    decimal billedPrice = 0;
                    decimal pendingQty = poQty - billedQty;
                    decimal pendingPrice = poPrice - billedPrice;

                    return new POTrackingReportViewModel
                    {
                        SrNo = srNo++,
                        DealerName = x.dealer != null ? x.dealer.Compname : "",
                        DealerCode = x.po.CustomerCode,
                        LocationName = x.loc != null ? x.loc.Locname : "",
                        OrderNumber = x.po.Ponumber,
                        OrderDate = x.po.PurchaseDate,
                        SubmitToERPDate = x.po.UpdatedDate,
                        POType = x.po.OrderType,
                        POQty = poQty,
                        BilledQty = billedQty,
                        PendingQty = pendingQty,
                        Archived = 0,
                        POPrice = poPrice,
                        BilledPrice = billedPrice,
                        PendingPOPrice = pendingPrice,
                        ArchivedPriceExclGST = 0,
                        POStatus = x.po.Status ? "Active" : "Inactive",
                        UniqueId = x.po.Id.ToString(),
                        DealerPONo = x.po.Ponumber,
                        WalletDebit = 0,
                        PGDebit = 0,
                        PGStatus = "",
                        PaymentLink = "",
                        PaymentType = "",
                        TempPONo = x.po.Ponumber,
                        MerchantOrderNo = "",
                        MerchantOrderStatus = ""
                    };
                })
                .ToList();

                return new PagedResponse<POTrackingReportViewModel>
                {
                    Data = result,
                    TotalRecords = totalRecords
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching PO Tracking Report", ex);
            }
        }

        public async Task<List<string>> GetPOTypeDropdownAsync()
        {
            return await _context.PurchaseOrders
                .Where(x => x.OrderType != null && x.OrderType != "")
                .Select(x => x.OrderType!)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();
        }

        public async Task<List<string>> GetPOStatusDropdownAsync()
        {
            return await Task.FromResult(new List<string>
                {
                    "Active",
                    "Inactive"
                });
        }


        // ═════════════════════════════════════════════════════════════════════
        // PRIVATE HELPERS
        // ═════════════════════════════════════════════════════════════════════
        public async Task<List<PartsDispatchReportViewModel>> GetPartsDispatchReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            try
            {
                var query = await (
                    from vd in _context.VehicleInwards.AsNoTracking()

                    join dm in _context.DealerMasters.AsNoTracking()
                        on vd.DealerCode equals dm.Dealercode into dealerGroup
                    from dm in dealerGroup.DefaultIfEmpty()

                    join im in _context.ItemMasters.AsNoTracking()
                        on vd.ItemCode equals im.Itemcode into itemGroup
                    from im in itemGroup.DefaultIfEmpty()

                    join jc in _context.JobCardCustomers.AsNoTracking()
                        on vd.ChasisNo equals jc.ChassisNo into customerGroup
                    from jc in customerGroup.DefaultIfEmpty()

                    join jh in _context.JobCardHeaders.AsNoTracking()
                        on jc.JobCardHeaderId equals jh.Id into jobGroup
                    from jh in jobGroup.DefaultIfEmpty()

                    select new PartsDispatchReportViewModel
                    {
                        DealerName = dm != null ? dm.Compname : null,
                        DealerCode = dm != null ? dm.Dealercode : null,
                        CustomerName = jc != null ? jc.CustomerName : null,
                        MobileNo = jc != null ? jc.CustomerMobile : null,
                        City = dm != null ? dm.City : null,
                        State = dm != null ? dm.State : null,
                        VehicleModel = im != null ? im.Itemname : null,
                        VehicleVIN = vd.ChasisNo,
                        BatteryMasterName = vd.BatteryMake,
                        DateOfSale = jc != null ? jc.SaleDate : null,
                        PartName = im != null ? im.Itemname : null,
                        DeviceGroup = im != null ? im.Itemtype.ToString() : null,
                        DeviceType = im != null ? im.Vehtype.ToString() : null,
                        ItemDescription = im != null ? im.Itemdesc : null,
                        VehicleStandardWarrantyMonths = 36,
                        VehicleStandardWarrantyODOReading = 30000,
                        VehicleExtendedWarrantyMonths = 12,
                        VehicleExtendedWarrantyODOReading = 10000,
                        StandardWarrantyExpiryDate =
                            jc != null && jc.SaleDate.HasValue ? jc.SaleDate.Value.AddMonths(36) : null,
                        ExtendedWarrantyExpiryDate =
                            jc != null && jc.SaleDate.HasValue ? jc.SaleDate.Value.AddMonths(48) : null,
                        LastODOReadingDate = jh != null ? jh.CreatedDate : null,
                        ODOReadingLastDate = jh != null ? (jh.Vehiclekms ?? 0) : 0,
                        CurrentWarrantyStatusDate =
                            jc != null && jc.SaleDate.HasValue && jc.SaleDate.Value.AddMonths(36) >= DateTime.Now
                                ? "In Warranty" : "Expired",
                        CurrentWarrantyStatusODO =
                            jh != null && (jh.Vehiclekms ?? 0) <= 30000 ? "In Warranty" : "Expired",
                        FinalWarrantyStatus =
                            jc != null && jc.SaleDate.HasValue && jc.SaleDate.Value.AddMonths(36) >= DateTime.Now
                            && jh != null && (jh.Vehiclekms ?? 0) <= 30000 ? "Active" : "Expired"
                    }).ToListAsync();

                if (!string.IsNullOrWhiteSpace(dealerCode))
                {
                    query = query.Where(x => DealerList(dealerCode).Contains(x.DealerCode)).ToList();
                }

                if (fromDate.HasValue)
                {
                    query = query.Where(x => x.DateOfSale.HasValue && x.DateOfSale.Value.Date >= fromDate.Value.Date).ToList();
                }

                if (toDate.HasValue)
                {
                    query = query.Where(x => x.DateOfSale.HasValue && x.DateOfSale.Value.Date <= toDate.Value.Date).ToList();
                }

                int srNo = 1;

                query = query.OrderByDescending(x => x.DateOfSale).ToList();

                query.ForEach(x => { x.SrNo = srNo++; });

                return query;
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching Parts Dispatch Report", ex);
            }
        }

        public async Task<List<object>> GetDealerListAsync()
        {
            try
            {
                return await _context.DealerMasters
                    .AsNoTracking()
                    .Select(x => new
                    {
                        dealerCode = x.Dealercode,
                        dealerName = x.Compname
                    })
                    .OrderBy(x => x.dealerName)
                    .ToListAsync<object>();
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching dealer list", ex);
            }
        }

        public async Task<List<object>> GetModelListAsync()
        {
            try
            {
                var data = await (
                    from vi in _context.VehicleInwards
                    join im in _context.ItemMasters
                        on vi.ItemCode equals im.Itemcode
                    where
                        !string.IsNullOrEmpty(im.Itemname)
                        && !im.Itemname.Contains("BRAKE")
                        && !im.Itemname.Contains("LEVER")
                        && !im.Itemname.Contains("BUZZER")
                        && !im.Itemname.Contains("CONTROLLER")
                        && !im.Itemname.Contains("HARNESS")
                        && !im.Itemname.Contains("CABLE")
                        && !im.Itemname.Contains("SWITCH")
                        && !im.Itemname.Contains("FOOTREST")
                        && !im.Itemname.Contains("DRUM")
                        && !im.Itemname.Contains("TOOL")
                        && !im.Itemname.Contains("PART")
                        && !im.Itemname.Contains("KIT")
                    select new
                    {
                        modelCode = im.Itemcode,
                        modelName = im.Itemname
                    }
                )
                .Distinct()
                .OrderBy(x => x.modelName)
                .ToListAsync();

                return data.Cast<object>().ToList();
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching model list", ex);
            }
        }

        public async Task<List<object>> GetModelListByDealerAsync(string dealerCode)
        {
            try
            {
                var data = await (
                    from vi in _context.VehicleInwards
                    join im in _context.ItemMasters
                        on vi.ItemCode equals im.Itemcode
                    where vi.DealerCode == dealerCode
                    select new
                    {
                        modelCode = im.Itemcode,
                        modelName = im.Itemname
                    }
                )
                .Distinct()
                .OrderBy(x => x.modelName)
                .ToListAsync();

                return data.Cast<object>().ToList();
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching model list", ex);
            }
        }

        public async Task<List<string>> GetChassisListAsync()
        {
            try
            {
                return await _context.VehicleInwards
                    .AsNoTracking()
                    .Where(x => x.ChasisNo != null)
                    .Select(x => x.ChasisNo!)
                    .Distinct()
                    .OrderBy(x => x)
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching chassis list", ex);
            }
        }

        public async Task<List<PartDispatchKitReportViewModel>> GetPartDispatchKitReportAsync(DateTime? fromDate, DateTime? toDate, string? dealerCode)
        {
            try
            {
                var query =
                    from po in _context.PurchaseOrders
                    join dealer in _context.DealerMasters
                        on po.CustomerCode equals dealer.Dealercode
                        into dealerGroup
                    from dealer in dealerGroup.DefaultIfEmpty()
                    where po.Id > 0
                       && po.IsAgainstKit == true   // ← NEW: only kit-linked POs
                    select new PartDispatchKitReportViewModel
                    {
                        PONumber = po.Ponumber,
                        PODate = po.PurchaseDate,
                        SubmitToERPDate = po.UpdatedDate,
                        POType = (po.TransactionType ?? "") + "-" + (po.OrderType ?? ""),
                        CompanyName = dealer != null ? dealer.Compname : "",
                        MobileNo = dealer != null ? dealer.Mobile : "",
                        DealerCode = dealer != null ? dealer.Dealercode : "",
                        DealerCity = dealer != null ? dealer.City : "",
                        DealerState = dealer != null ? dealer.State : "",
                        LocationCode = po.LocCode,
                        LocationName = dealer != null ? dealer.Compname : "",
                        LocationCity = dealer != null ? dealer.City : ""
                    };

                if (!string.IsNullOrWhiteSpace(dealerCode))
                {
                    query = query.Where(x => DealerList(dealerCode).Contains(x.DealerCode));
                }

                if (fromDate.HasValue)
                {
                    query = query.Where(x => x.PODate.HasValue && x.PODate.Value.Date >= fromDate.Value.Date);
                }

                if (toDate.HasValue)
                {
                    query = query.Where(x => x.PODate.HasValue && x.PODate.Value.Date <= toDate.Value.Date);
                }

                var result = await query.OrderByDescending(x => x.PODate).ToListAsync();

                for (int i = 0; i < result.Count; i++)
                {
                    result[i].SrNo = i + 1;
                }

                return result;
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching Part Dispatch Kit Report", ex);
            }
        }

        public async Task<List<string>> GetPartDispatchKitPOTypeDropdownAsync()
        {
            try
            {
                return await _context.PurchaseOrders
                    .Where(x => x.TransactionType != null && x.OrderType != null)
                    .Select(x => x.TransactionType + "-" + x.OrderType)
                    .Distinct()
                    .OrderBy(x => x)
                    .ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<Form22SlipViewModel> GenerateForm22Report(string chassisNo)
        {
            try
            {
                var data = await (
                    from vi in _context.VehicleInwards
                    join im in _context.ItemMasters
                        on vi.ItemCode equals im.Itemcode
                    join f2 in _context.Form22Masters
                        on (im.Oemmodelname ?? "").Trim().ToLower()
                        equals (f2.OemModelName ?? "").Trim().ToLower()
                        into formGroup
                    from f2 in formGroup.DefaultIfEmpty()
                    where vi.ChasisNo == chassisNo
                    select new Form22SlipViewModel
                    {
                        ChassisNo = chassisNo,
                        TypeApprovalCertNo = f2.ApprovalCertificateNo,
                        BrandName = im.Itemname,
                        MotorNo = _context.ChassisBatteryDetails
                            .Where(x => x.ChassisNo == vi.ChasisNo && x.MotorOrderNo == 1)
                            .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                            .Select(x => x.MotorNo)
                            .FirstOrDefault(),
                        Emission = "",
                        SoundLevelHorn = f2.SoundLevelHorn,
                        NoiseLevel = f2.PassbyNoiseLevel
                    }
                ).FirstOrDefaultAsync();

                return data;
            }
            catch
            {
                throw;
            }
        }

        public async Task<VehicleSaleBillReportResponse> GetVehicleSaleBillReportAsync(VehicleSaleBillReportFilterModel filter)
        {
            try
            {
                var baseQuery =
                    from vd in _context.VehicleSaleBillDetails

                    join vh in _context.VehicleSaleBillHeaders
                        on vd.VehicleSaleBillId equals vh.Id

                    join im in _context.ItemMasters
                        on vd.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()

                    join dm in _context.DealerMasters
                        on vh.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()

                    join cust in _context.LedgerMasters
                        on vh.LedgerId equals cust.Id into custJoin
                    from cust in custJoin.DefaultIfEmpty()

                    join city in _context.Cities
                        on cust.City equals city.CityId into cityJoin
                    from city in cityJoin.DefaultIfEmpty()

                    join state in _context.States
                        on cust.State equals state.StateId into stateJoin
                    from state in stateJoin.DefaultIfEmpty()

                    join occ in _context.OccupationMasters
                        on cust.OccupationId equals occ.Id into occJoin
                    from occ in occJoin.DefaultIfEmpty()

                    select new { vd, vh, im, dm, cust, city, state, occ };


                if (HasDealerFilter(filter.DealerCode))
                    baseQuery = baseQuery.Where(x => DealerList(filter.DealerCode).Contains(x.vh.DealerCode));

                if (filter.FromDate.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.SaleDate.Date >= filter.FromDate.Value.Date);

                if (filter.ToDate.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.SaleDate.Date <= filter.ToDate.Value.Date);

                if (!string.IsNullOrWhiteSpace(filter.SaleType))
                    baseQuery = baseQuery.Where(x => x.vh.SaleType == filter.SaleType);

                if (!string.IsNullOrWhiteSpace(filter.CustomerType))
                    baseQuery = baseQuery.Where(x => x.vh.CustomerType == filter.CustomerType);

                if (filter.BillType.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.BillType == filter.BillType.Value);

                if (!string.IsNullOrWhiteSpace(filter.Status))
                    baseQuery = baseQuery.Where(x => x.vh.Status == filter.Status);

                if (!string.IsNullOrWhiteSpace(filter.SaleBillNo))
                    baseQuery = baseQuery.Where(x => (x.vh.SaleBillNo != null && x.vh.SaleBillNo.Contains(filter.SaleBillNo))
                                                  || (x.vh.InvoiceNo != null && x.vh.InvoiceNo.Contains(filter.SaleBillNo)));

                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    baseQuery = baseQuery.Where(x => x.vd.ChassisNo != null && x.vd.ChassisNo.Contains(filter.ChassisNo));

                if (HasDealerFilter(filter.DealerCode))
                    baseQuery = baseQuery.Where(x => DealerList(filter.DealerCode).Contains(x.vh.DealerCode));
                baseQuery = baseQuery.Where(x => !x.vh.IsDeleted);
                var rawRows = await baseQuery.ToListAsync();
                var financierLookup = await GetFinancierNameLookupAsync();
                var chassisNos = rawRows.Select(x => x.vd.ChassisNo).ToList();
                var inwardLookup = await GetLatestVehicleInwardByChassisAsync(chassisNos);
                var locationLookup = await GetLocationLookupAsync();
                var colorLookup = await GetColorLookupAsync();





                var rows = rawRows.Select(x =>
                {
                    var vi = x.vd.ChassisNo != null && inwardLookup.TryGetValue(x.vd.ChassisNo, out var vinw) ? vinw : null;
                    var clr = (vi?.ColrCode != null && colorLookup.TryGetValue(vi.ColrCode, out var c) ? c : null)
                        ?? (x.vd.Colour != null && colorLookup.TryGetValue(x.vd.Colour, out var c2) ? c2 : null);   // imported bills: colour code on the bill
                    var locM = (vi?.LocCode != null && locationLookup.TryGetValue(vi.LocCode, out var l) ? l : null)
                        ?? (x.vh.Location != null && locationLookup.TryGetValue(x.vh.Location, out var l2) ? l2 : null);   // no inward (imported bills): bill's Loccode


                    return new VehicleSaleBillReportViewModel
                    {
                        SaleBillId = x.vh.Id,
                        SaleBillNo = x.vh.SaleBillNo,
                        InvoiceNo = x.vh.InvoiceNo,
                        SaleDate = x.vh.SaleDate,
                        Status = x.vh.Status,
                        Location = locM != null ? locM.Locname : x.vh.Location,
                        DealerCode = x.vh.DealerCode,
                        DealerName = x.dm?.Compname,
                        CustomerName = x.vh.CustomerName ?? x.cust?.LedgerName,
                        BillingName = x.vh.BillingName,
                        CustomerType = x.vh.CustomerType,
                        SaleType = x.vh.SaleType,
                        BillType = x.vh.BillType,
                        Financier = x.vh.Financier.HasValue && financierLookup.TryGetValue(x.vh.Financier.Value, out var finName)
                            ? finName : SaleNarrTag(x.vd.Narration, "Financier"),
                        FinancierId = x.vh.Financier,
                        SalesExecutive = x.vh.SalesExecutive,
                        CustomerMobile = x.cust?.MobileNumber,
                        CustomerCity = x.city?.CityName ?? SaleNarrTag(x.vd.Narration, "City"),
                        CustomerState = x.state?.StateName ?? SaleNarrTag(x.vd.Narration, "State"),

                        ChassisNo = x.vd.ChassisNo,
                        MotorNo = vi?.MotorNo ?? SaleNarrTag(x.vd.Narration, "Motor"),
                        ItemCode = x.vd.ItemCode,
                        ModelName = x.im?.Itemname ?? x.vd.ModelName,
                        OemModelName = x.im?.Oemmodelname,
                        Colour = clr?.Colorname ?? x.vd.Colour,
                        Hsn = x.im?.Hsncode ?? SaleNarrTag(x.vd.Narration, "HSN"),
                        MfgYear = x.vd.MfgYear ?? vi?.MfgYear,
                        RegNo = x.vd.RegNo,
                        InsNo = x.vd.InsNo,
                        ItemRate = x.vd.ItemRate,
                        PreGstDiscount = x.vd.PreGstDiscount ?? 0,
                        TaxableAmount = x.vd.ItemRate - (x.vd.PreGstDiscount ?? 0),
                        SgstPer = x.vd.Sgstper ?? 0,
                        SgstAmount = x.vd.Sgstamnt ?? 0,
                        CgstPer = x.vd.Cgstper ?? 0,
                        CgstAmount = x.vd.Cgstamnt ?? 0,
                        IgstPer = x.vd.Igstper ?? 0,
                        IgstAmount = x.vd.Igstamnt ?? 0,
                        FameIIDiscount = x.vd.FameIi ?? 0,
                        RegAmount = x.vd.RegAmount ?? 0,
                        InsuranceAmount = x.vd.InsuranceAmount ?? 0,
                        PostGstDiscount = x.vd.PostGstDisc ?? 0,
                        FinalAmount = x.vd.FinalAmount,
                        Battery = x.vd.Battery,
                        ChargerNo = x.vd.ChargerNo,
                        ControllerNo = x.vd.ControllerNo,
                        Vcu = x.vd.Vcu,
                        PartyEmail = x.cust?.EMail,
                        Gender = x.cust?.Gender,
                        Dob = x.cust != null && x.cust.DateOfBirth.HasValue
                            ? x.cust.DateOfBirth.Value.ToDateTime(TimeOnly.MinValue) : null,
                        AccountType = x.cust?.LedgerType,
                        Occupation = x.occ != null ? x.occ.OccupationName : SaleNarrTag(x.vd.Narration, "Occupation"),
                        BatteryMake = vi?.BatteryMake ?? x.vd.BatteryMake,
                        BatteryType = vi?.BatteryChemistry ?? x.vd.BatteryChemical,
                        DealerCity = x.dm?.City,
                        DealerState = x.dm?.State,
                        LocCode = vi?.LocCode ?? locM?.Loccode,
                        LocCity = locM != null ? locM.City : x.dm?.City,
                        Pin = x.cust?.Pin,
                        PartyAddress = x.cust?.Address,
                        ColorCode = clr?.Colorcode,
                        VehicleGroup = x.im?.Itemdesc,
                        SubsidyAmnt = x.im?.Fame2amount ?? 0,
                        FameIIRequired = (x.im?.Fame2amount ?? 0) > 0,
                        ProspectName = x.vh.RefName,
                        BookingId = x.vh.BookingId,
                        TotalAmount = x.vh.TotalAmount ?? 0,
                        DispatchDate = vi != null && vi.InvoiceDate.HasValue
                            ? vi.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue) : null
                    };
                }).ToList();

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    var s = filter.Search.Trim().ToLower();
                    rows = rows.Where(x =>
                        (x.SaleBillNo ?? "").ToLower().Contains(s) ||
                        (x.InvoiceNo ?? "").ToLower().Contains(s) ||
                        (x.CustomerName ?? "").ToLower().Contains(s) ||
                        (x.BillingName ?? "").ToLower().Contains(s) ||
                        (x.ChassisNo ?? "").ToLower().Contains(s) ||
                        (x.ModelName ?? "").ToLower().Contains(s) ||
                        (x.RegNo ?? "").ToLower().Contains(s)
                    ).ToList();
                }

                // 03.12.2026 Financier filter (the dropdown on /vehicle-sale-report was sent but never applied)
                if (!string.IsNullOrWhiteSpace(filter.Financier))
                {
                    var fin = filter.Financier.Trim();
                    rows = rows.Where(x => string.Equals((x.Financier ?? "").Trim(), fin, StringComparison.OrdinalIgnoreCase)).ToList();
                }

                rows = rows.OrderByDescending(x => x.SaleDate).ThenByDescending(x => x.SaleBillNo).ToList();

                var response = new VehicleSaleBillReportResponse
                {
                    TotalRecords = rows.Count,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalItemRate = rows.Sum(x => x.ItemRate),
                    TotalTaxable = rows.Sum(x => x.TaxableAmount),
                    TotalSgst = rows.Sum(x => x.SgstAmount),
                    TotalCgst = rows.Sum(x => x.CgstAmount),
                    TotalIgst = rows.Sum(x => x.IgstAmount),
                    TotalFameII = rows.Sum(x => x.FameIIDiscount),
                    TotalRegistration = rows.Sum(x => x.RegAmount),
                    TotalInsurance = rows.Sum(x => x.InsuranceAmount),
                    GrandTotal = rows.Sum(x => x.FinalAmount)
                };

                var paged = rows.Skip((filter.PageIndex - 1) * filter.PageSize).Take(filter.PageSize).ToList();

                int srNo = ((filter.PageIndex - 1) * filter.PageSize) + 1;
                foreach (var r in paged) r.SrNo = srNo++;

                response.Data = paged;
                return response;
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching vehicle sale bill report: " + ex.Message, ex);
            }
        }

        public async Task<List<VehicleSaleBillReportViewModel>> GetVehicleSaleBillReportForExportAsync(
            string? dealerCode, DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                var filter = new VehicleSaleBillReportFilterModel
                {
                    DealerCode = dealerCode,
                    FromDate = fromDate,
                    ToDate = toDate,
                    PageIndex = 1,
                    PageSize = int.MaxValue
                };

                var result = await GetVehicleSaleBillReportAsync(filter);
                return result.Data;
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting vehicle sale bill report: " + ex.Message, ex);
            }
        }

        public async Task<List<string>> GetSaleTypeDropdownAsync()
        {
            try
            {
                return await _context.VehicleSaleBillHeaders
                    .AsNoTracking()
                    .Where(x => x.SaleType != null && x.SaleType != "")
                    .Select(x => x.SaleType!)
                    .Distinct().OrderBy(x => x).ToListAsync();
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching sale type dropdown: " + ex.Message, ex);
            }
        }

        public async Task<List<string>> GetSaleBillStatusDropdownAsync()
        {
            try
            {
                return await _context.VehicleSaleBillHeaders
                    .AsNoTracking()
                    .Where(x => x.Status != null && x.Status != "")
                    .Select(x => x.Status!)
                    .Distinct().OrderBy(x => x).ToListAsync();
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching status dropdown: " + ex.Message, ex);
            }
        }

        public async Task<CounterBillPrintViewModel?> GetCounterBillPrintById(int id)
        {
            try
            {
                var header = await _context.CounterBillHeaders
                    .Include(x => x.CounterBillDetails)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                string? cityName = null;

                if (header == null)
                    return null;

                var dealer = await _context.DealerMasters
                    .FirstOrDefaultAsync(x => x.Dealercode == header.DealerCode);

                LedgerMaster? customer = null;

                if (header.CustomerLedgerId.HasValue)
                {
                    customer = await _context.LedgerMasters
                        .FirstOrDefaultAsync(x => x.Id == header.CustomerLedgerId.Value);
                    if (customer != null)
                    {
                        cityName = await _context.Cities
                            .Where(i => i.CityId == customer.City)
                            .Select(i => i.CityName)
                            .FirstOrDefaultAsync();
                    }
                }

                var stateName = await _context.States
                    .Where(x => x.StateId == header.PartyState)
                    .Select(x => x.StateName)
                    .FirstOrDefaultAsync();

                var partCodes = header.CounterBillDetails
                    .Select(x => x.PartCode)
                    .Distinct()
                    .ToList();

                var itemLookup = await _context.ItemMasters
                            .ToDictionaryAsync(
                                x => x.Itemcode,
                                x => new
                                {
                                    x.Itemname,
                                    x.Hsncode,
                                });

                return new CounterBillPrintViewModel
                {
                    DealerCode = header.DealerCode,
                    DealerName = dealer?.Compname,
                    DealerAddress1 = dealer?.Adress1,
                    DealerAddress2 = dealer?.Adress2,
                    Pin = dealer?.Pin,
                    PhoneNo1 = dealer?.Mobile,
                    PhoneNo2 = dealer?.PhoneOff,
                    PanNo = dealer?.Pan,
                    GSTNo = dealer?.CompgstinNo,
                    ChassisNo = header?.ChassisNo,
                    BillType = header?.BillType,
                    City = cityName,
                    Remarks = header.Remarks,
                    InvoiceNo = header.BillNo,
                    InvoiceDate = header.BillDate,
                    CustomerName = header.PartyName,
                    CustomerMobile = header.MobileNo,
                    CustomerAddress = customer?.Address,
                    CustomerGST = customer?.Gstno,
                    State = stateName,
                    TermsAndConditions = await _context.TermandConditionMasters
                                        .Where(i => i.ConditionModule == 7 &&
                                                    i.ConditionEffectiveDate <= header.BillDate)
                                        .OrderBy(i => i.Id)
                                        .Select(i => new SalesConditionViewModel
                                        {
                                            Id = i.Id,
                                            SrNo = null,
                                            ConditionText = i.TermCondition
                                        })
                                        .ToListAsync(),
                    Details = header.CounterBillDetails
                            .Select(d =>
                            {
                                itemLookup.TryGetValue(d.PartCode, out var item);

                                return new CounterBillDetailsViewModel
                                {
                                    PartCode = d.PartCode,
                                    PartName = item?.Itemname,
                                    HSNCode = item?.Hsncode,
                                    SaleType = d.SaleType,
                                    Qty = d.Qty,
                                    Rate = d.Rate,
                                    DiscType = d.DiscType,
                                    Discount = d.Discount,
                                    Mrp = d.Mrp,
                                    Igstper = d.Igstper,
                                    Igstamnt = d.Igstamnt,
                                    Cgstper = d.Cgstper,
                                    Cgstamnt = d.Cgstamnt,
                                    Sgstper = d.Sgstper,
                                    Sgstamnt = d.Sgstamnt
                                };
                            })
                            .ToList()
                };
            }
            catch
            {
                throw;
            }
        }

        public async Task<VehicleSaleBillReportResponse> GetVehicleSaleBillOnlyReportAsync(VehicleSaleBillReportFilterModel filter)
        {
            try
            {
                var baseQuery =
                    from vd in _context.VehicleSaleBillDetails.AsNoTracking()

                    join vh in _context.VehicleSaleBillHeaders.AsNoTracking()
                        on vd.VehicleSaleBillId equals vh.Id

                    join im in _context.ItemMasters.AsNoTracking()
                        on vd.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()

                    join dm in _context.DealerMasters.AsNoTracking()
                        on vh.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()

                    join cust in _context.LedgerMasters.AsNoTracking()
                        on vh.LedgerId equals cust.Id into custJoin
                    from cust in custJoin.DefaultIfEmpty()

                    join city in _context.Cities.AsNoTracking()
                        on cust.City equals city.CityId into cityJoin
                    from city in cityJoin.DefaultIfEmpty()

                    join state in _context.States.AsNoTracking()
                        on cust.State equals state.StateId into stateJoin
                    from state in stateJoin.DefaultIfEmpty()

                    join occ in _context.OccupationMasters.AsNoTracking()
                        on cust.OccupationId equals occ.Id into occJoin
                    from occ in occJoin.DefaultIfEmpty()

                    select new { vd, vh, im, dm, cust, city, state, occ };

                if (HasDealerFilter(filter.DealerCode))
                    baseQuery = baseQuery.Where(x => DealerList(filter.DealerCode).Contains(x.vh.DealerCode));

                if (filter.FromDate.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.SaleDate.Date >= filter.FromDate.Value.Date);

                if (filter.ToDate.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.SaleDate.Date <= filter.ToDate.Value.Date);

                if (!string.IsNullOrWhiteSpace(filter.SaleType))
                    baseQuery = baseQuery.Where(x => x.vh.SaleType == filter.SaleType);

                if (!string.IsNullOrWhiteSpace(filter.CustomerType))
                    baseQuery = baseQuery.Where(x => x.vh.CustomerType == filter.CustomerType);

                if (filter.BillType.HasValue)
                    baseQuery = baseQuery.Where(x => x.vh.BillType == filter.BillType.Value);

                if (!string.IsNullOrWhiteSpace(filter.Status))
                    baseQuery = baseQuery.Where(x => x.vh.Status == filter.Status);

                if (!string.IsNullOrWhiteSpace(filter.SaleBillNo))
                    baseQuery = baseQuery.Where(x => (x.vh.SaleBillNo != null && x.vh.SaleBillNo.Contains(filter.SaleBillNo))
                                                  || (x.vh.InvoiceNo != null && x.vh.InvoiceNo.Contains(filter.SaleBillNo)));

                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    baseQuery = baseQuery.Where(x => x.vd.ChassisNo != null && x.vd.ChassisNo.Contains(filter.ChassisNo));

                var rawRows = await baseQuery.ToListAsync();
                var financierLookup = await GetFinancierNameLookupAsync();

                var chassisNos = rawRows.Select(x => x.vd.ChassisNo).ToList();
                var inwardLookup = await GetLatestVehicleInwardByChassisAsync(chassisNos);
                var locationLookup = await GetLocationLookupAsync();
                var colorLookup = await GetColorLookupAsync();


                var rows = rawRows.Select(x =>
                {
                    var vi = x.vd.ChassisNo != null && inwardLookup.TryGetValue(x.vd.ChassisNo, out var vinw) ? vinw : null;
                    var clr = (vi?.ColrCode != null && colorLookup.TryGetValue(vi.ColrCode, out var c) ? c : null)
                        ?? (x.vd.Colour != null && colorLookup.TryGetValue(x.vd.Colour, out var c2) ? c2 : null);   // imported bills: colour code on the bill
                    var locM = (vi?.LocCode != null && locationLookup.TryGetValue(vi.LocCode, out var l) ? l : null)
                        ?? (x.vh.Location != null && locationLookup.TryGetValue(x.vh.Location, out var l2) ? l2 : null);   // no inward (imported bills): bill's Loccode


                    return new VehicleSaleBillReportViewModel
                    {
                        SaleBillId = x.vh.Id,
                        SaleBillNo = x.vh.SaleBillNo,
                        InvoiceNo = x.vh.InvoiceNo,
                        SaleDate = x.vh.SaleDate,
                        Status = x.vh.Status,
                        Location = locM != null ? locM.Locname : x.vh.Location,
                        DealerCode = x.vh.DealerCode,
                        DealerName = x.dm?.Compname,
                        CustomerName = x.vh.CustomerName ?? x.cust?.LedgerName,
                        BillingName = x.vh.BillingName,
                        CustomerType = x.vh.CustomerType,
                        SaleType = x.vh.SaleType,
                        BillType = x.vh.BillType,
                        Financier = x.vh.Financier.HasValue && financierLookup.TryGetValue(x.vh.Financier.Value, out var finName)
                            ? finName : SaleNarrTag(x.vd.Narration, "Financier"),
                        FinancierId = x.vh.Financier,
                        SalesExecutive = x.vh.SalesExecutive,
                        CustomerMobile = x.cust?.MobileNumber,
                        CustomerCity = x.city?.CityName ?? SaleNarrTag(x.vd.Narration, "City"),
                        CustomerState = x.state?.StateName ?? SaleNarrTag(x.vd.Narration, "State"),

                        ChassisNo = x.vd.ChassisNo,
                        MotorNo = vi?.MotorNo ?? SaleNarrTag(x.vd.Narration, "Motor"),
                        ItemCode = x.vd.ItemCode,
                        ModelName = x.im?.Itemname ?? x.vd.ModelName,
                        OemModelName = x.im?.Oemmodelname,
                        Colour = clr?.Colorname ?? x.vd.Colour,
                        Hsn = x.im?.Hsncode ?? SaleNarrTag(x.vd.Narration, "HSN"),
                        MfgYear = x.vd.MfgYear ?? vi?.MfgYear,
                        RegNo = x.vd.RegNo,
                        InsNo = x.vd.InsNo,
                        ItemRate = x.vd.ItemRate,
                        PreGstDiscount = x.vd.PreGstDiscount ?? 0,
                        TaxableAmount = x.vd.ItemRate - (x.vd.PreGstDiscount ?? 0),
                        SgstPer = x.vd.Sgstper ?? 0,
                        SgstAmount = x.vd.Sgstamnt ?? 0,
                        CgstPer = x.vd.Cgstper ?? 0,
                        CgstAmount = x.vd.Cgstamnt ?? 0,
                        IgstPer = x.vd.Igstper ?? 0,
                        IgstAmount = x.vd.Igstamnt ?? 0,
                        FameIIDiscount = x.vd.FameIi ?? 0,
                        RegAmount = x.vd.RegAmount ?? 0,
                        InsuranceAmount = x.vd.InsuranceAmount ?? 0,
                        PostGstDiscount = x.vd.PostGstDisc ?? 0,
                        FinalAmount = x.vd.FinalAmount,
                        Battery = x.vd.Battery,
                        ChargerNo = x.vd.ChargerNo,
                        ControllerNo = x.vd.ControllerNo,
                        Vcu = x.vd.Vcu,
                        PartyEmail = x.cust?.EMail,
                        Gender = x.cust?.Gender,
                        Dob = x.cust != null && x.cust.DateOfBirth.HasValue
                            ? x.cust.DateOfBirth.Value.ToDateTime(TimeOnly.MinValue) : null,
                        AccountType = x.cust?.LedgerType,
                        Occupation = x.occ != null ? x.occ.OccupationName : SaleNarrTag(x.vd.Narration, "Occupation"),
                        BatteryMake = vi?.BatteryMake ?? x.vd.BatteryMake,
                        BatteryType = vi?.BatteryChemistry ?? x.vd.BatteryChemical
                    };
                }).ToList();

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    var s = filter.Search.Trim().ToLower();
                    rows = rows.Where(x =>
                        (x.SaleBillNo ?? "").ToLower().Contains(s) ||
                        (x.InvoiceNo ?? "").ToLower().Contains(s) ||
                        (x.CustomerName ?? "").ToLower().Contains(s) ||
                        (x.BillingName ?? "").ToLower().Contains(s) ||
                        (x.ChassisNo ?? "").ToLower().Contains(s) ||
                        (x.ModelName ?? "").ToLower().Contains(s) ||
                        (x.RegNo ?? "").ToLower().Contains(s)
                    ).ToList();
                }

                rows = rows.OrderByDescending(x => x.SaleDate).ThenByDescending(x => x.SaleBillNo).ToList();

                var response = new VehicleSaleBillReportResponse
                {
                    TotalRecords = rows.Count,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalItemRate = rows.Sum(x => x.ItemRate),
                    TotalTaxable = rows.Sum(x => x.TaxableAmount),
                    TotalSgst = rows.Sum(x => x.SgstAmount),
                    TotalCgst = rows.Sum(x => x.CgstAmount),
                    TotalIgst = rows.Sum(x => x.IgstAmount),
                    TotalFameII = rows.Sum(x => x.FameIIDiscount),
                    TotalRegistration = rows.Sum(x => x.RegAmount),
                    TotalInsurance = rows.Sum(x => x.InsuranceAmount),
                    GrandTotal = rows.Sum(x => x.FinalAmount)
                };

                var paged = rows.Skip((filter.PageIndex - 1) * filter.PageSize).Take(filter.PageSize).ToList();

                int srNo = ((filter.PageIndex - 1) * filter.PageSize) + 1;
                foreach (var r in paged) r.SrNo = srNo++;

                response.Data = paged;
                return response;
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching vehicle sale bill only report: " + ex.Message, ex);
            }
        }

        public async Task<VehicleInwardReportResponse> GetVehicleInwardReportAsync(VehicleInwardReportFilterModel filter)
        {
            try
            {
                var query =
                    from vi in _context.VehicleInwards.AsNoTracking()
                    where vi.IsAccepted == true
                    join dm in _context.DealerMasters.AsNoTracking()
                        on vi.DealerCode equals dm.Dealercode into dmJoin
                    from dm in dmJoin.DefaultIfEmpty()
                    join loc in _context.LocationMasters.AsNoTracking()
                        on vi.LocCode equals loc.Loccode into locJoin
                    from loc in locJoin.DefaultIfEmpty()
                    join im in _context.ItemMasters.AsNoTracking()
                        on vi.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()
                    join clr in _context.ColorMasters.AsNoTracking()
                        on vi.ColrCode equals clr.Colorcode into clrJoin
                    from clr in clrJoin.DefaultIfEmpty()
                        //join lih in _context.LotinspectionHeaders.AsNoTracking()
                        //    on vi.InvoiceNo equals lih.InvoiceNo into lihJoin
                        //from lih in lihJoin.DefaultIfEmpty()
                        //select new { vi, dm, loc, im, clr, lih };
                    let lih = _context.LotinspectionHeaders.AsNoTracking()
                    .Where(h => h.InvoiceNo == vi.InvoiceNo)
                    .OrderBy(h => h.Id)
                    .FirstOrDefault()
                    select new { vi, dm, loc, im, clr, lih };

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                    query = query.Where(x => DealerList(filter.DealerCode).Contains(x.vi.DealerCode));

                if (!string.IsNullOrWhiteSpace(filter.LocationCode))
                    query = query.Where(x => x.vi.LocCode == filter.LocationCode);

                if (!string.IsNullOrWhiteSpace(filter.InvoiceNo))
                    query = query.Where(x => x.vi.InvoiceNo != null && x.vi.InvoiceNo.Contains(filter.InvoiceNo));

                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    query = query.Where(x => x.vi.ChasisNo != null && x.vi.ChasisNo.Contains(filter.ChassisNo));

                if (!string.IsNullOrWhiteSpace(filter.MotorNo))
                    query = query.Where(x => x.vi.MotorNo != null && x.vi.MotorNo.Contains(filter.MotorNo));

                if (!string.IsNullOrWhiteSpace(filter.BatteryNo))
                    query = query.Where(x => x.vi.BatteryNo != null && x.vi.BatteryNo.Contains(filter.BatteryNo));

                var rawData = await query.ToListAsync();

                var withDates = rawData.Select(x => new
                {
                    x.vi,
                    x.dm,
                    x.loc,
                    x.im,
                    x.clr,
                    x.lih,
                    InvoiceDateTime = x.vi.InvoiceDate.HasValue
                        ? x.vi.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
                        : (DateTime?)null
                }).AsEnumerable();

                if (filter.FromDate.HasValue)
                    withDates = withDates.Where(x =>
                        x.InvoiceDateTime.HasValue && x.InvoiceDateTime.Value.Date >= filter.FromDate.Value.Date);

                if (filter.ToDate.HasValue)
                    withDates = withDates.Where(x =>
                        x.InvoiceDateTime.HasValue && x.InvoiceDateTime.Value.Date <= filter.ToDate.Value.Date);

                var filteredList = withDates
                    .OrderByDescending(x => x.InvoiceDateTime)
                    .ThenByDescending(x => x.vi.Id)
                    .ToList();

                var totalRecords = filteredList.Count;

                var allMapped = filteredList.Select(x =>
                {
                    var rate = x.vi.Dlrprice ?? 0;
                    var sgstPer = x.im?.Sgst ?? 0;
                    var cgstPer = x.im?.Cgst ?? 0;
                    var igstPer = x.im?.Igst ?? 0;
                    var ugstPer = x.im?.Ugst ?? 0;
                    var invoiceNo = x.vi.InvoiceNo ?? "";
                    var partyName = invoiceNo.StartsWith("BG", StringComparison.OrdinalIgnoreCase)
                        ? "BGauss"
                        : (x.dm != null ? x.dm.Compname : x.vi.DealerCode);

                    return new VehicleInwardReportViewModel
                    {
                        ReceivingDate = x.InvoiceDateTime,
                        InvoiceDate = x.InvoiceDateTime,
                        DealerCode = x.vi.DealerCode,
                        DealerName = x.dm != null ? x.dm.Compname : x.vi.DealerCode,
                        BgInvoiceNo = x.vi.InvoiceNo,
                        LotInspectionNo = x.lih != null ? x.lih.LotNo : (int?)null,
                        PartyName = partyName,
                        PurchaseReceivingLocation = x.loc != null ? x.loc.Locname : x.vi.LocCode,
                        ModelName = x.im != null
                            ? (x.im.Oemmodelname ?? x.im.Itemname ?? x.vi.ItemCode)
                            : x.vi.ItemCode,
                        Quantity = 1,
                        ChassisNo = x.vi.ChasisNo,
                        MotorNo = x.vi.MotorNo,
                        Colour = x.clr != null ? x.clr.Colorname : x.vi.ColrCode,
                        MfgYear = x.vi.MfgYear,
                        BatteryNo = x.vi.BatteryNo,
                        BatteryMake = x.vi.BatteryMake,
                        BatteryCapacity = x.vi.BatteryCapacity,
                        BatteryChemical = x.vi.BatteryChemistry,
                        ChargerNo = x.vi.ChargerNo,
                        ControllerNo = x.vi.ControllerNo,
                        Rate = rate,
                        SubsidyAmountFame2 = x.vi.Fame2Discount ?? 0,
                        Sgst = Math.Round(rate * sgstPer / 100m, 2),
                        Cgst = Math.Round(rate * cgstPer / 100m, 2),
                        Igst = Math.Round(rate * igstPer / 100m, 2),
                        Hst = Math.Round(rate * ugstPer / 100m, 2),
                    };
                }).ToList();

                var paged = allMapped
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

               
                var pagedChassis = paged
                    .Where(r => !string.IsNullOrEmpty(r.ChassisNo))
                    .Select(r => r.ChassisNo)
                    .Distinct()
                    .ToList();

               
                var cdSales = await _context.ChassisDetails.AsNoTracking()
                    .Where(c => pagedChassis.Contains(c.ChassisNo) && c.SaleDate != null)
                    .Select(c => new { c.ChassisNo, c.SaleDate })
                    .ToListAsync();


                                var billSales = await (
                     from d in _context.VehicleSaleBillDetails.AsNoTracking()
                     join h in _context.VehicleSaleBillHeaders.AsNoTracking()
                         on d.VehicleSaleBillId equals h.Id
                     where pagedChassis.Contains(d.ChassisNo)
                           && !h.IsDeleted
                           && h.Status == "Invoiced"          
                     select new { d.ChassisNo, h.SaleDate, h.Id }
                 ).ToListAsync();

                var cdByChassis = cdSales
                    .GroupBy(c => c.ChassisNo)
                    .ToDictionary(g => g.Key, g => g.First().SaleDate);

                var billByChassis = billSales
                    .GroupBy(b => b.ChassisNo)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(b => b.Id).First().SaleDate);

                foreach (var r in paged)
                {
                    DateTime? sd = null;
                    if (r.ChassisNo != null)
                    {
                        if (cdByChassis.TryGetValue(r.ChassisNo, out var d1)) sd = d1;
                        else if (billByChassis.TryGetValue(r.ChassisNo, out var d2)) sd = d2;
                    }
                    r.SaleStatus = sd.HasValue ? "Sold" : "";
                    r.SaleDate = sd;
                }

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                foreach (var row in paged)
                    row.SrNo = srNo++;

                return new VehicleInwardReportResponse
                {
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalQuantity = allMapped.Sum(x => x.Quantity),
                    TotalRate = allMapped.Sum(x => x.Rate),
                    TotalSubsidy = allMapped.Sum(x => x.SubsidyAmountFame2),
                    TotalSgst = allMapped.Sum(x => x.Sgst),
                    TotalCgst = allMapped.Sum(x => x.Cgst),
                    TotalIgst = allMapped.Sum(x => x.Igst),
                    TotalHst = allMapped.Sum(x => x.Hst),
                    GrandTotal = allMapped.Sum(x => x.Rate + x.Sgst + x.Cgst + x.Igst + x.Hst - x.SubsidyAmountFame2),
                    Data = paged
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching vehicle inward report: " + ex.Message, ex);
            }
        }

        // ═════════════════════════════════════════════════════════════════════
        // MODEL-WISE VARIANT STOCK (COUNT-WISE) — pivoted Model x Colour Variant
        // ═════════════════════════════════════════════════════════════════════
        public async Task<ModelWiseVariantStockPivotResponse> GetModelWiseVariantStockCountReportAsync(string? dealerCode, DateTime? fromDate, DateTime? toDate)
        {
            try
            {
                static bool IsInvoiced(VehicleSaleBillHeader hdr) =>
                    hdr != null && hdr.Status == "Invoiced";

                var canonicalModels = await _context.OemmodelMasters
                    .Where(x => x.IsActive)
                    .OrderBy(x => x.ModelName)
                    .Select(x => x.ModelName)
                    .ToListAsync();

                var canonicalVariants = await _context.ColorMasters
                    .AsNoTracking()
                    .OrderBy(c => c.Colorname)
                    .Select(c => c.Colorname)
                    .ToListAsync();

                var canonicalModelLookup = BuildNormalizedLookup(canonicalModels);
                var canonicalVariantLookup = BuildNormalizedLookup(canonicalVariants);

                var query =
                    from vi in _context.VehicleInwards.AsNoTracking()

                    join im in _context.ItemMasters.AsNoTracking()
                        on vi.ItemCode equals im.Itemcode into imJoin
                    from im in imJoin.DefaultIfEmpty()

                    join cm in _context.ColorMasters.AsNoTracking()
                        on vi.ColrCode equals cm.Colorcode into cmJoin
                    from cm in cmJoin.DefaultIfEmpty()

                    join vsd in _context.VehicleSaleBillDetails.AsNoTracking()
                        on vi.ChasisNo equals vsd.ChassisNo into saleDetailJoin
                    from vsd in saleDetailJoin.DefaultIfEmpty()

                    join vsh in _context.VehicleSaleBillHeaders.AsNoTracking()
                        on vsd.VehicleSaleBillId equals vsh.Id into saleHeaderJoin
                    from vsh in saleHeaderJoin.DefaultIfEmpty()

                    select new { Vehicle = vi, Item = im, Color = cm, SaleHdr = vsh };

                if (HasDealerFilter(dealerCode))
                    query = query.Where(x => DealerList(dealerCode).Contains(x.Vehicle.DealerCode));

                if (fromDate.HasValue)
                {
                    var fromDateOnly = DateOnly.FromDateTime(fromDate.Value.Date);
                    query = query.Where(x =>
                        x.Vehicle.InvoiceDate.HasValue &&
                        x.Vehicle.InvoiceDate.Value >= fromDateOnly);
                }

                if (toDate.HasValue)
                {
                    var toDateOnly = DateOnly.FromDateTime(toDate.Value.Date);
                    query = query.Where(x =>
                        x.Vehicle.InvoiceDate.HasValue &&
                        x.Vehicle.InvoiceDate.Value <= toDateOnly);
                }

                var rawRows = await query.ToListAsync();
                rawRows = rawRows.Where(x => !IsInvoiced(x.SaleHdr)).ToList();

                const string UnmappedVariant = "Unmapped";

                var mapped = rawRows
                    .Select(x => new
                    {
                        ModelName = ResolveCanonicalName(x.Item?.Oemmodelname, canonicalModelLookup),
                        VariantName = ResolveCanonicalName(x.Color?.Colorname, canonicalVariantLookup) ?? UnmappedVariant
                    })
                    .Where(x => x.ModelName != null)
                    .Select(x => new { ModelName = x.ModelName!, x.VariantName })
                    .ToList();

                var actualVariants = mapped.Select(x => x.VariantName).Distinct().ToList();
                bool hasUnmapped = actualVariants.Contains(UnmappedVariant);


                var variantNames = HasDealerFilter(dealerCode)
                    ? actualVariants
                        .Where(v => v != UnmappedVariant)
                        .OrderBy(v => v)
                        .Concat(hasUnmapped ? new[] { UnmappedVariant } : Array.Empty<string>())
                        .ToList()
                    : canonicalVariants
                        .Concat(hasUnmapped ? new[] { UnmappedVariant } : Array.Empty<string>())
                        .ToList();

                var modelNames = mapped
                    .Select(x => x.ModelName)
                    .Distinct()
                    .OrderBy(m => m)
                    .ToList();

                var rows = modelNames
                    .Select(model =>
                    {
                        var itemsForModel = mapped.Where(x => x.ModelName == model).ToList();
                        return new ModelWiseVariantStockPivotRow
                        {
                            ModelName = model,
                            VariantCounts = variantNames.ToDictionary(
                                v => v,
                                v => itemsForModel.Count(x => x.VariantName == v)),
                            Total = itemsForModel.Count
                        };
                    })
                    .Where(r => r.Total > 0)
                    .OrderByDescending(x => x.Total)
                    .ToList();

                var columnTotals = variantNames.ToDictionary(
                    v => v,
                    v => rows.Sum(r => r.VariantCounts.TryGetValue(v, out var c) ? c : 0));

                return new ModelWiseVariantStockPivotResponse
                {
                    VariantNames = variantNames,
                    Rows = rows,
                    ColumnTotals = columnTotals,
                    GrandTotal = rows.Sum(r => r.Total)
                };
            }
            catch (Exception ex)
            {
                throw new Exception(
                    "Error fetching model-wise variant stock count report: "
                    + ex.Message,
                    ex);
            }
        }

        // ═════════════════════════════════════════════════════════════════════
        // D2D (DOOR-TO-DOOR) REPORT
        // ═════════════════════════════════════════════════════════════════════
        public async Task<D2DReportResponse> GetD2DReportAsync(D2DReportFilterModel filter)
        {
            try
            {
                var allMapped = await BuildD2DReportRowsAsync(filter);

                var totalRecords = allMapped.Count;

                var paged = allMapped
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                foreach (var row in paged) row.SrNo = srNo++;

                return new D2DReportResponse
                {
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    Data = paged
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching D2D report: " + ex.Message, ex);
            }
        }

        private async Task<List<D2DReportViewModel>> BuildD2DReportRowsAsync(D2DReportFilterModel filter)
        {
            var query =
                from vi in _context.VehicleInwards.AsNoTracking()
                where vi.IsD2d == true
                join dm in _context.DealerMasters.AsNoTracking()
                    on vi.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()
                join loc in _context.LocationMasters.AsNoTracking()
                    on vi.LocCode equals loc.Loccode into locJoin
                from loc in locJoin.DefaultIfEmpty()
                join im in _context.ItemMasters.AsNoTracking()
                    on vi.ItemCode equals im.Itemcode into imJoin
                from im in imJoin.DefaultIfEmpty()
                join clr in _context.ColorMasters.AsNoTracking()
                    on vi.ColrCode equals clr.Colorcode into clrJoin
                from clr in clrJoin.DefaultIfEmpty()
                    //join vsd in _context.VehicleSaleBillDetails.AsNoTracking()
                    //    on vi.ChasisNo equals vsd.ChassisNo into vsdJoin
                    //from vsd in vsdJoin.DefaultIfEmpty()
                    //join vsh in _context.VehicleSaleBillHeaders.AsNoTracking().Where(h => !h.IsDeleted)
                    //    on vsd.VehicleSaleBillId equals vsh.Id into vshJoin
                    //from vsh in vshJoin.DefaultIfEmpty()
                select new { vi, dm, loc, im, clr };

            if (HasDealerFilter(filter.DealerCode))
                query = query.Where(x => DealerList(filter.DealerCode).Contains(x.vi.DealerCode));

            if (!string.IsNullOrWhiteSpace(filter.LocationCode))
                query = query.Where(x => x.vi.LocCode == filter.LocationCode);

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                query = query.Where(x => x.vi.ChasisNo != null && x.vi.ChasisNo.Contains(filter.ChassisNo));

            if (!string.IsNullOrWhiteSpace(filter.MotorNo))
                query = query.Where(x => x.vi.MotorNo != null && x.vi.MotorNo.Contains(filter.MotorNo));

            if (!string.IsNullOrWhiteSpace(filter.BatteryNo))
                query = query.Where(x => x.vi.BatteryNo != null && x.vi.BatteryNo.Contains(filter.BatteryNo));

            if (!string.IsNullOrWhiteSpace(filter.ChargerNo))
                query = query.Where(x => x.vi.ChargerNo != null && x.vi.ChargerNo.Contains(filter.ChargerNo));

            if (!string.IsNullOrWhiteSpace(filter.ControllerNo))
                query = query.Where(x => x.vi.ControllerNo != null && x.vi.ControllerNo.Contains(filter.ControllerNo));

            var rawData = await query.ToListAsync();

            var chassisNosForHistory = rawData.Select(x => x.vi.ChasisNo).ToList();
            var d2dHistoryLookup = await GetLatestD2dHistoryByChassisAsync(chassisNosForHistory);
            var stockStatusLookup = await GetLatestStockStatusByChassisAsync(chassisNosForHistory);
            var dealerLookup = await GetDealerLookupAsync();

            var withDates = rawData.Select(x => new
            {
                x.vi,
                x.dm,
                x.loc,
                x.im,
                x.clr,
                //x.vsh,
                InvoiceDateTime = x.vi.InvoiceDate.HasValue
                    ? x.vi.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
                    : (DateTime?)null
            }).AsEnumerable();

            if (filter.FromDate.HasValue)
                withDates = withDates.Where(x =>
                    x.InvoiceDateTime.HasValue && x.InvoiceDateTime.Value.Date >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                withDates = withDates.Where(x =>
                    x.InvoiceDateTime.HasValue && x.InvoiceDateTime.Value.Date <= filter.ToDate.Value.Date);

            var filteredList = withDates
                .OrderByDescending(x => x.InvoiceDateTime)
                .ThenByDescending(x => x.vi.Id)
                .ToList();

            var allMapped = filteredList.Select(x =>
            {
                var stockStatus = x.vi.ChasisNo != null && stockStatusLookup.TryGetValue(x.vi.ChasisNo, out var liveStatus)
                                          ? liveStatus
                                          : "In Stock";

                var history = x.vi.ChasisNo != null && d2dHistoryLookup.TryGetValue(x.vi.ChasisNo, out var hist)
                            ? hist : null;

                DealerMaster? fromDealer = history?.IssueingDealerCode != null
                    && dealerLookup.TryGetValue(history.IssueingDealerCode, out var fd)
                    ? fd : null;

                return new D2DReportViewModel
                {
                    ReceivingDate = x.InvoiceDateTime,
                    InvoiceDate = x.InvoiceDateTime,
                    DealerCode = x.vi.DealerCode,
                    DealerName = x.dm != null ? x.dm.Compname : x.vi.DealerCode,
                    DealerCity = x.dm != null ? x.dm.City : null,
                    DealerState = x.dm != null ? x.dm.State : null,
                    FromDealerCode = history?.IssueingDealerCode,
                    FromDealerName = fromDealer?.Compname,
                    FromDealerCity = fromDealer?.City,
                    FromDealerState = fromDealer?.State,
                    BgInvoiceNo = x.vi.InvoiceNo,
                    LocationCode = x.vi.LocCode,
                    PurchaseReceivingLocation = x.loc != null ? x.loc.Locname : x.vi.LocCode,
                    LocationCity = x.loc != null ? x.loc.City : null,
                    ModelCode = x.vi.ItemCode,
                    ModelName = x.im != null
                        ? (x.im.Oemmodelname ?? x.im.Itemname ?? x.vi.ItemCode)
                        : x.vi.ItemCode,
                    OemModelName = x.im != null ? x.im.Oemmodelname : null,
                    ChassisNo = x.vi.ChasisNo,
                    MotorNo = x.vi.MotorNo,
                    Colour = x.clr != null ? x.clr.Colorname : x.vi.ColrCode,
                    MfgYear = x.vi.MfgYear,
                    BatteryNo = x.vi.BatteryNo,
                    BatteryMake = x.vi.BatteryMake,
                    BatteryCapacity = x.vi.BatteryCapacity,
                    BatteryChemical = x.vi.BatteryChemistry,
                    ChargerNo = x.vi.ChargerNo,
                    ControllerNo = x.vi.ControllerNo,
                    StockStatus = stockStatus,
                    IsD2D = x.vi.IsD2d == true
                };
            }).ToList();

            allMapped = allMapped
                       .Where(x => !string.IsNullOrWhiteSpace(x.FromDealerCode))
                       .Where(x => !string.Equals(x.FromDealerCode, x.DealerCode, StringComparison.OrdinalIgnoreCase))
                       .ToList();

            if (HasDealerFilter(filter.FromDealerCode))
            {
                allMapped = allMapped
                    .Where(x => string.Equals(x.FromDealerCode, filter.FromDealerCode, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(filter.StockStatus))
            {
                allMapped = allMapped
                    .Where(x => string.Equals(x.StockStatus, filter.StockStatus, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim().ToLower();
                allMapped = allMapped.Where(x =>
                    (x.ChassisNo ?? "").ToLower().Contains(s) ||
                    (x.MotorNo ?? "").ToLower().Contains(s) ||
                    (x.DealerName ?? "").ToLower().Contains(s) ||
                    (x.ModelName ?? "").ToLower().Contains(s) ||
                    (x.BgInvoiceNo ?? "").ToLower().Contains(s)
                ).ToList();
            }

            return allMapped;
        }

        // Returns one entry per chassis — the status from its single most recent
        // LIVE (non-deleted) sale bill, if any. Deliberately excludes deleted
        // headers entirely (not just filters them at read time), so a chassis
        // with both a deleted bill and a live bill is never ambiguous, and never
        // produces more than one row in the report.
        private async Task<Dictionary<string, string>> GetLatestStockStatusByChassisAsync(IEnumerable<string?> chassisNos)
        {
            var codes = chassisNos.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
            if (codes.Count == 0) return new Dictionary<string, string>();

            var saleRows = await (
                from vsd in _context.VehicleSaleBillDetails.AsNoTracking()
                join vsh in _context.VehicleSaleBillHeaders.AsNoTracking()
                    on vsd.VehicleSaleBillId equals vsh.Id
                where codes.Contains(vsd.ChassisNo) && !vsh.IsDeleted
                select new { vsd.ChassisNo, vsh.Status, vsh.CreatedDate }
            ).ToListAsync();

            return saleRows
                .GroupBy(x => x.ChassisNo)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var latest = g.OrderByDescending(x => x.CreatedDate).First();
                        return latest.Status == "Invoiced" ? "Sold" : "Allocated";
                    });
        }
        public async Task<List<D2DReportViewModel>> GetD2DReportForExportAsync(D2DReportFilterModel filter)
        {
            try
            {
                var allMapped = await BuildD2DReportRowsAsync(filter);

                int srNo = 1;
                foreach (var row in allMapped) row.SrNo = srNo++;

                return allMapped;
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting D2D report: " + ex.Message, ex);
            }
        }

        // ═════════════════════════════════════════════════════════════════════
        // MATERIAL TRANSFER REPORT
        // ═════════════════════════════════════════════════════════════════════

        // Carries the raw joined entities through filtering/paging before any
        // C# mapping happens — same two-phase pattern used for the D2D and
        // print-quotation methods, to avoid in-query conversions EF Core
        // can't translate.
        private class MaterialTransferRawRow
        {
            public MaterialTransfer Mt { get; set; } = null!;
            public ItemMaster? Im { get; set; }
            public JobCardHeader Jh { get; set; } = null!;
            public JobCardCustomer? Jc { get; set; }
            public DealerMaster? Dm { get; set; }
            public LocationMaster? Loc { get; set; }
        }

        private IQueryable<MaterialTransferRawRow> BuildMaterialTransferFilteredQuery(MaterialTransferReportFilterModel filter)
        {
            var query =
                from mt in _context.MaterialTransfers.AsNoTracking()
                join im in _context.ItemMasters.AsNoTracking()
                    on mt.ItemId equals im.Id into imJoin
                from im in imJoin.DefaultIfEmpty()
                join jh in _context.JobCardHeaders.AsNoTracking()
                    on mt.JobId equals (int?)jh.Id
                join jc in _context.JobCardCustomers.AsNoTracking()
                    on jh.Id equals jc.JobCardHeaderId into jcJoin
                from jc in jcJoin.DefaultIfEmpty()
                join dm in _context.DealerMasters.AsNoTracking()
                    on jh.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()
                join loc in _context.LocationMasters.AsNoTracking()
                    on jh.Serviceloc equals loc.Loccode into locJoin
                from loc in locJoin.DefaultIfEmpty()
                select new MaterialTransferRawRow { Mt = mt, Im = im, Jh = jh, Jc = jc, Dm = dm, Loc = loc };

            if (HasDealerFilter(filter.DealerCode))
                query = query.Where(x => DealerList(filter.DealerCode).Contains(x.Jh.DealerCode));

            if (filter.FromDate.HasValue)
                query = query.Where(x => x.Mt.CreatedDate.Date >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                query = query.Where(x => x.Mt.CreatedDate.Date <= filter.ToDate.Value.Date);

            if (filter.JobNo.HasValue)
                query = query.Where(x => x.Jh.JobNo == filter.JobNo.Value);

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                query = query.Where(x => x.Jh.Chassisno != null && x.Jh.Chassisno.Contains(filter.ChassisNo));

            if (!string.IsNullOrWhiteSpace(filter.PartyName))
                query = query.Where(x => x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(filter.PartyName));

            if (!string.IsNullOrWhiteSpace(filter.ItemCode))
                query = query.Where(x => x.Im != null && x.Im.Itemcode == filter.ItemCode);

            // NEW — filter by Issue Type (raw numeric code; no lookup table exists
            // anywhere in the codebase to translate this to a label).
            if (filter.IssueType.HasValue)
                query = query.Where(x => x.Mt.IssueType == filter.IssueType.Value);

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                query = query.Where(x =>
                    (x.Jh.Chassisno != null && x.Jh.Chassisno.Contains(s)) ||
                    (x.Im != null && x.Im.Itemname != null && x.Im.Itemname.Contains(s)) ||
                    (x.Im != null && x.Im.Itemcode != null && x.Im.Itemcode.Contains(s)) ||
                    (x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(s)) ||
                    (x.Jh.JobNo != null && x.Jh.JobNo.ToString().Contains(s))
                );
            }

            return query;
        }

        public async Task<MaterialTransferReportPagedResponse> GetMaterialTransferReportAsync(MaterialTransferReportFilterModel filter)
        {
            try
            {
                var baseQuery = BuildMaterialTransferFilteredQuery(filter);

                var totalRecords = await baseQuery.CountAsync();

                var pagedRaw = await baseQuery
                    .OrderByDescending(x => x.Mt.CreatedDate)
                    .ThenByDescending(x => x.Mt.Id)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync();

                var data = await MapMaterialTransferRowsAsync(pagedRaw, (filter.PageIndex - 1) * filter.PageSize + 1);

                return new MaterialTransferReportPagedResponse
                {
                    Data = data,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalQuantity = data.Sum(x => x.Quantity),
                    TotalAmount = data.Sum(x => x.Amount),
                    TotalMrp = data.Sum(x => x.Mrp),
                    TotalCgstAmount = data.Sum(x => x.CgstAmount),
                    TotalSgstAmount = data.Sum(x => x.SgstAmount),
                    TotalIgstAmount = data.Sum(x => x.IgstAmount),
                    TotalGstAmount = data.Sum(x => x.TotalGstAmount)
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching material transfer report: " + ex.Message, ex);
            }
        }

        public async Task<List<MaterialTransferReportRowViewModel>> GetMaterialTransferReportForExportAsync(MaterialTransferReportFilterModel filter)
        {
            try
            {
                var baseQuery = BuildMaterialTransferFilteredQuery(filter);

                var allRaw = await baseQuery
                    .OrderByDescending(x => x.Mt.CreatedDate)
                    .ThenByDescending(x => x.Mt.Id)
                    .ToListAsync();

                return await MapMaterialTransferRowsAsync(allRaw, 1);
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting material transfer report: " + ex.Message, ex);
            }
        }

        private async Task<List<MaterialTransferReportRowViewModel>> MapMaterialTransferRowsAsync(List<MaterialTransferRawRow> rows, int startingSrNo)
        {
            if (rows.Count == 0) return new List<MaterialTransferReportRowViewModel>();

            var headerIds = rows.Select(r => r.Jh.Id).Distinct().ToList();

            var repairBillRows = await _context.RepairBillHeaders
                          .AsNoTracking()
                          .Where(r => r.JobId.HasValue && headerIds.Contains(r.JobId.Value) && r.IsDelete != true)
                          .ToListAsync();
            var repairBillLookup = repairBillRows
                .GroupBy(r => r.JobId!.Value)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedDate).First());

            var userIds = rows
                .SelectMany(r => new[] { r.Mt.CreatedBy, r.Mt.UpdatedBy })
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct()
                .ToList();

            var userLookup = await _context.AspNetUsers
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.DealerCode);

            int srNo = startingSrNo;

            return rows.Select(r =>
            {
                var rb = repairBillLookup.TryGetValue(r.Jh.Id, out var rbVal) ? rbVal : null;

                var jobCardStatus = rb != null && rb.RepairbillStatus == "Billed" ? "Closed" : "Open";

                var preparedBy = !string.IsNullOrEmpty(r.Mt.CreatedBy) && userLookup.TryGetValue(r.Mt.CreatedBy, out var createdDealer)
                    ? createdDealer : null;

                var modifiedBy = !string.IsNullOrEmpty(r.Mt.UpdatedBy) && userLookup.TryGetValue(r.Mt.UpdatedBy, out var updatedDealer)
                    ? updatedDealer : null;

                // NEW — GST % sourced from ItemMaster, amount computed as
                // ItemRate × rate%. ASSUMPTION: ItemMaster has an "Mrp"
                // property following the same naming convention as
                // Custprice/Fame2amount seen elsewhere in this codebase —
                // if the real column name differs, this line alone needs
                // correcting.
                var cgstPercent = r.Im?.Cgst ?? 0;
                var sgstPercent = r.Im?.Sgst ?? 0;
                var igstPercent = r.Im?.Igst ?? 0;
                var mrp = r.Im?.Custprice ?? 0;

                var itemRate = r.Mt.ItemRate;
                var cgstAmount = Math.Round(itemRate * cgstPercent / 100, 2);
                var sgstAmount = Math.Round(itemRate * sgstPercent / 100, 2);
                var igstAmount = Math.Round(itemRate * igstPercent / 100, 2);

                return new MaterialTransferReportRowViewModel
                {
                    SrNo = srNo++,

                    DealerCode = r.Jh.DealerCode,
                    DealerName = r.Dm != null ? r.Dm.Compname : r.Jh.DealerCode,

                    // CHANGED — was ServiceLocationCode/Name (job card's
                    // service location); now the dealer's own location,
                    // shown next to Dealer Code/Name.
                    DealerLocation = r.Dm != null ? r.Dm.City : null,

                    LocationName = r.Loc != null ? r.Loc.Locname : null,

                    DealerCity = r.Dm?.City,
                    DealerState = r.Dm?.State,

                    JobId = r.Jh.Id,
                    JobNo = r.Jh.JobNo,

                    // REMOVED: JobInvoiceNo, RegisterNo

                    ChassisNo = r.Jh.Chassisno,
                    CustomerName = r.Jc?.CustomerName,
                    CustomerMobile = r.Jc?.CustomerMobile,

                    MaterialPrefix = r.Mt.MaterialPrefix,
                    MaterialIssueNumber = (int)r.Mt.MaterialIssueNumber,
                    TransferDate = r.Mt.CreatedDate,

                    ItemCode = r.Im?.Itemcode,
                    ItemName = r.Im?.Itemname,
                    ItemDesc = r.Im?.Itemdesc,
                    Hsncode = r.Im?.Hsncode,

                    Quantity = r.Mt.Quantity,
                    ItemRate = itemRate,
                    Amount = r.Mt.Quantity * itemRate,

                    Mrp = mrp,

                    CgstPercent = cgstPercent,
                    CgstAmount = cgstAmount,
                    SgstPercent = sgstPercent,
                    SgstAmount = sgstAmount,
                    IgstPercent = igstPercent,
                    IgstAmount = igstAmount,
                    TotalGstAmount = cgstAmount + sgstAmount + igstAmount,

                    SerialNo = r.Mt.SerialNo,
                    Remarks = r.Mt.Remarks,

                    // REMOVED: ItemReceived, ValidDays

                    RackNo = r.Mt.RackNo,
                    Bin = r.Mt.Bin,

                    TechnicianId = r.Mt.Technician,
                    IssueType = r.Mt.IssueType,

                    JobCardStatus = jobCardStatus,

                    PreparedByDealerCode = preparedBy,
                    ModifiedByDealerCode = modifiedBy
                };
            }).ToList();
        }

        // ═════════════════════════════════════════════════════════════════════
        // REPAIR BILL REPORT
        // Two separate queries combined in C#, deliberately NOT one combined
        // LEFT-JOIN query — accessing d.PartItem/d.LabourMaster/d.PartWiseLabour
        // off a "d" that itself comes from a LEFT JOIN silently returned nulls
        // for GST/Part/Labour data (a known class of EF Core translation
        // limitation we've hit before in this codebase). Query A below keeps
        // RepairBillDetails as the root (proven-safe, navigation properties
        // resolve correctly); Query B is a simple NOT EXISTS check for bills
        // with zero detail lines. Combined + paginated in C#.
        // ═════════════════════════════════════════════════════════════════════

        private class RepairBillDetailRawRow
        {
            public RepairBillDetail D { get; set; } = null!;
            public RepairBillHeader Rbh { get; set; } = null!;
            public JobCardHeader? Jh { get; set; }
            public JobCardCustomer? Jc { get; set; }
            public DealerMaster? Dm { get; set; }
            public LocationMaster? Loc { get; set; }
            public JobType? Jt { get; set; }
            public ServiceHead? Sh { get; set; }
            public ServiceType? St { get; set; }
            public LedgerMaster? Cl { get; set; }
            public ItemMaster? Pi { get; set; }
            public LabourMaster? Lm { get; set; }
            public PartWiseLabourMaster? Pwl { get; set; }
        }

        private class RepairBillHeaderOnlyRawRow
        {
            public RepairBillHeader Rbh { get; set; } = null!;
            public JobCardHeader? Jh { get; set; }
            public JobCardCustomer? Jc { get; set; }
            public DealerMaster? Dm { get; set; }
            public LocationMaster? Loc { get; set; }
            public JobType? Jt { get; set; }
            public ServiceHead? Sh { get; set; }
            public ServiceType? St { get; set; }
            public LedgerMaster? Cl { get; set; }
        }


        private IQueryable<RepairBillDetailRawRow> BuildRepairBillDetailQuery(RepairBillReportFilterModel filter)
        {
            var query =
                from d in _context.RepairBillDetails.AsNoTracking()
                where d.RepairBillId.HasValue
                join rbh in _context.RepairBillHeaders.AsNoTracking()
                    on d.RepairBillId!.Value equals rbh.Id
                join jh in _context.JobCardHeaders.AsNoTracking()
                    on rbh.JobId equals jh.Id into jhJoin
                from jh in jhJoin.DefaultIfEmpty()
                join jc in _context.JobCardCustomers.AsNoTracking()
                    on jh.Id equals jc.JobCardHeaderId into jcJoin
                from jc in jcJoin.DefaultIfEmpty()
                join dm in _context.DealerMasters.AsNoTracking()
                    on rbh.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()
                join loc in _context.LocationMasters.AsNoTracking()
                    on jh.Serviceloc equals loc.Loccode into locJoin
                from loc in locJoin.DefaultIfEmpty()
                join jt in _context.JobTypes.AsNoTracking()
                    on jh.Jobtype equals jt.Id into jtJoin
                from jt in jtJoin.DefaultIfEmpty()
                join sh in _context.ServiceHeads.AsNoTracking()
                    on jh.Servicehead equals sh.Id into shJoin
                from sh in shJoin.DefaultIfEmpty()
                join st in _context.ServiceTypes.AsNoTracking()
                    on jh.Servicetype equals st.Id into stJoin
                from st in stJoin.DefaultIfEmpty()
                join cl in _context.LedgerMasters.AsNoTracking()
                    on rbh.CustomerLedgerId equals cl.Id into clJoin
                from cl in clJoin.DefaultIfEmpty()
                select new RepairBillDetailRawRow
                {
                    D = d,
                    Rbh = rbh,
                    Jh = jh,
                    Jc = jc,
                    Dm = dm,
                    Loc = loc,
                    Jt = jt,
                    Sh = sh,
                    St = st,
                    Cl = cl,
                    Pi = d.PartItem,
                    Lm = d.LabourMaster,
                    Pwl = d.PartWiseLabour
                };

            if (HasDealerFilter(filter.DealerCode))
                query = query.Where(x => DealerList(filter.DealerCode).Contains(x.Rbh.DealerCode));

            if (filter.FromDate.HasValue)
                query = query.Where(x => x.Rbh.CreatedDate.HasValue && x.Rbh.CreatedDate.Value.Date >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                query = query.Where(x => x.Rbh.CreatedDate.HasValue && x.Rbh.CreatedDate.Value.Date <= filter.ToDate.Value.Date);

            if (filter.BillNo.HasValue)
                query = query.Where(x => x.Rbh.BillNo == filter.BillNo.Value);

            if (filter.JobNo.HasValue)
                query = query.Where(x => x.Jh != null && x.Jh.JobNo == filter.JobNo.Value);

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                query = query.Where(x => x.Jc != null && x.Jc.ChassisNo != null && x.Jc.ChassisNo.Contains(filter.ChassisNo));

            if (!string.IsNullOrWhiteSpace(filter.PartCode))
                query = query.Where(x => x.Pi != null && x.Pi.Itemcode != null && x.Pi.Itemcode.Contains(filter.PartCode));

            if (!string.IsNullOrWhiteSpace(filter.LabourCode))
                query = query.Where(x =>
                    (x.Lm != null && x.Lm.LabourCode != null && x.Lm.LabourCode.Contains(filter.LabourCode)) ||
                    (x.Pwl != null && x.Pwl.LabourCode != null && x.Pwl.LabourCode.Contains(filter.LabourCode)));

            if (!string.IsNullOrWhiteSpace(filter.JobStatus))
            {
                bool wantClosed = filter.JobStatus.Equals("Closed", StringComparison.OrdinalIgnoreCase);
                query = wantClosed
                    ? query.Where(x => x.Rbh.RepairbillStatus == "Billed")
                    : query.Where(x => x.Rbh.RepairbillStatus != "Billed");
            }

            if (!string.IsNullOrWhiteSpace(filter.PartyName))
            {
                query = query.Where(x =>
                    (x.Jh != null && x.Jh.Jobtype == 1 && x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(filter.PartyName)) ||
                    ((x.Jh == null || x.Jh.Jobtype != 1) && x.Cl != null && x.Cl.LedgerName != null && x.Cl.LedgerName.Contains(filter.PartyName))
                );
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                query = query.Where(x =>
                    (x.Jc != null && x.Jc.ChassisNo != null && x.Jc.ChassisNo.Contains(s)) ||
                    (x.Rbh.BillNo.ToString().Contains(s)) ||
                    (x.Jh != null && x.Jh.JobNo != null && x.Jh.JobNo.ToString().Contains(s)) ||
                    (x.Pi != null && x.Pi.Itemcode != null && x.Pi.Itemcode.Contains(s)) ||
                    (x.Lm != null && x.Lm.LabourCode != null && x.Lm.LabourCode.Contains(s)) ||
                    (x.Pwl != null && x.Pwl.LabourCode != null && x.Pwl.LabourCode.Contains(s)) ||
                    (x.Cl != null && x.Cl.LedgerName != null && x.Cl.LedgerName.Contains(s)) ||
                    (x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(s))
                );
            }

            return query;
        }


        private IQueryable<RepairBillHeaderOnlyRawRow> BuildRepairBillHeaderOnlyQuery(RepairBillReportFilterModel filter)
        {
            bool hasDetailFilter = !string.IsNullOrWhiteSpace(filter.PartCode) || !string.IsNullOrWhiteSpace(filter.LabourCode);

            if (hasDetailFilter)
                return Enumerable.Empty<RepairBillHeaderOnlyRawRow>().AsQueryable();

            var query =
                from rbh in _context.RepairBillHeaders.AsNoTracking()
                where !_context.RepairBillDetails.Any(d => d.RepairBillId == rbh.Id)
                join jh in _context.JobCardHeaders.AsNoTracking()
                    on rbh.JobId equals jh.Id into jhJoin
                from jh in jhJoin.DefaultIfEmpty()
                join jc in _context.JobCardCustomers.AsNoTracking()
                    on jh.Id equals jc.JobCardHeaderId into jcJoin
                from jc in jcJoin.DefaultIfEmpty()
                join dm in _context.DealerMasters.AsNoTracking()
                    on rbh.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()
                join loc in _context.LocationMasters.AsNoTracking()
                    on jh.Serviceloc equals loc.Loccode into locJoin
                from loc in locJoin.DefaultIfEmpty()
                join jt in _context.JobTypes.AsNoTracking()
                    on jh.Jobtype equals jt.Id into jtJoin
                from jt in jtJoin.DefaultIfEmpty()
                join sh in _context.ServiceHeads.AsNoTracking()
                    on jh.Servicehead equals sh.Id into shJoin
                from sh in shJoin.DefaultIfEmpty()
                join st in _context.ServiceTypes.AsNoTracking()
                    on jh.Servicetype equals st.Id into stJoin
                from st in stJoin.DefaultIfEmpty()
                join cl in _context.LedgerMasters.AsNoTracking()
                    on rbh.CustomerLedgerId equals cl.Id into clJoin
                from cl in clJoin.DefaultIfEmpty()
                select new RepairBillHeaderOnlyRawRow
                {
                    Rbh = rbh,
                    Jh = jh,
                    Jc = jc,
                    Dm = dm,
                    Loc = loc,
                    Jt = jt,
                    Sh = sh,
                    St = st,
                    Cl = cl
                };

            if (HasDealerFilter(filter.DealerCode))
                query = query.Where(x => DealerList(filter.DealerCode).Contains(x.Rbh.DealerCode));

            if (filter.FromDate.HasValue)
                query = query.Where(x => x.Rbh.CreatedDate.HasValue && x.Rbh.CreatedDate.Value.Date >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                query = query.Where(x => x.Rbh.CreatedDate.HasValue && x.Rbh.CreatedDate.Value.Date <= filter.ToDate.Value.Date);

            if (filter.BillNo.HasValue)
                query = query.Where(x => x.Rbh.BillNo == filter.BillNo.Value);

            if (filter.JobNo.HasValue)
                query = query.Where(x => x.Jh != null && x.Jh.JobNo == filter.JobNo.Value);

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                query = query.Where(x => x.Jc != null && x.Jc.ChassisNo != null && x.Jc.ChassisNo.Contains(filter.ChassisNo));

            if (!string.IsNullOrWhiteSpace(filter.JobStatus))
            {
                bool wantClosed = filter.JobStatus.Equals("Closed", StringComparison.OrdinalIgnoreCase);
                query = wantClosed
                    ? query.Where(x => x.Rbh.RepairbillStatus == "Billed")
                    : query.Where(x => x.Rbh.RepairbillStatus != "Billed");
            }

            if (!string.IsNullOrWhiteSpace(filter.PartyName))
            {
                query = query.Where(x =>
                    (x.Jh != null && x.Jh.Jobtype == 1 && x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(filter.PartyName)) ||
                    ((x.Jh == null || x.Jh.Jobtype != 1) && x.Cl != null && x.Cl.LedgerName != null && x.Cl.LedgerName.Contains(filter.PartyName))
                );
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                query = query.Where(x =>
                    (x.Jc != null && x.Jc.ChassisNo != null && x.Jc.ChassisNo.Contains(s)) ||
                    (x.Rbh.BillNo.ToString().Contains(s)) ||
                    (x.Jh != null && x.Jh.JobNo != null && x.Jh.JobNo.ToString().Contains(s)) ||
                    (x.Cl != null && x.Cl.LedgerName != null && x.Cl.LedgerName.Contains(s)) ||
                    (x.Jc != null && x.Jc.CustomerName != null && x.Jc.CustomerName.Contains(s))
                );
            }

            return query;
        }

        public async Task<RepairBillReportPagedResponse> GetRepairBillReportAsync(RepairBillReportFilterModel filter)
        {
            try
            {
                var detailRaw = await BuildRepairBillDetailQuery(filter).ToListAsync();
                var headerOnlyRaw = await BuildRepairBillHeaderOnlyQuery(filter).ToListAsync();

                var combined = MapRepairBillDetailRows(detailRaw)
                    .Concat(MapRepairBillHeaderOnlyRows(headerOnlyRaw))
                    .OrderByDescending(x => x.RepairBillDate)
                    .ThenByDescending(x => x.RepairBillId)
                    .ToList();

                var totalRecords = combined.Count;

                var paged = combined
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                foreach (var row in paged) row.SrNo = srNo++;

                var distinctBills = paged
                    .GroupBy(x => x.RepairBillId)
                    .Select(g => g.First())
                    .ToList();

                return new RepairBillReportPagedResponse
                {
                    Data = paged,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalItemRate = paged.Sum(x => x.ItemRate),
                    TotalLabourRate = paged.Sum(x => x.LabourRateRaw),
                    TotalCgstAmount = paged.Sum(x => x.CgstAmount),
                    TotalSgstAmount = paged.Sum(x => x.SgstAmount),
                    TotalIgstAmount = paged.Sum(x => x.IgstAmount),
                    TotalGstAmount = paged.Sum(x => x.TotalGstAmount),
                    TotalDiscount = paged.Sum(x => x.Discount),
                    TotalBillTaxableAmount = distinctBills.Sum(x => x.BillTotalTaxableAmount),
                    TotalBillDiscount = distinctBills.Sum(x => x.BillTotalDiscount),
                    TotalBillNetAmount = distinctBills.Sum(x => x.BillTotalNetAmount),
                    TotalBillAmountReceived = distinctBills.Sum(x => x.BillAmountReceived),
                    TotalBillBalanceAmount = distinctBills.Sum(x => x.BillBalanceAmount)
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching repair bill report: " + ex.Message, ex);
            }
        }

        public async Task<List<RepairBillReportRowViewModel>> GetRepairBillReportForExportAsync(RepairBillReportFilterModel filter)
        {
            try
            {
                var detailRaw = await BuildRepairBillDetailQuery(filter).ToListAsync();
                var headerOnlyRaw = await BuildRepairBillHeaderOnlyQuery(filter).ToListAsync();

                var combined = MapRepairBillDetailRows(detailRaw)
                    .Concat(MapRepairBillHeaderOnlyRows(headerOnlyRaw))
                    .OrderByDescending(x => x.RepairBillDate)
                    .ThenByDescending(x => x.RepairBillId)
                    .ToList();

                int srNo = 1;
                foreach (var row in combined) row.SrNo = srNo++;

                return combined;
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting repair bill report: " + ex.Message, ex);
            }
        }

        private List<RepairBillReportRowViewModel> MapRepairBillDetailRows(List<RepairBillDetailRawRow> rows)
        {
            decimal Round2(decimal v) => Math.Round(v, 2);

            return rows.Select(r =>
            {
                var isPdi = r.Jh != null && r.Jh.Jobtype == 1;
                var customerName = isPdi ? r.Jc?.CustomerName : r.Cl?.LedgerName;
                var customerMobile = isPdi ? r.Jc?.CustomerMobile : r.Cl?.MobileNumber;

                var billTaxable = r.Rbh.TotalTaxableAmount ?? 0;
                var billDiscount = r.Rbh.TotalDiscount ?? 0;
                var billNet = r.Rbh.TotalNetAmount ?? 0;
                var billReceived = r.Rbh.AmountReceived ?? 0;
                var billBalance = billNet - billReceived;

                // CHANGED — Part and Labour are no longer treated as mutually
                // exclusive. A single detail row can legitimately have BOTH a
                // linked part AND a linked labour master (e.g. "replace X" =
                // part cost + install labour recorded on one line). Each side is
                // now detected independently instead of an either/or switch, so
                // neither side's rate/code/GST is silently dropped when both apply.
                bool hasPart = r.D.PartItemId.HasValue && r.D.PartItemId.Value > 0;
                bool hasLabour = r.D.LabourMasterId.HasValue && r.D.LabourMasterId.Value > 0;

                // Legacy fallback — only when NEITHER FK is populated (manually
                // entered row, never linked to a master record). ItemType is a
                // single string and can't express "both", so this path only ever
                // resolves to one side, same as the original behavior.
                if (!hasPart && !hasLabour)
                {
                    if (string.Equals(r.D.ItemType, "Part", StringComparison.OrdinalIgnoreCase))
                        hasPart = true;
                    else
                        hasLabour = true;
                }

                // ── Part side ──
                decimal itemRateForRow = hasPart ? (r.D.PartRate ?? 0) : 0;
                decimal partDiscount = hasPart ? (r.D.PartDiscount ?? 0) : 0;
                string? partCode = hasPart ? r.Pi?.Itemcode : null;
                string? partDesc = hasPart ? r.Pi?.Itemdesc : null;
                decimal partCgstPercent = hasPart ? (r.Pi?.Cgst ?? 0) : 0;
                decimal partSgstPercent = hasPart ? (r.Pi?.Sgst ?? 0) : 0;
                decimal partIgstPercent = hasPart ? (r.Pi?.Igst ?? 0) : 0;

                // ── Labour side ──
                decimal labourRateForRow = hasLabour ? (r.D.LabourRate ?? 0) : 0;
                decimal labourDiscount = hasLabour ? (r.D.LabourDiscount ?? 0) : 0;
                string? labourCode = hasLabour ? (r.Lm?.LabourCode ?? r.Pwl?.LabourCode) : null;
                string? labourDesc = hasLabour ? (r.Lm?.LabourDescription ?? r.Pwl?.LabourName) : null;
                decimal labourCgstPercent = hasLabour ? (r.Lm?.Cgst ?? r.Pwl?.Cgst ?? 0) : 0;
                decimal labourSgstPercent = hasLabour ? (r.Lm?.Sgst ?? r.Pwl?.Sgst ?? 0) : 0;
                decimal labourIgstPercent = hasLabour ? (r.Lm?.Igst ?? r.Pwl?.Igst ?? 0) : 0;

                // GST amounts computed per-side against each side's own rate/%,
                // then summed — correct even when the two sides carry different
                // tax rates (goods vs. services commonly differ).
                var cgstAmount = Round2(itemRateForRow * partCgstPercent / 100)
                                + Round2(labourRateForRow * labourCgstPercent / 100);
                var sgstAmount = Round2(itemRateForRow * partSgstPercent / 100)
                                + Round2(labourRateForRow * labourSgstPercent / 100);
                var igstAmount = Round2(itemRateForRow * partIgstPercent / 100)
                                + Round2(labourRateForRow * labourIgstPercent / 100);

                // Display % columns: unambiguous when only one side applies; when
                // BOTH apply and the two rates genuinely differ, there's no single
                // correct number for one column — shown here as the part's rate
                // (ASSUMPTION — flag if you'd rather see the labour rate, or blank,
                // in that mixed case; the underlying Amount columns are correct
                // either way since they're computed per-side, not from this %).
                decimal cgstPercent = hasPart ? partCgstPercent : labourCgstPercent;
                decimal sgstPercent = hasPart ? partSgstPercent : labourSgstPercent;
                decimal igstPercent = hasPart ? partIgstPercent : labourIgstPercent;

                // Discount: single output column, so combine both sides when both
                // apply (matches how the other combined totals already work).
                decimal discount = partDiscount + labourDiscount;

                // Part Code / Part Code Description: show real part data whenever
                // a part exists on this row. Only reuse these columns for labour
                // info (per the earlier "don't add a new column" request) when
                // there's NO part on the row at all — so a genuine part's code
                // is never overwritten by labour info just because labour is
                // also present.
                if (!hasPart && hasLabour)
                {
                    partCode = labourCode;
                    partDesc = labourDesc;
                }

                return new RepairBillReportRowViewModel
                {
                    RepairBillDetailId = r.D.Id,
                    RepairBillId = r.Rbh.Id,

                    DealerCode = r.Rbh.DealerCode,
                    DealerName = r.Dm != null ? r.Dm.Compname : r.Rbh.DealerCode,
                    DealerLocation = r.Loc != null ? r.Loc.Locname : r.Jh?.Serviceloc,
                    City = r.Dm?.City,
                    State = r.Dm?.State,

                    JobDate = r.Jh != null && r.Jh.JobinDate.HasValue
                        ? r.Jh.JobinDate.Value.ToDateTime(TimeOnly.MinValue) : null,
                    JobNo = r.Jh?.JobNo,
                    JobType = r.Jt?.JobTypeName,
                    ServiceHead = r.Sh?.ServiceHeadName,
                    ServiceType = r.St?.ServiceTypeName,

                    CustomerName = customerName,
                    CustomerMobile = customerMobile,
                    ChassisNo = r.Jc?.ChassisNo,
                    ModelDetails = r.Jc?.ModelName,

                    JobStatus = r.Rbh.RepairbillStatus == "Billed" ? "Closed" : "Open",

                    RepairBillNo = (r.Rbh.Prefix ?? "") + r.Rbh.BillNo,
                    RepairBillDate = r.Rbh.CreatedDate,

                    PartCode = partCode,
                    PartCodeDescription = partDesc,

                    IssueType = r.D.IssutypeId,

                    ItemRate = itemRateForRow,
                    LabourRateRaw = labourRateForRow,

                    CgstPercent = cgstPercent,
                    CgstAmount = cgstAmount,
                    SgstPercent = sgstPercent,
                    SgstAmount = sgstAmount,
                    IgstPercent = igstPercent,
                    IgstAmount = igstAmount,
                    TotalGstAmount = cgstAmount + sgstAmount + igstAmount,

                    Discount = discount,
                    DiscountType = r.D.DiscountType,

                    LabourCode = labourCode,
                    LabourDescription = labourDesc,

                    TechnicianName = r.Jh?.Technician,

                    ItemType = r.D.ItemType,

                    BillTotalTaxableAmount = billTaxable,
                    BillTotalDiscount = billDiscount,
                    BillTotalNetAmount = billNet,
                    BillAmountReceived = billReceived,
                    BillBalanceAmount = billBalance
                };
            }).ToList();
        }


        private List<RepairBillReportRowViewModel> MapRepairBillHeaderOnlyRows(List<RepairBillHeaderOnlyRawRow> rows)
        {
            return rows.Select(r =>
            {
                var isPdi = r.Jh != null && r.Jh.Jobtype == 1;
                var customerName = isPdi ? r.Jc?.CustomerName : r.Cl?.LedgerName;
                var customerMobile = isPdi ? r.Jc?.CustomerMobile : r.Cl?.MobileNumber;

                var billTaxable = r.Rbh.TotalTaxableAmount ?? 0;
                var billDiscount = r.Rbh.TotalDiscount ?? 0;
                var billNet = r.Rbh.TotalNetAmount ?? 0;
                var billReceived = r.Rbh.AmountReceived ?? 0;
                var billBalance = billNet - billReceived;

                return new RepairBillReportRowViewModel
                {
                    RepairBillDetailId = 0,
                    RepairBillId = r.Rbh.Id,

                    DealerCode = r.Rbh.DealerCode,
                    DealerName = r.Dm != null ? r.Dm.Compname : r.Rbh.DealerCode,
                    DealerLocation = r.Loc != null ? r.Loc.Locname : r.Jh?.Serviceloc,
                    City = r.Dm?.City,
                    State = r.Dm?.State,

                    JobDate = r.Jh != null && r.Jh.JobinDate.HasValue
                        ? r.Jh.JobinDate.Value.ToDateTime(TimeOnly.MinValue) : null,
                    JobNo = r.Jh?.JobNo,
                    JobType = r.Jt?.JobTypeName,
                    ServiceHead = r.Sh?.ServiceHeadName,
                    ServiceType = r.St?.ServiceTypeName,

                    CustomerName = customerName,
                    CustomerMobile = customerMobile,
                    ChassisNo = r.Jc?.ChassisNo,
                    ModelDetails = r.Jc?.ModelName,

                    JobStatus = r.Rbh.RepairbillStatus == "Billed" ? "Closed" : "Open",

                    RepairBillNo = (r.Rbh.Prefix ?? "") + r.Rbh.BillNo,
                    RepairBillDate = r.Rbh.CreatedDate,

                    PartCode = null,
                    PartCodeDescription = null,
                    IssueType = null,
                    ItemRate = 0,
                    LabourRateRaw = 0,
                    CgstPercent = 0,
                    CgstAmount = 0,
                    SgstPercent = 0,
                    SgstAmount = 0,
                    IgstPercent = 0,
                    IgstAmount = 0,
                    TotalGstAmount = 0,
                    Discount = 0,
                    DiscountType = null,
                    LabourCode = null,
                    LabourDescription = null,

                    TechnicianName = r.Jh?.Technician,
                    ItemType = null,

                    BillTotalTaxableAmount = billTaxable,
                    BillTotalDiscount = billDiscount,
                    BillTotalNetAmount = billNet,
                    BillAmountReceived = billReceived,
                    BillBalanceAmount = billBalance
                };
            }).ToList();
        }

        // ═════════════════════════════════════════════════════════════════════
        // COMPARISON REPORT — Performa vs Sale Bill, derived entirely from
        // ═════════════════════════════════════════════════════════════════════

        private class ComparisonRawRow
        {
            public string ChassisNo { get; set; } = null!;
            public VehicleSaleBillHeader Header { get; set; } = null!;
            public DealerMaster? Dm { get; set; }
            public LocationMaster? Loc { get; set; }
            public LedgerMaster? Lm { get; set; }
        }

        private async Task<List<ComparisonRawRow>> BuildComparisonRawRowsAsync(ComparisonReportFilterModel filter)
        {
            var query =
                from d in _context.VehicleSaleBillDetails.AsNoTracking()
                join h in _context.VehicleSaleBillHeaders.AsNoTracking()
                    on d.VehicleSaleBillId equals h.Id
                where !h.IsDeleted && (h.BillType == 1 || h.BillType == 2)
                join dm in _context.DealerMasters.AsNoTracking()
                    on h.DealerCode equals dm.Dealercode into dmJoin
                from dm in dmJoin.DefaultIfEmpty()
                join loc in _context.LocationMasters.AsNoTracking()
                    on h.Location equals loc.Loccode into locJoin
                from loc in locJoin.DefaultIfEmpty()
                join lm in _context.LedgerMasters.AsNoTracking()
                    on h.LedgerId equals lm.Id into lmJoin
                from lm in lmJoin.DefaultIfEmpty()
                select new ComparisonRawRow
                {
                    ChassisNo = d.ChassisNo,
                    Header = h,
                    Dm = dm,
                    Loc = loc,
                    Lm = lm
                };

            if (HasDealerFilter(filter.DealerCode))
                query = query.Where(x => DealerList(filter.DealerCode).Contains(x.Header.DealerCode));

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                query = query.Where(x => x.ChassisNo.Contains(filter.ChassisNo));

            if (!string.IsNullOrWhiteSpace(filter.CustomerName))
                query = query.Where(x => x.Header.CustomerName != null && x.Header.CustomerName.Contains(filter.CustomerName));

            return await query.ToListAsync();
        }

        public async Task<ComparisonReportPagedResponse> GetComparisonReportAsync(ComparisonReportFilterModel filter)
        {
            try
            {
                var data = await BuildComparisonRowsAsync(filter);

                var totalRecords = data.Count;

                var paged = data
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                foreach (var row in paged) row.SrNo = srNo++;

                return new ComparisonReportPagedResponse
                {
                    Data = paged,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize,
                    TotalWithPerforma = data.Count(x => x.IsPerformaCreated),
                    TotalSaleBillCreated = data.Count(x => x.IsSaleBillCreated)
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching comparison report: " + ex.Message, ex);
            }
        }

        public async Task<List<ComparisonReportRowViewModel>> GetComparisonReportForExportAsync(ComparisonReportFilterModel filter)
        {
            try
            {
                var data = await BuildComparisonRowsAsync(filter);

                int srNo = 1;
                foreach (var row in data) row.SrNo = srNo++;

                return data;
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting comparison report: " + ex.Message, ex);
            }
        }
        private async Task<List<ComparisonReportRowViewModel>> BuildComparisonRowsAsync(ComparisonReportFilterModel filter)
        {
            var rawRows = await BuildComparisonRawRowsAsync(filter);

            var grouped = rawRows
                .Where(x => !string.IsNullOrWhiteSpace(x.ChassisNo))
                .GroupBy(x => x.ChassisNo)
                .Select(g =>
                {
                    var performa = g.Where(x => x.Header.BillType == 1)
                                     .OrderByDescending(x => x.Header.CreatedDate)
                                     .FirstOrDefault();

                    var saleBill = g.Where(x => x.Header.BillType == 2)
                                     .OrderByDescending(x => x.Header.CreatedDate)
                                     .FirstOrDefault();

                    // Prefer the Sale Bill row for display fields (dealer/customer/etc.);
                    // fall back to the Performa row if no Sale Bill exists yet.
                    var primary = saleBill ?? performa!;

                    return new
                    {
                        ChassisNo = g.Key,
                        Performa = performa,
                        SaleBill = saleBill,
                        Primary = primary
                    };
                })
                .ToList();

            // Date range filters apply against whichever row is "current" for that
            // deal (Sale Bill date if it exists, else the Performa date), so a
            // Performa-only deal isn't silently dropped just because its Performa
            // date falls outside a range meant for the invoice date.
            if (filter.FromDate.HasValue)
                grouped = grouped.Where(x => x.Primary.Header.SaleDate.Date >= filter.FromDate.Value.Date).ToList();

            if (filter.ToDate.HasValue)
                grouped = grouped.Where(x => x.Primary.Header.SaleDate.Date <= filter.ToDate.Value.Date).ToList();

            if (filter.PerformaCreated.HasValue)
                grouped = filter.PerformaCreated.Value
                    ? grouped.Where(x => x.Performa != null).ToList()
                    : grouped.Where(x => x.Performa == null).ToList();

            var mapped = grouped.Select(x => new ComparisonReportRowViewModel
            {
                VehicleSaleBillId = x.Primary.Header.Id,

                DealerCode = x.Primary.Header.DealerCode,
                DealerName = x.Primary.Dm != null ? x.Primary.Dm.Compname : x.Primary.Header.DealerCode,
                DealerLocation = x.Primary.Loc != null ? x.Primary.Loc.Locname : x.Primary.Header.Location,
                City = x.Primary.Dm?.City,
                State = x.Primary.Dm?.State,

                CustomerName = x.Primary.Header.CustomerName,
                CustomerMobile = x.Primary.Lm?.MobileNumber,
                ChassisNo = x.ChassisNo,

                IsPerformaCreated = x.Performa != null,
                PerformaCreatedDate = x.Performa?.Header.SaleDate,

                IsSaleBillCreated = x.SaleBill != null,
                SaleBillCreatedDate = x.SaleBill?.Header.SaleDate
            }).ToList();

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim().ToLower();
                mapped = mapped.Where(x =>
                    (x.ChassisNo ?? "").ToLower().Contains(s) ||
                    (x.CustomerName ?? "").ToLower().Contains(s) ||
                    (x.DealerCode ?? "").ToLower().Contains(s) ||
                    (x.DealerName ?? "").ToLower().Contains(s)
                ).ToList();
            }

            return mapped
                .OrderByDescending(x => x.SaleBillCreatedDate ?? x.PerformaCreatedDate)
                .ToList();
        }

        //async Task<IEnumerable<object>> IReportRepo.GetPartsStockDetailsByDealer(int groupId, DateTime fromDate, DateTime toDate, string? dealerCode)
        //{
        //    var aggregatedTaxes = _context.AggregateTaxCodes
        //        .GroupBy(at => at.AtaxCode)
        //        .Select(g => new
        //        {
        //            AtaxCode = g.Key,
        //            TotalTaxRate = g.Sum(x => x.TaxRate)
        //        });

        //    var data = await (
        //        from pi in _context.PartsInventories
        //        join im in _context.ItemMasters
        //            on pi.ItemCode equals im.Itemcode

        //        join lm in _context.LocationMasters
        //            on pi.DealerLocation equals lm.Loccode

        //        join h in _context.HsnwiseTaxCodes
        //            on im.Hsncode equals h.Hsncode into hsnTaxGroup
        //        from h in hsnTaxGroup
        //        .Where(x => x.EffectiveDate <= DateTime.Now)
        //        .OrderByDescending(x => x.EffectiveDate)
        //        .Take(1)
        //        .DefaultIfEmpty()

        //        join at in aggregatedTaxes
        //            on h.AtaxCode equals at.AtaxCode into aggregateTaxGroup
        //        from at in aggregateTaxGroup.DefaultIfEmpty()

        //        where (string.IsNullOrEmpty(dealerCode) || pi.VendorCode == dealerCode)
        //              && pi.FinalStockFlag == "Y"
        //              && pi.TransDate >= DateOnly.FromDateTime(fromDate)
        //              && pi.TransDate <= DateOnly.FromDateTime(toDate.Date)
        //        select new
        //        {
        //            im.Itemtype,
        //            im.Itemname,
        //            im.Itemcode,
        //            im.Itemdesc,
        //            im.Hsncode,
        //            im.Dlrprice,
        //            im.Custprice,
        //            im.Igst,
        //            im.Grpidno,

        //}

        async Task<IEnumerable<object>> IReportRepo.GetPartsStockDetailsByDealer(
            int groupId,
            DateTime fromDate,
            DateTime toDate,
            string? dealerCode,
            string? locationCode,
            string? locationDealerCode)
        {
            var aggregatedTaxes = _context.AggregateTaxCodes
                .GroupBy(at => at.AtaxCode)
                .Select(g => new
                {
                    AtaxCode = g.Key,
                    TotalTaxRate = (decimal?)g.Sum(x => x.TaxRate)
                });

            // 29.12.2026 Sale Qty = sales minus parts returned by a deleted / reduced Counter Bill (TI, Potype COUNTERBILL),
            // so a deleted Counter Bill no longer shows as a sale
            var saleCounts = _context.PartsInventories
                .Where(x =>
                x.TransDate >= DateOnly.FromDateTime(fromDate) &&
                x.TransDate <= DateOnly.FromDateTime(toDate) &&
                (x.TransType == "S" || (x.TransType == "TI" && x.Potype == "COUNTERBILL")))
                .GroupBy(x => new
                {
                    x.VendorCode,
                    x.DealerLocation,
                    x.ItemCode
                })
                .Select(g => new
                {
                    VendorCode = g.Key.VendorCode,
                    DealerLocation = g.Key.DealerLocation,
                    ItemCode = g.Key.ItemCode,
                    SaleQty = (int?)g.Sum(x => x.TransType == "S" ? x.BatchTransQty : -x.BatchTransQty)
                });

            var partsInwardCounts = _context.PartsInwards
                .Where(x =>
                    x.InvoiceDate >= fromDate.Date &&
                    x.InvoiceDate <= toDate.Date)
                .GroupBy(x => new
                {
                    DealerCode = x.DealerCode ?? "",
                    LocCode = x.LocCode ?? "",
                    PartNo = x.PartNo ?? ""
                })
                .Select(g => new
                {
                    g.Key.DealerCode,
                    g.Key.LocCode,
                    g.Key.PartNo,
                    InwardQty = (int?)g.Sum(x => x.ItemQty)
                });

            var localPurchaseCounts = _context.PartsInventories
                .Where(x =>
                    x.TransDate >= DateOnly.FromDateTime(fromDate) &&
                    x.TransDate <= DateOnly.FromDateTime(toDate) &&
                    x.TransType == "P" &&
                    x.Potype == "LOCAL")
                .GroupBy(x => new
                {
                    x.VendorCode,
                    x.DealerLocation,
                    x.ItemCode
                })
                .Select(g => new
                {
                    VendorCode = g.Key.VendorCode,
                    DealerLocation = g.Key.DealerLocation,
                    ItemCode = g.Key.ItemCode,
                    LocalPurchaseQty = (int?)g.Sum(x => x.BatchTransQty)
                });

            var d2dIncomingCounts = _context.PartsInventories
                .Where(x =>
                    x.TransDate >= DateOnly.FromDateTime(fromDate) &&
                    x.TransDate <= DateOnly.FromDateTime(toDate) &&
                    x.TransType == "TI" &&
                    x.Potype == "D2D-TARGET")
                .GroupBy(x => new
                {
                    x.VendorCode,
                    x.DealerLocation,
                    x.ItemCode
                })
                .Select(g => new
                {
                    VendorCode = g.Key.VendorCode,
                    DealerLocation = g.Key.DealerLocation,
                    ItemCode = g.Key.ItemCode,
                    D2DIncomingQty = (int?)g.Sum(x => x.BatchTransQty)
                });

            var d2dOutgoingCounts = _context.PartsInventories
                .Where(x =>
                    x.TransDate >= DateOnly.FromDateTime(fromDate) &&
                    x.TransDate <= DateOnly.FromDateTime(toDate) &&
                    x.TransType == "TO" &&
                    x.Potype == "D2D-SOURCE")
                .GroupBy(x => new
                {
                    x.VendorCode,
                    x.DealerLocation,
                    x.ItemCode
                })
                .Select(g => new
                {
                    VendorCode = g.Key.VendorCode,
                    DealerLocation = g.Key.DealerLocation,
                    ItemCode = g.Key.ItemCode,
                    D2DOutgoingQty = (int?)g.Sum(x => x.BatchTransQty)
                });

            // 29.12.2026 Counter Bill returns are taken off Sale Qty above, not added here as a purchase
            var reversedCounts = _context.PartsInventories
                .Where(x =>
                    x.TransDate >= DateOnly.FromDateTime(fromDate) &&
                    x.TransDate <= DateOnly.FromDateTime(toDate) &&
                    x.TransType == "SD")
                .GroupBy(x => new
                {
                    VendorCode = x.VendorCode ?? "",
                    DealerLocation = x.DealerLocation ?? "",
                    ItemCode = x.ItemCode ?? ""
                })
                .Select(g => new
                {
                    g.Key.VendorCode,
                    g.Key.DealerLocation,
                    g.Key.ItemCode,
                    ReversedQty = (int?)g.Sum(x => x.BatchTransQty)
                });

            // NEW — Stock Adjustment, sourced from PartsInventory per request. No
            // dedicated "adjustment" TransType exists in PartInventoryRepo.UpdateStock
            // (only P/S/TI/TO/PI/SD are recognized), so this uses "TI" (Touch point
            // inward) and "TO" (Touch point out) — the two types representing internal
            // stock movement/correction rather than a Purchase, Sale, Return, or
            // Sale-deletion-reversal. TI adds, TO subtracts, matching the exact sign
            // convention UpdateStock's own switch statement already uses, so this
            // stays consistent with how closing quantity is calculated elsewhere.
            //
            // ASSUMPTION — flag if "Stock Adjustment" actually means something else
            // in your process (e.g. a manual correction from a different table not
            // shown here); the TransType filter below is the one line to change.
            var stockAdjustmentCounts =
           from pa in _context.PartStockAdjustments
           join pd in _context.PartStockAdjustmentDetails
           on pa.Id equals pd.AdjustmentId
           where pa.AdjustmentDate >= fromDate
           && pa.AdjustmentDate <= toDate
           && (pa.Remarks == null || pa.Remarks != "OPENING BALANCE")
           group pd by new
           {
               VendorCode = pa.DealerCode,
               DealerLocation = pa.LocationCode,
               ItemCode = pd.PartNo
           }
          into g
           select new
           {
               g.Key.VendorCode,
               g.Key.DealerLocation,
               g.Key.ItemCode,
               AdjustmentQty = (int?)g.OrderByDescending(x => x.Id)
                 .Select(x => x.UpQuantityStg)
                 .FirstOrDefault()
           };

            var openingCounts =
            from pa in _context.PartStockAdjustments
            join pd in _context.PartStockAdjustmentDetails on pa.Id equals pd.AdjustmentId
            where pa.Remarks == "OPENING BALANCE"
            group pd by new
            {
                VendorCode = pa.DealerCode,
                DealerLocation = pa.LocationCode,
                ItemCode = pd.PartNo
            } into g
            select new
            {
                g.Key.VendorCode,
                g.Key.DealerLocation,
                g.Key.ItemCode,
                OpeningQty = (int?)g.Sum(x => x.UpQuantityStg)
            };

            try
            {
                var data = await (
                        from pi in _context.PartsInventories

                        join im in _context.ItemMasters
                            on pi.ItemCode equals im.Itemcode

                        join h in _context.HsnwiseTaxCodes
                            on im.Hsncode equals h.Hsncode into hsnTaxGroup
                        from h in hsnTaxGroup
                            .Where(x => x.EffectiveDate <= DateTime.Now
                                     && x.AtaxCode != null)
                            .OrderByDescending(x => x.EffectiveDate)
                             .ThenByDescending(x => x.StateFlag == "O")
                            .Take(1)
                            .DefaultIfEmpty()

                        join at in aggregatedTaxes
                            on h.AtaxCode equals at.AtaxCode
                            into aggregateTaxGroup
                        from at in aggregateTaxGroup.DefaultIfEmpty()

                        join sc in saleCounts
                        on new
                        {
                            pi.VendorCode,
                            pi.DealerLocation,
                            pi.ItemCode
                        }
                        equals new
                        {
                            sc.VendorCode,
                            sc.DealerLocation,
                            sc.ItemCode
                        }
                        into saleGroup
                        from sc in saleGroup.DefaultIfEmpty()

                        join pic in partsInwardCounts
                        on new
                        {
                            VendorCode = pi.VendorCode ?? "",
                            DealerLocation = pi.DealerLocation ?? "",
                            ItemCode = pi.ItemCode ?? ""
                        }
                        equals new
                        {
                            VendorCode = pic.DealerCode,
                            DealerLocation = pic.LocCode,
                            ItemCode = pic.PartNo
                        }
                        into inwardGroup
                        from pic in inwardGroup.DefaultIfEmpty()

                        join lpc in localPurchaseCounts
                        on new
                        {
                            pi.VendorCode,
                            pi.DealerLocation,
                            pi.ItemCode
                        }
                        equals new
                        {
                            lpc.VendorCode,
                            lpc.DealerLocation,
                            lpc.ItemCode
                        }
                        into localPurchaseGroup
                        from lpc in localPurchaseGroup.DefaultIfEmpty()

                        join dic in d2dIncomingCounts
                        on new
                        {
                            pi.VendorCode,
                            pi.DealerLocation,
                            pi.ItemCode
                        }
                        equals new
                        {
                            dic.VendorCode,
                            dic.DealerLocation,
                            dic.ItemCode
                        }
                        into d2dIncomingGroup
                        from dic in d2dIncomingGroup.DefaultIfEmpty()

                        join doc in d2dOutgoingCounts
                        on new
                        {
                            pi.VendorCode,
                            pi.DealerLocation,
                            pi.ItemCode
                        }
                        equals new
                        {
                            doc.VendorCode,
                            doc.DealerLocation,
                            doc.ItemCode
                        }
                        into d2dOutgoingGroup
                        from doc in d2dOutgoingGroup.DefaultIfEmpty()

                        join rc in reversedCounts
                        on new
                        {
                            VendorCode = pi.VendorCode ?? "",
                            DealerLocation = pi.DealerLocation ?? "",
                            ItemCode = pi.ItemCode ?? ""
                        }
                        equals new
                        {
                            VendorCode = rc.VendorCode,
                            DealerLocation = rc.DealerLocation,
                            ItemCode = rc.ItemCode
                        }
                        into reversedGroup
                        from rc in reversedGroup.DefaultIfEmpty()

                            // NEW join — Stock Adjustment, keyed identically to sc/pic/rc.
                        join sa in stockAdjustmentCounts
                        on new
                        {
                            VendorCode = pi.VendorCode ?? "",
                            DealerLocation = pi.DealerLocation ?? "",
                            ItemCode = pi.ItemCode ?? ""
                        }
                        equals new
                        {
                            VendorCode = sa.VendorCode,
                            DealerLocation = sa.DealerLocation,
                            ItemCode = sa.ItemCode
                        }
                        into adjustmentGroup
                        from sa in adjustmentGroup.DefaultIfEmpty()

                        join ob in openingCounts
                        on new
                        {
                            VendorCode = pi.VendorCode ?? "",
                            DealerLocation = pi.DealerLocation ?? "",
                            ItemCode = pi.ItemCode ?? ""
                        }
                        equals new
                        {
                            VendorCode = ob.VendorCode,
                            DealerLocation = ob.DealerLocation,
                            ItemCode = ob.ItemCode
                        }
                        into openingGroup
                        from ob in openingGroup.DefaultIfEmpty()

                            //where (string.IsNullOrEmpty(dealerCode) || pi.VendorCode == dealerCode)
                            //      && pi.FinalStockFlag == "Y"
                            //      && im.Grpidno == groupId
                        where (string.IsNullOrEmpty(dealerCode) || DealerList(dealerCode).Contains(pi.VendorCode))
                        && (string.IsNullOrEmpty(locationCode) || pi.DealerLocation == locationCode)
                        && (string.IsNullOrEmpty(locationDealerCode) || pi.VendorCode == locationDealerCode)
                        && pi.FinalStockFlag == "Y"
                        //&& im.Grpidno == groupId
                        && (groupId == 0 || im.Grpidno == groupId)
                        && pi.BatchClosingQty > 0
                        select new
                        {
                            im.Itemtype,
                            im.Itemname,
                            im.Itemcode,
                            im.Itemdesc,
                            im.Hsncode,
                            im.Dlrprice,
                            im.Custprice,
                            im.Igst,
                            im.Grpidno,

                            GroupType = im.Grpidno == 1 ? "Parts" : "Vehicle",
                            OpeningBalance = ob.OpeningQty ?? 0,
                          //  OpeningBalance = ob.OpeningQty ?? pi.BatchOpeningQty,

                            pi.VendorCode,
                            pi.DealerLocation,

                            DealerName = _context.DealerMasters
                                .Where(dm => dm.Dealercode == pi.VendorCode)
                                .OrderBy(dm => dm.Id)
                                .Select(dm => dm.Compname)
                                .FirstOrDefault(),

                            Locname = _context.LocationMasters
                                .Where(location => location.Dealercode == pi.VendorCode
                                    && location.Loccode == pi.DealerLocation)
                                .OrderBy(location => location.Id)
                                .Select(location => location.Locname)
                                .FirstOrDefault() ?? "Unknown",

                            GST = im.Igst,

                            MRP = im.Dlrprice +
                            ((im.Dlrprice * (at != null ? at.TotalTaxRate ?? 0m : 0m)) / 100),

                            SaleCount = sc.SaleQty ?? 0,

                            PurchaseCount = (pic.InwardQty ?? 0)
                                + (rc.ReversedQty ?? 0)
                                + (lpc.LocalPurchaseQty ?? 0)
                                + (dic.D2DIncomingQty ?? 0),

                            D2DOutgoingQty = doc.D2DOutgoingQty ?? 0,

                            // NEW — net TI/TO quantity in the selected date range.
                            StockAdjustmentQty = sa.AdjustmentQty ?? 0,

                            // Balance stays exactly as before — Purchase + reversed
                            // sale-deletions minus Sale. Intentionally NOT folding
                            // StockAdjustmentQty into this formula, since doing so
                            // wasn't asked for and would silently change the existing,
                            // already-verified Bal.Qty column's meaning.


                            //BatchClosingQty = (((int?)pic.InwardQty ?? 0) + ((int?)rc.ReversedQty ?? 0))
                            //                   - ((int?)sc.SaleQty ?? 0)

                            BatchClosingQty = pi.BatchClosingQty
                        })
                        .ToListAsync();
                return data.Select((x, index) => new
                {
                    SrNo = index + 1,
                    x.Itemtype,
                    x.Itemname,
                    x.Itemcode,
                    x.Itemdesc,
                    x.Hsncode,
                    x.Dlrprice,
                    x.Custprice,
                    x.GST,
                    x.Grpidno,
                    x.BatchClosingQty,
                    x.VendorCode,
                    x.DealerLocation,
                    x.DealerName,
                    x.Locname,
                    x.GroupType,
                    x.OpeningBalance,
                    x.SaleCount,
                    x.PurchaseCount,
                    x.D2DOutgoingQty,
                    x.StockAdjustmentQty,
                    x.MRP
                });
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        public async Task<List<StockAdjustmentListViewModel>>
    GetStockAdjustmentListAsync(
        DateTime fromDate,
        DateTime toDate,
        string? locationCode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(locationCode))
                {
                    return new List<StockAdjustmentListViewModel>();
                }

                return await (
                    from pd in _context.PartStockAdjustmentDetails
                    join pa in _context.PartStockAdjustments
                        on pd.AdjustmentId equals pa.Id
                    where pa.AdjustmentDate >= fromDate.Date
                       && pa.AdjustmentDate < toDate.Date.AddDays(1)
                       && pa.LocationCode == locationCode
                    select new StockAdjustmentListViewModel
                    {
                        Id = pa.Id,
                        AdjustmentId = pd.AdjustmentId,
                        PrefixNo = pa.PrefixNo,
                        SrNo = pa.SrNo,
                        AdjustmentDate = pa.AdjustmentDate,
                        DealerCode = pa.DealerCode,
                        LocationCode = pa.LocationCode,
                        Remarks = pa.Remarks,
                        Status = pa.Status,
                        PartNo = pd.PartNo,
                        Description = pd.Description,
                        Rate = (int?)pd.RateStock,
                        CurrentStock = pd.CurrentStock,
                        UpdateStock = pd.UpdateStock,
                        UpQuantityStg = pd.UpQuantityStg,
                        FinalQty = pd.FinalQty,
                        CreatedDate = pa.CreatedDate
                    }
                )
                .OrderByDescending(x => x.Id)
                .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new Exception(ex.ToString());
            }
        }
        public async Task<StockAdjustmentEditViewModel?> GetStockAdjustmentByIdAsync(int id)
        {
            var header = await _context.PartStockAdjustments
                .Where(x => x.Id == id)
                .Select(x => new StockAdjustmentEditViewModel
                {
                    Id = x.Id,
                    PrefixNo = x.PrefixNo,
                    AdjustmentDate = x.AdjustmentDate,
                    LocationCode = x.LocationCode,
                    Remarks = x.Remarks,

                    Items = (
                            from d in _context.PartStockAdjustmentDetails
                            join im in _context.ItemMasters
                                on d.PartNo equals im.Itemcode into imj
                            from im in imj.DefaultIfEmpty()

                            where d.AdjustmentId == x.Id

                            select new StockAdjustmentItemViewModel
                            {
                                PartNo = d.PartNo,
                                Description = d.Description,

                                RateStock = d.RateStock,

                                CurrentStock = d.CurrentStock,
                                UpdateStock = d.UpdateStock,

                                UpQuantityStg = d.UpQuantityStg,

                                FinalQty = d.FinalQty
                            }
                        ).ToList()
                })
                .FirstOrDefaultAsync();

            return header;
        }
        public async Task DeleteStockAdjustmentAsync(int id)
        {
            var header = await _context.PartStockAdjustments
                .FirstOrDefaultAsync(x => x.Id == id);

            if (header == null)
                return;

            var details = await _context.PartStockAdjustmentDetails
                .Where(x => x.AdjustmentId == id)
                .ToListAsync();

            foreach (var detail in details)
            {
                var inventory = await _context.PartsInventories
                    .FirstOrDefaultAsync(x =>
                        x.ItemCode == detail.PartNo &&
                        x.DealerLocation == header.LocationCode &&
                        x.VendorCode == header.DealerCode &&
                        x.FinalStockFlag == "Y");

                if (inventory != null)
                {

                    _context.PartsInventories.Remove(inventory);

                }
            }

            _context.PartStockAdjustmentDetails.RemoveRange(details);
            _context.PartStockAdjustments.Remove(header);

            await _context.SaveChangesAsync();
        }

        private IQueryable<PartsInventory> GetStockAdjustmentInventoryQuery(
            string dealerCode,
            string? locationCode)
        {
            return _context.PartsInventories
                .AsNoTracking()
                .Where(inventory =>
                    inventory.VendorCode == dealerCode &&
                    inventory.FinalStockFlag == "Y" &&
                    (locationCode == null || inventory.DealerLocation == locationCode));
        }

        public async Task<List<PartBalanceStockViewModel>> GetPartBalanceStockForAdjustmentAsync(
            string dealerCode,
            string? locationCode)
        {
            dealerCode = dealerCode.Trim();
            locationCode = string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim();


            var stockRows = await GetStockAdjustmentInventoryQuery(dealerCode, locationCode)
          .Select(inventory => new
          {
              PartNo = inventory.ItemCode,
              LocationCode = inventory.DealerLocation,
              BalanceStock = (long)inventory.BatchClosingQty
          })
        .ToListAsync();

            //if (stockRows.Count == 0)
            //    return new List<PartBalanceStockViewModel>();

            var partNos = stockRows.Select(row => row.PartNo).Distinct().ToList();
            var itemRows = await _context.ItemMasters
                .AsNoTracking()
               //.Where(item => partNos.Contains(item.Itemcode) && item.Grpidno == 1)
               .Where(item => item.Grpidno == 1)

                .OrderByDescending(item => item.DealerCode == dealerCode)
                //.Select(item => new { item.Itemcode, item.Itemdesc })
                .Select(item => new
                {
                    item.Itemcode,
                    item.Itemdesc,
                    item.Custprice
                })
                .ToListAsync();
            var descriptionsByPartNo = itemRows
                .GroupBy(item => item.Itemcode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Itemdesc, StringComparer.OrdinalIgnoreCase);

            var locationCodes = stockRows.Select(row => row.LocationCode).Distinct().ToList();
            var locationRows = await _context.LocationMasters
                .AsNoTracking()
                .Where(location =>
                    location.Dealercode == dealerCode &&
                    locationCodes.Contains(location.Loccode))
                .OrderBy(location => location.Id)
                .Select(location => new { location.Loccode, location.Locname })
                .ToListAsync();
            var locationNamesByCode = locationRows
                .GroupBy(location => location.Loccode)
                .ToDictionary(group => group.Key, group => group.First().Locname);


            var result = itemRows
 .Select(item => new PartBalanceStockViewModel
 {
     PartNo = item.Itemcode,
     Description = item.Itemdesc,
     RateStock = item.Custprice,

     BalanceStock = stockRows
            .Where(x => x.PartNo == item.Itemcode)
            .Select(x => (int?)x.BalanceStock)
            .FirstOrDefault() ?? 0,
     LocationCode = locationCode,
     LocationName = null
 })
          .ToList();
            return result
           .OrderBy(part => part.PartNo)
           .ToList();
        }
        public async Task<List<StockAdjustmentPartViewModel>> SearchStockAdjustmentPartsAsync
           (string dealerCode, string? search, string? locationCode)
        {
            dealerCode = dealerCode.Trim();
            search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            locationCode = string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim();
            var itemQuery = _context.ItemMasters
                .AsNoTracking()
                .Where(item =>
                    item.Grpidno == 1 &&
                    item.Status &&
                    (item.DealerCode == null || item.DealerCode == dealerCode));

            if (search != null)
            {
                itemQuery = itemQuery.Where(item =>
                    item.Itemcode.Contains(search) ||
                    item.Itemdesc.Contains(search));
            }

            var activeItems = await itemQuery
                .OrderBy(item => item.Itemcode)
                .ToListAsync();

            if (activeItems.Count == 0)
                return new List<StockAdjustmentPartViewModel>();

            var partNos = activeItems.Select(x => x.Itemcode).ToList();

            var stockRows = await _context.PartsInventories
                .AsNoTracking()
                .Where(x =>
                    x.VendorCode == dealerCode &&
                    x.FinalStockFlag == "Y" &&
                    partNos.Contains(x.ItemCode))
                .Select(x => new
                {
                    PartNo = x.ItemCode,
                    Stock = (long)x.BatchClosingQty
                })
                .ToListAsync();

            var stockByPart = stockRows
                .GroupBy(x => x.PartNo)
                .ToDictionary(
                    x => x.Key,
                    x => x.First().Stock,
                    StringComparer.OrdinalIgnoreCase);

            var result = new List<StockAdjustmentPartViewModel>();

            foreach (var item in activeItems)
            {
                var stock = stockByPart.TryGetValue(item.Itemcode, out var balance)
                    ? balance
                    : 0;

                result.Add(new StockAdjustmentPartViewModel
                {
                    PartNo = item.Itemcode,
                    Description = item.Itemdesc,
                    StockQty = (int)stock,
                    ItemRate = item.Custprice
                });
            }

            return result;
        }
        public async Task<StockAdjustmentPartDetailsViewModel?> GetStockAdjustmentPartDetailsAsync(
            string dealerCode,
            string locationCode,
            string partNo)
        {
            dealerCode = dealerCode.Trim();
            locationCode = string.IsNullOrWhiteSpace(locationCode)
                ? throw new StockAdjustmentValidationException("Location code is required.")
                : locationCode.Trim();
            partNo = partNo.Trim();

            var locationExists = await _context.LocationMasters
                .AsNoTracking()
                .AnyAsync(location =>
                    location.Dealercode == dealerCode &&
                    location.Loccode == locationCode &&
                    location.Active == "Y");
            if (!locationExists)
                throw new StockAdjustmentValidationException("Location does not belong to the selected dealer.");

            var item = await _context.ItemMasters
                .AsNoTracking()
                .Where(candidate =>
                    candidate.Itemcode == partNo &&
                    candidate.Grpidno == 1 &&
                    candidate.Status &&
                    (candidate.DealerCode == null || candidate.DealerCode == dealerCode))
                .Select(candidate => new
                {
                    candidate.Itemcode,
                    candidate.Itemdesc,
                    ItemRate = candidate.Ipurrate
                })
                .FirstOrDefaultAsync();
            if (item == null)
                return null;

            var currentStock = await GetStockAdjustmentInventoryQuery(dealerCode, locationCode)
                .Where(inventory => inventory.ItemCode == item.Itemcode)
                .SumAsync(inventory => (long?)inventory.BatchClosingQty) ?? 0;

            if (currentStock < 0 || currentStock > int.MaxValue)
                throw new StockAdjustmentValidationException(
                    $"Current stock for part '{item.Itemcode}' is outside the supported range.");

            return new StockAdjustmentPartDetailsViewModel
            {
                PartNo = item.Itemcode,
                Description = item.Itemdesc,
                CurrentStock = (int)currentStock,
                Rate = item.ItemRate
            };
        }

        public async Task<List<StockAdjustmentLocationViewModel>> GetStockAdjustmentLocationsAsync(
            string dealerCode,
            bool includeAllLocations)
        {
            dealerCode = dealerCode.Trim();

            var locations = await _context.LocationMasters
                .AsNoTracking()
                .Where(location =>
                    location.Dealercode == dealerCode &&
                    (location.Active == "Y" || location.Active == null))
                .OrderBy(location => location.Locname)
                .ThenBy(location => location.Id)
                .Select(location => new StockAdjustmentLocationViewModel
                {
                    LocationId = location.Id,
                    LocationCode = location.Loccode,
                    LocationName = location.Locname
                })
                .ToListAsync();

            locations = locations
                .DistinctBy(location => (
                    Code: location.LocationCode?.Trim().ToUpperInvariant(),
                    Name: location.LocationName.Trim().ToUpperInvariant()))
                .ToList();

            if (includeAllLocations)
            {
                locations.Insert(0, new StockAdjustmentLocationViewModel
                {
                    LocationId = 0,
                    LocationCode = null,
                    LocationName = "All Locations"
                });
            }

            return locations;
        }


        public async Task<StockAdjustmentSaveResponseViewModel> SaveStockAdjustmentAsync(
             StockAdjustmentCreateViewModel request,
             string createdBy)
        {
            if (request.AdjustmentDate == null)
                throw new StockAdjustmentValidationException("Adjustment date is required.");


            var dealerCode = request.DealerCode?.Trim();
            var locationCode = request.LocationCode?.Trim();
            if (string.IsNullOrWhiteSpace(dealerCode))
                throw new StockAdjustmentValidationException("Dealer code is required.");
            if (string.IsNullOrWhiteSpace(locationCode))
                throw new StockAdjustmentValidationException("Location code is required.");
            if (string.IsNullOrWhiteSpace(createdBy) || createdBy.Length > 100)
                throw new StockAdjustmentValidationException("Authenticated user information is invalid.");
            if (request.Items == null || request.Items.Count == 0)
                throw new StockAdjustmentValidationException("At least one adjustment item is required.");


            var items = request.Items;
            var partNos = new List<string>(items.Count);
            var uniquePartNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


            foreach (var item in items)
            {
                if (item == null)
                    throw new StockAdjustmentValidationException("Adjustment items cannot be null.");


                var partNo = item.PartNo?.Trim();
                if (string.IsNullOrWhiteSpace(partNo))
                    throw new StockAdjustmentValidationException("Part number is required for every item.");
                if (item.CurrentStock == null || item.CurrentStock < 0)
                    throw new StockAdjustmentValidationException($"Current stock is invalid for part '{partNo}'.");
                if (item.UpdateStock == null || item.UpdateStock < 0)
                    throw new StockAdjustmentValidationException($"Update stock is invalid for part '{partNo}'.");
                if (item.UpQuantityStg == null || item.FinalQty == null || item.FinalQty < 0)
                    throw new StockAdjustmentValidationException($"Adjustment quantities are invalid for part '{partNo}'.");
                if (!uniquePartNos.Add(partNo))
                    throw new StockAdjustmentValidationException($"Part '{partNo}' appears more than once in this adjustment.");


                item.PartNo = partNo;
                partNos.Add(partNo);
            }


            if (request.Remarks?.Length > 1000)
                throw new StockAdjustmentValidationException("Remarks cannot exceed 1000 characters.");


            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);


            var activeSequences = await _prefixRepo.GetActiveSequencesByDealerAndModuleForUpdate(
                dealerCode,
                NumberSequenceModules.StockAdjustment);
            if (activeSequences.Count == 0)
                throw new StockAdjustmentValidationException(
                    "Stock Adjustment Number Sequence Configuration is not configured for the selected dealer.");
            if (activeSequences.Count > 1)
                throw new StockAdjustmentValidationException("More than one active Stock Adjustment Number Sequence Configuration exists.");




            var sequence = activeSequences[0];
            if (string.IsNullOrWhiteSpace(sequence.SequenceCode) ||
                sequence.NextNo < 0 ||
                sequence.Increment <= 0)
            {
                throw new StockAdjustmentValidationException("Stock Adjustment Number Sequence Configuration is incomplete.");
            }
            if (sequence.NextNo > int.MaxValue - sequence.Increment)
                throw new StockAdjustmentValidationException("Stock Adjustment number sequence has reached its maximum value.");


            string prefixNo;
            try
            {
                prefixNo = NumberSequenceNumberFormatter.Format(sequence.SequenceCode, sequence.NextNo);
            }
            catch (ArgumentException)
            {
                throw new StockAdjustmentValidationException(
                    "Stock Adjustment Number Sequence Configuration has an invalid prefix format.");
            }


            var sequenceSuffix = Regex.Match(prefixNo, @"(\d+)$");
            if (!sequenceSuffix.Success || !int.TryParse(sequenceSuffix.Value, out var srNo))
                throw new StockAdjustmentValidationException(
                    "Stock Adjustment Number Sequence Configuration must end with a numeric sequence.");


            var dealerExists = await _context.DealerMasters
                .AsNoTracking()
                .AnyAsync(dealer => dealer.Dealercode == dealerCode);
            if (!dealerExists)
                throw new StockAdjustmentValidationException("Dealer code was not found.");


            var locationExists = await _context.LocationMasters
                .AsNoTracking()
                .AnyAsync(location =>
                    location.Loccode == locationCode &&
                    location.Dealercode == dealerCode &&
                    location.Active == "Y");


            //if (!locationExists)
            //    throw new StockAdjustmentValidationException(
            //        "Location does not belong to the selected dealer.");


            var catalogItems = await _context.ItemMasters
                .AsNoTracking()
                .Where(item => partNos.Contains(item.Itemcode) && item.Grpidno == 1)
                //.Where(item => item.Grpidno == 1)
                .Select(item => new { item.Itemcode, item.Itemdesc, item.Custprice })
                .ToListAsync();
            var catalogByPartNo = catalogItems.ToDictionary(
                item => item.Itemcode,
                StringComparer.OrdinalIgnoreCase);


            var missingPart = partNos.FirstOrDefault(partNo => !catalogByPartNo.ContainsKey(partNo));
            if (missingPart != null)
                throw new StockAdjustmentValidationException($"Part '{missingPart}' was not found in the parts catalog.");


            var currentStockTotals = await GetStockAdjustmentInventoryQuery(dealerCode, locationCode)
                .Where(inventory => partNos.Contains(inventory.ItemCode))
                .GroupBy(inventory => inventory.ItemCode)
                .Select(group => new
                {
                    PartNo = group.Key,
                    CurrentStock = group.Sum(inventory => (long)inventory.BatchClosingQty)
                })
                .ToListAsync();


            var currentStocks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var stockRow in currentStockTotals)
            {
                if (stockRow.CurrentStock < 0 || stockRow.CurrentStock > int.MaxValue)
                    throw new StockAdjustmentValidationException($"Current stock for part '{stockRow.PartNo}' is outside the supported range.");


                currentStocks.Add(stockRow.PartNo, (int)stockRow.CurrentStock);
            }


            PartStockAdjustment adjustment;
            var createdDate = DateTime.Now;

            if (request.Id.HasValue && request.Id.Value > 0)
            {
                // UPDATE

                adjustment = await _context.PartStockAdjustments
                    .Include(x => x.Details)
                    .FirstOrDefaultAsync(x => x.Id == request.Id.Value);

                if (adjustment == null)
                {
                    throw new StockAdjustmentValidationException(
                        "Stock Adjustment record not found.");
                }

                adjustment.AdjustmentDate = request.AdjustmentDate.Value.Date;
                adjustment.LocationCode = locationCode;
                adjustment.Remarks = request.Remarks?.Trim();

                _context.PartStockAdjustmentDetails.RemoveRange(adjustment.Details);

                adjustment.Details.Clear();
                _context.PartStockAdjustments.Update(adjustment);

            }
            else
            {
                // CREATE

                adjustment = new PartStockAdjustment
                {
                    AdjustmentDate = request.AdjustmentDate.Value.Date,
                    PrefixNo = prefixNo,
                    SrNo = srNo,
                    DealerCode = dealerCode,
                    LocationCode = locationCode,
                    Remarks = request.Remarks?.Trim(),
                    Status = "Draft",
                    CreatedBy = createdBy,
                    CreatedDate = createdDate
                };

                _context.PartStockAdjustments.Add(adjustment);
                await _context.SaveChangesAsync();
            }
            foreach (var item in items)
            {
                var partNo = item.PartNo!;

                if (!catalogByPartNo.TryGetValue(partNo, out var catalogItem) || catalogItem == null)
                {
                    throw new StockAdjustmentValidationException(
                        $"Item Master record not found for Part No '{partNo}'.");
                }
                var currentStock = currentStocks.TryGetValue(partNo, out var stock) ? stock : 0;
                if (item.CurrentStock!.Value != currentStock)
                {
                    item.CurrentStock = currentStock;
                    int recalculatedAdj;
                    int recalculatedFinal;
                    try
                    {
                        recalculatedAdj = checked(item.UpdateStock!.Value - currentStock);
                        recalculatedFinal = checked(currentStock + recalculatedAdj);
                    }
                    catch (OverflowException)
                    {
                        throw new StockAdjustmentValidationException(
                        $"Adjustment quantities for part '{partNo}' exceed the supported range.");
                    }
                    item.UpQuantityStg = recalculatedAdj;
                    item.FinalQty = recalculatedFinal;

                }

                int adjustmentQuantity;
                int finalQuantity;
                try
                {
                    adjustmentQuantity = checked(item.UpdateStock!.Value - currentStock);
                    finalQuantity = checked(currentStock + adjustmentQuantity);
                }
                catch (OverflowException)
                {
                    throw new StockAdjustmentValidationException(
                        $"Adjustment quantities for part '{partNo}' exceed the supported range.");
                }


                if (item.UpQuantityStg!.Value != adjustmentQuantity || item.FinalQty!.Value != finalQuantity)
                {
                    throw new StockAdjustmentValidationException(
                        $"Submitted adjustment quantities do not match the calculation for part '{partNo}'.");
                }


                if (catalogItem == null)
                {
                    throw new Exception(
                        $"Item Master record not found for Part No '{item.PartNo}'.");
                }


                var detail = new PartStockAdjustmentDetail
                {
                    AdjustmentId = adjustment.Id,
                    PartNo = catalogItem.Itemcode,
                    Description = catalogItem.Itemdesc,
                    RateStock = catalogItem.Custprice,
                    CurrentStock = currentStock,
                    UpdateStock = item.UpdateStock.Value,
                    UpQuantityStg = adjustmentQuantity,
                    FinalQty = finalQuantity,
                    CreatedBy = createdBy,
                    CreatedDate = createdDate
                };

                _context.PartStockAdjustmentDetails.Add(detail);
            }
            await _context.SaveChangesAsync();

            var inventoryRows = await _context.PartsInventories
               .Where(x =>
                x.VendorCode == dealerCode &&
                x.FinalStockFlag == "Y" &&
                x.DealerLocation == locationCode &&
               partNos.Contains(x.ItemCode))
              .ToListAsync();

            var adjustmentDetails = await _context.PartStockAdjustmentDetails
            .AsNoTracking()
            .Where(x => x.AdjustmentId == adjustment.Id)
            .ToListAsync();

            foreach (var detail in adjustmentDetails)

            {
                var inventory = inventoryRows
                    .FirstOrDefault(x => x.ItemCode == detail.PartNo);


                //if (inventory != null)
                //{
                //    inventory.BatchClosingQty = detail.FinalQty;
                //}


                if (inventory != null)
                {
                    inventory.BatchClosingQty = detail.FinalQty;
                }
                else
                {
                    var newInventory = new PartsInventory
                    {
                        TransId = Guid.NewGuid().ToString(),

                        ItemCode = detail.PartNo,

                        VoucherNo = prefixNo,

                        TransType = "TI",

                        BatchNo = null,

                        BatchOpeningQty = 0,
                        BatchTransQty = detail.FinalQty,
                        BatchClosingQty = detail.FinalQty,

                        TransDate = DateOnly.FromDateTime(DateTime.Now),

                        DealerLocation = locationCode,
                        VendorCode = dealerCode,

                        FinalStockFlag = "Y",

                        TotalRate = 0,
                        PurchaseRate = 0,

                        Potype = "B2C",

                        PostTransaction = null,

                        CreatedBy = createdBy,
                        CreatedDate = DateTime.Now
                    };

                    _context.PartsInventories.Add(newInventory);
                }
            }
            _context.PartsInventories.UpdateRange(
              inventoryRows.Where(x => x.Id > 0));


            _context.PartsInventories.AddRange(
                inventoryRows.Where(x => x.Id == 0));


            // _context.PartStockAdjustments.Add(adjustment);


            await _context.SaveChangesAsync();


            try
            {
                sequence.NextNo = checked(sequence.NextNo + sequence.Increment);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(
                    "SaveStockAdjustment: error updating sequence. Message: {Message}; Inner: {Inner}; Stack: {Stack}",
                    ex.Message,
                    ex.InnerException?.Message,
                    ex.StackTrace);


                throw;
            }


            await transaction.CommitAsync();


            return new StockAdjustmentSaveResponseViewModel
            {
                AdjustmentId = adjustment.Id,
                PrefixNo = adjustment.PrefixNo!,
                SrNo = adjustment.SrNo!.Value,
                Status = adjustment.Status,
                AdjustmentDate = adjustment.AdjustmentDate,
                DealerCode = adjustment.DealerCode,
                LocationCode = adjustment.LocationCode,
                Remarks = adjustment.Remarks,
                Items = await _context.PartStockAdjustmentDetails
    .Where(x => x.AdjustmentId == adjustment.Id)
    .Select(detail => new StockAdjustmentItemResponseViewModel
    {
        Id = detail.Id,
        PartNo = detail.PartNo,
        Description = detail.Description,
        RateStock = detail.RateStock,
        CurrentStock = detail.CurrentStock,
        UpdateStock = detail.UpdateStock,
        UpQuantityStg = detail.UpQuantityStg,
        FinalQty = detail.FinalQty
    })
    .ToListAsync()
            };
        }


        public async Task<ItemMaster?> GetByPartNoAsync(string partNo)
        {
            return await _context.ItemMasters
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Itemcode == partNo);
        }

        // ═════════════════════════════════════════════════════════════════════
        // WARRANTY REGISTER REPORT
        // ═════════════════════════════════════════════════════════════════════

        public async Task<WarrantyRegisterPagedResponse> GetWarrantyRegisterReportAsync(WarrantyRegisterFilterModel filter)
        {
            try
            {
                var allRows = await BuildWarrantyRegisterRowsAsync(filter);

                var totalRecords = allRows.Count;

                var paged = allRows
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToList();

                int srNo = (filter.PageIndex - 1) * filter.PageSize + 1;
                foreach (var row in paged)
                    row.SrNo = (srNo++).ToString();

                return new WarrantyRegisterPagedResponse
                {
                    Data = paged,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize
                };
            }
            catch (Exception ex)
            {
                throw new Exception("Error fetching warranty register report: " + ex.Message, ex);
            }
        }

        public async Task<List<WarrantyRegisterViewModel>> GetWarrantyRegisterReportForExportAsync(WarrantyRegisterFilterModel filter)
        {
            try
            {
                var allRows = await BuildWarrantyRegisterRowsAsync(filter);

                int srNo = 1;
                foreach (var row in allRows)
                    row.SrNo = (srNo++).ToString();

                return allRows;
            }
            catch (Exception ex)
            {
                throw new Exception("Error exporting warranty register report: " + ex.Message, ex);
            }
        }

        private async Task<List<WarrantyRegisterViewModel>> BuildWarrantyRegisterRowsAsync(WarrantyRegisterFilterModel filter)
        {

            var claimsQuery = _context.WarrantyJcclaims
                .AsNoTracking()
                .Include(c => c.Supplier)
                .Include(c => c.JobCardHeader)
                .Include(c => c.RepairBillHeader)
                .Include(c => c.WarrantyJcclaimDetails).ThenInclude(d => d.RepairBillDetail).ThenInclude(rb => rb.PartItem)
                .Include(c => c.WarrantyJcclaimDetails).ThenInclude(d => d.RepairBillDetail).ThenInclude(rb => rb.LabourMaster)
                .Include(c => c.WarrantyJcclaimDetails).ThenInclude(d => d.RepairBillDetail).ThenInclude(rb => rb.PartWiseLabour)
                .AsQueryable();

            if (HasDealerFilter(filter.DealerCode))
                claimsQuery = claimsQuery.Where(c => DealerList(filter.DealerCode).Contains(c.DealerCode));

            if (!string.IsNullOrWhiteSpace(filter.LocationCode))
                claimsQuery = claimsQuery.Where(c => c.LocationCode == filter.LocationCode);

            if (filter.FromDate.HasValue)
                claimsQuery = claimsQuery.Where(c => c.ClaimDate.HasValue && c.ClaimDate.Value.Date >= filter.FromDate.Value.Date);

            if (filter.ToDate.HasValue)
                claimsQuery = claimsQuery.Where(c => c.ClaimDate.HasValue && c.ClaimDate.Value.Date <= filter.ToDate.Value.Date);

            if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                claimsQuery = claimsQuery.Where(c => c.ChassisNo != null && c.ChassisNo.Contains(filter.ChassisNo));

            if (filter.ClaimNo.HasValue)
                claimsQuery = claimsQuery.Where(c => c.ClaimNo == filter.ClaimNo.Value);

            var claims = await claimsQuery.ToListAsync();
            var claimIds = claims.Select(c => c.Id).ToList();

            if (claimIds.Count == 0)
                return new List<WarrantyRegisterViewModel>();

            var chassisNos = claims
                .Select(c => c.ChassisNo)
                .Where(cn => !string.IsNullOrWhiteSpace(cn))
                .Select(cn => cn!)
                .Distinct()
                .ToList();

            var chassisRows = chassisNos.Count == 0
                ? new List<(string ChassisNo, string? ItemCode)>()
                : (await _context.ChassisDetails.AsNoTracking()
                        .Where(cd => chassisNos.Contains(cd.ChassisNo))
                        .Select(cd => new { cd.ChassisNo, cd.ItemCode })
                        .ToListAsync())
                    .Select(cd => (cd.ChassisNo, cd.ItemCode))
                    .ToList();

            var chassisItemCodeByChassisNo = chassisRows
                .GroupBy(cd => cd.ChassisNo, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ItemCode, StringComparer.OrdinalIgnoreCase);

            var modelItemCodes = chassisItemCodeByChassisNo.Values
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code!)
                .Distinct()
                .ToList();

            var modelItemRows = modelItemCodes.Count == 0
                ? new List<(string Itemcode, string? Itemname, string? Displayname, string? Itemdesc)>()
                : (await _context.ItemMasters.AsNoTracking()
                        .Where(im => modelItemCodes.Contains(im.Itemcode))
                        .Select(im => new { im.Itemcode, im.Itemname, im.Displayname, im.Itemdesc })
                        .ToListAsync())
                    .Select(im => (im.Itemcode, im.Itemname, im.Displayname, im.Itemdesc))
                    .ToList();

            var modelItemsByCode = modelItemRows
                .GroupBy(im => im.Itemcode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var jobCardHeaderIds = claims
                                .Where(c => c.JobCardHeader != null)
                                .Select(c => c.JobCardHeader.Id)
                                .Distinct()
                                .ToList();

            var jobCardCustomerByHeaderId = jobCardHeaderIds.Count == 0
                                        ? new Dictionary<int, JobCardCustomer>()
                                        : (await _context.JobCardCustomers.AsNoTracking()
                                                .Where(jc => jobCardHeaderIds.Contains(jc.JobCardHeaderId))
                                                .ToListAsync())
                                            .GroupBy(jc => jc.JobCardHeaderId)
                                            .ToDictionary(g => g.Key, g => g.First());


            var uwByClaimId = (await _context.UwLineItems.AsNoTracking()
                    .Where(u => claimIds.Contains(u.WarrantyJcclaimId))
                    .ToListAsync())
                .GroupBy(u => u.WarrantyJcclaimId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.CreatedDate).First());

            var approverUserIds = uwByClaimId.Values
                .Select(u => u.ActionBy)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var approverUsers = approverUserIds.Count == 0
                ? new List<(string Id, string? UserName, string? Email, string? PhoneNumber)>()
                : (await _context.AspNetUsers.AsNoTracking()
                        .Where(u =>
                            approverUserIds.Contains(u.Id) ||
                            (u.UserName != null && approverUserIds.Contains(u.UserName)) ||
                            (u.Email != null && approverUserIds.Contains(u.Email)))
                        .Select(u => new { u.Id, u.UserName, u.Email, u.PhoneNumber })
                        .ToListAsync())
                    .Select(u => (u.Id, u.UserName, u.Email, u.PhoneNumber))
                    .ToList();

            var approverNameById = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in approverUsers)
            {
                string? displayName = !string.IsNullOrWhiteSpace(u.UserName) ? u.UserName
                                     : !string.IsNullOrWhiteSpace(u.Email) ? u.Email
                                     : u.PhoneNumber;

                if (!string.IsNullOrWhiteSpace(u.Id) && !approverNameById.ContainsKey(u.Id))
                    approverNameById[u.Id] = displayName;
                if (!string.IsNullOrWhiteSpace(u.UserName) && !approverNameById.ContainsKey(u.UserName))
                    approverNameById[u.UserName] = displayName;
                if (!string.IsNullOrWhiteSpace(u.Email) && !approverNameById.ContainsKey(u.Email))
                    approverNameById[u.Email] = displayName;
            }

            var orderDetails = await _context.WarrantyOrderDetails.AsNoTracking()
                .Where(od => claimIds.Contains(od.WarrantyJcclaimId))
                .ToListAsync();
            var orderHeaderIds = orderDetails.Select(od => od.WarrantyOrderHeaderId).Distinct().ToList();

            var ordersById = orderHeaderIds.Count == 0
                ? new Dictionary<int, WarrantyOrder>()
                : (await _context.WarrantyOrders.AsNoTracking()
                        .Where(o => orderHeaderIds.Contains(o.Id)).ToListAsync())
                    .ToDictionary(o => o.Id, o => o);

            var latestOrderByClaimId = orderDetails
                .Where(od => ordersById.ContainsKey(od.WarrantyOrderHeaderId))
                .GroupBy(od => od.WarrantyJcclaimId)
                .ToDictionary(
                    g => g.Key,
                    g => ordersById[g.OrderByDescending(od => od.CreatedDate).First().WarrantyOrderHeaderId]);

            var invoiceDetails = orderHeaderIds.Count == 0
                ? new List<WarrantyInvoiceDetail>()
                : await _context.WarrantyInvoiceDetails.AsNoTracking()
                    .Where(id => orderHeaderIds.Contains(id.WarrantyOrderHeaderId))
                    .ToListAsync();
            var invoiceHeaderIds = invoiceDetails.Select(id => id.WarrantyInvoiceHeaderId).Distinct().ToList();

            var invoicesById = invoiceHeaderIds.Count == 0
                ? new Dictionary<int, WarrantyInvoice>()
                : (await _context.WarrantyInvoices.AsNoTracking()
                        .Where(i => invoiceHeaderIds.Contains(i.Id)).ToListAsync())
                    .ToDictionary(i => i.Id, i => i);

            var latestInvoiceByOrderId = invoiceDetails
                .Where(id => invoicesById.ContainsKey(id.WarrantyInvoiceHeaderId))
                .GroupBy(id => id.WarrantyOrderHeaderId)
                .ToDictionary(
                    g => g.Key,
                    g => invoicesById[g.OrderByDescending(id => id.CreatedDate).First().WarrantyInvoiceHeaderId]);

            var packingSlipsByInvoiceId = invoiceHeaderIds.Count == 0
                ? new Dictionary<int, WarrantyPackingSlip>()
                : (await _context.WarrantyPackingSlips.AsNoTracking()
                        .Where(s => invoiceHeaderIds.Contains(s.WarrantyInvoiceHeaderId) && s.IsActive)
                        .ToListAsync())
                    .GroupBy(s => s.WarrantyInvoiceHeaderId)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.CreatedDate).First());

            var gridRows = await _context.WarrantyOrderGridDetails.AsNoTracking()
                .Where(g => claimIds.Contains(g.WarrantyJcclaimId))
                .ToListAsync();
            var gridRowsByClaimId = gridRows.GroupBy(g => g.WarrantyJcclaimId).ToDictionary(g => g.Key, g => g.ToList());
            var gridRowIds = gridRows.Select(g => g.Id).ToList();

            var packingDetails = gridRowIds.Count == 0
                ? new List<WarrantyPackingSlipDetail>()
                : await _context.WarrantyPackingSlipDetails.AsNoTracking()
                    .Where(pd => gridRowIds.Contains(pd.WarrantyOrderGridDetailId))
                    .ToListAsync();

            var boxIds = packingDetails.Select(pd => pd.WarrantyPackingSlipBoxId).Distinct().ToList();
            var boxesById = boxIds.Count == 0
                ? new Dictionary<int, WarrantyPackingSlipBox>()
                : (await _context.WarrantyPackingSlipBoxes.AsNoTracking()
                        .Where(b => boxIds.Contains(b.Id)).ToListAsync())
                    .ToDictionary(b => b.Id, b => b);

            var slipHeaderIdsFromBoxes = boxesById.Values.Select(b => b.WarrantyPackingSlipHeaderId).Distinct().ToList();
            var slipsById = slipHeaderIdsFromBoxes.Count == 0
                ? new Dictionary<int, WarrantyPackingSlip>()
                : (await _context.WarrantyPackingSlips.AsNoTracking()
                        .Where(s => slipHeaderIdsFromBoxes.Contains(s.Id) && s.IsActive).ToListAsync())
                    .ToDictionary(s => s.Id, s => s);

            var packingByGridRowId = new Dictionary<int, (string? PrnNo, WarrantyPackingSlip Slip)>();
            foreach (var grp in packingDetails.GroupBy(pd => pd.WarrantyOrderGridDetailId))
            {
                var best = grp
                    .Where(pd => boxesById.ContainsKey(pd.WarrantyPackingSlipBoxId) &&
                                 slipsById.ContainsKey(boxesById[pd.WarrantyPackingSlipBoxId].WarrantyPackingSlipHeaderId))
                    .OrderByDescending(pd => pd.CreatedDate)
                    .FirstOrDefault();

                if (best != null)
                {
                    var slip = slipsById[boxesById[best.WarrantyPackingSlipBoxId].WarrantyPackingSlipHeaderId];
                    packingByGridRowId[grp.Key] = (best.PrnNo, slip);
                }
            }

            var result = new List<WarrantyRegisterViewModel>();

            foreach (var c in claims)
            {
                JobCardCustomer? jobCardCustomer = c.JobCardHeader != null &&
                        jobCardCustomerByHeaderId.TryGetValue(c.JobCardHeader.Id, out var jcCustomerVal)
                        ? jcCustomerVal
                        : null;
                var order = latestOrderByClaimId.TryGetValue(c.Id, out var ord) ? ord : null;
                var invoice = order != null && latestInvoiceByOrderId.TryGetValue(order.Id, out var inv) ? inv : null;
                var invoicePackingSlip = invoice != null && packingSlipsByInvoiceId.TryGetValue(invoice.Id, out var slp) ? slp : null;
                var uw = uwByClaimId.TryGetValue(c.Id, out var uwVal) ? uwVal : null;
                var claimGridRows = gridRowsByClaimId.TryGetValue(c.Id, out var grList) ? grList : new List<WarrantyOrderGridDetail>();
                string? customerName = jobCardCustomer?.CustomerName;
                string? customerMobile = jobCardCustomer?.CustomerMobile;
                string claimStatus = uw?.Status ?? "Pending";
                string orderStatus = order == null ? "" : (order.IsApproved ? "Approved" : "Pending");
                string invoiceStatus = invoice == null ? "" : (invoice.IsApproved ? "Approved" : "Pending");


                string? approverName = null;
                if (uw != null && !string.IsNullOrWhiteSpace(uw.ActionBy))
                {
                    var key = uw.ActionBy.Trim();
                    approverName = approverNameById.TryGetValue(key, out var nm) && !string.IsNullOrWhiteSpace(nm)
                        ? nm
                        : uw.ActionBy;
                }

                string? modelName = null;
                string? modelDescription = null;

                if (!string.IsNullOrWhiteSpace(c.ChassisNo) &&
                    chassisItemCodeByChassisNo.TryGetValue(c.ChassisNo, out var modelItemCode) &&
                    !string.IsNullOrWhiteSpace(modelItemCode) &&
                    modelItemsByCode.TryGetValue(modelItemCode!, out var modelItem))
                {
                    modelName = modelItem.Itemname ?? modelItem.Displayname;
                    modelDescription = modelItem.Itemdesc;
                }

                List<WarrantyJcclaimDetail?> lines = (c.WarrantyJcclaimDetails != null && c.WarrantyJcclaimDetails.Any())
                    ? c.WarrantyJcclaimDetails.Cast<WarrantyJcclaimDetail?>().ToList()
                    : new List<WarrantyJcclaimDetail?> { null };

                foreach (var d in lines)
                {
                    bool isLabour = d?.ItemType == "Labour";
                    var rbd = d?.RepairBillDetail;

                    string? itemCode = d == null
                        ? null
                        : (isLabour ? (rbd?.LabourMaster?.LabourCode ?? rbd?.PartWiseLabour?.LabourCode) : rbd?.PartItem?.Itemcode);

                    string? itemDesc = d == null
                        ? null
                        : (isLabour ? (rbd?.LabourMaster?.LabourDescription ?? rbd?.PartWiseLabour?.LabourName) : rbd?.PartItem?.Itemdesc);
                    string? partCode = (d == null || isLabour) ? null : rbd?.PartItem?.Itemcode;
                    string? partName = (d == null || isLabour) ? null : rbd?.PartItem?.Itemname;
                    string? partDescription = (d == null || isLabour) ? null : rbd?.PartItem?.Itemdesc;

                    string? labourName = (d == null || !isLabour) ? null : (rbd?.LabourMaster?.LabourCode ?? rbd?.PartWiseLabour?.LabourCode);
                    string? labourDescription = (d == null || !isLabour) ? null : (rbd?.LabourMaster?.LabourDescription ?? rbd?.PartWiseLabour?.LabourName);

                    var matchingGridRow = d == null
                        ? claimGridRows.FirstOrDefault()
                        : (claimGridRows.FirstOrDefault(g => g.ItemType == d.ItemType &&
                                (isLabour ? g.LabourCode == itemCode : g.PartCode == itemCode))
                           ?? claimGridRows.FirstOrDefault());

                    string? prnNo = null;
                    WarrantyPackingSlip? packingSlipForLine = invoicePackingSlip;

                    if (matchingGridRow != null && packingByGridRowId.TryGetValue(matchingGridRow.Id, out var packingMatch))
                    {
                        prnNo = packingMatch.PrnNo;
                        packingSlipForLine = packingMatch.Slip;
                    }

                    decimal qty = d?.Qty ?? 0;
                    decimal rate = d?.Rate ?? 0;
                    decimal mrp = d?.Mrp ?? 0;
                    decimal taxableAmount = d?.Amount ?? 0;
                    decimal claimTotalAmount = d?.TotalAmount ?? 0;
                    decimal claimTaxAmount = d?.TaxAmount ?? 0;

                    decimal cgstPercent = 0, sgstPercent = 0, igstPercent = 0;
                    decimal cgstAmount = 0, sgstAmount = 0, igstAmount = 0;

                    if (d != null)
                    {
                        cgstPercent = isLabour ? (rbd?.LabourMaster?.Cgst ?? rbd?.PartWiseLabour?.Cgst ?? 0) : (rbd?.PartItem?.Cgst ?? 0);
                        sgstPercent = isLabour ? (rbd?.LabourMaster?.Sgst ?? rbd?.PartWiseLabour?.Sgst ?? 0) : (rbd?.PartItem?.Sgst ?? 0);
                        igstPercent = isLabour ? (rbd?.LabourMaster?.Igst ?? rbd?.PartWiseLabour?.Igst ?? 0) : (rbd?.PartItem?.Igst ?? 0);

                        cgstAmount = rbd?.Cgstamount ?? 0;
                        sgstAmount = rbd?.Sgstamount ?? 0;
                        igstAmount = rbd?.Igstamount ?? 0;
                    }

                    decimal totalGstAmount = claimTaxAmount > 0 ? claimTaxAmount : (cgstAmount + sgstAmount + igstAmount);
                    decimal totalAmount = claimTotalAmount > 0 ? claimTotalAmount : (taxableAmount + totalGstAmount);

                    result.Add(new WarrantyRegisterViewModel
                    {
                        Id = d?.Id ?? 0,
                        ClaimType = d?.ClaimType ?? "Warranty",

                        JobNo = c.JobCardHeader != null ? $"{c.JobCardHeader.Jobprefix}{c.JobCardHeader.JobNo}" : null,
                        JobDate = c.JobCardHeader != null && c.JobCardHeader.JobinDate.HasValue
                            ? c.JobCardHeader.JobinDate.Value.ToDateTime(TimeOnly.MinValue)
                            : (DateTime?)null,

                        RbillNo = c.RepairBillHeader != null ? $"{c.RepairBillHeader.Prefix}{c.RepairBillHeader.BillNo}" : null,
                        RbillDate = c.RepairBillHeader?.CreatedDate,

                        ItemName = itemCode,
                        Description = itemDesc,
                        PartCode = partCode,
                        PartName = partName,
                        PartDescription = partDescription,
                        LabourName = labourName,
                        LabourDescription = labourDescription,
                        ModelName = modelName,
                        ModelDescription = modelDescription,

                        Qty = qty,
                        Rate = rate,
                        Mrp = mrp,
                        TaxableAmount = taxableAmount,
                        CgstPercent = cgstPercent,
                        CgstAmount = cgstAmount,
                        SgstPercent = sgstPercent,
                        SgstAmount = sgstAmount,
                        IgstPercent = igstPercent,
                        IgstAmount = igstAmount,
                        TotalGstAmount = totalGstAmount,
                        TotalAmount = totalAmount,

                        WarrantyClaimNo = $"{c.ClaimPrefix}{c.ClaimNo}",
                        WarrantyClaimDate = c.ClaimDate,
                        ChasisNo = c.ChassisNo,

                        // Read directly off the claim - no lookup/join needed.
                        LocationCode = c.LocationCode,
                        LocationName = c.LocationName,

                        PartyName = c.Supplier?.LedgerName,
                        CustomerName = customerName,
                        CustomerMobile = customerMobile,

                        WarrantyClaimStatus = claimStatus,
                        ApproverEngineerName = approverName,
                        ClaimAcceptRejectReason = uw?.RejectionReason,

                        PrnNo = prnNo,

                        WarrantyOrderStatus = orderStatus,
                        WarrantyOrderNo = order?.OrderNo,
                        WarrantyOrderDate = order?.OrderDate,
                        ErpPoNumber = order?.ErpPoNumber,
                        ErpPoDate = order?.ErpPoDate,

                        WarrantyInvoiceStatus = invoiceStatus,
                        WarrantyInvoiceNo = invoice != null ? $"{invoice.InvoicePrefix}{invoice.InvoiceNo}" : null,
                        WarrantyInvoiceDate = invoice?.InvoiceDate,

                        PackingSlipNo = packingSlipForLine != null ? $"{packingSlipForLine.SlipPrefix}{packingSlipForLine.SlipNo}" : null,
                        PackingSlipDate = packingSlipForLine?.SlipDate,

                        // GENUINELY UNCONFIRMED — see class-level comment.
                        DispatchNo = null,
                        DispatchDate = null,
                        DispatchReceivedStatus = null,
                        DispatchReceivedDate = null,
                        DispatchReceivedRemarks = null,
                        VerificationDate = null,
                        PackingConcern = null,
                        PackingConcernType = null,
                        PackingConcernRemarks = null,
                        MaterialConcern = null,
                        MaterialConcernType = null,
                        MaterialConcernRemarks = null
                    });
                }
            }

            // ── Post-shape filters: these depend on values resolved in Phase 3
            // (formatted job no, derived statuses), so they run in-memory. ──
            if (!string.IsNullOrWhiteSpace(filter.JobNo))
                result = result.Where(r => (r.JobNo ?? "").IndexOf(filter.JobNo, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            if (!string.IsNullOrWhiteSpace(filter.WarrantyClaimStatus))
                result = result.Where(r => string.Equals(r.WarrantyClaimStatus, filter.WarrantyClaimStatus, StringComparison.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(filter.WarrantyOrderStatus))
                result = result.Where(r => string.Equals(r.WarrantyOrderStatus, filter.WarrantyOrderStatus, StringComparison.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(filter.WarrantyInvoiceStatus))
                result = result.Where(r => string.Equals(r.WarrantyInvoiceStatus, filter.WarrantyInvoiceStatus, StringComparison.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                result = result.Where(r =>
                    (r.ChasisNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.WarrantyClaimNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.JobNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.RbillNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.LocationCode ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.LocationName ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.PartyName ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.WarrantyOrderNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.WarrantyInvoiceNo ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.ApproverEngineerName ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0
                ).ToList();
            }

            return result
                .OrderByDescending(r => r.WarrantyClaimDate)
                .ThenByDescending(r => r.WarrantyClaimNo)
                .ToList();
        }


        public async Task<List<StockAdjustmentReportViewModel>> GetStockAdjustmentReportAsync(DateTime fromDate, DateTime toDate, string? dealerCode, string? locationCode, string? locationDealerCode)
        {
            return await (
                from pa in _context.PartStockAdjustments
                join pd in _context.PartStockAdjustmentDetails
                    on pa.Id equals pd.AdjustmentId
                where pa.AdjustmentDate >= fromDate.Date
                   && pa.AdjustmentDate < toDate.Date.AddDays(1)
                   && (string.IsNullOrEmpty(dealerCode)
                       || DealerList(dealerCode).Contains(pa.DealerCode))
                   && (string.IsNullOrEmpty(locationCode)
                       || pa.LocationCode == locationCode)
                   && (string.IsNullOrEmpty(locationDealerCode)
                       || pa.DealerCode == locationDealerCode)

                select new StockAdjustmentReportViewModel
                {
                    PrefixNo = pa.PrefixNo,
                    AdjustmentDate = pa.AdjustmentDate,
                    DealerCode = pa.DealerCode,
                    LocationCode = pa.LocationCode,
                    DealerName = _context.DealerMasters
                        .Where(dm => dm.Dealercode == pa.DealerCode)
                        .OrderBy(dm => dm.Id)
                        .Select(dm => dm.Compname)
                        .FirstOrDefault(),
                    LocationName = _context.LocationMasters
                        .Where(location => location.Dealercode == pa.DealerCode
                            && location.Loccode == pa.LocationCode)
                        .OrderBy(location => location.Id)
                        .Select(location => location.Locname)
                        .FirstOrDefault(),
                    LocAreaIdNo = _context.LocationMasters
                        .Where(location => location.Dealercode == pa.DealerCode
                            && location.Loccode == pa.LocationCode)
                        .OrderBy(location => location.Id)
                        .Select(location => (int?)location.Locareaidno)
                        .FirstOrDefault(),

                    PartNo = pd.PartNo,
                    Description = pd.Description,

                    RateStock = pd.RateStock,
                    CurrentStock = pd.CurrentStock,
                    UpdateStock = pd.UpdateStock,
                    UpQuantityStg = pd.UpQuantityStg,
                    FinalQty = pd.FinalQty,

                    Remarks = pa.Remarks
                }
            )
            .OrderByDescending(x => x.AdjustmentDate)
            .ToListAsync();
        }


        //public async Task<object> ImportPartsStockDetailsExcelAsync(
        //IFormFile file,
        //string dealerCode,
        //string? locationCode,
        //string userId)
        //{
        //    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        //    if (ext != ".xlsx" && ext != ".xls")
        //        throw new ArgumentException("Only .xlsx or .xls files are supported.");

        //    // Expected Excel headers (row 1):
        //    // Part Code | Location Code | Bal.Qty
        //    var parsedRows = new List<(string PartCode, string LocCode, decimal Qty)>();

        //    using var stream = new MemoryStream();
        //    await file.CopyToAsync(stream);
        //    stream.Position = 0;

        //    using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        //    var ws = workbook.Worksheets.First();
        //    var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;

        //    for (int row = 2; row <= lastRow; row++)
        //    {
        //        var partCode = ws.Cell(row, 1).GetString().Trim();
        //        var rowLoc = ws.Cell(row, 2).GetString().Trim();
        //        var effectiveLoc = !string.IsNullOrWhiteSpace(locationCode) ? locationCode : rowLoc;

        //        if (string.IsNullOrWhiteSpace(partCode) || string.IsNullOrWhiteSpace(effectiveLoc))
        //            continue;

        //        if (!decimal.TryParse(ws.Cell(row, 3).GetString().Trim(), out var qty) || qty < 0)
        //            throw new ArgumentException($"Invalid Bal.Qty at row {row} for Part Code '{partCode}'.");

        //        parsedRows.Add((partCode, effectiveLoc, qty));
        //    }

        //    if (parsedRows.Count == 0)
        //        throw new ArgumentException("No valid rows found in Excel.");

        //    var partCodes = parsedRows.Select(r => r.PartCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        //    var validParts = await _context.ItemMasters
        //        .AsNoTracking()
        //        .Where(im => partCodes.Contains(im.Itemcode))
        //        .Select(im => im.Itemcode)
        //        .ToListAsync();
        //    var validPartSet = validParts.ToHashSet(StringComparer.OrdinalIgnoreCase);

        //    var missingParts = partCodes.Where(p => !validPartSet.Contains(p)).ToList();
        //    if (missingParts.Count > 0)
        //        throw new ArgumentException($"Unknown Part Code(s): {string.Join(", ", missingParts.Take(10))}");

        //    await using var tx = await _context.Database.BeginTransactionAsync();

        //    int updated = 0;
        //    int inserted = 0;

        //    foreach (var grp in parsedRows.GroupBy(r => new { Part = r.PartCode.ToUpperInvariant(), Loc = r.LocCode.ToUpperInvariant() }))
        //    {
        //        var finalQty = grp.Last().Qty;
        //        var partCode = grp.First().PartCode;
        //        var locCode = grp.First().LocCode;

        //        var existing = await _context.PartsInventories
        //            .FirstOrDefaultAsync(pi =>
        //                pi.VendorCode == dealerCode &&
        //                pi.DealerLocation == locCode &&
        //                pi.ItemCode == partCode &&
        //                pi.FinalStockFlag == "Y");

        //        int qtyInt = Convert.ToInt32(Math.Round(finalQty, MidpointRounding.AwayFromZero));

        //        if (existing != null)
        //        {
        //            existing.BatchClosingQty = qtyInt;
        //            existing.TransDate = DateOnly.FromDateTime(DateTime.Today);
        //            existing.UpdatedBy = userId;
        //            existing.UpdatedDate = DateTime.Now;
        //            updated++;
        //        }
        //        else
        //        {
        //            _context.PartsInventories.Add(new PartsInventory
        //            {
        //                TransId = Guid.NewGuid().ToString(),
        //                ItemCode = partCode,
        //                VoucherNo = "IMP-" + DateTime.Now.ToString("yyyyMMddHHmmss"),
        //                TransType = "TI",
        //                Potype = "IMPORT",
        //                BatchOpeningQty = 0,
        //                BatchTransQty = qtyInt,
        //                BatchClosingQty = qtyInt,
        //                TransDate = DateOnly.FromDateTime(DateTime.Today),
        //                DealerLocation = locCode,
        //                VendorCode = dealerCode,
        //                FinalStockFlag = "Y",
        //                TotalRate = 0,
        //                PurchaseRate = 0,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now
        //            });
        //            inserted++;
        //        }
        //    }

        //    await _context.SaveChangesAsync();
        //    await tx.CommitAsync();

        //    return new
        //    {
        //        success = true,
        //        importedCount = updated + inserted,
        //        updatedCount = updated,
        //        insertedCount = inserted,
        //        message = $"Imported successfully ({updated} updated, {inserted} inserted)."
        //    };
        //}

        private async Task UpsertOpeningBalanceAdjustmentAsync(
    string dealerCode,
    string locationCode,
    string partCode,
    string? description,
    decimal rate,
    int targetQty,
    string userId)
        {
            var header = await _context.PartStockAdjustments
                .Include(x => x.Details)
                .FirstOrDefaultAsync(x =>
                    x.DealerCode == dealerCode &&
                    x.LocationCode == locationCode &&
                    x.Remarks == "OPENING BALANCE");

            var today = DateTime.Today;

            if (header == null)
            {
                header = new PartStockAdjustment
                {
                    AdjustmentDate = today,
                    PrefixNo = "OB-IMP",
                    SrNo = 0,
                    DealerCode = dealerCode,
                    LocationCode = locationCode,
                    Remarks = "OPENING BALANCE",
                    Status = "Approved",
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now,
                    Details = new List<PartStockAdjustmentDetail>
            {
                new PartStockAdjustmentDetail
                {
                    PartNo = partCode,
                    Description = description ?? partCode,
                    RateStock = rate,
                    CurrentStock = 0,
                    UpdateStock = targetQty,
                    UpQuantityStg = targetQty,
                    FinalQty = targetQty,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                }
            }
                };
                _context.PartStockAdjustments.Add(header);
                return;
            }

            var detail = header.Details.FirstOrDefault(d =>
                string.Equals(d.PartNo, partCode, StringComparison.OrdinalIgnoreCase));

            if (detail == null)
            {
                header.Details.Add(new PartStockAdjustmentDetail
                {
                    AdjustmentId = header.Id,
                    PartNo = partCode,
                    Description = description ?? partCode,
                    RateStock = rate,
                    CurrentStock = 0,
                    UpdateStock = targetQty,
                    UpQuantityStg = targetQty,
                    FinalQty = targetQty,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                });
            }
            else
            {
                detail.UpdateStock = targetQty;
                detail.UpQuantityStg = targetQty;
                detail.FinalQty = targetQty;
            }

            header.AdjustmentDate = today;
        }
    }
}
