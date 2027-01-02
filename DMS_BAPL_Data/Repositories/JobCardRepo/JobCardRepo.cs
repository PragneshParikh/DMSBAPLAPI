using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Data.Repositories.AgreeTaxcodeRepo;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.ExtendedProperties;
using DocumentFormat.OpenXml.Office2010.Excel;
using DocumentFormat.OpenXml.Office2016.Drawing.ChartDrawing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Crypto.Engines;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using static DMS_BAPL_Utils.ViewModels.RepairBillViewModel;

namespace DMS_BAPL_Data.Repositories.JobCardRepo
{
    public class JobCardRepo : IJobCardRepo
    {
        // ------------------------------------------------------------------------------------------------------------
        // 31.12.2026 dbo.ServicehistoryNewDMS (merged Cogxim service history + JobCardScanner job cards) in the job card
        // chassis search of every job type except PDI. Read with plain SQL (the table is not in the EF model); a missing
        // table only skips this step.
        // ------------------------------------------------------------------------------------------------------------
        private sealed class ShNewRow
        {
            public int Id { get; set; }
            public string? DealerCode { get; set; }
            public string? JobNo { get; set; }
            public DateTime? JobDate { get; set; }
            public string? CompName { get; set; }
            public string? Location { get; set; }
            public string? Model { get; set; }
            public string? RegNo { get; set; }
            public string? EngineNo { get; set; }
            public string? ChassisNo { get; set; }
            public decimal? Kms { get; set; }
            public string? BatterySerialNo1 { get; set; }
            public string? PartyName { get; set; }
            public string? MobileNumber { get; set; }
            public string? Supervisor { get; set; }
            public string? Technician { get; set; }
            public DateTime? SaleDate { get; set; }
            public string? JobStatus { get; set; }
        }

        // ------------------------------------------------------------------------------------------------------------
        // 31.12.2026 LIVE vehicle master for the job card: ChassisDetails (Reg No) and ChassisBatteryDetails (motor,
        // battery, charger, controller, converter - edited in Vehicle Info Update). One chassis has several rows (one per
        // slot "OrderNo" and per change); the job card shows slot 1 (lowest slot), its latest value (UpdatedDate/CreatedDate),
        // exactly as /vehicle-info shows it. Before, the job card took the newest ROW, which is often a partial row
        // (e.g. only battery 2) - motor / charger then came empty or stale.
        // ------------------------------------------------------------------------------------------------------------
        private static string? LatestSlot1(IEnumerable<ChassisBatteryDetail> rows, Func<ChassisBatteryDetail, string?> val, Func<ChassisBatteryDetail, int?> slot)
        {
            var withVal = rows.Where(r => !string.IsNullOrWhiteSpace(val(r))).ToList();
            if (withVal.Count == 0) return null;
            var first = withVal.Min(r => slot(r) ?? 1);
            return withVal.Where(r => (slot(r) ?? 1) == first)
                .OrderByDescending(r => r.UpdatedDate ?? r.CreatedDate).ThenByDescending(r => r.Id)
                .Select(r => val(r)!.Trim()).First();
        }

        private async Task ApplyLiveVehicleMasterAsync(List<LotInspectionChassisVM> data)
        {
            // 01.01.2027 components = the slot changed LAST per type (Battery 1-4, Motor / Charger / Controller /
            // Converter 1-2, see VehicleMasterHelper); insurance = VDN form / Vehicle Info Update (or ChassisInsurance)
            try
            {
                var keys = data.Where(d => !string.IsNullOrWhiteSpace(d.ChassisNumber)).Select(d => d.ChassisNumber.Trim()).Distinct().ToList();
                if (keys.Count == 0) return;
                var comp = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetLiveComponentsAsync(_context, keys);
                var ins = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetInsuranceAsync(_context, keys);
                var reg = (await _context.ChassisDetails.AsNoTracking().Where(x => keys.Contains(x.ChassisNo) && x.RegNo != null && x.RegNo != "")
                        .Select(x => new { x.ChassisNo, x.RegNo }).ToListAsync())
                    .GroupBy(x => x.ChassisNo.Trim().ToUpper()).ToDictionary(g => g.Key, g => g.First().RegNo!.Trim());

                foreach (var d in data)
                {
                    var k = d.ChassisNumber.Trim().ToUpper();
                    if (reg.TryGetValue(k, out var rn) && !string.IsNullOrWhiteSpace(rn)) d.RegisterNo = rn;
                    if (ins.TryGetValue(k, out var i))
                    {
                        d.InsNo = i.InsNo;
                        d.InsStartDate = i.InsStartDate;
                        d.InsuranceLedgerId = i.InsuranceLedgerId;
                        d.InsuranceCompany = i.InsuranceCompany;
                        if (i.InsExpDate.HasValue) d.InsuranceExpDate = i.InsExpDate;
                    }
                    if (!comp.TryGetValue(k, out var c)) continue;
                    d.MotorNo = c.MotorNo ?? d.MotorNo;
                    d.BatteryNumber = c.BatteryNo ?? d.BatteryNumber;
                    d.ChargerNumber = c.ChargerNo ?? d.ChargerNumber;
                    d.ControllerNo = c.ControllerNo ?? d.ControllerNo;
                    d.ConverterNo = c.ConverterNo ?? d.ConverterNo;
                    if (c.BatteryNo != null)
                    {
                        d.BatteryMake = string.IsNullOrWhiteSpace(c.BatteryMake) ? d.BatteryMake : c.BatteryMake;
                        d.BatteryCapacity = string.IsNullOrWhiteSpace(c.BatteryCapacity) ? d.BatteryCapacity : c.BatteryCapacity;
                        d.BatteryChemestry = string.IsNullOrWhiteSpace(c.BatteryChemical) ? d.BatteryChemestry : c.BatteryChemical;
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine($"Live vehicle master skipped: {ex.Message}"); }
        }

        /// <summary>
        /// 31.12.2026 / 01.01.2027 a job card saved with a Reg No / motor / battery / charger / controller / converter
        /// different from the vehicle master writes it back: ChassisDetails.RegNo + newest sale bill detail, and the
        /// component into the slot the job card showed (the slot changed last, else slot 1), logged in
        /// ChassisComponentLog. The next job card, estimate, Vehicle Info Update and Repo Billing then show the same.
        /// Empty values never clear the master.
        /// </summary>
        private async Task SyncVehicleMasterFromJobCardAsync(string? chassisNo, JobCardCustomerVM? cust, JobCardBatteryVM? bat, string? userId)
        {
            if (string.IsNullOrWhiteSpace(chassisNo)) return;
            var ch = chassisNo.Trim();
            static string N(string? v) => DMS_BAPL_Data.Helpers.VehicleMasterHelper.Norm(v);
            var who = string.IsNullOrWhiteSpace(userId) ? "JobCard" : userId;

            var newReg = cust?.RegisterNo?.Trim();
            if (!string.IsNullOrWhiteSpace(newReg))
            {
                var master = await _context.ChassisDetails.FirstOrDefaultAsync(x => x.ChassisNo == ch);
                if (master != null && N(newReg) != N(master.RegNo))
                {
                    master.RegNo = newReg; master.UpdatedBy = who; master.UpdatedDate = DateTime.Now;
                }
                var sale = await (from d in _context.VehicleSaleBillDetails
                                  join h in _context.VehicleSaleBillHeaders on d.VehicleSaleBillId equals h.Id
                                  where d.ChassisNo == ch && !h.IsDeleted
                                  orderby (d.UpdatedDate ?? d.CreatedDate) descending, d.Id descending
                                  select d).FirstOrDefaultAsync();
                if (sale != null && N(newReg) != N(sale.RegNo))
                {
                    sale.RegNo = newReg; sale.UpdatedBy = who; sale.UpdatedDate = DateTime.Now;
                }
            }

            var live = (await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetLiveComponentsAsync(_context, new[] { ch }))
                .GetValueOrDefault(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Key(ch)) ?? new DMS_BAPL_Data.Helpers.LiveComponents();
            var rows = await _context.ChassisBatteryDetails.Where(x => x.ChassisNo == ch).ToListAsync();
            var changes = new List<(string Type, int Slot, string? Old, string New)>();
            void Put(string type, string? value, string? current, int? currentSlot, Func<ChassisBatteryDetail, string?> get,
                     Action<ChassisBatteryDetail, string> set, Func<ChassisBatteryDetail, int?> slot, Action<ChassisBatteryDetail, int> markSlot)
            {
                if (string.IsNullOrWhiteSpace(value) || N(current) == N(value)) return;
                var s = currentSlot ?? 1;
                var row = rows.Where(r => (slot(r) ?? 0) == s && !string.IsNullOrWhiteSpace(get(r)))
                              .OrderByDescending(r => r.UpdatedDate ?? r.CreatedDate).ThenByDescending(r => r.Id).FirstOrDefault()
                          ?? rows.Where(r => (slot(r) ?? 0) == s).OrderByDescending(r => r.UpdatedDate ?? r.CreatedDate).FirstOrDefault();
                if (row == null)
                {
                    row = new ChassisBatteryDetail { ChassisNo = ch, CreatedBy = who, CreatedDate = DateTime.Now };
                    _context.ChassisBatteryDetails.Add(row);
                    rows.Add(row);
                }
                else { row.UpdatedBy = who; row.UpdatedDate = DateTime.Now; }
                markSlot(row, s);
                set(row, value.Trim());
                changes.Add((type, s, current, value.Trim()));
            }
            Put(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Motor, cust?.MotorNo, live.MotorNo, live.MotorSlot,
                x => x.MotorNo, (x, v) => x.MotorNo = v, x => x.MotorOrderNo, (x, n) => x.MotorOrderNo = n);
            Put(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Battery, bat?.BatterySerialNo ?? cust?.BatteryNo, live.BatteryNo, live.BatterySlot,
                x => x.BatteryNo, (x, v) => x.BatteryNo = v, x => x.BatteryOrderNo, (x, n) => x.BatteryOrderNo = n);
            Put(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Charger, bat?.ChargerNo, live.ChargerNo, live.ChargerSlot,
                x => x.ChargerNo, (x, v) => x.ChargerNo = v, x => x.ChargerOrderNo, (x, n) => x.ChargerOrderNo = n);
            Put(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Controller, bat?.ControllerNo, live.ControllerNo, live.ControllerSlot,
                x => x.ControllerNo, (x, v) => x.ControllerNo = v, x => x.ControllerOrderNo, (x, n) => x.ControllerOrderNo = n);
            Put(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Converter, bat?.ConverterNo, live.ConverterNo, live.ConverterSlot,
                x => x.ConverterNo, (x, v) => x.ConverterNo = v, x => x.ConverterOrderNo, (x, n) => x.ConverterOrderNo = n);
            foreach (var c in changes)
                await DMS_BAPL_Data.Helpers.VehicleMasterHelper.LogChangeAsync(_context, ch, c.Type, c.Slot, c.Old, c.New, who, "JobCard");
        }

        private sealed class OwnerRow
        {
            public string ChassisNo { get; set; } = "";
            public DateTime? TransDate { get; set; }
            public int? LedgerId { get; set; }
            public string? LedgerName { get; set; }
            public string? MobileNumber { get; set; }
        }

        private sealed class OpenJobRow
        {
            public string ChassisNo { get; set; } = "";
            public string? Jobprefix { get; set; }
            public int? JobNo { get; set; }
            public string? DealerCode { get; set; }
            public DateTime CreatedDate { get; set; }
            public string? OpenedBy { get; set; }
        }

        private async Task MergeServiceHistoryNewDmsAsync(List<LotInspectionChassisVM> data, string? t, string? regKey,
            bool isSuperAdmin, string? dealer, bool byChassisOnly = false, bool byRegOnly = false)
        {
            try
            {
                var known = data.Where(d => !string.IsNullOrWhiteSpace(d.ChassisNumber))
                    .Select(d => d.ChassisNumber.Trim().ToUpper()).Distinct().ToList();
                var knownJson = System.Text.Json.JsonSerializer.Serialize(known);
                // 31.12.2026 speed: 2-3 characters match from the start ('p6%', index), 4+ anywhere; a Reg No of 2-3
                // characters only when it starts with 2 letters (state code)
                var any = t == null ? null : (t.Trim().Length < 4 || _startsOnlySearch ? t.Trim() + "%" : "%" + t.Trim() + "%");
                var like = byRegOnly ? null : any;   // chassis pattern (null = no chassis match)
                bool regLike = !string.IsNullOrWhiteSpace(regKey) && (byRegOnly || System.Text.RegularExpressions.Regex.IsMatch(regKey!, "^[A-Za-z]{2}"));
                var regRaw = byChassisOnly || string.IsNullOrWhiteSpace(regKey) || (regKey!.Length >= 4 && !_startsOnlySearch)
                             || (!byRegOnly && (regKey.Length < 2 || !regLike)) ? null : regKey + "%";
                // 02.01.2027 first pass (_startsOnlySearch): the normalised Reg No only from the start and only for
                // reg-like text - "%p6ded%" on REPLACE(...) scanned the whole service history
                var regNorm = byChassisOnly || string.IsNullOrWhiteSpace(regKey) || regKey!.Length < 4 ? null
                             : _startsOnlySearch ? (regLike ? regKey + "%" : null) : "%" + regKey + "%";
                var dlr = isSuperAdmin ? null : dealer;

                // step 1: at most 60 matching chassis (typed text, this dealer) + the chassis already found;
                // step 2: the latest history job of only those chassis
                var rows = await _context.Database.SqlQuery<ShNewRow>($@"
                    WITH c AS (
                        SELECT CAST(value AS varchar(50)) AS ChassisNo FROM OPENJSON({knownJson})
                        UNION
                        SELECT TOP 60 x.ChassisNo FROM (
                            SELECT DISTINCT s.ChassisNo FROM dbo.ServicehistoryNewDMS s
                            WHERE {any} IS NOT NULL AND ({dlr} IS NULL OR s.DealerCode = {dlr})
                              AND ( ({like} IS NOT NULL AND s.ChassisNo LIKE {like})
                                 OR ({regRaw} IS NOT NULL AND s.RegNo LIKE {regRaw})
                                 OR ({regNorm} IS NOT NULL AND REPLACE(REPLACE(s.RegNo, ' ', ''), '-', '') LIKE {regNorm}) )
                        ) x ORDER BY x.ChassisNo
                    ),
                    m AS (
                        SELECT s.Id, s.DealerCode, s.JobNo, CAST(s.JobDate AS datetime2) AS JobDate, s.CompName, s.Location,
                               s.Model, s.RegNo, s.EngineNo, UPPER(LTRIM(RTRIM(s.ChassisNo))) AS ChassisNo,
                               CAST(s.KMS AS decimal(18,2)) AS Kms, s.BatterySerialNo1, s.PartyName, s.MobileNumber,
                               s.Supervisor, s.Technician, CAST(s.SaleDate AS datetime2) AS SaleDate, s.JobStatus,
                               ROW_NUMBER() OVER (PARTITION BY s.ChassisNo ORDER BY s.JobDate DESC, s.Id DESC) AS rn
                        FROM dbo.ServicehistoryNewDMS s
                        WHERE s.ChassisNo IN (SELECT ChassisNo FROM c)
                    )
                    SELECT Id, DealerCode, JobNo, JobDate, CompName, Location, Model, RegNo, EngineNo, ChassisNo, Kms,
                           BatterySerialNo1, PartyName, MobileNumber, Supervisor, Technician, SaleDate, JobStatus
                    FROM m WHERE rn = 1
                    OPTION (RECOMPILE)").ToListAsync();   // 02.01.2027 plan per dealer / pattern: seeks the dealer's rows

                var hist = rows.Where(r => !string.IsNullOrWhiteSpace(r.ChassisNo))
                    .GroupBy(r => r.ChassisNo!).ToDictionary(g => g.Key, g => g.First());

                // vehicles only in the history: add them to the list
                foreach (var h in hist.Values)
                {
                    if (known.Contains(h.ChassisNo!)) continue;
                    known.Add(h.ChassisNo!);
                    data.Add(new LotInspectionChassisVM
                    {
                        InvoiceNo = "",
                        ChassisNumber = h.ChassisNo!,
                        CustomerLedgerId = 0,
                        CustomerName = h.PartyName,
                        CustomerMobile = h.MobileNumber,
                        ModelName = h.Model,
                        RegisterNo = h.RegNo,
                        SaleDate = h.SaleDate,
                        MotorNo = h.EngineNo,
                        BatteryNumber = h.BatterySerialNo1,
                        VehiclePrevkms = h.Kms.HasValue ? (int)h.Kms.Value : null
                    });
                }

                if (data.Count == 0) return;
                var allChassis = data.Select(d => d.ChassisNumber.Trim().ToUpper()).Distinct().ToList();

                // latest DMS job card of each chassis (km and customer)
                var dmsLast = await (
                        from jh in _context.JobCardHeaders.AsNoTracking()
                        join jc in _context.JobCardCustomers.AsNoTracking() on jh.Id equals jc.JobCardHeaderId
                        where jh.IsDelete != true && jh.Chassisno != null && allChassis.Contains(jh.Chassisno)
                        select new { Chassis = jh.Chassisno!, jh.Id, jh.CreatedDate, jh.Vehiclekms, jc.CustomerName, jc.CustomerMobile, jc.CustomerLedgerId })
                    .ToListAsync();
                var dmsByChassis = dmsLast.GroupBy(x => x.Chassis.Trim().ToUpper())
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedDate).ThenByDescending(x => x.Id).First());

                // open DMS job card: no billed Repair Bill and no Material Transfer (same rule as the save check)
                var open = await _context.Database.SqlQuery<OpenJobRow>($@"
                    SELECT UPPER(LTRIM(RTRIM(j.Chassisno))) AS ChassisNo, j.Jobprefix, j.JobNo, j.DealerCode, j.CreatedDate,
                           COALESCE(u.UserName, u.Email, j.CreatedBy) AS OpenedBy
                    FROM dbo.JobCardHeader j
                    LEFT JOIN dbo.AspNetUsers u ON u.Id = j.CreatedBy
                    WHERE ISNULL(j.IsDelete, 0) = 0 AND ISNULL(j.IsMaterialTransfer, 0) = 0
                      AND j.Chassisno IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({System.Text.Json.JsonSerializer.Serialize(allChassis)}))
                      AND NOT EXISTS (SELECT 1 FROM dbo.RepairBillHeader r WHERE r.JobId = j.Id AND ISNULL(r.IsDelete, 0) = 0 AND r.RepairbillStatus = 'Billed')").ToListAsync();
                var openByChassis = open.GroupBy(o => o.ChassisNo).ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.CreatedDate).First());

                // 31.12.2026 owner change (Repo / D2D: ChassisDetailsD2DHistory) of the chassis - wins when it is newer
                // than the last job (the vehicle now belongs to the new party)
                var owners = await _context.Database.SqlQuery<OwnerRow>($@"
                    SELECT c.ChassisNo, h.TransDate, c.LedgerId, l.LedgerName, l.MobileNumber
                    FROM dbo.ChassisDetails c
                    OUTER APPLY (SELECT TOP 1 CAST(x.TransDate AS datetime2) AS TransDate FROM dbo.ChassisDetailsD2DHistory x
                                 WHERE x.ChassisNo = c.ChassisNo ORDER BY x.TransDate DESC) h
                    LEFT JOIN dbo.LedgerMaster l ON l.Id = c.LedgerId
                    WHERE c.ChassisNo IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({System.Text.Json.JsonSerializer.Serialize(allChassis)}))").ToListAsync();
                var ownerByChassis = owners.Where(o => !string.IsNullOrWhiteSpace(o.ChassisNo))
                    .GroupBy(o => o.ChassisNo.Trim().ToUpper()).ToDictionary(g => g.Key, g => g.First());

                foreach (var d in data)
                {
                    var key = d.ChassisNumber.Trim().ToUpper();
                    hist.TryGetValue(key, out var h);
                    dmsByChassis.TryGetValue(key, out var dj);

                    // last km = highest of the latest DMS job card and the latest history job
                    var hk = h?.Kms.HasValue == true ? (int?)h.Kms!.Value : null;
                    var best = new[] { d.VehiclePrevkms, dj?.Vehiclekms, hk }.Where(x => x.HasValue).Select(x => x!.Value).DefaultIfEmpty(-1).Max();
                    d.VehiclePrevkms = best >= 0 ? best : null;

                    // last customer = customer of the latest job (DMS job card or history)
                    var dmsDate = dj?.CreatedDate;
                    var histDate = h?.JobDate;
                    if (dj != null && (histDate == null || dmsDate >= histDate))
                    {
                        d.LastJobPartyName = dj.CustomerName; d.LastJobMobile = dj.CustomerMobile;
                        d.LastJobLedgerId = dj.CustomerLedgerId; d.LastJobDate = dmsDate; d.LastJobSource = "DMS";
                    }
                    else if (h != null && !string.IsNullOrWhiteSpace(h.PartyName))
                    {
                        d.LastJobPartyName = h.PartyName; d.LastJobMobile = h.MobileNumber;
                        d.LastJobLedgerId = null; d.LastJobDate = histDate; d.LastJobSource = "History";
                    }
                    if (ownerByChassis.TryGetValue(key, out var ow) && ow.LedgerId > 0 && ow.TransDate != null
                        && !string.IsNullOrWhiteSpace(ow.LedgerName) && (d.LastJobDate == null || ow.TransDate > d.LastJobDate))
                    {
                        d.LastJobPartyName = ow.LedgerName; d.LastJobMobile = ow.MobileNumber;
                        d.LastJobLedgerId = ow.LedgerId; d.LastJobDate = ow.TransDate; d.LastJobSource = "Owner change";
                    }

                    // open job card: DMS (blocks a new one) or a history job not closed (warning)
                    if (openByChassis.TryGetValue(key, out var o))
                    {
                        d.OpenJobCardNo = $"{o.Jobprefix}{o.JobNo}";
                        d.OpenJobOpenedBy = o.OpenedBy;
                        d.OpenJobDate = o.CreatedDate;
                        d.OpenJobDealer = o.DealerCode;
                        d.OpenJobInDms = true;
                    }
                    else if (h != null && !string.IsNullOrWhiteSpace(h.JobStatus) && !h.JobStatus.Trim().Equals("Closed", StringComparison.OrdinalIgnoreCase))
                    {
                        d.OpenJobCardNo = h.JobNo;
                        d.OpenJobOpenedBy = string.Join(" / ", new[] { h.Supervisor, h.Technician }.Where(x => !string.IsNullOrWhiteSpace(x)));
                        d.OpenJobDate = h.JobDate;
                        d.OpenJobDealer = string.IsNullOrWhiteSpace(h.Location) ? h.CompName ?? h.DealerCode : h.Location;
                        d.OpenJobInDms = false;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ServicehistoryNewDMS merge skipped: {ex.Message} | {ex.InnerException?.Message}");
            }
        }

        private readonly BapldmsvadContext _context;
        private readonly JobCardScannerDbContext _jobCardScannerContext;

        public JobCardRepo(BapldmsvadContext context, JobCardScannerDbContext jobCardScannerContext)
        {
            _context = context;
            _jobCardScannerContext = jobCardScannerContext;
        }
        // bind jobtype dropdown
        public async Task<List<JobCardViewModel>> GetJobtype()
        {
            return await _context.JobTypes
                .Select(j => new JobCardViewModel
                {
                    JobTypeId = j.Id,
                    JobtypeName = j.JobTypeName
                })
                .ToListAsync();
        }
        // bind service head dropdown based on job type
        public async Task<List<ServiceHeadViewModel>> GetServiceHead(int jobTypeId)
        {
            return await _context.ServiceHeads
                .Where(x => x.JobTypeId == jobTypeId)
                .Select(x => new ServiceHeadViewModel
                {
                    ServiceHeadId = x.Id,
                    ServiceHeadName = x.ServiceHeadName
                }).ToListAsync();
        }
        // bind service type dropdown based on service head
        public async Task<List<ServiceTypeViewModel>> GetServiceType(int serviceHeadId)
        {
            return await _context.ServiceTypes
                .Where(x => x.ServiceHeadId == serviceHeadId)
                .Select(x => new ServiceTypeViewModel
                {
                    ServiceTypeId = x.Id,
                    ServiceTypeName = x.ServiceTypeName
                }).ToListAsync();
        }
        // get service data based on job type
        public async Task<List<ServiceDataViewModel>> GetServiceDataByJobType(string jobTypeName)
        {
            var result = await (from jt in _context.JobTypes
                                join sh in _context.ServiceHeads on jt.JobTypeName equals sh.ServiceHeadName
                                join st in _context.ServiceTypes on sh.Id equals st.ServiceHeadId
                                where jt.JobTypeName == jobTypeName
                                select new ServiceDataViewModel
                                {
                                    JobTypeName = jt.JobTypeName,
                                    ServiceHead = sh.ServiceHeadName,
                                    ServiceType = st.ServiceTypeName
                                }).ToListAsync();

            return result;
        }
        //public async Task<List<LotInspectionChassisVM>> GetAllInspectedLotChassisAsync(string dealerCode, int jobTypeId)

        //{
        //    try
        //    {

        //        if (dealerCode?.Trim().ToLower() == "null")
        //        {
        //            dealerCode = null;
        //        }

        //        bool isSuperAdmin = string.IsNullOrWhiteSpace(dealerCode);
        //        if (jobTypeId == 1)
        //        {
        //            // ===================== PDI =====================
        //            var data = await (
        //                from h in _context.LotinspectionHeaders

        //                join d in _context.LotinspectionDetails
        //                  on h.Id equals d.LotHeaderId
        //                join v in _context.ChassisDetails
        //                  on d.ChassisNo equals v.ChassisNo

        //                join dealerLg in _context.LedgerMasters.Where(x => x.LedgerType == "Dealer")
        //                on v.DealerId equals dealerLg.DealerCode

        //                join i in _context.ItemMasters
        //                    on v.ItemCode equals i.Itemcode

        //                let vc = _context.ChassisBatteryDetails
        //                 .Where(x => x.ChassisNo == v.ChassisNo)
        //                 .OrderByDescending(x => x.CreatedDate)
        //                 .FirstOrDefault()


        //                let existingjobCard = _context.JobCardHeaders
        //                    .Where(j => j.Chassisno == v.ChassisNo && j.IsDelete != true || j.IsDelete == null)
        //                    .OrderByDescending(j => j.CreatedDate)
        //                    .FirstOrDefault()


        //                join o in _context.OemmodelMasters
        //                    on i.Oemmodelname.Trim().ToLower()
        //                    equals o.ModelName.Trim().ToLower()
        //                    into oGroup

        //                from o in oGroup.DefaultIfEmpty()


        //                where h.IsLotInspected == true
        //                 && v.SaleDate == null
        //                //&& (h.IsD2d == true || h.IsD2d == null) 
        //                && (isSuperAdmin || v.DealerId == dealerCode)

        //                select new LotInspectionChassisVM
        //                {
        //                    InvoiceNo = h.InvoiceNo,
        //                    ChassisNumber = v.ChassisNo,

        //                    CustomerLedgerId = dealerLg.Id,
        //                    CustomerName = dealerLg.LedgerName,
        //                    CustomerMobile = dealerLg.MobileNumber,
        //                    InwardType = h.InwardType,
        //                    VehiclePrevkms = existingjobCard != null ? existingjobCard.Vehiclekms : null,


        //                    ModelName = i.Itemname,
        //                    RegisterNo = v.RegNo,
        //                    BatteryNumber = vc.BatteryNo,
        //                    ChargerNumber = vc.ChargerNo,
        //                    ControllerNo = vc.ControllerNo,
        //                    BatteryMake = vc.BatteryMake,
        //                    BatteryCapacity = vc.BatteryCapacity,
        //                    BatteryChemestry = vc.BatteryChemical,
        //                    ConverterNo = vc.ConverterNo,
        //                    MotorNo = vc.MotorNo,

        //                    oemModelId = o != null ? o.Id : 0
        //                }
        //            ).Distinct().ToListAsync();

        //            return data;
        //        }
        //        else
        //        {
        //            // ===================== SALE / SERVICE =====================
        //            var data = await (
        //            from h in _context.LotinspectionHeaders

        //            join d in _context.LotinspectionDetails
        //            on h.Id equals d.LotHeaderId

        //            join v in _context.ChassisDetails
        //            on d.ChassisNo equals v.ChassisNo

        //            join i in _context.ItemMasters
        //            on v.ItemCode equals i.Itemcode

        //            join vsd in _context.VehicleSaleBillDetails
        //            on d.ChassisNo equals vsd.ChassisNo

        //            join vsh in _context.VehicleSaleBillHeaders
        //            on vsd.VehicleSaleBillId equals vsh.Id

        //            join custLg in _context.LedgerMasters
        //            on v.LedgerId equals custLg.Id

        //            join o in _context.OemmodelMasters
        //            on i.Oemmodelname.Trim().ToLower()
        //            equals o.ModelName.Trim().ToLower()
        //            into oGroup

        //            from o in oGroup.DefaultIfEmpty()

        //            let vc = _context.ChassisBatteryDetails
        //            .Where(x => x.ChassisNo == v.ChassisNo)
        //            .OrderByDescending(x => x.CreatedDate)
        //            .FirstOrDefault()

        //            let existingjobCardaftersale = _context.JobCardHeaders
        //                .Where(j => j.Chassisno == v.ChassisNo && j.IsDelete != true)
        //                .OrderByDescending(j => j.CreatedDate)
        //                .FirstOrDefault()

        //            where h.IsLotInspected == true
        //            && (isSuperAdmin || v.DealerId == dealerCode)
        //            && v.SaleDate != null

        //            select new LotInspectionChassisVM
        //            {
        //                InvoiceNo = h.InvoiceNo,
        //                ChassisNumber = d.ChassisNo,
        //                CustomerLedgerId = custLg.Id,
        //                CustomerName = custLg.LedgerName,
        //                CustomerMobile = custLg.MobileNumber,
        //                SaleDate = v.SaleDate,
        //                ModelName = i.Itemname,
        //                RegisterNo = v.RegNo,
        //                InsuranceExpDate = vsd.InsExpDate,
        //                InwardType = h.InwardType,
        //                VehiclePrevkms = existingjobCardaftersale != null ? existingjobCardaftersale.Vehiclekms : null,

        //                // Latest Battery Details
        //                BatteryNumber = vc != null ? vc.BatteryNo : null,
        //                ChargerNumber = vc != null ? vc.ChargerNo : null,
        //                ControllerNo = vc != null ? vc.ControllerNo : null,
        //                BatteryMake = vc != null ? vc.BatteryMake : null,
        //                BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
        //                BatteryChemestry = vc != null ? vc.BatteryChemical : null,
        //                ConverterNo = vc != null ? vc.ConverterNo : null,
        //                MotorNo = vc != null ? vc.MotorNo : null,

        //                oemModelId = o != null ? o.Id : 0
        //            }
        //            ).Distinct().ToListAsync();

        //            foreach (var item in data)
        //            {
        //                if (!item.SaleDate.HasValue)
        //                    continue;

        //                var completedServiceCount = await (
        //                from jh in _context.JobCardHeaders
        //                join jc in _context.JobCardCustomers
        //                on jh.Id equals jc.JobCardHeaderId
        //                where jc.ChassisNo == item.ChassisNumber
        //                && jh.Jobtype != 1
        //                select jh.Id
        //                ).CountAsync();

        //                var nextSchedule = await _context.ModelwiseServiceSchedules
        //                .Where(x => x.OemmodelId == item.oemModelId)
        //                .OrderBy(x => x.Seqno)
        //                .Skip(completedServiceCount)
        //                .FirstOrDefaultAsync();

        //                if (nextSchedule != null)
        //                {
        //                    item.NextserviceDueDate =
        //                    item.SaleDate.Value.Date.AddDays(nextSchedule.DaysFrom);
        //                }
        //            }

        //            var warranties = await _context.OemmodelWarranties
        //            .GroupBy(x => x.OemmodelId)
        //            .Select(g => g.OrderByDescending(x => x.EffectiveDate).FirstOrDefault())
        //            .ToListAsync();

        //            foreach (var item in data)
        //            {
        //                var warranty = warranties
        //                .FirstOrDefault(x => x.OemmodelId == item.oemModelId);

        //                if (warranty != null)
        //                {
        //                    item.OdoReading = warranty.Odoreading;
        //                    item.Duration = warranty.Duration;
        //                    item.DurationType = warranty.DurationType;
        //                    item.EffectiveDate = warranty.EffectiveDate;

        //                    item.ExpireWarrentyDate =
        //                    warranty.EffectiveDate == null
        //                    ? null
        //                    : warranty.DurationType == "MONTH"
        //                    ? warranty.EffectiveDate.Value.AddMonths((int)(warranty.Duration ?? 0))
        //                    : warranty.DurationType == "YEAR"
        //                    ? warranty.EffectiveDate.Value.AddYears((int)(warranty.Duration ?? 0))
        //                    : warranty.EffectiveDate;
        //                }
        //            }

        //            return data;
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Console.WriteLine(ex.Message);
        //        return new List<LotInspectionChassisVM>();
        //    }
        //}

        // Method: GetAllInspectedLotChassisAsync
        // Method: GetAllInspectedLotChassisAsync
        // ------------------------------------------------------------------------------------------------------------
        // 02.01.2027 speed: a chassis / Reg No is typed from its start, so the search first looks only at numbers
        // STARTING with the text (answered from the indexes in a moment). Only when nothing starts with it does it
        // search anywhere inside the numbers (slow, scans the tables) - "p6ded" took long because it always did.
        // ------------------------------------------------------------------------------------------------------------
        private bool _startsOnlySearch;

        public async Task<List<LotInspectionChassisVM>> GetAllInspectedLotChassisAsync(string dealerCode, int jobTypeId,bool useServiceHistoryVehicle = false, string? term = null, string? locationCode = null, string? searchBy = null)
        {
            var t = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
            if (t == null || t.Length < 4)
                return await GetAllInspectedLotChassisCoreAsync(dealerCode, jobTypeId, useServiceHistoryVehicle, term, locationCode, searchBy);
            try
            {
                _startsOnlySearch = true;
                var first = await GetAllInspectedLotChassisCoreAsync(dealerCode, jobTypeId, useServiceHistoryVehicle, term, locationCode, searchBy);
                if (first.Count > 0) return first;
            }
            finally { _startsOnlySearch = false; }
            return await GetAllInspectedLotChassisCoreAsync(dealerCode, jobTypeId, useServiceHistoryVehicle, term, locationCode, searchBy);
        }

        private async Task<List<LotInspectionChassisVM>> GetAllInspectedLotChassisCoreAsync(string dealerCode, int jobTypeId, bool useServiceHistoryVehicle, string? term, string? locationCode, string? searchBy)
        {
            try
            {
                if (dealerCode?.Trim().ToLower() == "null")
                {
                    dealerCode = null;
                }

                bool isSuperAdmin = string.IsNullOrWhiteSpace(dealerCode);
                var normalizedDealerCode = dealerCode?.Trim().ToUpper();
                // 24.12.2026 typed search: only chassis / reg nos containing the text (the job card's chassis box
                // asks this while the full list is still loading, so a match shows in a second instead of minutes)
                var t = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
                // 28.12.2026 typed search was slow for short text ("p6" matches almost every chassis): the heavy query
                // below ran for all of them. Now the matching chassis numbers are picked first (cheap, at most
                // ChassisMatchLimit, chassis starting with the text first) and only those go through the heavy query.
                const int ChassisMatchLimit = 60;

                // 29.12.2026 the chassis box also finds a vehicle by its Reg No (spaces / dashes ignored: "MH12AB1234" finds
                // "MH 12 AB 1234"): chassis numbers whose registration (job cards, service history, chassis master) matches
                var regKey = t == null ? null : t.Replace(" ", "").Replace("-", "");
                // 31.12.2026 speed: a short text (2-3 characters) matches from the START only ("p6" -> 'p6%'), which SQL
                // Server answers from the index; 4+ characters match anywhere. "%p6%" made it scan every table (1.7 min).
                var chassisLike = t == null ? null : (t.Length < 4 || _startsOnlySearch ? t + "%" : "%" + t + "%");
                bool startsOnly = t != null && (t.Length < 4 || _startsOnlySearch);
                // 31.12.2026 Search Criteria on the job card: "chassis" = chassis numbers only, "reg" = Reg Nos only,
                // empty = both (older callers). From 1 character.
                var crit = (searchBy ?? "").Trim().ToLower();
                bool byChassisOnly = crit == "chassis", byRegOnly = crit == "reg";
                var chassisPat = byRegOnly ? null : chassisLike;   // LIKE NULL = no match
                var regPat = byChassisOnly ? null : chassisLike;
                // a Reg No starts with 2 letters (state code): "p6..." is a chassis, so no Reg No look-up for it
                // (Search Criteria "Reg No.": always, from 1 character)
                bool regPossible = regKey != null && !byChassisOnly
                    && (byRegOnly || System.Text.RegularExpressions.Regex.IsMatch(regKey, "^[A-Za-z]{2}")
                        // 02.01.2027 second pass ("anywhere"): 4+ digits can be the END of a Reg No ("9545" finds
                        // KA01AQ9545) - the first pass skipped them, so a Reg No was not found by its last digits
                        || (!_startsOnlySearch && regKey.Length >= 4 && System.Text.RegularExpressions.Regex.IsMatch(regKey, "^[0-9]+$")));
                var regChassis = new List<string>();
                // 29.12.2026 from 2 characters ("RJ" lists vehicles registered in Rajasthan); up to 3 characters the Reg No must
                // START with the text, from 4 it may contain it (reg nos starting with it are listed first)
                if (regKey != null && regKey.Length >= (byRegOnly ? 1 : 2) && regPossible)
                {
                    // plain queries per table (no projected / conditional expressions) so SQL Server always gets a simple
                    // LIKE 'TN%' (or '%TN05%' from 4 characters) on REPLACE(REPLACE(reg,' ',''),'-','')
                    var starts = regKey.Length < 4 || _startsOnlySearch;
                    var found = new List<string>();
                    try
                    {
                        var jc = _context.JobCardCustomers.AsNoTracking().Where(c => c.ChassisNo != null && c.RegisterNo != null);
                        jc = starts ? jc.Where(c => c.RegisterNo!.StartsWith(regKey))
                                    : jc.Where(c => c.RegisterNo!.Replace(" ", "").Replace("-", "").Contains(regKey));
                        found.AddRange(await jc.Select(c => c.ChassisNo!).Take(ChassisMatchLimit).ToListAsync());

                        var sb = _context.VehicleSaleBillDetails.AsNoTracking().Where(d => d.ChassisNo != null && d.RegNo != null);
                        sb = starts ? sb.Where(d => d.RegNo!.StartsWith(regKey))
                                    : sb.Where(d => d.RegNo!.Replace(" ", "").Replace("-", "").Contains(regKey));
                        found.AddRange(await sb.Select(d => d.ChassisNo!).Take(ChassisMatchLimit).ToListAsync());

                        var sh = _context.JobCardServiceHistories.AsNoTracking().Where(x => x.ChassisNo != null && x.RegNo != null);
                        sh = starts ? sh.Where(x => x.RegNo!.StartsWith(regKey))
                                    : sh.Where(x => x.RegNo!.Replace(" ", "").Replace("-", "").Contains(regKey));
                        found.AddRange(await sh.Select(x => x.ChassisNo!).Take(ChassisMatchLimit).ToListAsync());

                        var cd = _context.ChassisDetails.AsNoTracking().Where(v => v.ChassisNo != null && v.RegNo != null);
                        cd = starts ? cd.Where(v => v.RegNo!.StartsWith(regKey))
                                    : cd.Where(v => v.RegNo!.Replace(" ", "").Replace("-", "").Contains(regKey));
                        found.AddRange(await cd.Select(v => v.ChassisNo).Take(ChassisMatchLimit).ToListAsync());
                    }
                    catch (Exception regEx)
                    {
                        // never let the Reg No look-up empty the whole chassis search
                        Console.WriteLine($"Chassis search - Reg No look-up failed: {regEx.Message} | {regEx.InnerException?.Message}");
                    }
                    regChassis = found.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct()
                        .Take(ChassisMatchLimit * 2).ToList();
                }
                DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("reg-match");

                if (jobTypeId == 1)
                {
                    // ===================== PDI =====================
                    // 30.12.2026 PDI = a vehicle in the dealer's stock (Vehicle Stock Report): lot-inspected, of this dealer,
                    // with NO invoiced sale bill ("Available" or "Allocated") and no sale date on the chassis record
                    // (31.12.2026: a vehicle sold before the DMS / imported sale is not stock either). locationCode (a dealer employee): only the
                    // vehicles now at his location (ChassisDetails.LocationCode, moved by Vehicle Stock Transfer;
                    // 31.12.2026 never transferred = the inward location VehicleInwards.LocCode, as the Vehicle Stock Report).
                    // Customer Details = the dealer's own ledger; no sale date.
                    var pdiLoc = string.IsNullOrWhiteSpace(locationCode) ? null : locationCode.Trim().ToUpper();
                    List<string>? pdiMatch = t == null ? null : await _context.ChassisDetails.AsNoTracking()
                        .Where(v => v.SaleDate == null && !_context.VehicleSaleBillDetails.Any(sd => sd.ChassisNo == v.ChassisNo
                                        && _context.VehicleSaleBillHeaders.Any(sh => sh.Id == sd.VehicleSaleBillId && !sh.IsDeleted && sh.Status == "Invoiced"))
                                 && (pdiLoc == null || (v.LocationCode ?? _context.VehicleInwards.Where(vi => vi.ChasisNo == v.ChassisNo).OrderByDescending(vi => vi.Id).Select(vi => vi.LocCode).FirstOrDefault() ?? "").Trim().ToUpper() == pdiLoc)
                                 && (isSuperAdmin || (v.DealerId != null && v.DealerId.Trim().ToUpper() == normalizedDealerCode))
                                 && (EF.Functions.Like(v.ChassisNo, chassisPat!) || (v.RegNo != null && EF.Functions.Like(v.RegNo, regPat!)) || regChassis.Contains(v.ChassisNo)))
                        .OrderBy(v => startsOnly || v.ChassisNo.StartsWith(t) ? 0 : 1).ThenBy(v => v.ChassisNo)
                        .Select(v => v.ChassisNo).Take(ChassisMatchLimit).ToListAsync();
                    var data = await (
                        from h in _context.LotinspectionHeaders

                        join d in _context.LotinspectionDetails
                          on h.Id equals d.LotHeaderId
                        join v in _context.ChassisDetails
                          on d.ChassisNo equals v.ChassisNo

                        join dealerLg in _context.LedgerMasters.Where(x => x.LedgerType == "Dealer")
                            on v.DealerId equals dealerLg.DealerCode into dealerLgGroup
                        from dealerLg in dealerLgGroup.DefaultIfEmpty()

                        join currentCustomer in _context.LedgerMasters
                            on v.LedgerId equals (int?)currentCustomer.Id into currentCustomerGroup
                        from currentCustomer in currentCustomerGroup.DefaultIfEmpty()

                        join i in _context.ItemMasters
                            on v.ItemCode equals i.Itemcode into itemGroup
                        from i in itemGroup.DefaultIfEmpty()

                        let vc = _context.ChassisBatteryDetails
                            .Where(x => x.ChassisNo == v.ChassisNo)
                            .OrderByDescending(x => x.CreatedDate)
                            .FirstOrDefault()

                        let existingjobCard = _context.JobCardHeaders
                            .Where(j => j.Chassisno == v.ChassisNo && j.IsDelete != true)
                            .OrderByDescending(j => j.CreatedDate)
                            .FirstOrDefault()

                        let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null

                        join o in _context.OemmodelMasters
                            on oemModelNameLower
                            equals o.ModelName.Trim().ToLower()
                            into oGroup
                        from o in oGroup.DefaultIfEmpty()

                        where h.IsLotInspected == true
                           && v.SaleDate == null && !_context.VehicleSaleBillDetails.Any(sd => sd.ChassisNo == v.ChassisNo
                                        && _context.VehicleSaleBillHeaders.Any(sh => sh.Id == sd.VehicleSaleBillId && !sh.IsDeleted && sh.Status == "Invoiced"))
                           && (pdiLoc == null || (v.LocationCode ?? _context.VehicleInwards.Where(vi => vi.ChasisNo == v.ChassisNo).OrderByDescending(vi => vi.Id).Select(vi => vi.LocCode).FirstOrDefault() ?? "").Trim().ToUpper() == pdiLoc)
                           && (isSuperAdmin || (v.DealerId != null && v.DealerId.Trim().ToUpper() == normalizedDealerCode))
                           && (pdiMatch == null || pdiMatch.Contains(v.ChassisNo))

                        select new LotInspectionChassisVM
                        {
                            InvoiceNo = h.InvoiceNo,
                            ChassisNumber = v.ChassisNo,

                            // 30.12.2026 PDI: the dealer's own ledger (vehicle not sold)
                            CustomerLedgerId = dealerLg != null ? dealerLg.Id : 0,
                            CustomerName = dealerLg != null ? dealerLg.LedgerName : null,
                            CustomerMobile = dealerLg != null ? dealerLg.MobileNumber : null,
                            InwardType = h.InwardType,
                            VehiclePrevkms = existingjobCard != null ? existingjobCard.Vehiclekms : null,

                            SaleDate = null,   // 30.12.2026 PDI: not sold yet

                            ModelName = (i != null && !string.IsNullOrWhiteSpace(i.Itemname))
                                ? i.Itemname.Trim()
                                : (o != null && !string.IsNullOrWhiteSpace(o.ModelName))
                                    ? o.ModelName.Trim()
                                    : null,

                            RegisterNo = v.RegNo,
                            BatteryNumber = vc != null ? vc.BatteryNo : null,
                            ChargerNumber = vc != null ? vc.ChargerNo : null,
                            ControllerNo = vc != null ? vc.ControllerNo : null,
                            BatteryMake = vc != null ? vc.BatteryMake : null,
                            BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
                            BatteryChemestry = vc != null ? vc.BatteryChemical : null,
                            ConverterNo = vc != null ? vc.ConverterNo : null,
                            MotorNo = vc != null ? vc.MotorNo : null,

                            oemModelId = o != null ? o.Id : 0
                        }
                    ).Distinct().ToListAsync();

                    await ApplyLiveVehicleMasterAsync(data);   // 31.12.2026 Vehicle Info Update values
                    return data;
                }
                else
                {

                    //// ===================== SALE / SERVICE =====================
                    //var data = await (
                    //from h in _context.LotinspectionHeaders

                        //join d in _context.LotinspectionDetails
                        //on h.Id equals d.LotHeaderId

                        //join v in _context.ChassisDetails
                        //on d.ChassisNo equals v.ChassisNo

                        //// FIXED: same silent-drop risk as the PDI branch — left join.
                        //join i in _context.ItemMasters
                        //    on v.ItemCode equals i.Itemcode into itemGroup2
                        //from i in itemGroup2.DefaultIfEmpty()

                        //    // FIXED: was inner — a sale bill detail row missing for this
                        //    // chassis (data entry gap) previously hid the whole chassis.
                        //join vsd in _context.VehicleSaleBillDetails
                        //    on d.ChassisNo equals vsd.ChassisNo into vsdGroup
                        //from vsd in vsdGroup.DefaultIfEmpty()

                        //    // FIXED: was inner, and vsh's own fields were never even used in
                        //    // the projection below — it existed purely as a referential check.
                        //    // Left join removes an unnecessary way to drop a valid chassis.
                        //join vsh in _context.VehicleSaleBillHeaders
                        //    on (vsd != null ? vsd.VehicleSaleBillId : (int?)null) equals vsh.Id into vshGroup
                        //from vsh in vshGroup.DefaultIfEmpty()

                        //    // FIXED: was inner — a chassis whose customer ledger record is
                        //    // missing/mismatched no longer disappears entirely.
                        //join custLg in _context.LedgerMasters
                        //    on v.LedgerId equals custLg.Id into custLgGroup
                        //from custLg in custLgGroup.DefaultIfEmpty()

                        //let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null

                        //join o in _context.OemmodelMasters
                        //on oemModelNameLower
                        //equals o.ModelName.Trim().ToLower()
                        //into oGroup

                        //from o in oGroup.DefaultIfEmpty()

                        //let vc = _context.ChassisBatteryDetails
                        //.Where(x => x.ChassisNo == v.ChassisNo)
                        //.OrderByDescending(x => x.CreatedDate)
                        //.FirstOrDefault()

                        //let existingjobCardaftersale = _context.JobCardHeaders
                        //    .Where(j => j.Chassisno == v.ChassisNo && j.IsDelete != true)
                        //    .OrderByDescending(j => j.CreatedDate)
                        //    .FirstOrDefault()

                        //where h.IsLotInspected == true
                        //&& (isSuperAdmin || (v.DealerId != null && v.DealerId.Trim().ToUpper() == normalizedDealerCode))
                        //&& v.SaleDate != null

                        //select new LotInspectionChassisVM
                        //{
                        //    InvoiceNo = h.InvoiceNo,
                        //    ChassisNumber = d.ChassisNo,
                        //    CustomerLedgerId = custLg != null ? custLg.Id : 0,
                        //    CustomerName = custLg != null ? custLg.LedgerName : null,
                        //    CustomerMobile = custLg != null ? custLg.MobileNumber : null,
                        //    SaleDate = v.SaleDate,
                        //    ModelName = i != null ? i.Itemname : null,
                        //    RegisterNo = v.RegNo,
                        //    InsuranceExpDate = vsd != null ? vsd.InsExpDate : null,
                        //    InwardType = h.InwardType,
                        //    VehiclePrevkms = existingjobCardaftersale != null ? existingjobCardaftersale.Vehiclekms : null,

                        //    BatteryNumber = vc != null ? vc.BatteryNo : null,
                        //    ChargerNumber = vc != null ? vc.ChargerNo : null,
                        //    ControllerNo = vc != null ? vc.ControllerNo : null,
                        //    BatteryMake = vc != null ? vc.BatteryMake : null,
                        //    BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
                        //    BatteryChemestry = vc != null ? vc.BatteryChemical : null,
                        //    ConverterNo = vc != null ? vc.ConverterNo : null,
                        //    MotorNo = vc != null ? vc.MotorNo : null,

                        //    oemModelId = o != null ? o.Id : 0
                        //}
                        //).Distinct().ToListAsync();

                        //// ===================== SALE / SERVICE =====================

                        //var rows = await (
                        //    from vsd in _context.VehicleSaleBillDetails
                        //    join vsh in _context.VehicleSaleBillHeaders
                        //        on vsd.VehicleSaleBillId equals vsh.Id


                        //    join v in _context.ChassisDetails
                        //        on vsd.ChassisNo equals v.ChassisNo into vGroup
                        //    from v in vGroup.DefaultIfEmpty()

                        //    let itemCode = vsd.ItemCode ?? (v != null ? v.ItemCode : null)

                        //    join i in _context.ItemMasters
                        //        on itemCode equals i.Itemcode into itemGroup
                        //    from i in itemGroup.DefaultIfEmpty()

                        //    join custLg in _context.LedgerMasters
                        //        on (int?)vsh.LedgerId equals (int?)custLg.Id into custGroup
                        //    from custLg in custGroup.DefaultIfEmpty()

                        //    let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null

                        //    join o in _context.OemmodelMasters
                        //        on oemModelNameLower equals o.ModelName.Trim().ToLower()
                        //        into oGroup
                        //    from o in oGroup.DefaultIfEmpty()

                        //        // Lot inspection ata optional
                        //    let lot = (from h in _context.LotinspectionHeaders
                        //               join d in _context.LotinspectionDetails on h.Id equals d.LotHeaderId
                        //               where d.ChassisNo == vsd.ChassisNo && h.IsLotInspected == true
                        //               select h).FirstOrDefault()

                        //    let vc = _context.ChassisBatteryDetails
                        //        .Where(x => x.ChassisNo == vsd.ChassisNo)
                        //        .OrderByDescending(x => x.CreatedDate)
                        //        .FirstOrDefault()

                        //    let existingJob = _context.JobCardHeaders
                        //        .Where(j => j.Chassisno == vsd.ChassisNo && j.IsDelete != true)
                        //        .OrderByDescending(j => j.CreatedDate)
                        //        .FirstOrDefault()

                        //    let histRegNo = _context.JobCardServiceHistories
                        //        .Where(x => x.ChassisNo == vsd.ChassisNo
                        //                 && x.RegNo != null && x.RegNo != "")
                        //        .Select(x => x.RegNo)
                        //        .FirstOrDefault()

                        //    where vsh.IsDeleted != true
                        //       && (isSuperAdmin ||
                        //           (vsh.DealerCode != null && vsh.DealerCode.Trim().ToUpper() == normalizedDealerCode))

                        //    select new
                        //    {
                        //        BillId = vsh.Id,   
                        //        Vm = new LotInspectionChassisVM
                        //        {
                        //            InvoiceNo = lot != null ? lot.InvoiceNo : null,
                        //            ChassisNumber = vsd.ChassisNo,
                        //            CustomerLedgerId = custLg != null ? custLg.Id : 0,
                        //            CustomerName = custLg != null ? custLg.LedgerName : vsh.CustomerName,
                        //            CustomerMobile = custLg != null ? custLg.MobileNumber : null,
                        //            SaleDate = (DateTime?)vsh.SaleDate ?? (v != null ? v.SaleDate : null),
                        //            ModelName = i != null ? i.Itemname : vsd.ModelName,
                        //            //RegisterNo = vsd.RegNo ?? (v != null ? v.RegNo : null),
                        //            RegisterNo = (vsd.RegNo != null && vsd.RegNo.Trim() != "") ? vsd.RegNo : (v != null && v.RegNo != null && v.RegNo.Trim() != "") ? v.RegNo : histRegNo,
                        //            InsuranceExpDate = vsd.InsExpDate,
                        //            InwardType = lot != null ? lot.InwardType : null,
                        //            VehiclePrevkms = existingJob != null ? existingJob.Vehiclekms : null,

                        //            BatteryNumber = vc != null ? vc.BatteryNo : vsd.Battery,
                        //            ChargerNumber = vc != null ? vc.ChargerNo : vsd.ChargerNo,
                        //            ControllerNo = vc != null ? vc.ControllerNo : vsd.ControllerNo,
                        //            ConverterNo = vc != null ? vc.ConverterNo : vsd.ConvertorNo,
                        //            BatteryMake = vc != null ? vc.BatteryMake : null,
                        //            BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
                        //            BatteryChemestry = vc != null ? vc.BatteryChemical : null,
                        //            MotorNo = vc != null ? vc.MotorNo : null,

                        //            oemModelId = o != null ? o.Id : 0
                        //        }
                        //    }
                        //).ToListAsync();


                        //var data = rows
                        //    .GroupBy(x => x.Vm.ChassisNumber)
                        //    .Select(g => g.OrderByDescending(x => x.BillId).First().Vm)
                        //    .ToList();


                  
                        // ===================== SALE / SERVICE (DMS_VehicleSales + VehicleSaleBill) =====================
                        // 02.01.2027 each source on its own: an error in one (sale bills / imported sales / service counts)
                        // no longer empties the whole chassis list; the reason goes to the console and the response header
                        List<LotInspectionChassisVM> data = new();
                        try {
                        List<string>? saleMatch = t == null ? null : await (
                                from d in _context.VehicleSaleBillDetails.AsNoTracking()
                                join h in _context.VehicleSaleBillHeaders.AsNoTracking() on d.VehicleSaleBillId equals h.Id
                                where h.IsDeleted != true
                                   && (isSuperAdmin || (h.DealerCode != null && h.DealerCode.Trim().ToUpper() == normalizedDealerCode))
                                   && d.ChassisNo != null
                                   && (EF.Functions.Like(d.ChassisNo, chassisPat!) || (d.RegNo != null && EF.Functions.Like(d.RegNo, regPat!)) || regChassis.Contains(d.ChassisNo))
                                select d.ChassisNo!)
                            .Distinct()
                            .OrderBy(c => startsOnly || c.StartsWith(t) ? 0 : 1).ThenBy(c => c)
                            .Take(ChassisMatchLimit).ToListAsync();
                        DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("sale-match");
                        var rows = await (
                            from vsd in _context.VehicleSaleBillDetails
                            join vsh in _context.VehicleSaleBillHeaders
                                on vsd.VehicleSaleBillId equals vsh.Id

                            join v in _context.ChassisDetails
                                on vsd.ChassisNo equals v.ChassisNo into vGroup
                            from v in vGroup.DefaultIfEmpty()

                            let itemCode = vsd.ItemCode ?? (v != null ? v.ItemCode : null)

                            join i in _context.ItemMasters
                                on itemCode equals i.Itemcode into itemGroup
                            from i in itemGroup.DefaultIfEmpty()

                            join custLg in _context.LedgerMasters
                                on (int?)vsh.LedgerId equals (int?)custLg.Id into custGroup
                            from custLg in custGroup.DefaultIfEmpty()

                            join currentCustomer in _context.LedgerMasters
                                on (v != null ? v.LedgerId : null) equals (int?)currentCustomer.Id into currentCustomerGroup
                            from currentCustomer in currentCustomerGroup.DefaultIfEmpty()

                            let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null

                            join o in _context.OemmodelMasters
                                on oemModelNameLower equals o.ModelName.Trim().ToLower()
                                into oGroup
                            from o in oGroup.DefaultIfEmpty()

                            let lot = (from h in _context.LotinspectionHeaders
                                       join d in _context.LotinspectionDetails on h.Id equals d.LotHeaderId
                                       where d.ChassisNo == vsd.ChassisNo && h.IsLotInspected == true
                                       select h).FirstOrDefault()

                            let vc = _context.ChassisBatteryDetails
                                .Where(x => x.ChassisNo == vsd.ChassisNo)
                                .OrderByDescending(x => x.CreatedDate)
                                .FirstOrDefault()

                            let existingJob = _context.JobCardHeaders
                                .Where(j => j.Chassisno == vsd.ChassisNo && j.IsDelete != true)
                                .OrderByDescending(j => j.CreatedDate)
                                .FirstOrDefault()

                            let histRegNo = _context.JobCardServiceHistories
                                .Where(x => x.ChassisNo == vsd.ChassisNo
                                         && x.RegNo != null && x.RegNo != "")
                                .Select(x => x.RegNo)
                                .FirstOrDefault()

                            where vsh.IsDeleted != true
                               && (isSuperAdmin ||
                                   (vsh.DealerCode != null && vsh.DealerCode.Trim().ToUpper() == normalizedDealerCode))
                               && (saleMatch == null || saleMatch.Contains(vsd.ChassisNo))

                            select new
                            {
                                BillId = vsh.Id,
                                Vm = new LotInspectionChassisVM
                                {
                                    InvoiceNo = lot != null ? lot.InvoiceNo : null,
                                    ChassisNumber = vsd.ChassisNo,
                                    CustomerLedgerId = currentCustomer != null ? currentCustomer.Id : custLg != null ? custLg.Id : 0,
                                    CustomerName = currentCustomer != null ? currentCustomer.LedgerName : custLg != null ? custLg.LedgerName : vsh.CustomerName,
                                    CustomerMobile = currentCustomer != null ? currentCustomer.MobileNumber : custLg != null ? custLg.MobileNumber : null,
                                    CustomerAltMobile = currentCustomer != null ? currentCustomer.AlternateMobileNo : null,
                                    CustomerEmail = currentCustomer != null ? currentCustomer.EMail : null,
                                    Address1 = currentCustomer != null ? currentCustomer.Address : null,
                                    Pin = currentCustomer != null ? currentCustomer.Pin : null,
                                    SaleDate = (DateTime?)vsh.SaleDate ?? (v != null ? v.SaleDate : null),
                                    ModelName = i != null ? i.Itemname : vsd.ModelName,
                                    RegisterNo = (vsd.RegNo != null && vsd.RegNo.Trim() != "")
                                        ? vsd.RegNo
                                        : (v != null && v.RegNo != null && v.RegNo.Trim() != "") ? v.RegNo : histRegNo,
                                    InsuranceExpDate = vsd.InsExpDate,
                                    InwardType = lot != null ? lot.InwardType : null,
                                    VehiclePrevkms = existingJob != null ? existingJob.Vehiclekms : null,

                                    BatteryNumber = vc != null ? vc.BatteryNo : vsd.Battery,
                                    ChargerNumber = vc != null ? vc.ChargerNo : vsd.ChargerNo,
                                    ControllerNo = vc != null ? vc.ControllerNo : vsd.ControllerNo,
                                    ConverterNo = vc != null ? vc.ConverterNo : vsd.ConvertorNo,
                                    BatteryMake = vc != null ? vc.BatteryMake : null,
                                    BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
                                    BatteryChemestry = vc != null ? vc.BatteryChemical : null,
                                    MotorNo = vc != null ? vc.MotorNo : null,

                                    oemModelId = o != null ? o.Id : 0
                                }
                            }
                        ).ToListAsync();

                        data = rows
                            .GroupBy(x => x.Vm.ChassisNumber)
                            .Select(g => g.OrderByDescending(x => x.BillId).First().Vm)
                            .ToList();
                        } catch (Exception secEx) { DMS_BAPL_Data.Helpers.ChassisSearchTiming.Error("sale bills", secEx); }

                        var existingChassisSet = new HashSet<string>(
                            data.Where(x => !string.IsNullOrWhiteSpace(x.ChassisNumber))
                                .Select(x => x.ChassisNumber.Trim().ToUpper())
                        );

                    if (useServiceHistoryVehicle)
                    {
                        var citiesList = await _context.Cities.AsNoTracking().ToListAsync();
                        var statesList = await _context.States.AsNoTracking().ToListAsync();

                        List<string>? historyMatch = t == null ? null : await _context.ChassisDetails.AsNoTracking()
                            .Where(v => v.ChassisNo != null && (EF.Functions.Like(v.ChassisNo, chassisPat!) || (v.RegNo != null && EF.Functions.Like(v.RegNo, regPat!)) || regChassis.Contains(v.ChassisNo)))
                            .OrderBy(v => startsOnly || v.ChassisNo.StartsWith(t) ? 0 : 1).ThenBy(v => v.ChassisNo)
                            .Select(v => v.ChassisNo).Take(ChassisMatchLimit).ToListAsync();
                        var serviceHistoryQuery =
                            from v in _context.ChassisDetails.AsNoTracking()
                            where v.ChassisNo != null && v.ChassisNo.Trim() != ""
                               && (historyMatch == null || historyMatch.Contains(v.ChassisNo))

                            join lm in _context.LedgerMasters.AsNoTracking()
                                on v.LedgerId equals lm.Id into lmGroup
                            from lm in lmGroup.DefaultIfEmpty()

                            let cleanChassis = v.ChassisNo!.Trim()
                            let vc = _context.ChassisBatteryDetails.AsNoTracking()
                                .Where(x => x.ChassisNo == cleanChassis)
                                .OrderByDescending(x => x.Id)
                                .FirstOrDefault()

                            let existingJob = _context.JobCardHeaders.AsNoTracking()
                                .Where(j => j.Chassisno == cleanChassis && j.IsDelete != true)
                                .OrderByDescending(j => j.CreatedDate)
                                .FirstOrDefault()

                            select new
                            {
                                v,
                                lm,
                                cleanChassis,
                                vc,
                                existingJob
                            };

                        var serviceHistoryRows = await serviceHistoryQuery.ToListAsync();

                        return serviceHistoryRows.Select(x =>
                        {
                            var cityName = x.lm?.City.HasValue == true
                                ? (citiesList.FirstOrDefault(c => c.CityId == x.lm!.City.Value)?.CityName ?? x.lm!.City.Value.ToString())
                                : null;

                            var stateName = x.lm?.State.HasValue == true
                                ? (statesList.FirstOrDefault(s => s.StateId == x.lm!.State.Value)?.StateName ?? x.lm!.State.Value.ToString())
                                : null;

                            return new LotInspectionChassisVM
                            {
                                InvoiceNo = null,
                                ChassisNumber = x.cleanChassis,
                                CustomerLedgerId = x.lm != null ? x.lm.Id : 0,
                                CustomerName = x.lm != null ? x.lm.LedgerName : null,
                                CustomerMobile = x.lm != null ? x.lm.MobileNumber : null,
                                CustomerAltMobile = x.lm != null ? x.lm.AlternateMobileNo : null,
                                CustomerEmail = x.lm != null ? x.lm.EMail : null,
                                Address1 = x.lm != null ? x.lm.Address : null,
                                Address2 = null,
                                City = cityName,
                                State = stateName,
                                Pin = x.lm != null ? x.lm.Pin : null,

                                SaleDate = x.v.SaleDate,
                                ModelName = !string.IsNullOrWhiteSpace(x.v.ItemName) ? x.v.ItemName.Trim() : null,
                                RegisterNo = !string.IsNullOrWhiteSpace(x.v.RegNo) ? x.v.RegNo.Trim() : null,
                                InwardType = "B2C",
                                VehiclePrevkms = x.existingJob != null ? x.existingJob.Vehiclekms : null,

                                BatteryNumber = x.vc != null ? x.vc.BatteryNo : null,
                                ChargerNumber = x.vc != null ? x.vc.ChargerNo : null,
                                ControllerNo = x.vc != null ? x.vc.ControllerNo : null,
                                ConverterNo = x.vc != null ? x.vc.ConverterNo : null,
                                BatteryMake = x.vc != null ? x.vc.BatteryMake : null,
                                BatteryCapacity = x.vc != null ? x.vc.BatteryCapacity : null,
                                BatteryChemestry = x.vc != null ? x.vc.BatteryChemical : null,
                                MotorNo = x.vc != null ? x.vc.MotorNo : null,

                                oemModelId = 0
                            };
                        }).ToList();
                    }

                    DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("sale-bills");
                    try {
                    var dmsSalesQuery = _context.DmsVehicleSales
                            .AsNoTracking()
                            .Where(s => s.ChassisNo != null && s.ChassisNo.Trim() != "");
                    if (t != null) dmsSalesQuery = dmsSalesQuery.Where(s => EF.Functions.Like(s.ChassisNo!, chassisPat!) || regChassis.Contains(s.ChassisNo!));

                        if (!isSuperAdmin)
                        {
                            dmsSalesQuery = dmsSalesQuery.Where(s =>
                                (s.DealerCode != null && s.DealerCode.Trim().ToUpper() == normalizedDealerCode) ||
                                _context.ChassisDetails.Any(v =>
                                    v.ChassisNo == s.ChassisNo!.Trim() &&
                                    v.DealerId != null &&
                                    v.DealerId.Trim().ToUpper() == normalizedDealerCode));
                        }

                    //var dmsSalesRows = await (
                    //    from s in dmsSalesQuery
                    //    join v in _context.ChassisDetails
                    //        on s.ChassisNo.Trim() equals v.ChassisNo into vGroup
                    //    from v in vGroup.DefaultIfEmpty()

                    //    let itemCode = v != null ? v.ItemCode : null
                    //    join i in _context.ItemMasters
                    //        on itemCode equals i.Itemcode into itemGroup
                    //    from i in itemGroup.DefaultIfEmpty()

                    //    let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null
                    //    join o in _context.OemmodelMasters
                    //        on oemModelNameLower equals o.ModelName.Trim().ToLower()
                    //        into oGroup
                    //    from o in oGroup.DefaultIfEmpty()

                    //    let vc = _context.ChassisBatteryDetails
                    //        .Where(x => x.ChassisNo == s.ChassisNo.Trim())
                    //        .OrderByDescending(x => x.CreatedDate)
                    //        .FirstOrDefault()

                    //    let existingJob = _context.JobCardHeaders
                    //        .Where(j => j.Chassisno == s.ChassisNo.Trim() && j.IsDelete != true)
                    //        .OrderByDescending(j => j.CreatedDate)
                    //        .FirstOrDefault()

                    //    let histRegNo = _context.JobCardServiceHistories
                    //        .Where(x => x.ChassisNo == s.ChassisNo.Trim() && x.RegNo != null && x.RegNo != "")
                    //        .Select(x => x.RegNo)
                    //        .FirstOrDefault()

                    //    select new LotInspectionChassisVM
                    //    {
                    //        InvoiceNo = s.InvoiceNo,
                    //        ChassisNumber = s.ChassisNo.Trim(),
                    //        CustomerLedgerId = 0,
                    //        CustomerName = s.SoldTo,
                    //        CustomerMobile = null,
                    //        SaleDate = v != null ? v.SaleDate : null,
                    //        ModelName = i != null ? i.Itemname : null,
                    //        RegisterNo = (v != null && !string.IsNullOrWhiteSpace(v.RegNo)) ? v.RegNo : histRegNo,
                    //        InwardType = "B2C",
                    //        VehiclePrevkms = existingJob != null ? existingJob.Vehiclekms : null,

                    //        BatteryNumber = vc != null ? vc.BatteryNo : null,
                    //        ChargerNumber = vc != null ? vc.ChargerNo : null,
                    //        ControllerNo = vc != null ? vc.ControllerNo : null,
                    //        ConverterNo = vc != null ? vc.ConverterNo : null,
                    //        BatteryMake = vc != null ? vc.BatteryMake : null,
                    //        BatteryCapacity = vc != null ? vc.BatteryCapacity : null,
                    //        BatteryChemestry = vc != null ? vc.BatteryChemical : null,
                    //        MotorNo = vc != null ? vc.MotorNo : null,

                    //        oemModelId = o != null ? o.Id : 0
                    //    }
                    //).ToListAsync();



                    // 28.12.2026 typed search: only the first ChassisMatchLimit matching imported sales (chassis starting with
                    // the text first) go through the look-ups below - "p6" matched almost every imported sale and each one
                    // was looked up in full, which is what kept "Searching chassis..." busy for every Job Type except PDI
                    // 28.12.2026 typed search: the imported sales (121,928 rows) are only searched when the DMS sale bills gave
                    // fewer than ChassisMatchLimit matches - for short text like "p6" the sale bills already fill the list
                    var skipImported = t != null && data.Count >= ChassisMatchLimit;
                    if (skipImported) dmsSalesQuery = dmsSalesQuery.Where(s => false);
                    else if (t != null)
                    {
                        var dmsMatch = await dmsSalesQuery.Select(s => s.ChassisNo!).Distinct()
                            .OrderBy(c => startsOnly || c.StartsWith(t) ? 0 : 1).ThenBy(c => c)
                            .Take(ChassisMatchLimit).ToListAsync();
                        dmsSalesQuery = dmsSalesQuery.Where(s => dmsMatch.Contains(s.ChassisNo!));
                    }

                    DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("imported-sales-match");
                    var dmsSalesRows = await (
                                        from s in dmsSalesQuery
                                        join v in _context.ChassisDetails
                                            on s.ChassisNo!.Trim() equals v.ChassisNo into vGroup
                                        from v in vGroup.DefaultIfEmpty()

                                        join currentCustomer in _context.LedgerMasters
                                            on (v != null ? v.LedgerId : null) equals (int?)currentCustomer.Id into currentCustomerGroup
                                        from currentCustomer in currentCustomerGroup.DefaultIfEmpty()

                                        let itemCode = v != null ? v.ItemCode : null
                                        join i in _context.ItemMasters
                                            on itemCode equals i.Itemcode into itemGroup
                                        from i in itemGroup.DefaultIfEmpty()

                                        let oemModelNameLower = i != null ? i.Oemmodelname.Trim().ToLower() : null
                                        join o in _context.OemmodelMasters
                                            on oemModelNameLower equals o.ModelName.Trim().ToLower()
                                            into oGroup
                                        from o in oGroup.DefaultIfEmpty()

                                        let vc = _context.ChassisBatteryDetails
                                            .Where(x => x.ChassisNo == s.ChassisNo!.Trim())
                                            .OrderByDescending(x => x.CreatedDate)
                                            .FirstOrDefault()

                                        let existingJob = _context.JobCardHeaders
                                            .Where(j => j.Chassisno == s.ChassisNo!.Trim() && j.IsDelete != true)
                                            .OrderByDescending(j => j.CreatedDate)
                                            .FirstOrDefault()

                                        let histRegNo = _context.JobCardServiceHistories
                                            .Where(x => x.ChassisNo == s.ChassisNo!.Trim() && x.RegNo != null && x.RegNo != "")
                                            .Select(x => x.RegNo)
                                            .FirstOrDefault()

                                        select new LotInspectionChassisVM
                                        {
                                            InvoiceNo = s.InvoiceNo,
                                            ChassisNumber = s.ChassisNo!.Trim(),
                                            CustomerLedgerId = currentCustomer != null ? currentCustomer.Id : 0,
                                            CustomerName = currentCustomer != null ? currentCustomer.LedgerName : s.SoldTo,
                                            CustomerMobile = currentCustomer != null ? currentCustomer.MobileNumber : s.CusMob,
                                            CustomerAltMobile = currentCustomer != null ? currentCustomer.AlternateMobileNo : null,
                                            CustomerEmail = currentCustomer != null ? currentCustomer.EMail : s.PartyEmail,
                                            Address1 = currentCustomer != null ? currentCustomer.Address : s.Address1,
                                            Address2 = s.Address2,
                                            City = s.City,
                                            State = s.State,
                                            Pin = s.Pin,

                                            SaleDate = s.InvoiceDate ?? (v != null ? v.SaleDate : null),
                                            ModelName = (!string.IsNullOrWhiteSpace(s.ItemModel))
                                                ? s.ItemModel.Trim()
                                                : (!string.IsNullOrWhiteSpace(s.OEMModel))
                                                    ? s.OEMModel.Trim()
                                                    : (i != null && !string.IsNullOrWhiteSpace(i.Itemname))
                                                        ? i.Itemname.Trim()
                                                        : (o != null && !string.IsNullOrWhiteSpace(o.ModelName))
                                                            ? o.ModelName.Trim()
                                                            : null,

                                            RegisterNo = (v != null && !string.IsNullOrWhiteSpace(v.RegNo)) ? v.RegNo : histRegNo,
                                            InwardType = "B2C",
                                            VehiclePrevkms = existingJob != null ? existingJob.Vehiclekms : null,

                                            BatteryNumber = (vc != null && !string.IsNullOrWhiteSpace(vc.BatteryNo)) ? vc.BatteryNo : s.Battery,
                                            ChargerNumber = (vc != null && !string.IsNullOrWhiteSpace(vc.ChargerNo)) ? vc.ChargerNo : s.ChargerNo,
                                            ControllerNo = (vc != null && !string.IsNullOrWhiteSpace(vc.ControllerNo)) ? vc.ControllerNo : s.ControllerNo,
                                            ConverterNo = (vc != null && !string.IsNullOrWhiteSpace(vc.ConverterNo)) ? vc.ConverterNo : s.Converter,
                                            BatteryMake = (vc != null && !string.IsNullOrWhiteSpace(vc.BatteryMake)) ? vc.BatteryMake : s.BatteryMake,
                                            BatteryCapacity = (vc != null && !string.IsNullOrWhiteSpace(vc.BatteryCapacity)) ? vc.BatteryCapacity : s.BatteryCapacity,
                                            BatteryChemestry = (vc != null && !string.IsNullOrWhiteSpace(vc.BatteryChemical)) ? vc.BatteryChemical : s.BatteryChemical,
                                            MotorNo = (!string.IsNullOrWhiteSpace(s.MotorNo))
                                                ? s.MotorNo.Trim()
                                                : (vc != null ? vc.MotorNo : null),

                                            oemModelId = o != null ? o.Id : 0
                                        }
                                        ).ToListAsync();

                    foreach (var dmsItem in dmsSalesRows
                            .GroupBy(x => x.ChassisNumber.Trim().ToUpper())
                            .Select(g => g.First()))
                        {
                            if (existingChassisSet.Add(dmsItem.ChassisNumber.Trim().ToUpper()))
                            {
                                data.Add(dmsItem);
                            }
                        }
                    } catch (Exception secEx) { DMS_BAPL_Data.Helpers.ChassisSearchTiming.Error("imported sales", secEx); }



                        //foreach (var item in data)
                        //{
                        //    if (!item.SaleDate.HasValue)
                        //        continue;

                        //    var completedServiceCount = await (
                        //    from jh in _context.JobCardHeaders
                        //    join jc in _context.JobCardCustomers
                        //    on jh.Id equals jc.JobCardHeaderId
                        //    where jc.ChassisNo == item.ChassisNumber
                        //    && jh.Jobtype != 1
                        //    select jh.Id
                        //    ).CountAsync();

                        //    var nextSchedule = await _context.ModelwiseServiceSchedules
                        //    .Where(x => x.OemmodelId == item.oemModelId)
                        //    .OrderBy(x => x.Seqno)
                        //    .Skip(completedServiceCount)
                        //    .FirstOrDefaultAsync();

                        //    if (nextSchedule != null)
                        //    {
                        //        item.NextserviceDueDate =
                        //        item.SaleDate.Value.Date.AddDays(nextSchedule.DaysFrom);
                        //    }
                        //}

                        // 31.12.2026 every other job type (not PDI): also the vehicles of the merged service history
                        // (dbo.ServicehistoryNewDMS = Cogxim service history + JobCardScanner job cards), last km and
                        // last customer from the latest job (DMS job card or history), and an open job card warning
                        await MergeServiceHistoryNewDmsAsync(data, t, regKey, isSuperAdmin, normalizedDealerCode, byChassisOnly, byRegOnly);

                        var chassisNos = data.Select(d => d.ChassisNumber).ToList();

                    DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("imported-sales");
                    try {
                    var serviceCounts = await (
                        from jh in _context.JobCardHeaders
                        join jc in _context.JobCardCustomers on jh.Id equals jc.JobCardHeaderId
                        where chassisNos.Contains(jc.ChassisNo) && jh.Jobtype != 1
                        group jh by jc.ChassisNo into g
                        select new { ChassisNo = g.Key, Count = g.Count() }
                    ).ToDictionaryAsync(x => x.ChassisNo, x => x.Count);

                   
                    var schedules = await _context.ModelwiseServiceSchedules
                        .OrderBy(x => x.Seqno)
                        .ToListAsync();
                    var schedulesByModel = schedules
                        .GroupBy(x => x.OemmodelId)
                        .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Seqno).ToList());

                    foreach (var item in data)
                    {
                        if (!item.SaleDate.HasValue) continue;

                        int done = serviceCounts.TryGetValue(item.ChassisNumber, out var c) ? c : 0;
                        int modelId = item.oemModelId ?? 0;                      

                        if (schedulesByModel.TryGetValue(modelId, out var list) && list.Count > done)   
                        {
                            item.NextserviceDueDate = item.SaleDate.Value.Date.AddDays(list[done].DaysFrom);
                        }
                    }

                    } catch (Exception secEx) { DMS_BAPL_Data.Helpers.ChassisSearchTiming.Error("service schedule", secEx); }
                    DMS_BAPL_Data.Helpers.ChassisSearchTiming.Mark("service-counts");
                    try {
                    var warranties = await _context.OemmodelWarranties
                    .GroupBy(x => x.OemmodelId)
                    .Select(g => g.OrderByDescending(x => x.EffectiveDate).FirstOrDefault())
                    .ToListAsync();

                    foreach (var item in data)
                    {
                        var warranty = warranties
                        .FirstOrDefault(x => x.OemmodelId == item.oemModelId);

                        if (warranty != null)
                        {
                            item.OdoReading = warranty.Odoreading;
                            item.Duration = warranty.Duration;
                            item.DurationType = warranty.DurationType;
                            item.EffectiveDate = warranty.EffectiveDate;

                            item.ExpireWarrentyDate =
                            warranty.EffectiveDate == null
                            ? null
                            : warranty.DurationType == "MONTH"
                            ? warranty.EffectiveDate.Value.AddMonths((int)(warranty.Duration ?? 0))
                            : warranty.DurationType == "YEAR"
                            ? warranty.EffectiveDate.Value.AddYears((int)(warranty.Duration ?? 0))
                            : warranty.EffectiveDate;
                        }
                    }

                    } catch (Exception secEx) { DMS_BAPL_Data.Helpers.ChassisSearchTiming.Error("warranty", secEx); }

                    await ApplyLiveVehicleMasterAsync(data);   // 31.12.2026 Vehicle Info Update values
                    return data;
                }
            }
            catch (Exception ex)
            {
                // 29.12.2026 full error in the API console / log (it used to show only "No chassis found" on screen)
                Console.WriteLine($"GetAllInspectedLotChassisAsync error (term '{term}', job type {jobTypeId}): {ex.Message} | {ex.InnerException?.Message}");
                DMS_BAPL_Data.Helpers.ChassisSearchTiming.Error("chassis search", ex);
                return new List<LotInspectionChassisVM>();
            }
        }
        public async Task<List<JobSourceViewModel>> GetJobSource()
        {
            return await _context.JobSources
                .Select(j => new JobSourceViewModel
                {
                    JobSourceId = j.Id,
                    JobSourceName = j.JobSourceName
                })
                .ToListAsync();
        }
        public async Task<List<PdichecklistMaster>> GetPdichecklist(int oemModelId)
        {
            return await _context.PdichecklistMasters
                .Where(x => x.OemModelId == oemModelId && x.Isactive == true && !x.IsTestData)
                .OrderBy(x => x.Isactive == true)
                .ToListAsync();
        }
        //public async Task<List<JobCardlistDetailsViewModel>> GetJobCardListViewAsync(JobCardSearchVM search)
        //{
        //    try
        //    {
        //        var query =
        //            from jh in _context.JobCardHeaders

        //            join c in _context.JobCardCustomers
        //                on jh.Id equals c.JobCardHeaderId into custJoin
        //            from c in custJoin.DefaultIfEmpty()

        //            join job in _context.JobTypes
        //                on jh.Jobtype equals job.Id into jobJoin
        //            from job in jobJoin.DefaultIfEmpty()

        //            join sh in _context.ServiceHeads
        //                on jh.Servicehead equals sh.Id into shJoin
        //            from sh in shJoin.DefaultIfEmpty()

        //            join st in _context.ServiceTypes
        //                on jh.Servicetype equals st.Id into stJoin
        //            from st in stJoin.DefaultIfEmpty()

        //            join js in _context.JobSources
        //                on jh.JobSource equals js.Id into jsJoin
        //            from js in jsJoin.DefaultIfEmpty()

        //            join loc in _context.LocationMasters
        //                on jh.Serviceloc equals loc.Loccode into locJoin
        //            from loc in locJoin.DefaultIfEmpty()

        //            join lg in _context.LedgerMasters
        //                on c.CustomerLedgerId equals lg.Id into lgJoin
        //            from lg in lgJoin.DefaultIfEmpty()


        //            join sta in _context.States
        //                on lg.State equals sta.StateId into staJoin
        //            from sta in staJoin.DefaultIfEmpty()

        //            join rb in _context.RepairBillHeaders
        //            on jh.Id equals rb.JobId into repairBillJoin
        //            from rb in repairBillJoin.DefaultIfEmpty()

        //            join fr in _context.Ffirheaders
        //            on jh.Id equals fr.JobCardHeaderId into ffirJoin
        //            from fr in ffirJoin.DefaultIfEmpty()


        //            select new
        //            {
        //                jh,
        //                c,
        //                job,
        //                sh,
        //                st,
        //                js,
        //                loc,
        //                lg,
        //                sta,
        //                rb,
        //                fr
        //            };
        //        //query = query.Where(x => !_context.RepairBillHeaders.Any(rbh => rbh.JobId == x.jh.Id && rbh.IsActive == true));

        //        // Dealer Filter
        //        if (!string.IsNullOrWhiteSpace(search.DealerCode))
        //        {
        //            query = query.Where(x =>
        //                x.jh.DealerCode == search.DealerCode);
        //        }

        //        // Date From
        //        if (search.DateFrom.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobinDate >= search.DateFrom.Value);
        //        }

        //        // Date To
        //        if (search.DateTo.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobinDate <= search.DateTo.Value);
        //        }

        //        // Job No
        //        if (search.JobNo.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobNo == search.JobNo.Value);
        //        }

        //        // Register No
        //        if (!string.IsNullOrWhiteSpace(search.RegisterNo))
        //        {
        //            query = query.Where(x =>
        //                x.c != null &&
        //                x.c.RegisterNo.Contains(search.RegisterNo));
        //        }

        //        if (!string.IsNullOrWhiteSpace(search.serviceLocation))
        //        {
        //            query = query.Where(x =>
        //                x.loc != null &&
        //                x.loc.Locname.Contains(search.serviceLocation));
        //        }

        //        // Chassis No
        //        if (!string.IsNullOrWhiteSpace(search.ChassisNo))
        //        {
        //            query = query.Where(x =>
        //                x.c != null &&
        //                x.c.ChassisNo.Contains(search.ChassisNo));
        //        }


        //        var jobCardsResult = await query
        //            .Select(x => new JobCardlistDetailsViewModel
        //            {
        //                Jobtype = x.job != null ? x.job.JobTypeName : null,
        //                Jobsource = x.js != null ? x.js.JobSourceName : null,
        //                serviceHead = x.sh != null ? x.sh.ServiceHeadName : null,
        //                serviceType = x.st != null ? x.st.ServiceTypeName : null,
        //                Location = x.loc != null ? x.loc.Locname : null,

        //                PartyName = x.lg != null ? x.lg.LedgerName : null,
        //                PartyMobileNo = x.lg != null ? x.lg.MobileNumber : null,
        //                PartyState = x.sta != null ? x.sta.StateName : null,
        //                CustomerLedgerId = x.lg != null ? x.lg.Id : (int?)null,
        //                RepairBillStatus = x.rb != null ? x.rb.RepairbillStatus : null,

        //                IsMaterialTransfer = x.jh.IsMaterialTransfer,

        //                JobCardHeader = new JobCardHeaderVM
        //                {
        //                    Id = x.jh.Id,
        //                    DealerCode = x.jh.DealerCode,
        //                    Jobtype = x.jh.Jobtype,
        //                    Servicehead = x.jh.Servicehead,
        //                    Servicetype = x.jh.Servicetype,
        //                    JobSource = x.jh.JobSource,
        //                    Chassisno = x.jh.Chassisno,
        //                    Couponno = x.jh.Couponno,
        //                    InwardType = x.jh.InwardType,
        //                    Jobprefix = x.jh.Jobprefix,
        //                    JobNo = x.jh.JobNo,
        //                    Vehiclekms = x.jh.Vehiclekms,
        //                    JobinDate = x.jh.JobinDate,
        //                    JobinTime = x.jh.JobinTime,
        //                    EstdelDate = x.jh.EstdelDate,
        //                    EstdelTime = x.jh.EstdelTime,
        //                    InvoiceNo = x.jh.InvoiceNo,
        //                    ManualjobNo = x.jh.ManualjobNo,
        //                    Serviceloc = x.jh.Serviceloc,
        //                    Supervisor = x.jh.Supervisor,
        //                    Technician = x.jh.Technician,
        //                    Jobestmate = x.jh.Jobestmate,
        //                    AirpressureRearTyre = x.jh.AirpressureRearTyre,
        //                    AirpressurefrontTyre = x.jh.AirpressurefrontTyre,
        //                    IsPdiSuccess = x.jh.IsPdiSuccess,
        //                    Observation = x.jh.Observation,
        //                    SupervisorComment = x.jh.SupervisorComment,
        //                    IsDelete = x.jh.IsDelete,
        //                    CreatedDate = x.jh.CreatedDate,
        //                    UpdatedDate = x.jh.UpdatedDate,
        //                    JobStatus =
        //                           x.rb != null && x.rb.RepairbillStatus == "Billed"
        //                                ? "Closed"

        //                           : x.rb != null && x.rb.TotalNetAmount > 0
        //                                ? "Complete"

        //                           : x.jh.IsMaterialTransfer == true
        //                                ? "Material Transfer"
        //                           : x.fr != null
        //                                ? "FFIR Created"
        //                           : x.fr != null &&
        //                             DateTime.Now >= x.fr.CreatedDate.AddHours(24)
        //                                ? "Work In Progress"
        //                           : x.fr != null && x.fr.Ffirstatus == "Closed"
        //                                ? "FFIR Closed"
        //                           : "Open",
        //                },

        //                JobCardBattery = _context.JobCardBatteryDetails
        //                    .Where(b => b.JobCardHeaderId == x.jh.Id)
        //                    .Select(b => new JobCardBatteryVM
        //                    {
        //                        JobCardHeaderId = b.JobCardHeaderId,
        //                        BatteryMake = b.BatteryMake,
        //                        BatterySerialNo = b.BatterySerialNo,
        //                        BatteryOcv = b.BatteryOcv,
        //                        BatteryCcv = b.BatteryCcv,
        //                        BatteryDischarge = b.BatteryDischarge,
        //                        BatteryCapacityAh = b.BatteryCapacityAh,
        //                        BatteryVoltage = b.BatteryVoltage,
        //                        MotorDrawing = b.MotorDrawing,
        //                        ChargerMake = b.ChargerMake,
        //                        ChargerNo = b.ChargerNo,
        //                        ConverterNo = b.ConverterNo,
        //                        ControllerNo = b.ControllerNo,
        //                        BatteryChemical = b.BatteryChemical,
        //                        BatteryCapacity = b.BatteryCapacity
        //                    })
        //                    .FirstOrDefault(),

        //                JobCardCustomer = x.c == null ? null : new JobCardCustomerVM
        //                {
        //                    Id = x.c.Id,
        //                    JobCardHeaderId = x.c.JobCardHeaderId,
        //                    SaleDate = x.c.SaleDate,
        //                    RegisterNo = x.c.RegisterNo,
        //                    ChassisNo = x.c.ChassisNo,
        //                    ModelName = x.c.ModelName,
        //                    CustomerLedgerId = x.c.CustomerLedgerId,
        //                    CustomerName = x.c.CustomerName,
        //                    CustomerMobile = x.c.CustomerMobile,
        //                    CustomerAltMobile = x.c.CustomerAltMobile,
        //                    MotorNo = x.c.MotorNo,
        //                    BatteryNo = x.c.BatteryNo,
        //                    InsuranceExpDate = x.c.InsuranceExpDate,
        //                    NextserviceDueDate = x.c.NextserviceDueDate,
        //                    RsarenewalDate = x.c.RsarenewalDate,
        //                    Remarks = x.c.Remarks
        //                },

        //                JobCardComplaint = _context.JobCardComplaints
        //                    .Where(cc => cc.JobCardHeaderId == x.jh.Id)
        //                    .Select(cc => new JobCardComplaintVM
        //                    {
        //                        Id = cc.Id,
        //                        JobCardHeaderId = cc.JobCardHeaderId,
        //                        Complaint = cc.Complaint,
        //                        ComplaintCode = cc.ComplaintCode,
        //                        CustomerVoice = cc.CustomerVoice
        //                    })
        //                    .ToList(),

        //                PdiChecklistChassiWise = _context.PdichecklistChassisWises
        //                    .Where(pdi => pdi.JobCardMasterId == x.jh.Id)
        //                    .Select(x => new PdiChecklistChassiWiseVM
        //                    {
        //                        Id = x.Id,
        //                        PdichecklistMasterId = x.PdichecklistMasterId,
        //                        JobCardMasterId = x.JobCardMasterId,
        //                        IsStatus = x.IsStatus,
        //                        Remarks = x.Remarks,
        //                        CreatedBy = x.CreatedBy,
        //                        CreatedDate = x.CreatedDate
        //                    })
        //                    .ToList(),

        //                Complaint = _context.JobCardComplaints
        //                    .Where(cc => cc.JobCardHeaderId == x.jh.Id)
        //                    .Select(cc => cc.Complaint)
        //                    .FirstOrDefault(),

        //            })
        //            //.GroupBy(x => x.JobCardHeader.Id)
        //            //.Select(g => g.First())
        //            .Where(x => x.JobCardHeader.IsDelete != true)
        //            .OrderByDescending(x => x.JobCardHeader.CreatedDate)
        //            .ToListAsync();


        //        return jobCardsResult;
        //    }
        //    catch (Exception ex)
        //    {
        //        throw new Exception(
        //    $"GetJobCardListViewAsync Error : {ex.Message} | Inner : {ex.InnerException?.Message}",
        //    ex);
        //    }
        //}
        public async Task<List<JobCardlistDetailsViewModel>> GetJobCardListViewAsync(JobCardSearchVM search)
        {
            try
            {
                var query =
                    from jh in _context.JobCardHeaders

                    join c in _context.JobCardCustomers
                        on jh.Id equals c.JobCardHeaderId into custJoin
                    from c in custJoin.DefaultIfEmpty()

                    join job in _context.JobTypes
                        on jh.Jobtype equals job.Id into jobJoin
                    from job in jobJoin.DefaultIfEmpty()

                    join sh in _context.ServiceHeads
                        on jh.Servicehead equals sh.Id into shJoin
                    from sh in shJoin.DefaultIfEmpty()

                    join st in _context.ServiceTypes
                        on jh.Servicetype equals st.Id into stJoin
                    from st in stJoin.DefaultIfEmpty()

                    join js in _context.JobSources
                        on jh.JobSource equals js.Id into jsJoin
                    from js in jsJoin.DefaultIfEmpty()

                    join loc in _context.LocationMasters
                        on jh.Serviceloc equals loc.Loccode into locJoin
                    from loc in locJoin.DefaultIfEmpty()

                    join lg in _context.LedgerMasters
                        on c.CustomerLedgerId equals lg.Id into lgJoin
                    from lg in lgJoin.DefaultIfEmpty()

                    join sta in _context.States
                        on lg.State equals sta.StateId into staJoin
                    from sta in staJoin.DefaultIfEmpty()

                    join rb in _context.RepairBillHeaders
                    on jh.Id equals rb.JobId into repairBillJoin
                    from rb in repairBillJoin.DefaultIfEmpty()

                    join fr in _context.Ffirheaders
                    on jh.Id equals fr.JobCardHeaderId into ffirJoin
                    from fr in ffirJoin.DefaultIfEmpty()

                    // Keep job cards from every creation source and dealer. Dealer access is
                    // scoped by the controller; only mapped workshop locations are included.

                    where jh.IsDelete != true
                       && jh.DealerCode != null
                       && (loc == null || loc.Locareaidno == 2)

                    select new
                    {
                        jh,
                        c,
                        job,
                        sh,
                        st,
                        js,
                        loc,
                        lg,
                        sta,
                        rb,
                        fr
                    };

                var dealerCodes = (search.DealerCode ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (dealerCodes.Count > 0)
                {
                    query = query.Where(x => dealerCodes.Contains(x.jh.DealerCode));
                }

                // Date From
                if (search.DateFrom.HasValue)
                {
                    query = query.Where(x => x.jh.JobinDate >= search.DateFrom.Value);
                }

                // Date To
                if (search.DateTo.HasValue)
                {
                    query = query.Where(x => x.jh.JobinDate <= search.DateTo.Value);
                }

                // Job No
                if (search.JobNo.HasValue)
                {
                    query = query.Where(x => x.jh.JobNo == search.JobNo.Value);
                }

                // Register No
                if (!string.IsNullOrWhiteSpace(search.RegisterNo))
                {
                    query = query.Where(x => x.c != null && x.c.RegisterNo.Contains(search.RegisterNo));
                }

                if (!string.IsNullOrWhiteSpace(search.serviceLocation))
                {
                    query = query.Where(x => x.loc != null && x.loc.Locname.Contains(search.serviceLocation));
                }

                // Chassis No
                if (!string.IsNullOrWhiteSpace(search.ChassisNo))
                {
                    query = query.Where(x => x.c != null && x.c.ChassisNo.Contains(search.ChassisNo));
                }

                var rawResult = await query
                    .Select(x => new JobCardlistDetailsViewModel
                    {
                        Jobtype = x.job != null ? x.job.JobTypeName : null,
                        Jobsource = x.js != null ? x.js.JobSourceName : null,
                        serviceHead = x.sh != null ? x.sh.ServiceHeadName : null,
                        serviceType = x.st != null ? x.st.ServiceTypeName : null,
                        Location = x.loc != null ? x.loc.Locname : null,

                        PartyName = x.lg != null ? x.lg.LedgerName : null,
                        PartyMobileNo = x.lg != null ? x.lg.MobileNumber : null,
                        PartyState = x.sta != null ? x.sta.StateName : null,
                        CustomerLedgerId = x.lg != null ? x.lg.Id : (int?)null,

                        // CHANGED: only trust rb.RepairbillStatus when the repair
                        // bill itself hasn't been soft-deleted. Otherwise a deleted
                        // bill keeps reporting "Billed" forever.
                        RepairBillStatus = x.rb != null && x.rb.IsDelete != true ? x.rb.RepairbillStatus : null,

                        IsMaterialTransfer = x.jh.IsMaterialTransfer,

                        JobCardHeader = new JobCardHeaderVM
                        {
                            Id = x.jh.Id,
                            DealerCode = x.jh.DealerCode,
                            Jobtype = x.jh.Jobtype,
                            Servicehead = x.jh.Servicehead,
                            Servicetype = x.jh.Servicetype,
                            JobSource = x.jh.JobSource,
                            Chassisno = x.jh.Chassisno,
                            Couponno = x.jh.Couponno,
                            InwardType = x.jh.InwardType,
                            Jobprefix = x.jh.Jobprefix,
                            JobNo = x.jh.JobNo,
                            Vehiclekms = x.jh.Vehiclekms,
                            JobinDate = x.jh.JobinDate,
                            JobinTime = x.jh.JobinTime,
                            EstdelDate = x.jh.EstdelDate,
                            EstdelTime = x.jh.EstdelTime,
                            InvoiceNo = x.jh.InvoiceNo,
                            ManualjobNo = x.jh.ManualjobNo,
                            Serviceloc = x.jh.Serviceloc,
                            Supervisor = x.jh.Supervisor,
                            Technician = x.jh.Technician,
                            Jobestmate = x.jh.Jobestmate,
                            AirpressureRearTyre = x.jh.AirpressureRearTyre,
                            AirpressurefrontTyre = x.jh.AirpressurefrontTyre,
                            IsPdiSuccess = x.jh.IsPdiSuccess,
                            Observation = x.jh.Observation,
                            Priority = x.jh.Priority,   // 30.12.2026
                            SupervisorComment = x.jh.SupervisorComment,
                            IsDelete = x.jh.IsDelete,
                            CreatedDate = x.jh.CreatedDate,
                            UpdatedDate = x.jh.UpdatedDate,
                            CreationSource = x.jh.CreationSource,

                            // CHANGED: both "Closed" and "Complete" branches now
                            // require rb.IsDelete != true. Once a repair bill is
                            // deleted, these branches no longer fire, and the
                            // formula falls through to Material Transfer / FFIR /
                            // Open exactly as the two business rules require.
                            JobStatus =
                                   x.rb != null && x.rb.IsDelete != true && x.rb.RepairbillStatus == "Billed"
                                        ? "Closed"

                                   : x.rb != null && x.rb.IsDelete != true && x.rb.TotalNetAmount > 0
                                        ? "Complete"

                                   : x.jh.IsMaterialTransfer == true
                                        ? "Material Transfer"        // Condition 1
                                   : x.fr != null
                                        ? "FFIR Created"
                                   : x.fr != null &&
                                     DateTime.Now >= x.fr.CreatedDate.AddHours(24)
                                        ? "Work In Progress"
                                   : x.fr != null && x.fr.Ffirstatus == "Closed"
                                        ? "FFIR Closed"
                                   : "Open",                          // Condition 2
                        },

                        JobCardCustomer = x.c == null ? null : new JobCardCustomerVM
                        {
                            Id = x.c.Id,
                            JobCardHeaderId = x.c.JobCardHeaderId,
                            SaleDate = x.c.SaleDate,
                            RegisterNo = x.c.RegisterNo,
                            ChassisNo = x.c.ChassisNo,
                            ModelName = x.c.ModelName,
                            Email = x.c.Email != null && x.c.Email != ""
                                ? x.c.Email
                                : x.lg != null ? x.lg.EMail : null,
                            Address1 = x.c.Address1,
                            Address2 = x.c.Address2,
                            City = x.c.City,
                            State = x.c.State,
                            Pin = x.c.Pin,
                            CustomerLedgerId = x.c.CustomerLedgerId,
                            CustomerName = x.c.CustomerName,
                            CustomerMobile = x.c.CustomerMobile,
                            CustomerAltMobile = x.c.CustomerAltMobile,
                            MotorNo = x.c.MotorNo,
                            BatteryNo = x.c.BatteryNo,
                            InsuranceExpDate = x.c.InsuranceExpDate,
                            NextserviceDueDate = x.c.NextserviceDueDate,
                            RsarenewalDate = x.c.RsarenewalDate,
                            Remarks = x.c.Remarks
                        },

                    })
                    .Where(x => x.JobCardHeader.IsDelete != true)
                    .ToListAsync();

                // De-duplicate in memory (fan-out from the joins). Within a group
                // of duplicate rows for the same header, prefer: a live (non-deleted)
                // Billed repair bill > any live repair bill > most recently updated.
                // CHANGED: added "&& x.RepairBillIsDelete != true" equivalent by
                // relying on the already-guarded RepairBillStatus above (it's null
                // for deleted bills), so a deleted-but-"Billed" row can no longer
                // win the group ordering.
                var jobCardsResult = rawResult
                    .GroupBy(x => x.JobCardHeader.Id)
                    .Select(g => g
                        .OrderByDescending(x => x.RepairBillStatus == "Billed")
                        .ThenByDescending(x => x.RepairBillStatus != null)
                        .ThenByDescending(x => x.JobCardHeader.UpdatedDate ?? x.JobCardHeader.CreatedDate)
                        .First())
                    .OrderByDescending(x => x.JobCardHeader.CreatedDate)
                    .ToList();

                // 29.12.2026 speed: battery / complaints / PDI checklist were sub-queries inside the main projection, so SQL
                // returned (rows x complaints x PDI lines) and the list took minutes. They are now read once for the listed
                // job cards and attached here - same fields as before (the edit form still gets them from the list row).
                var ids = jobCardsResult.Select(x => x.JobCardHeader.Id).ToList();
                if (ids.Count > 0)
                {
                    var batteries = (await _context.JobCardBatteryDetails.AsNoTracking()
                            .Where(b => ids.Contains(b.JobCardHeaderId))
                            .Select(b => new JobCardBatteryVM
                            {
                                JobCardHeaderId = b.JobCardHeaderId,
                                BatteryMake = b.BatteryMake,
                                BatterySerialNo = b.BatterySerialNo,
                                BatteryOcv = b.BatteryOcv,
                                BatteryCcv = b.BatteryCcv,
                                BatteryDischarge = b.BatteryDischarge,
                                BatteryCapacityAh = b.BatteryCapacityAh,
                                BatteryVoltage = b.BatteryVoltage,
                                MotorDrawing = b.MotorDrawing,
                                ChargerMake = b.ChargerMake,
                                ChargerNo = b.ChargerNo,
                                ConverterNo = b.ConverterNo,
                                ControllerNo = b.ControllerNo,
                                BatteryChemical = b.BatteryChemical,
                                BatteryCapacity = b.BatteryCapacity
                            })
                            .ToListAsync())
                        .GroupBy(b => b.JobCardHeaderId)
                        .ToDictionary(g => g.Key, g => g.First());

                    var complaints = (await _context.JobCardComplaints.AsNoTracking()
                            .Where(cc => ids.Contains(cc.JobCardHeaderId))
                            .OrderBy(cc => cc.Id)
                            .Select(cc => new JobCardComplaintVM
                            {
                                Id = cc.Id,
                                JobCardHeaderId = cc.JobCardHeaderId,
                                Complaint = cc.Complaint,
                                ComplaintCode = cc.ComplaintCode,
                                CustomerVoice = cc.CustomerVoice
                            })
                            .ToListAsync())
                        .GroupBy(cc => cc.JobCardHeaderId)
                        .ToDictionary(g => g.Key, g => g.ToList());

                    var pdi = (await _context.PdichecklistChassisWises.AsNoTracking()
                            .Where(p => p.JobCardMasterId != null && ids.Contains(p.JobCardMasterId.Value))
                            .Select(p => new PdiChecklistChassiWiseVM
                            {
                                Id = p.Id,
                                PdichecklistMasterId = p.PdichecklistMasterId,
                                JobCardMasterId = p.JobCardMasterId,
                                IsStatus = p.IsStatus,
                                Remarks = p.Remarks,
                                CreatedBy = p.CreatedBy,
                                CreatedDate = p.CreatedDate
                            })
                            .ToListAsync())
                        .GroupBy(p => p.JobCardMasterId!.Value)
                        .ToDictionary(g => g.Key, g => g.ToList());

                    foreach (var row in jobCardsResult)
                    {
                        var id = row.JobCardHeader.Id;
                        row.JobCardBattery = batteries.GetValueOrDefault(id);
                        var list = complaints.GetValueOrDefault(id) ?? new List<JobCardComplaintVM>();
                        row.JobCardComplaint = list;
                        row.Complaint = list.FirstOrDefault()?.Complaint;
                        row.PdiChecklistChassiWise = pdi.GetValueOrDefault(id) ?? new List<PdiChecklistChassiWiseVM>();
                    }
                }

                return jobCardsResult;
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"GetJobCardListViewAsync Error : {ex.Message} | Inner : {ex.InnerException?.Message}",
                    ex);
            }
        }
        public async Task<int> InsertJobCardinfoDetails(JobCardDetailsViewModel jobCardDetails, string userId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // 1. PDI not allowed after sale
                var vehicle = await _context.ChassisDetails
                    .FirstOrDefaultAsync(x => x.ChassisNo == jobCardDetails.JobCardHeader.Chassisno);
                if (vehicle?.SaleDate != null && jobCardDetails.JobCardHeader.Jobtype == 1)
                {
                    throw new Exception(StringConstants.aftervehiclesalestatus);
                }

                var dealerCode = jobCardDetails.JobCardHeader.DealerCode;
                var chassisNo = jobCardDetails.JobCardHeader.Chassisno;

                // -------------------------------------------------------
                // Serialize per dealer: only one request at a time can be
                // inside this block for a given DealerCode. @LockOwner =
                // 'Transaction' means SQL Server releases the lock
                // automatically on Commit/Rollback — no manual cleanup
                // needed, and it can't be left dangling if an exception
                // is thrown.
                // -------------------------------------------------------
                await _context.Database.ExecuteSqlRawAsync(
                    "EXEC sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000",
                    $"JobCard_{dealerCode}");

                // 2. Existing open job card check — now race-free, we hold the lock
                // 31.12.2026 a Material Transfer also closes the job card (not only a billed Repair Bill)
                var openJobCardExists = await _context.JobCardHeaders
                    .Where(j => j.Chassisno == chassisNo && j.IsDelete != true && j.IsMaterialTransfer != true)
                    .AnyAsync(j => !_context.RepairBillHeaders.Any(r =>
                        r.JobId == j.Id &&
                        r.IsDelete != true &&
                        r.RepairbillStatus == "Billed"));

                if (openJobCardExists)
                {
                    throw new Exception(StringConstants.jobCardException);
                }

                // 3. Compute JobNo ourselves, under the lock. Do NOT use
                // jobCardDetails.JobCardHeader.JobNo for persistence — it
                // may be a stale "preview" number fetched earlier by
                // GetNextJobNumber and reused by a second, concurrent
                // submission.
                //
                // FIXED: exclude soft-deleted job cards from the MAX. If a
                // dealer's only job card (say, JobNo 1) gets deleted and
                // nothing else was ever created after it, numbering must
                // restart at 1 — not silently jump to 2 just because a
                // deleted row still counted toward the max.
                // 02.01.2027 Job No. runs per dealer AND Job Prefix: a new dealer / a new prefix (e.g. the next financial
                // year "JC/288/27-28/") starts at 1. The prefix is saved with the job card (Job Prefix + Job No.).
                var jobPrefix = string.IsNullOrWhiteSpace(jobCardDetails.JobCardHeader.Jobprefix) ? null : jobCardDetails.JobCardHeader.Jobprefix.Trim();
                jobCardDetails.JobCardHeader.Jobprefix = jobPrefix;
                int nextJobNo = await NextJobNoAsync(dealerCode, jobPrefix) - 1;
                nextJobNo += 1;

                // Insert Header
                var header = new JobCardHeader
                {
                    Jobtype = jobCardDetails.JobCardHeader.Jobtype,
                    DealerCode = dealerCode,
                    InvoiceNo = jobCardDetails.JobCardHeader.InvoiceNo,
                    Chassisno = chassisNo,
                    Vehiclekms = jobCardDetails.JobCardHeader.Vehiclekms,
                    Servicehead = jobCardDetails.JobCardHeader.Servicehead,
                    Servicetype = jobCardDetails.JobCardHeader.Servicetype,
                    Serviceloc = jobCardDetails.JobCardHeader.Serviceloc,
                    Couponno = jobCardDetails.JobCardHeader.Couponno,
                    InwardType = jobCardDetails.JobCardHeader.InwardType,
                    Jobprefix = jobCardDetails.JobCardHeader.Jobprefix,
                    JobinDate = jobCardDetails.JobCardHeader.JobinDate ?? DateOnly.FromDateTime(DateTime.Now),
                    JobinTime = jobCardDetails.JobCardHeader.JobinTime,
                    JobNo = nextJobNo, // <-- server-computed, not client-supplied
                    EstNo = jobCardDetails.JobCardHeader.EstimateNo,
                    ManualjobNo = jobCardDetails.JobCardHeader.ManualjobNo,
                    EstdelDate = jobCardDetails.JobCardHeader.EstdelDate ?? DateOnly.FromDateTime(DateTime.Now),
                    EstdelTime = jobCardDetails.JobCardHeader.EstdelTime,
                    JobSource = jobCardDetails.JobCardHeader.JobSource ?? 1,
                    Supervisor = jobCardDetails.JobCardHeader.Supervisor,
                    Technician = jobCardDetails.JobCardHeader.Technician,
                    Jobestmate = jobCardDetails.JobCardHeader.Jobestmate,
                    AirpressureRearTyre = jobCardDetails.JobCardHeader.AirpressureRearTyre,
                    AirpressurefrontTyre = jobCardDetails.JobCardHeader.AirpressurefrontTyre,
                    Observation = jobCardDetails.JobCardHeader.Observation,
                    SupervisorComment = jobCardDetails.JobCardHeader.SupervisorComment,
                    Priority = jobCardDetails.JobCardHeader.Priority,   // 30.12.2026 B2B priority
                    IsPdiSuccess = jobCardDetails.JobCardHeader.IsPdiSuccess,
                    CreationSource = jobCardDetails.JobCardHeader.CreationSource ?? "Portal",
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now,
                };

                _context.JobCardHeaders.Add(header);
                await _context.SaveChangesAsync();

                int headerId = header.Id;

                // Insert Battery
                if (jobCardDetails.JobCardBattery != null)
                {
                    var battery = new JobCardBatteryDetail
                    {
                        JobCardHeaderId = headerId,
                        DealerCode = jobCardDetails.JobCardBattery.DealerCode,
                        BatteryMake = jobCardDetails.JobCardBattery.BatteryMake,
                        BatterySerialNo = jobCardDetails.JobCardBattery.BatterySerialNo,
                        BatteryOcv = jobCardDetails.JobCardBattery.BatteryOcv,
                        BatteryCcv = jobCardDetails.JobCardBattery.BatteryCcv,
                        BatteryDischarge = jobCardDetails.JobCardBattery.BatteryDischarge,
                        BatteryCapacityAh = jobCardDetails.JobCardBattery.BatteryCapacityAh,
                        BatteryVoltage = jobCardDetails.JobCardBattery.BatteryVoltage,
                        MotorDrawing = jobCardDetails.JobCardBattery.MotorDrawing,
                        ChargerMake = jobCardDetails.JobCardBattery.ChargerMake,
                        ChargerNo = jobCardDetails.JobCardBattery.ChargerNo,
                        ConverterNo = jobCardDetails.JobCardBattery.ConverterNo,
                        ControllerNo = jobCardDetails.JobCardBattery.ControllerNo,
                        BatteryChemical = jobCardDetails.JobCardBattery.BatteryChemical,
                        BatteryCapacity = jobCardDetails.JobCardBattery.BatteryCapacity,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now,
                    };

                    _context.JobCardBatteryDetails.Add(battery);
                }

                // Insert Customer
                if (jobCardDetails.JobCardCustomer != null)
                {
                    var customer = new JobCardCustomer
                    {
                        JobCardHeaderId = headerId,
                        CustomerLedgerId = jobCardDetails.JobCardCustomer.CustomerLedgerId,
                        CustomerName = jobCardDetails.JobCardCustomer.CustomerName,
                        CustomerMobile = jobCardDetails.JobCardCustomer.CustomerMobile,
                        CustomerAltMobile = jobCardDetails.JobCardCustomer.CustomerAltMobile,
                        Email = jobCardDetails.JobCardCustomer.Email,
                        Address1 = jobCardDetails.JobCardCustomer.Address1,
                        Address2 = jobCardDetails.JobCardCustomer.Address2,
                        City = jobCardDetails.JobCardCustomer.City,
                        State = jobCardDetails.JobCardCustomer.State,
                        Pin = jobCardDetails.JobCardCustomer.Pin,
                        ModelName = jobCardDetails.JobCardCustomer.ModelName,
                        ChassisNo = jobCardDetails.JobCardCustomer.ChassisNo,
                        RegisterNo = jobCardDetails.JobCardCustomer.RegisterNo,
                        MotorNo = jobCardDetails.JobCardCustomer.MotorNo,
                        BatteryNo = jobCardDetails.JobCardCustomer.BatteryNo,
                        SaleDate = jobCardDetails.JobCardCustomer.SaleDate,
                        InsuranceExpDate = jobCardDetails.JobCardCustomer.InsuranceExpDate,
                        NextserviceDueDate = jobCardDetails.JobCardCustomer.NextserviceDueDate,
                        RsarenewalDate = jobCardDetails.JobCardCustomer.RsarenewalDate,
                        Remarks = jobCardDetails.JobCardCustomer.Remarks,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now,
                    };

                    _context.JobCardCustomers.Add(customer);
                }

                // Multiple Complaints Insert()
                if (jobCardDetails.JobCardComplaint != null && jobCardDetails.JobCardComplaint.Any())
                {
                    var complaints = jobCardDetails.JobCardComplaint.Select(c => new JobCardComplaint
                    {
                        DealerCode = jobCardDetails.JobCardHeader.DealerCode,
                        JobCardHeaderId = headerId,
                        CustomerVoice = c.CustomerVoice,
                        ComplaintCode = c.ComplaintCode,
                        Complaint = c.Complaint,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now,
                    }).ToList();

                    _context.JobCardComplaints.AddRange(complaints);
                }

                // multiple PDI Checklist Insert()
                if (jobCardDetails.PdiChecklistChassiWise != null && jobCardDetails.PdiChecklistChassiWise.Any())
                {
                    var pdiList = jobCardDetails.PdiChecklistChassiWise.Select(p => new PdichecklistChassisWise
                    {
                        PdichecklistMasterId = p.PdichecklistMasterId,
                        JobCardMasterId = headerId,
                        OemmodelId = p.OemModelId,
                        IsStatus = p.IsStatus,
                        Remarks = p.Remarks,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now
                    }).ToList();

                    _context.PdichecklistChassisWises.AddRange(pdiList);
                }

                // Save all
                // 31.12.2026 Reg No / components changed on the job card -> vehicle master (next job card, Vehicle Info)
                await SyncVehicleMasterFromJobCardAsync(chassisNo, jobCardDetails.JobCardCustomer, jobCardDetails.JobCardBattery, userId);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync(); // also releases the sp_getapplock

                return headerId;
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        //public async Task<int> InsertJobCardinfoDetails(JobCardDetailsViewModel jobCardDetails, string userId)
        //{
        //    using var transaction = await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        // 1. PDI not allowed after sale
        //        var vehicle = await _context.ChassisDetails
        //            .FirstOrDefaultAsync(x => x.ChassisNo == jobCardDetails.JobCardHeader.Chassisno);
        //        if (vehicle?.SaleDate != null && jobCardDetails.JobCardHeader.Jobtype == 1)
        //        {
        //            throw new Exception(StringConstants.aftervehiclesalestatus);
        //        }

        //        var dealerCode = jobCardDetails.JobCardHeader.DealerCode;
        //        var chassisNo = jobCardDetails.JobCardHeader.Chassisno;

        //        // -------------------------------------------------------
        //        // Serialize per dealer: only one request at a time can be
        //        // inside this block for a given DealerCode. @LockOwner =
        //        // 'Transaction' means SQL Server releases the lock
        //        // automatically on Commit/Rollback — no manual cleanup
        //        // needed, and it can't be left dangling if an exception
        //        // is thrown.
        //        // -------------------------------------------------------
        //        await _context.Database.ExecuteSqlRawAsync(
        //            "EXEC sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000",
        //            $"JobCard_{dealerCode}");

        //        // 2. Existing open job card check — now race-free, we hold the lock
        //        var openJobCardExists = await _context.JobCardHeaders
        //            .Where(j => j.Chassisno == chassisNo && j.IsDelete != true)
        //            .AnyAsync(j => !_context.RepairBillHeaders.Any(r =>
        //                r.JobId == j.Id &&
        //                r.IsDelete != true &&
        //                r.RepairbillStatus == "Billed"));

        //        if (openJobCardExists)
        //        {
        //            throw new Exception(StringConstants.jobCardException);
        //        }

        //        // 3. Compute JobNo ourselves, under the lock. Do NOT use
        //        // jobCardDetails.JobCardHeader.JobNo for persistence — it
        //        // may be a stale "preview" number fetched earlier by
        //        // GetNextJobNumber and reused by a second, concurrent
        //        // submission.
        //        int nextJobNo = (await _context.JobCardHeaders
        //            .Where(x => x.DealerCode == dealerCode)
        //            .MaxAsync(x => (int?)x.JobNo)) ?? 0;
        //        nextJobNo += 1;

        //        // Insert Header
        //        var header = new JobCardHeader
        //        {
        //            Jobtype = jobCardDetails.JobCardHeader.Jobtype,
        //            DealerCode = dealerCode,
        //            InvoiceNo = jobCardDetails.JobCardHeader.InvoiceNo,
        //            Chassisno = chassisNo,
        //            Vehiclekms = jobCardDetails.JobCardHeader.Vehiclekms,
        //            Servicehead = jobCardDetails.JobCardHeader.Servicehead,
        //            Servicetype = jobCardDetails.JobCardHeader.Servicetype,
        //            Serviceloc = jobCardDetails.JobCardHeader.Serviceloc,
        //            Couponno = jobCardDetails.JobCardHeader.Couponno,
        //            InwardType = jobCardDetails.JobCardHeader.InwardType,
        //            Jobprefix = jobCardDetails.JobCardHeader.Jobprefix,
        //            JobinDate = jobCardDetails.JobCardHeader.JobinDate ?? DateOnly.FromDateTime(DateTime.Now),
        //            JobinTime = jobCardDetails.JobCardHeader.JobinTime,
        //            JobNo = nextJobNo, // <-- server-computed, not client-supplied
        //            EstNo = jobCardDetails.JobCardHeader.EstimateNo,
        //            ManualjobNo = jobCardDetails.JobCardHeader.ManualjobNo,
        //            EstdelDate = jobCardDetails.JobCardHeader.EstdelDate ?? DateOnly.FromDateTime(DateTime.Now),
        //            EstdelTime = jobCardDetails.JobCardHeader.EstdelTime,
        //            JobSource = jobCardDetails.JobCardHeader.JobSource ?? 1,
        //            Supervisor = jobCardDetails.JobCardHeader.Supervisor,
        //            Technician = jobCardDetails.JobCardHeader.Technician,
        //            Jobestmate = jobCardDetails.JobCardHeader.Jobestmate,
        //            AirpressureRearTyre = jobCardDetails.JobCardHeader.AirpressureRearTyre,
        //            AirpressurefrontTyre = jobCardDetails.JobCardHeader.AirpressurefrontTyre,
        //            Observation = jobCardDetails.JobCardHeader.Observation,
        //            SupervisorComment = jobCardDetails.JobCardHeader.SupervisorComment,
        //            IsPdiSuccess = jobCardDetails.JobCardHeader.IsPdiSuccess,
        //            CreatedBy = userId,
        //            CreatedDate = DateTime.Now,
        //        };

        //        _context.JobCardHeaders.Add(header);
        //        await _context.SaveChangesAsync();

        //        int headerId = header.Id;

        //        // Insert Battery
        //        if (jobCardDetails.JobCardBattery != null)
        //        {
        //            var battery = new JobCardBatteryDetail
        //            {
        //                JobCardHeaderId = headerId,
        //                DealerCode = jobCardDetails.JobCardBattery.DealerCode,
        //                BatteryMake = jobCardDetails.JobCardBattery.BatteryMake,
        //                BatterySerialNo = jobCardDetails.JobCardBattery.BatterySerialNo,
        //                BatteryOcv = jobCardDetails.JobCardBattery.BatteryOcv,
        //                BatteryCcv = jobCardDetails.JobCardBattery.BatteryCcv,
        //                BatteryDischarge = jobCardDetails.JobCardBattery.BatteryDischarge,
        //                BatteryCapacityAh = jobCardDetails.JobCardBattery.BatteryCapacityAh,
        //                BatteryVoltage = jobCardDetails.JobCardBattery.BatteryVoltage,
        //                MotorDrawing = jobCardDetails.JobCardBattery.MotorDrawing,
        //                ChargerMake = jobCardDetails.JobCardBattery.ChargerMake,
        //                ChargerNo = jobCardDetails.JobCardBattery.ChargerNo,
        //                ConverterNo = jobCardDetails.JobCardBattery.ConverterNo,
        //                ControllerNo = jobCardDetails.JobCardBattery.ControllerNo,
        //                BatteryChemical = jobCardDetails.JobCardBattery.BatteryChemical,
        //                BatteryCapacity = jobCardDetails.JobCardBattery.BatteryCapacity,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            };

        //            _context.JobCardBatteryDetails.Add(battery);
        //        }

        //        // Insert Customer
        //        if (jobCardDetails.JobCardCustomer != null)
        //        {
        //            var customer = new JobCardCustomer
        //            {
        //                JobCardHeaderId = headerId,
        //                CustomerLedgerId = jobCardDetails.JobCardCustomer.CustomerLedgerId,
        //                CustomerName = jobCardDetails.JobCardCustomer.CustomerName,
        //                CustomerMobile = jobCardDetails.JobCardCustomer.CustomerMobile,
        //                CustomerAltMobile = jobCardDetails.JobCardCustomer.CustomerAltMobile,
        //                ModelName = jobCardDetails.JobCardCustomer.ModelName,
        //                ChassisNo = jobCardDetails.JobCardCustomer.ChassisNo,
        //                RegisterNo = jobCardDetails.JobCardCustomer.RegisterNo,
        //                MotorNo = jobCardDetails.JobCardCustomer.MotorNo,
        //                BatteryNo = jobCardDetails.JobCardCustomer.BatteryNo,
        //                SaleDate = jobCardDetails.JobCardCustomer.SaleDate,
        //                InsuranceExpDate = jobCardDetails.JobCardCustomer.InsuranceExpDate,
        //                NextserviceDueDate = jobCardDetails.JobCardCustomer.NextserviceDueDate,
        //                RsarenewalDate = jobCardDetails.JobCardCustomer.RsarenewalDate,
        //                Remarks = jobCardDetails.JobCardCustomer.Remarks,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            };

        //            _context.JobCardCustomers.Add(customer);
        //        }

        //        // Multiple Complaints Insert()
        //        if (jobCardDetails.JobCardComplaint != null && jobCardDetails.JobCardComplaint.Any())
        //        {
        //            var complaints = jobCardDetails.JobCardComplaint.Select(c => new JobCardComplaint
        //            {
        //                DealerCode = jobCardDetails.JobCardHeader.DealerCode,
        //                JobCardHeaderId = headerId,
        //                CustomerVoice = c.CustomerVoice,
        //                ComplaintCode = c.ComplaintCode,
        //                Complaint = c.Complaint,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            }).ToList();

        //            _context.JobCardComplaints.AddRange(complaints);
        //        }

        //        // multiple PDI Checklist Insert()
        //        if (jobCardDetails.PdiChecklistChassiWise != null && jobCardDetails.PdiChecklistChassiWise.Any())
        //        {
        //            var pdiList = jobCardDetails.PdiChecklistChassiWise.Select(p => new PdichecklistChassisWise
        //            {
        //                PdichecklistMasterId = p.PdichecklistMasterId,
        //                JobCardMasterId = headerId,
        //                OemmodelId = p.OemModelId,
        //                IsStatus = p.IsStatus,
        //                Remarks = p.Remarks,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now
        //            }).ToList();

        //            _context.PdichecklistChassisWises.AddRange(pdiList);
        //        }

        //        // Save all
        //        await _context.SaveChangesAsync();

        //        await transaction.CommitAsync(); // also releases the sp_getapplock

        //        return headerId;
        //    }
        //    catch (Exception)
        //    {
        //        await transaction.RollbackAsync();
        //        throw;
        //    }
        //}

        // -------------------------------------------------------------
        // GetNextJobNumber is now PREVIEW-ONLY. It's fine to keep it for
        // showing the user "this will probably be Job No. 104" in the UI
        // before they save, but it must never be trusted as the number
        // that gets persisted — InsertJobCardinfoDetails recomputes the
        // real number itself, under the per-dealer lock, at save time.
        // -------------------------------------------------------------
        //public async Task<int> GetNextJobNumber(string dealerCode)
        //{
        //    int maxId = await _context.JobCardHeaders
        //        .Where(x => x.DealerCode == dealerCode)
        //        .MaxAsync(x => (int?)x.JobNo) ?? 0;

        //    return maxId + 1;
        //}

        /// <summary>02.01.2027 next Job No. for the dealer + Job Prefix (no prefix: over all the dealer's job cards, as before)</summary>
        private async Task<int> NextJobNoAsync(string dealerCode, string? jobPrefix)
        {
            var q = _context.JobCardHeaders.Where(x => x.DealerCode == dealerCode && x.IsDelete != true);
            if (!string.IsNullOrWhiteSpace(jobPrefix))
            {
                var p = jobPrefix.Trim();
                q = q.Where(x => x.Jobprefix != null && x.Jobprefix.Trim() == p);
            }
            return ((await q.MaxAsync(x => (int?)x.JobNo)) ?? 0) + 1;
        }

        public Task<int> GetNextJobNumber(string dealerCode, string? jobPrefix) => NextJobNoAsync(dealerCode, jobPrefix);

        public async Task<int> GetNextJobNumber(string dealerCode)
        {
            // FIXED: same exclusion as the authoritative computation above —
            // a soft-deleted job card must not hold the sequence hostage, and
            // this preview should show a number consistent with what save
            // time will actually assign.
            int maxId = await _context.JobCardHeaders
                .Where(x => x.DealerCode == dealerCode && x.IsDelete != true)
                .MaxAsync(x => (int?)x.JobNo) ?? 0;

            return maxId + 1;
        }

        //public async Task<int> InsertJobCardinfoDetails(JobCardDetailsViewModel jobCardDetails, string userId)
        //{
        //    using var transaction = await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        // Check vehicle sale details
        //        // 1. PDI not allowed after sale
        //        var vehicle = await _context.ChassisDetails
        //            .FirstOrDefaultAsync(x => x.ChassisNo == jobCardDetails.JobCardHeader.Chassisno);
        //        if (vehicle?.SaleDate != null && jobCardDetails.JobCardHeader.Jobtype == 1)
        //        {
        //            throw new Exception(StringConstants.aftervehiclesalestatus);
        //
        //        


        //        // 2. Existing open job card check

        //        var openJobCardExists = await _context.JobCardHeaders
        //        .Where(j =>
        //        j.Chassisno == jobCardDetails.JobCardHeader.Chassisno &&
        //        j.IsDelete != true)
        //        .AnyAsync(j =>
        //        !_context.RepairBillHeaders.Any(r =>
        //        r.JobId == j.Id &&
        //        r.IsDelete != true &&
        //        r.RepairbillStatus == "Billed"));
        //        if (openJobCardExists)
        //        {
        //            throw new Exception(StringConstants.jobCardException);
        //        }


        //        // Insert Header

        //        var header = new JobCardHeader
        //        {
        //            Jobtype = jobCardDetails.JobCardHeader.Jobtype,
        //            DealerCode = jobCardDetails.JobCardHeader.DealerCode,
        //            InvoiceNo = jobCardDetails.JobCardHeader.InvoiceNo,
        //            Chassisno = jobCardDetails.JobCardHeader.Chassisno,
        //            Vehiclekms = jobCardDetails.JobCardHeader.Vehiclekms,
        //            Servicehead = jobCardDetails.JobCardHeader.Servicehead,
        //            Servicetype = jobCardDetails.JobCardHeader.Servicetype,
        //            Serviceloc = jobCardDetails.JobCardHeader.Serviceloc,
        //            Couponno = jobCardDetails.JobCardHeader.Couponno,
        //            InwardType = jobCardDetails.JobCardHeader.InwardType,
        //            Jobprefix = jobCardDetails.JobCardHeader.Jobprefix,
        //            JobinDate = jobCardDetails.JobCardHeader.JobinDate ?? DateOnly.FromDateTime(DateTime.Now),
        //            JobinTime = jobCardDetails.JobCardHeader.JobinTime,
        //            JobNo = jobCardDetails.JobCardHeader.JobNo,
        //            EstNo = jobCardDetails.JobCardHeader.EstimateNo,
        //            ManualjobNo = jobCardDetails.JobCardHeader.ManualjobNo,
        //            EstdelDate = jobCardDetails.JobCardHeader.EstdelDate ?? DateOnly.FromDateTime(DateTime.Now),
        //            EstdelTime = jobCardDetails.JobCardHeader.EstdelTime,
        //            JobSource = jobCardDetails.JobCardHeader.JobSource ?? 1,
        //            Supervisor = jobCardDetails.JobCardHeader.Supervisor,
        //            Technician = jobCardDetails.JobCardHeader.Technician,
        //            Jobestmate = jobCardDetails.JobCardHeader.Jobestmate,
        //            AirpressureRearTyre = jobCardDetails.JobCardHeader.AirpressureRearTyre,
        //            AirpressurefrontTyre = jobCardDetails.JobCardHeader.AirpressurefrontTyre,
        //            Observation = jobCardDetails.JobCardHeader.Observation,
        //            SupervisorComment = jobCardDetails.JobCardHeader.SupervisorComment,
        //            IsPdiSuccess = jobCardDetails.JobCardHeader.IsPdiSuccess,
        //            CreatedBy = userId,
        //            CreatedDate = DateTime.Now,
        //        };

        //        _context.JobCardHeaders.Add(header);
        //        await _context.SaveChangesAsync();

        //        int headerId = header.Id;

        //        // Insert Battery
        //        if (jobCardDetails.JobCardBattery != null)
        //        {
        //            var battery = new JobCardBatteryDetail
        //            {
        //                JobCardHeaderId = headerId,
        //                DealerCode = jobCardDetails.JobCardBattery.DealerCode,
        //                BatteryMake = jobCardDetails.JobCardBattery.BatteryMake,
        //                BatterySerialNo = jobCardDetails.JobCardBattery.BatterySerialNo,
        //                BatteryOcv = jobCardDetails.JobCardBattery.BatteryOcv,
        //                BatteryCcv = jobCardDetails.JobCardBattery.BatteryCcv,
        //                BatteryDischarge = jobCardDetails.JobCardBattery.BatteryDischarge,
        //                BatteryCapacityAh = jobCardDetails.JobCardBattery.BatteryCapacityAh,
        //                BatteryVoltage = jobCardDetails.JobCardBattery.BatteryVoltage,
        //                MotorDrawing = jobCardDetails.JobCardBattery.MotorDrawing,
        //                ChargerMake = jobCardDetails.JobCardBattery.ChargerMake,
        //                ChargerNo = jobCardDetails.JobCardBattery.ChargerNo,
        //                ConverterNo = jobCardDetails.JobCardBattery.ConverterNo,
        //                ControllerNo = jobCardDetails.JobCardBattery.ControllerNo,
        //                BatteryChemical = jobCardDetails.JobCardBattery.BatteryChemical,
        //                BatteryCapacity = jobCardDetails.JobCardBattery.BatteryCapacity,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            };

        //            _context.JobCardBatteryDetails.Add(battery);
        //        }

        //        // Insert Customer
        //        if (jobCardDetails.JobCardCustomer != null)
        //        {
        //            var customer = new JobCardCustomer
        //            {
        //                JobCardHeaderId = headerId,
        //                CustomerLedgerId = jobCardDetails.JobCardCustomer.CustomerLedgerId,
        //                CustomerName = jobCardDetails.JobCardCustomer.CustomerName,
        //                CustomerMobile = jobCardDetails.JobCardCustomer.CustomerMobile,
        //                CustomerAltMobile = jobCardDetails.JobCardCustomer.CustomerAltMobile,
        //                ModelName = jobCardDetails.JobCardCustomer.ModelName,
        //                ChassisNo = jobCardDetails.JobCardCustomer.ChassisNo,
        //                RegisterNo = jobCardDetails.JobCardCustomer.RegisterNo,
        //                MotorNo = jobCardDetails.JobCardCustomer.MotorNo,
        //                BatteryNo = jobCardDetails.JobCardCustomer.BatteryNo,
        //                SaleDate = jobCardDetails.JobCardCustomer.SaleDate,
        //                InsuranceExpDate = jobCardDetails.JobCardCustomer.InsuranceExpDate,
        //                NextserviceDueDate = jobCardDetails.JobCardCustomer.NextserviceDueDate,
        //                RsarenewalDate = jobCardDetails.JobCardCustomer.RsarenewalDate,
        //                Remarks = jobCardDetails.JobCardCustomer.Remarks,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            };

        //            _context.JobCardCustomers.Add(customer);
        //        }

        //        // Multiple Complaints Insert()
        //        if (jobCardDetails.JobCardComplaint != null && jobCardDetails.JobCardComplaint.Any())
        //        {
        //            var complaints = jobCardDetails.JobCardComplaint.Select(c => new JobCardComplaint
        //            {
        //                DealerCode = jobCardDetails.JobCardHeader.DealerCode,
        //                JobCardHeaderId = headerId,
        //                CustomerVoice = c.CustomerVoice,
        //                ComplaintCode = c.ComplaintCode,
        //                Complaint = c.Complaint,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now,
        //            }).ToList();

        //            _context.JobCardComplaints.AddRange(complaints);
        //        }

        //        // multiple PDI Checklist Insert()
        //        if (jobCardDetails.PdiChecklistChassiWise != null && jobCardDetails.PdiChecklistChassiWise.Any())
        //        {
        //            var pdiList = jobCardDetails.PdiChecklistChassiWise.Select(p => new PdichecklistChassisWise
        //            {
        //                PdichecklistMasterId = p.PdichecklistMasterId,
        //                JobCardMasterId = headerId,
        //                OemmodelId = p.OemModelId,
        //                IsStatus = p.IsStatus,
        //                Remarks = p.Remarks,
        //                CreatedBy = userId,
        //                CreatedDate = DateTime.Now
        //            }).ToList();

        //            _context.PdichecklistChassisWises.AddRange(pdiList);
        //        }
        //        // Save all
        //        await _context.SaveChangesAsync();

        //        await transaction.CommitAsync();

        //        return headerId;
        //    }
        //    catch (Exception ex)
        //    {
        //        await transaction.RollbackAsync();
        //        throw;
        //    }
        //}
        public async Task<int> UpdateJobCardinfoDetails(UpdateJobCardVM updateJobCardDetails)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // HEADER UPDATE
                var header = await _context.JobCardHeaders
                    .FirstOrDefaultAsync(x => x.Id == updateJobCardDetails.JobCardHeader.Id);

                if (header == null)
                    return 0;

                header.Jobtype = updateJobCardDetails.JobCardHeader.Jobtype;
                header.Chassisno = updateJobCardDetails.JobCardHeader.Chassisno;
                header.Vehiclekms = updateJobCardDetails.JobCardHeader.Vehiclekms;
                header.Servicehead = updateJobCardDetails.JobCardHeader.Servicehead;
                header.Servicetype = updateJobCardDetails.JobCardHeader.Servicetype;
                header.Serviceloc = updateJobCardDetails.JobCardHeader.Serviceloc;
                header.Couponno = updateJobCardDetails.JobCardHeader.Couponno;
                header.InwardType = updateJobCardDetails.JobCardHeader.InwardType;
                header.Jobprefix = updateJobCardDetails.JobCardHeader.Jobprefix;
                header.JobinDate = updateJobCardDetails.JobCardHeader.JobinDate;
                header.JobinTime = updateJobCardDetails.JobCardHeader.JobinTime;
                header.JobNo = updateJobCardDetails.JobCardHeader.JobNo;
                header.ManualjobNo = updateJobCardDetails.JobCardHeader.ManualjobNo;
                header.EstdelDate = updateJobCardDetails.JobCardHeader.EstdelDate;
                header.EstdelTime = updateJobCardDetails.JobCardHeader.EstdelTime;
                header.JobSource = updateJobCardDetails.JobCardHeader.JobSource;
                header.Supervisor = updateJobCardDetails.JobCardHeader.Supervisor;
                header.Technician = updateJobCardDetails.JobCardHeader.Technician;
                header.Jobestmate = updateJobCardDetails.JobCardHeader.Jobestmate;
                header.AirpressureRearTyre = updateJobCardDetails.JobCardHeader.AirpressureRearTyre;
                header.AirpressurefrontTyre = updateJobCardDetails.JobCardHeader.AirpressurefrontTyre;
                header.Observation = updateJobCardDetails.JobCardHeader.Observation;
                header.SupervisorComment = updateJobCardDetails.JobCardHeader.SupervisorComment;
                header.Priority = updateJobCardDetails.JobCardHeader.Priority;   // 30.12.2026 B2B priority
                header.IsPdiSuccess = updateJobCardDetails.JobCardHeader.IsPdiSuccess;
                header.UpdateBy = updateJobCardDetails.JobCardHeader.CreatedBy;
                header.UpdatedDate = DateTime.Now;

                await _context.SaveChangesAsync();

                int headerId = header.Id;

                //  BATTERY UPDATE
                var battery = await _context.JobCardBatteryDetails
                    .FirstOrDefaultAsync(x => x.JobCardHeaderId == headerId);

                if (battery != null)
                {
                    battery.BatteryMake = updateJobCardDetails.JobCardBattery.BatteryMake;
                    battery.BatterySerialNo = updateJobCardDetails.JobCardBattery.BatterySerialNo;
                    battery.BatteryOcv = updateJobCardDetails.JobCardBattery.BatteryOcv;
                    battery.BatteryCcv = updateJobCardDetails.JobCardBattery.BatteryCcv;
                    battery.BatteryDischarge = updateJobCardDetails.JobCardBattery.BatteryDischarge;
                    battery.BatteryCapacityAh = updateJobCardDetails.JobCardBattery.BatteryCapacityAh;
                    battery.BatteryVoltage = updateJobCardDetails.JobCardBattery.BatteryVoltage;
                    battery.MotorDrawing = updateJobCardDetails.JobCardBattery.MotorDrawing;
                    battery.ChargerMake = updateJobCardDetails.JobCardBattery.ChargerMake;
                    battery.ChargerNo = updateJobCardDetails.JobCardBattery.ChargerNo;
                    battery.ConverterNo = updateJobCardDetails.JobCardBattery.ConverterNo;
                    battery.ControllerNo = updateJobCardDetails.JobCardBattery.ControllerNo;
                    battery.BatteryChemical = updateJobCardDetails.JobCardBattery.BatteryChemical;
                    battery.BatteryCapacity = updateJobCardDetails.JobCardBattery.BatteryCapacity;
                    battery.UpdateBy = updateJobCardDetails.JobCardBattery.CreatedBy;
                    battery.UpdatedDate = DateTime.Now;
                }

                //  CUSTOMER UPDATE
                var customer = await _context.JobCardCustomers
                    .FirstOrDefaultAsync(x => x.JobCardHeaderId == headerId);

                if (customer != null)
                {
                    // 29.12.2026 customer changed on an existing job card (Party / Job ledger): keep the new ledger too
                    if (updateJobCardDetails.JobCardCustomer.CustomerLedgerId > 0)
                        customer.CustomerLedgerId = updateJobCardDetails.JobCardCustomer.CustomerLedgerId;
                    customer.CustomerName = updateJobCardDetails.JobCardCustomer.CustomerName;
                    customer.CustomerMobile = updateJobCardDetails.JobCardCustomer.CustomerMobile;
                    customer.CustomerAltMobile = updateJobCardDetails.JobCardCustomer.CustomerAltMobile;
                    customer.Email = updateJobCardDetails.JobCardCustomer.Email;
                    customer.Address1 = updateJobCardDetails.JobCardCustomer.Address1;
                    customer.Address2 = updateJobCardDetails.JobCardCustomer.Address2;
                    customer.City = updateJobCardDetails.JobCardCustomer.City;
                    customer.State = updateJobCardDetails.JobCardCustomer.State;
                    customer.Pin = updateJobCardDetails.JobCardCustomer.Pin;
                    customer.ModelName = updateJobCardDetails.JobCardCustomer.ModelName;
                    customer.ChassisNo = updateJobCardDetails.JobCardCustomer.ChassisNo;
                    customer.RegisterNo = updateJobCardDetails.JobCardCustomer.RegisterNo;
                    customer.MotorNo = updateJobCardDetails.JobCardCustomer.MotorNo;
                    customer.BatteryNo = updateJobCardDetails.JobCardCustomer.BatteryNo;
                    customer.SaleDate = updateJobCardDetails.JobCardCustomer.SaleDate;
                    customer.InsuranceExpDate = updateJobCardDetails.JobCardCustomer.InsuranceExpDate;
                    // customer.NextserviceDueDate = updateJobCardDetails.JobCardCustomer.NextServiceDueDate;
                    // customer.RsarenewalDate = updateJobCardDetails.JobCardCustomer.RsaRenewalDate;
                    customer.Remarks = updateJobCardDetails.JobCardCustomer.Remarks;
                    customer.UpdateBy = updateJobCardDetails.JobCardCustomer.CreatedBy;
                    customer.UpdatedDate = DateTime.Now;
                }

                //  COMPLAINT (DELETE + INSERT)
                // Existing DB data
                var existingComplaints = await _context.JobCardComplaints
                    .Where(x => x.JobCardHeaderId == headerId)
                    .ToListAsync();

                // Incoming IDs from frontend
                var incomingIds = updateJobCardDetails.JobCardComplaint
                    .Where(x => x.Id > 0)
                    .Select(x => x.Id)
                    .ToList();
                // ================= DELETE REMOVED RECORDS =================
                var deleteComplaints = existingComplaints
                    .Where(x => !incomingIds.Contains(x.Id))
                    .ToList();

                if (deleteComplaints.Any())
                {
                    _context.JobCardComplaints.RemoveRange(deleteComplaints);
                }
                // ================= UPDATE + INSERT =================
                foreach (var item in updateJobCardDetails.JobCardComplaint)
                {
                    // UPDATE
                    if (item.Id > 0)
                    {
                        var dbItem = existingComplaints
                            .FirstOrDefault(x => x.Id == item.Id);

                        if (dbItem != null)
                        {
                            dbItem.CustomerVoice = item.CustomerVoice;
                            dbItem.ComplaintCode = item.ComplaintCode;
                            dbItem.Complaint = item.Complaint;
                            dbItem.DealerCode = item.DealerCode;
                            dbItem.UpdateBy = item.UpdatedBy;
                            dbItem.UpdatedDate = DateTime.Now;
                        }
                    }

                    // INSERT
                    else
                    {
                        var newItem = new JobCardComplaint
                        {
                            DealerCode = item.DealerCode,
                            JobCardHeaderId = headerId,
                            CustomerVoice = item.CustomerVoice,
                            ComplaintCode = item.ComplaintCode,
                            Complaint = item.Complaint,
                            CreatedBy = item.CreatedBy,
                            CreatedDate = DateTime.Now
                        };

                        await _context.JobCardComplaints.AddAsync(newItem);
                    }
                }

                // PDI (DELETE + INSERT)
                var existingPdi = await _context.PdichecklistChassisWises
                                .Where(x => x.JobCardMasterId == headerId)
                                .ToListAsync();

                foreach (var item in updateJobCardDetails.PdiChecklistChassiWise)
                {
                    var dbItem = existingPdi.FirstOrDefault(x =>
                        x.PdichecklistMasterId == item.PdichecklistMasterId
                    );

                    if (dbItem != null)
                    {
                        // UPDATE
                        dbItem.IsStatus = item.IsStatus;
                        dbItem.Remarks = item.Remarks;
                    }
                    else
                    {
                        // INSERT (rare case)
                        var newPdi = new PdichecklistChassisWise
                        {
                            JobCardMasterId = headerId,
                            PdichecklistMasterId = item.PdichecklistMasterId,
                            IsStatus = item.IsStatus,
                            Remarks = item.Remarks,
                            CreatedBy = item.CreatedBy,
                            CreatedDate = DateTime.Now
                        };

                        await _context.PdichecklistChassisWises.AddAsync(newPdi);
                    }
                }

                // 31.12.2026 Reg No / components changed on the job card -> vehicle master
                await SyncVehicleMasterFromJobCardAsync(header.Chassisno, updateJobCardDetails.JobCardCustomer, updateJobCardDetails.JobCardBattery, updateJobCardDetails.JobCardHeader?.CreatedBy);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return 1;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        public async Task<PagedResponse<object>> GetFilterdJobCardDetails(DateTime? fromDate, DateTime? toDate, int? jobNo, int? manualJobNo, int pageIndex, int pageSize, string? dealerCode)
        {
            try
            {
                var query = from jh in _context.JobCardHeaders
                            join st in _context.ServiceTypes
                                on jh.Servicetype equals st.Id
                            join jt in _context.JobTypes
                                on jh.Jobtype equals jt.Id
                            join sh in _context.ServiceHeads
                                on jh.Servicehead equals sh.Id
                            join lotDetail in _context.LotinspectionDetails
                                on jh.Chassisno equals lotDetail.ChassisNo
                            join item in _context.ItemMasters
                                on lotDetail.Itemcode equals item.Itemcode

                            join jc in _context.JobCardCustomers
                                on jh.Id equals jc.JobCardHeaderId into customerGroup

                            from jc in customerGroup.DefaultIfEmpty()

                                // NEW — same soft-delete exclusion GetJobCardByStatus
                                // already has; this endpoint was missing it entirely.
                            where jh.IsDelete != true

                            select new
                            {
                                Id = jh.Id,
                                DealerCode = jh.DealerCode,
                                JobType = sh.ServiceHeadName,
                                ChasisNo = jh.Chassisno,
                                ServiceLoc = jh.Serviceloc,
                                JobDate = jh.JobinDate,
                                JobNo = jh.JobNo,
                                ManualJobNo = jh.ManualjobNo,
                                CreatedDate = jh.CreatedDate,
                                ServiceType = st.ServiceTypeName,
                                CustomerName = jc.CustomerName,
                                RegistorNo = jc.RegisterNo,
                                ModelName = item.Itemdesc
                            };

                // NEW — the actual dealer scoping this method was missing entirely.
                if (!string.IsNullOrEmpty(dealerCode))
                    query = query.Where(x => x.DealerCode == dealerCode);

                if (fromDate.HasValue)
                    query = query.Where(x => x.CreatedDate.Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(x => x.CreatedDate.Date <= toDate.Value.Date);

                if (jobNo.HasValue && jobNo > 0)
                    query = query.Where(x => x.JobNo == jobNo.Value);

                if (manualJobNo.HasValue && manualJobNo > 0)
                    query = query.Where(x => x.ManualJobNo == manualJobNo.Value);

                var totalRecords = await query.CountAsync();

                var data = await query
                    .OrderByDescending(x => x.CreatedDate)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Cast<object>()
                    .ToListAsync();

                return new PagedResponse<object>
                {
                    Data = data,
                    TotalRecords = totalRecords,
                };
            }
            catch { throw; }
        }
        public async Task<int> UpdateSaleDetails(UpdateSaleDetailsVM updateSale)
        {
            try
            {
                var job = await _context.JobCardCustomers.Where(i => i.ChassisNo == updateSale.ChassisNo).FirstOrDefaultAsync();
                job.SaleDate = updateSale.SaleDate;
                job.InsuranceExpDate = updateSale.InsuranceExpDate;
                job.RegisterNo = updateSale.RegisterNo;
                await _context.SaveChangesAsync();
                return 1;

            }
            catch
            {
                throw;

            }
        }
        //public async Task<int> DeleteJobCard(int jobId, string role)
        //{

        //    var jobCardHeader = await _context.JobCardHeaders.FirstOrDefaultAsync(x => x.Id == jobId);
        //    if (jobCardHeader == null)
        //    {
        //        throw new Exception("Job card header not found");
        //    }
        //    if (role != "SuperAdmin")
        //    {
        //        throw new Exception("Only SuperAdmin can delete job cards.");
        //    }
        //    // Delete Repair Bill if exists
        //    var repairBills = await _context.RepairBillHeaders
        //        .Where(x => x.JobId == jobId)
        //        .ToListAsync();
        //    if (repairBills.Any())
        //    {
        //        var repairBillHeaderDetails = _context.RepairBillHeaders;
        //        repairBills.ForEach(repairBills =>
        //        {
        //            var repairBillDetails = _context.RepairBillHeaders.Where(d => d.JobId == jobId).ToList();
        //            repairBillDetails.ForEach(detail =>
        //            {
        //                detail.IsDelete = true;
        //                detail.UpdatedBy = role;
        //                detail.UpdatedDate = DateTime.UtcNow;
        //            });
        //        });

        //    }

        //    // Delete FFIR if exists
        //    var ffirs = await _context.Ffirheaders
        //    .Where(x => x.JobCardHeaderId == jobId)
        //    .ToListAsync();
        //    if (ffirs.Any())
        //    {
        //        var ffirHeaderDetails = _context.Ffirheaders;
        //        ffirs.ForEach(ffir =>
        //        {
        //            var ffirDetails = _context.Ffirheaders.Where(d => d.JobCardHeaderId == jobId).ToList();
        //            ffirDetails.ForEach(detail =>
        //            {
        //                detail.IsDelete = true;
        //                detail.UpdatedBy = role;
        //                detail.UpdatedDate = DateTime.UtcNow;
        //            });
        //        });
        //    }

        //    // Delete Material Transfer if exists
        //    var materialTransfers = await _context.MaterialTransfers
        //    .Where(x => x.JobId == jobId)
        //    .ToListAsync();
        //    if (materialTransfers.Any())
        //    {
        //        var materialTransferDetails = _context.MaterialTransfers;
        //        materialTransfers.ForEach(mt =>
        //        {
        //            var mtDetails = _context.MaterialTransfers.Where(d => d.JobId == jobId).ToList();
        //            mtDetails.ForEach(detail =>
        //            {
        //                detail.IsDelete = true;
        //                detail.UpdatedBy = role;
        //                detail.UpdatedDate = DateTime.UtcNow;
        //            });
        //        });
        //    }
        //    // Soft Delete Job Card
        //    jobCardHeader.IsDelete = true;
        //    jobCardHeader.UpdateBy = role;
        //    jobCardHeader.UpdatedDate = DateTime.UtcNow; // optional

        //    _context.JobCardHeaders.Update(jobCardHeader);
        //    return await _context.SaveChangesAsync();
        //}
        public async Task<int> DeleteJobCard(int jobId, string role)
        {
            var jobCardHeader = await _context.JobCardHeaders.FirstOrDefaultAsync(x => x.Id == jobId);
            if (jobCardHeader == null)
            {
                throw new Exception("Job card header not found");
            }
            if (role != "SuperAdmin")
            {
                throw new Exception("Only SuperAdmin can delete job cards.");
            }

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // Delete Repair Bill if exists

                var repairBills = await _context.RepairBillHeaders
                    .Where(x => x.JobId == jobId)
                    .ToListAsync();
                if (repairBills.Any())
                {
                    repairBills.ForEach(detail =>
                    {
                        detail.IsDelete = true;
                        detail.UpdatedBy = role;
                        detail.UpdatedDate = DateTime.UtcNow;
                    });
                }

                // Delete FFIR if exists
                // FIXED: same redundant re-query pattern as above, removed the
                // same way.
                var ffirs = await _context.Ffirheaders
                    .Where(x => x.JobCardHeaderId == jobId)
                    .ToListAsync();
                if (ffirs.Any())
                {
                    ffirs.ForEach(detail =>
                    {
                        detail.IsDelete = true;
                        detail.UpdatedBy = role;
                        detail.UpdatedDate = DateTime.UtcNow;
                    });
                }

                // Delete Material Transfer if exists
                var materialTransfers = await _context.MaterialTransfers
                    .Where(x => x.JobId == jobId)
                    .ToListAsync();
                if (materialTransfers.Any())
                {
                    materialTransfers.ForEach(detail =>
                    {
                        detail.IsDelete = true;
                        detail.UpdatedBy = role;
                        detail.UpdatedDate = DateTime.UtcNow;
                    });
                }

                // Soft Delete Job Card
                jobCardHeader.IsDelete = true;
                jobCardHeader.UpdateBy = role;
                jobCardHeader.UpdatedDate = DateTime.UtcNow; // optional

                _context.JobCardHeaders.Update(jobCardHeader);
                var result = await _context.SaveChangesAsync();

                await transaction.CommitAsync();
                return result;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        public async Task<List<JobCardlistDetailsViewModel>> SearchJobCards(JobCardSearchModel model)
        {
            var query = from jc in _context.JobCardHeaders
                        join cust in _context.JobCardCustomers
                        on jc.Id equals cust.JobCardHeaderId
                        select new { jc, cust };

            query = query.Where(x => x.jc.IsDelete != true);

            // Dealer
            if (!string.IsNullOrWhiteSpace(model.DealerCode))
                query = query.Where(x => x.jc.DealerCode == model.DealerCode);

            // Date From
            if (model.FromDate.HasValue)
                query = query.Where(x => x.jc.JobinDate >= model.FromDate.Value);

            // Date To (FULL DAY FIX)
            if (model.ToDate.HasValue)
                query = query.Where(x => x.jc.JobinDate < model.ToDate.Value.AddDays(1));

            // Location
            if (!string.IsNullOrWhiteSpace(model.ServiceLocation))
                query = query.Where(x => x.jc.Serviceloc == model.ServiceLocation);

            // Job No (IMPORTANT FIX)
            if (model.JobNo.HasValue && model.JobNo > 0)
                query = query.Where(x => x.jc.JobNo == model.JobNo.Value);

            // Customer Name
            if (!string.IsNullOrWhiteSpace(model.CustomerName))
                query = query.Where(x => x.cust.CustomerName.Contains(model.CustomerName));

            // Chassis (FIX: use jc not cust if needed)
            if (!string.IsNullOrWhiteSpace(model.ChassisNo))
                query = query.Where(x => x.jc.Chassisno.Contains(model.ChassisNo));

            // FINAL SELECT
            var result = await query.Select(x => new JobCardlistDetailsViewModel
            {
                JobCardHeader = new JobCardHeaderVM
                {
                    Id = x.jc.Id, // IMPORTANT (for edit/delete)
                    JobNo = x.jc.JobNo,
                    JobinDate = x.jc.JobinDate,
                    InvoiceNo = x.jc.InvoiceNo,
                    ManualjobNo = x.jc.ManualjobNo,
                    Serviceloc = x.jc.Serviceloc,
                },

                JobCardCustomer = new JobCardCustomerVM
                {
                    CustomerName = x.cust.CustomerName,
                    ChassisNo = x.cust.ChassisNo,
                    ModelName = x.cust.ModelName,
                    RegisterNo = x.cust.RegisterNo,
                    CustomerMobile = x.cust.CustomerMobile
                },

                Jobtype = _context.JobTypes
                            .Where(j => j.Id == x.jc.Jobtype)
                            .Select(j => j.JobTypeName)
                            .FirstOrDefault(),

                Jobsource = _context.JobSources
                            .Where(js => js.Id == x.jc.JobSource)
                            .Select(js => js.JobSourceName)
                            .FirstOrDefault(),

                serviceHead = _context.ServiceHeads
                            .Where(s => s.Id == x.jc.Servicehead)
                            .Select(s => s.ServiceHeadName)
                            .FirstOrDefault(),

                serviceType = _context.ServiceTypes
                            .Where(s => s.Id == x.jc.Servicetype)
                            .Select(s => s.ServiceTypeName)
                            .FirstOrDefault(),

                Complaint = _context.JobCardComplaints
                            .Where(c => c.JobCardHeaderId == x.jc.Id)
                            .Select(c => c.Complaint)
                            .FirstOrDefault(),

            }).ToListAsync();



            return result;
        }
        //public async Task<JobCardHeader?> GetJobCardById(int id)
        //{
        //    return await _context.JobCardHeaders
        //        .FirstOrDefaultAsync(x => x.Id == id);
        //}
        public async Task<JsonResult?> GetJobCardById(int id)
        {
            var result = await (from JCH in _context.JobCardHeaders

                                join DM in _context.DealerMasters
                                    on JCH.DealerCode equals DM.Dealercode

                                join JCC in _context.JobCardCustomers
                                    on JCH.Id equals JCC.JobCardHeaderId

                                join ledger in _context.LedgerMasters
                                    on JCC.CustomerLedgerId equals ledger.Id into ledgerGroup
                                from LM in ledgerGroup.DefaultIfEmpty()

                                join state in _context.States
                                    on DM.State equals state.StateName into stateGroup
                                from S in stateGroup.DefaultIfEmpty()

                                where JCH.Id == id

                                let taxType = LM != null && S != null && S.StateId == LM.State ? "S" : "O"

                                select new
                                {
                                    Id = JCH.Id,
                                    DealerCode = JCH.DealerCode,
                                    InvoiceNo = JCH.InvoiceNo,
                                    Jobtype = JCH.Jobtype,
                                    Chassisno = JCH.Chassisno,
                                    Vehiclekms = JCH.Vehiclekms,
                                    Servicehead = JCH.Servicehead,
                                    Servicetype = JCH.Servicetype,
                                    Serviceloc = JCH.Serviceloc,
                                    Couponno = JCH.Couponno,
                                    InwardType = JCH.InwardType,
                                    Jobprefix = JCH.Jobprefix,
                                    JobinDate = JCH.JobinDate,
                                    JobinTime = JCH.JobinTime,
                                    JobNo = JCH.JobNo,
                                    ManualjobNo = JCH.ManualjobNo,
                                    EstdelDate = JCH.EstdelDate,
                                    EstdelTime = JCH.EstdelTime,
                                    JobSource = JCH.JobSource,
                                    Supervisor = JCH.Supervisor,
                                    Technician = JCH.Technician,
                                    Jobestmate = JCH.Jobestmate,
                                    AirpressureRearTyre = JCH.AirpressureRearTyre,
                                    AirpressurefrontTyre = JCH.AirpressurefrontTyre,
                                    Observation = JCH.Observation,
                                    SupervisorComment = JCH.SupervisorComment,
                                    Priority = JCH.Priority,   // 30.12.2026 B2B priority
                                    IsPdiSuccess = JCH.IsPdiSuccess,
                                    IsMaterialTransfer = JCH.IsMaterialTransfer,
                                    CreatedBy = JCH.CreatedBy,
                                    CreatedDate = JCH.CreatedDate,
                                    UpdateBy = JCH.UpdateBy,
                                    UpdatedDate = JCH.UpdatedDate,
                                    JobStatus = JCH.JobStatus,
                                    ISSameState = taxType == "S" ? true : false
                                })
                                .FirstOrDefaultAsync();

            return new JsonResult(result);
        }
        public async Task<List<ServiceHistoryViewModel>> GetServiceHistoryViewModellist(string chassisNo, int? jobCardId)
        {
            try
            {
                // All completed services for this chassis
                var completedServices = await (
                    from jh in _context.JobCardHeaders
                    join jc in _context.JobCardCustomers
                        on jh.Id equals jc.JobCardHeaderId
                    where jc.ChassisNo == chassisNo
                          && jh.Jobtype != 1
                          && (!jobCardId.HasValue || jobCardId.Value <= 0 || jh.Id != jobCardId.Value)
                    select new
                    {
                        jh.Servicehead,
                        jh.Servicetype,
                        jh.JobinDate
                    }
                ).ToListAsync();

                var rawData = await (
                    from jh in _context.JobCardHeaders

                    join loc in _context.LocationMasters
                        on jh.Serviceloc equals loc.Loccode

                    join jc in _context.JobCardCustomers
                        on jh.Id equals jc.JobCardHeaderId

                    join ch in _context.ChassisDetails
                        on jc.ChassisNo equals ch.ChassisNo

                    join i in _context.ItemMasters
                        on jc.ModelName equals i.Itemname

                    join oem in _context.OemmodelMasters
                        on i.Oemmodelname equals oem.ModelName

                    join sch in _context.ModelwiseServiceSchedules
                        on oem.Id equals sch.OemmodelId

                    join sh in _context.ServiceHeads
                        on sch.ServiceHead equals sh.Id

                    join st in _context.ServiceTypes
                        on sch.ServiceType equals st.Id

                    where jc.ChassisNo == chassisNo
                          && (!jobCardId.HasValue || jh.Id == jobCardId
                          && jh.Jobtype != 1)
                          && sch.EffectiveDate ==
                                _context.ModelwiseServiceSchedules
                                    .Where(x => x.OemmodelId == oem.Id)
                                    .Max(x => x.EffectiveDate)

                    orderby sch.Seqno

                    select new
                    {
                        jh,
                        loc,
                        jc,
                        ch,
                        i,
                        oem,
                        sch,
                        sh,
                        st
                    }
                ).ToListAsync();

                var finalResult = rawData.Select(x =>
                {
                    DateTime? dueDate = null;
                    DateTime? graceDate = null;
                    DateOnly? claimDate = null;

                    string status = "Upcoming";

                    if (x.ch.SaleDate.HasValue)
                    {
                        var saleDate = x.ch.SaleDate.Value.Date;

                        dueDate = saleDate.AddDays(x.sch.DaysFrom);
                        graceDate = dueDate.Value.AddDays(15);

                        // Check if this service already availed
                        var availedService = completedServices
                            .FirstOrDefault(s =>
                                s.Servicehead == x.sch.ServiceHead &&
                                s.Servicetype == x.sch.ServiceType);

                        if (availedService != null)
                        {
                            status = "Availed";
                            claimDate = availedService.JobinDate;
                        }
                        else if (graceDate.HasValue && DateTime.Today > graceDate.Value)
                        {
                            status = "Lapsed";
                        }
                        else
                        {
                            status = "Upcoming";
                        }
                    }

                    return new ServiceHistoryViewModel
                    {
                        srno = x.sch.Id,
                        serviceseq = x.sch.Seqno,
                        serviceHead = x.sh.ServiceHeadName,
                        serviceType = x.st.ServiceTypeName,
                        DealerName = x.loc.Locname,
                        DueDate = dueDate,
                        GraceDate = graceDate,
                        ServiceStatus = status,
                        ClaimDate = claimDate
                    };
                }).ToList();

                return finalResult;
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching service history", ex);
            }
        }
        public async Task<CIRJobcardViewModel?> GetCIRJobCardDetails(int id)
        {
            var ObjCIRJobcardViewModel = await (from jh in _context.JobCardHeaders
                                                join customerRow in _context.JobCardCustomers
                                                    on jh.Id equals customerRow.JobCardHeaderId into customerRows
                                                from jc in customerRows.DefaultIfEmpty()
                                                join locationRow in _context.LocationMasters
                                                    on jh.Serviceloc equals locationRow.Loccode into locationRows
                                                from loc in locationRows.DefaultIfEmpty()
                                                where jh.Id == id
                                                select new CIRJobcardViewModel
                                                {
                                                    JobNo = jh.JobNo,
                                                    ChassisNo = jh.Chassisno,
                                                    CustomerName = jc != null ? jc.CustomerName : null,
                                                    CustomerMobile = jc != null ? jc.CustomerMobile : null,
                                                    JobCardCustomerId = jc != null ? jc.Id : null,
                                                    ModelName = jc != null ? jc.ModelName : null,
                                                    Vehiclekms = jh.Vehiclekms,
                                                    RegisterNo = jc != null ? jc.RegisterNo : null,
                                                    MotorNo = jc != null ? jc.MotorNo : null,
                                                    BatteryNo = jc != null ? jc.BatteryNo : null,
                                                    BatteryType = _context.JobCardBatteryDetails
                                                        .Where(b => b.JobCardHeaderId == jh.Id)
                                                        .Select(b => b.BatteryChemical ?? b.BatteryMake)
                                                        .FirstOrDefault(),
                                                    Observation = jh.Observation,
                                                    JobDate = jh.JobinDate,
                                                    Technician = jh.Technician,
                                                    ServiceHead = jh.ServiceheadNavigation == null ? null : jh.ServiceheadNavigation.ServiceHeadName,
                                                    ServiceType = jh.ServicetypeNavigation == null ? null : jh.ServicetypeNavigation.ServiceTypeName,
                                                    DealerCode = jh.DealerCode,
                                                    Serviceloc = jh.Serviceloc,
                                                    LocationName = loc != null ? loc.Locname : null,
                                                    VehicleSaleDate = jc != null ? jc.SaleDate : null,
                                                    Complaints = _context.JobCardComplaints
                                                       .Where(c => c.JobCardHeaderId == jh.Id)
                                                       .Select(c => new ComplaintVM
                                                       {
                                                           Id = c.Id,
                                                           CustomerVoice = c.CustomerVoice,
                                                           ComplaintCode = c.ComplaintCode,
                                                           Complaint = c.Complaint
                                                       })
                                                       .ToList()
                                                }).FirstOrDefaultAsync();

            return ObjCIRJobcardViewModel;
        }
        //public async Task<int> GetNextJobNumber(string dealerCode)
        //{
        //    int maxId = await _context.JobCardHeaders
        //        .Where(x => x.DealerCode == dealerCode)
        //        .MaxAsync(x => (int?)x.JobNo) ?? 0;

        //    return maxId + 1;
        //}
        public async Task<List<MaterialedJobCardListVM>> GetMaterialedJobCardList(int? jobId, string? dealerCode)
        {
            var CustomerStateId = await (
                from c in _context.JobCardCustomers
                join lg in _context.LedgerMasters
                    on c.CustomerLedgerId equals lg.Id into lgJoin
                from lg in lgJoin.DefaultIfEmpty()
                where c.JobCardHeaderId == jobId
                select lg.State
            ).FirstOrDefaultAsync();
            var custState = await _context.States
                .Where(custst => custst.StateId == CustomerStateId)
                .Select(custst => custst.StateName)
                .FirstOrDefaultAsync();
            var DealerState = await _context.DealerMasters
                .Where(ds => ds.Dealercode == dealerCode)
                .Select(ds => ds.State)
                .FirstOrDefaultAsync();


            // First get customer city tier
            var cityTier = await (
                from c in _context.JobCardCustomers

                join lg in _context.LedgerMasters
                    on c.CustomerLedgerId equals lg.Id into lgJoin
                from lg in lgJoin.DefaultIfEmpty()

                join ct in _context.Cities
                    on lg.City equals ct.CityId into ctJoin
                from ct in ctJoin.DefaultIfEmpty()

                where c.JobCardHeaderId == jobId

                select ct.TierLevel
            ).FirstOrDefaultAsync();
            // Material Transfer + Item Details
            var stateFlag = string.Equals(custState, DealerState, StringComparison.OrdinalIgnoreCase) ? "S" : "O";

            var data = await (
                from m in _context.MaterialTransfers
                join i in _context.ItemMasters
                    on m.ItemId equals i.Id
                //join hsn in _context.HsnwiseTaxCodes
                //    on i.Hsncode equals hsn.Hsncode


                let hsn = _context.HsnwiseTaxCodes
                 .Where(h => h.Hsncode == i.Hsncode
                         && h.StateFlag == stateFlag
                        && h.EffectiveDate <= DateTime.Now)
                .OrderByDescending(h => h.EffectiveDate)
                .FirstOrDefault()

                where m.JobId == jobId
                      && hsn.StateFlag == stateFlag
                select new MaterialedJobCardListVM
                {
                    ItemId = i.Id,
                    MaterialTransferId = m.Id,
                    PartCode = i.Itemcode,
                    PartDesc = i.Itemdesc,
                    PartQty = m.Quantity,
                    PartRate = m.ItemRate,
                    PartHsnCode = i.Hsncode,
                    PartMRP = i.Custprice,

                    Cgst = stateFlag == "S"
                        ? (
                            from a in _context.AggregateTaxCodes
                            join t in _context.TaxCodeMasters
                                on a.TaxCode equals t.TaxCode
                            where a.AtaxCode == hsn.AtaxCode
                                  && a.TaxCode.StartsWith("CGST")
                                  && t.EffectiveDate <= DateTime.Now
                            orderby t.EffectiveDate descending
                            select t.TaxRate
                          ).FirstOrDefault()
                        : 0,

                    Sgst = stateFlag == "S"
                        ? (
                            from a in _context.AggregateTaxCodes
                            join t in _context.TaxCodeMasters
                                on a.TaxCode equals t.TaxCode
                            where a.AtaxCode == hsn.AtaxCode
                                  && a.TaxCode.StartsWith("SGST")
                                  && t.EffectiveDate <= DateTime.Now
                            orderby t.EffectiveDate descending
                            select t.TaxRate
                          ).FirstOrDefault()
                        : 0,

                    Igst = stateFlag == "O"
                        ? (
                            from a in _context.AggregateTaxCodes
                            join t in _context.TaxCodeMasters
                                on a.TaxCode equals t.TaxCode
                            where a.AtaxCode == hsn.AtaxCode
                                  && a.TaxCode.StartsWith("IGST")
                                  && t.EffectiveDate <= DateTime.Now
                            orderby t.EffectiveDate descending
                            select t.TaxRate
                          ).FirstOrDefault()
                        : 0,


                    IssueType = m.IssueType
                }).ToListAsync();
            foreach (var item in data)
            {
                decimal? taxableAmount = item.PartQty * item.PartRate;

                item.CgstAmount = Math.Round((decimal)((taxableAmount * (item.Cgst ?? 0)) / 100), 2);
                item.SgstAmount = Math.Round((decimal)((taxableAmount * (item.Sgst ?? 0)) / 100), 2);
                item.IgstAmount = Math.Round((decimal)((taxableAmount * (item.Igst ?? 0)) / 100), 2);
            }


            // ---- Part-wise labour attach kar ----
            var jobModelName = await _context.JobCardCustomers
                .Where(c => c.JobCardHeaderId == jobId)
                .Select(c => c.ModelName)
                .FirstOrDefaultAsync();

            // 02.01.2027 labour of the vehicle's model (see ModelMatch); all linked labour (PL and WL) - the Repair Bill
            // takes WL for a U/W part and PL for a Paid / FOC part
            var jobChassis = await _context.JobCardHeaders.Where(h => h.Id == jobId).Select(h => h.Chassisno).FirstOrDefaultAsync();
            var fitsModel = DMS_BAPL_Data.Helpers.ModelMatch.Filter(
                await DMS_BAPL_Data.Helpers.ModelMatch.VehicleNamesAsync(_context, jobModelName, jobChassis));

            var partCodes = data.Select(d => d.PartCode).Distinct().ToList();

            //var labourRows = await _context.PartWiseLabourMasters
            //    .Where(pl => partCodes.Contains(pl.PartCode)
            //              && pl.IsActive == true
            //              && (pl.CityTier == cityTier || pl.CityTier == 0))
            //    .ToListAsync();

            var labourRows = DMS_BAPL_Data.Helpers.ModelMatch.PickPartLabour(
                await _context.PartWiseLabourMasters
                    .Where(pl => partCodes.Contains(pl.PartCode) && pl.IsActive != false)
                    .ToListAsync(),
                fitsModel, cityTier, dealerCode);

            foreach (var item in data)
            {
                item.LabourCodeDetailslist = labourRows
                    .Where(x => x.PartCode == item.PartCode)
                    .Select(pl => new LabourCodeDetails
                    {
                        PartwiseLabourId = pl.Id,
                        LabourCode = pl.LabourCode,
                        LabourName = pl.LabourName,
                        LabourRate = pl.LabourRate,
                        LabourHsnCode = pl.Hsncode,
                        CityTier = pl.CityTier,
                        Igst = pl.Igst,
                        Cgst = pl.Cgst,
                        Sgst = pl.Sgst
                    }).ToList();
            }

            return data;

            //var data = await (
            //    from m in _context.MaterialTransfers

            //    join i in _context.ItemMasters
            //        on m.ItemId equals i.Id into itemJoin
            //    from i in itemJoin.DefaultIfEmpty()


            //    where m.JobId == jobId


            //    select new MaterialedJobCardListVM
            //    {

            //        ItemId = i.Id,
            //        MaterialTransferId = m.Id,
            //        PartCode = i.Itemcode,
            //        PartDesc = i.Itemdesc,
            //        PartQty = m.Quantity,
            //        PartRate = m.ItemRate,
            //        PartHsnCode = i.Hsncode,
            //        PartMRP = i.Custprice,

            //        //Igst = i.Igst,
            //        //Cgst = i.Cgst,
            //        //Sgst = i.Sgst,
            //        IssueType = m.IssueType,

            //        // Labour Codes
            //        LabourCodeDetailslist = _context.PartWiseLabourMasters
            //                .Where(pl =>
            //                    pl.PartCode == i.Itemcode &&
            //                    pl.CityTier == cityTier)
            //                .Select(pl => new LabourCodeDetails
            //                {
            //                    PartwiseLabourId = pl.Id,
            //                    //LabourId = pl.Id,
            //                    LabourCode = pl.LabourCode,
            //                    LabourName = pl.LabourName,
            //                    LabourRate = pl.LabourRate,
            //                    LabourHsnCode = pl.Hsncode,
            //                    CityTier = pl.CityTier,
            //                    Igst = pl.Igst,
            //                    Cgst = pl.Cgst,
            //                    Sgst = pl.Sgst
            //                })
            //                .ToList()
            //    }

            //).ToListAsync();

           // return data;
        }
        //public async Task<bool> UpdateMaterialTransferStatus(int jobId, bool status)
        //{
        //    var jobCard = await _context.JobCardHeaders
        //            .FirstOrDefaultAsync(x => x.Id == jobId);

        //    if (jobCard == null)
        //        throw new Exception("Job card not found");

        //    jobCard.IsMaterialTransfer = status;

        //    await _context.SaveChangesAsync();
        //    return true;
        //}

        public async Task<bool> UpdateMaterialTransferStatus(int jobId, bool status)
        {
            var jobCard = await _context.JobCardHeaders
                    .FirstOrDefaultAsync(x => x.Id == jobId);

            if (jobCard == null)
                throw new Exception("Job card not found");

            jobCard.IsMaterialTransfer = status;
            var ffir = await _context.Ffirheaders
                .Where(f => f.JobCardHeaderId == jobId)
                .OrderByDescending(f => f.CreatedDate)
                .FirstOrDefaultAsync();

            var hasLiveBilledRepairBill = await _context.RepairBillHeaders
                .AnyAsync(r => r.JobId == jobId && r.IsDelete != true && r.RepairbillStatus == "Billed");

            jobCard.JobStatus =
                hasLiveBilledRepairBill ? "Closed"
                : jobCard.IsMaterialTransfer == true ? "Material Transfer"
                : ffir != null && ffir.Ffirstatus == "Closed" ? "FFIR Closed"
                : ffir != null ? "FFIR Created"
                : "Open";

            await _context.SaveChangesAsync();
            return true;
        }
        //public async Task<InspectedChassisListVM> GetInspectedChassisListDropdown(string dealerCode)
        //{
        //    var result = await (
        //        from h in _context.LotinspectionHeaders
        //        join d in _context.LotinspectionDetails
        //            on h.Id equals d.LotHeaderId
        //        where h.IsLotInspected == true
        //              && h.DealerCode == dealerCode
        //        select d.ChassisNo
        //    )
        //    .Distinct()
        //    .ToListAsync();

        //    return new InspectedChassisListVM
        //    {
        //        ChassisNo = result
        //    };
        //}


        public Task<InspectedChassisListVM> GetInspectedChassisListDropdown(string dealerCode)
        {
            return GetInspectedChassisListDropdown(dealerCode, null);
        }

        public async Task<InspectedChassisListVM> GetInspectedChassisListDropdown(string? dealerCode, int? jobTypeId)
        {
            if (dealerCode?.Trim().ToLower() == "null")
            {
                dealerCode = null;
            }

            bool isSuperAdmin = string.IsNullOrWhiteSpace(dealerCode);
            var normalizedDealerCode = dealerCode?.Trim().ToUpper();

            if (jobTypeId != 1)
            {
                var salesQuery = _context.DmsVehicleSales
                    .AsNoTracking()
                    .Where(x => x.ChassisNo != null && x.ChassisNo.Trim() != "");

                if (!isSuperAdmin)
                {
                    salesQuery = salesQuery.Where(x => x.DealerCode != null && x.DealerCode.Trim().ToUpper() == normalizedDealerCode);
                }

                var salesChassis = await salesQuery
                    .Select(x => x.ChassisNo!.Trim())
                    .Distinct()
                    .OrderBy(x => x)
                    .ToListAsync();

                return new InspectedChassisListVM { ChassisNo = salesChassis };
            }

            var pdiQuery =
                from h in _context.LotinspectionHeaders
                join d in _context.LotinspectionDetails
                    on h.Id equals d.LotHeaderId
                where h.IsLotInspected == true
                      && d.ChassisNo != null && d.ChassisNo.Trim() != ""
                select new { h.DealerCode, ChassisNo = d.ChassisNo!.Trim() };

            if (!isSuperAdmin)
            {
                pdiQuery = pdiQuery.Where(x => x.DealerCode != null && x.DealerCode.Trim().ToUpper() == normalizedDealerCode);
            }

            var pdiChassis = await pdiQuery
                .Select(x => x.ChassisNo)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();

            return new InspectedChassisListVM
            {
                ChassisNo = pdiChassis
            };
        }

        public async Task<VehicleSalesChassisSearchVM> SearchVehicleSalesChassis(
            string searchText,
            int pageIndex,
            IReadOnlyCollection<string>? dealerCodes,
            bool searchRegistrationNo = false)
        {
            var normalizedSearch = searchText.Trim().ToLowerInvariant();
            IQueryable<string> query;

            if (searchRegistrationNo)
            {
                var historicalRegistrations =
                    from sale in _context.DmsVehicleSales.AsNoTracking()
                    join history in _context.JobCardServiceHistories.AsNoTracking()
                        on sale.ChassisNo!.Trim().ToUpper() equals history.ChassisNo.Trim().ToUpper()
                    where sale.ChassisNo != null
                        && history.RegNo != null
                        && history.RegNo.Trim() != ""
                    select new { RegistrationNo = history.RegNo, DealerCode = sale.DealerCode };

                var currentRegistrations =
                    from chassis in _context.ChassisDetails.AsNoTracking()
                    join detail in _context.VehicleSaleBillDetails.AsNoTracking()
                        on chassis.ChassisNo equals detail.ChassisNo into detailGroup
                    from detail in detailGroup.DefaultIfEmpty()
                    where (detail != null && detail.RegNo != null && detail.RegNo.Trim() != "")
                        || (chassis.RegNo != null && chassis.RegNo.Trim() != "")
                    select new
                    {
                        RegistrationNo = detail != null && detail.RegNo != null && detail.RegNo.Trim() != ""
                            ? detail.RegNo
                            : chassis.RegNo!,
                        DealerCode = chassis.DealerId
                    };

                if (dealerCodes != null)
                {
                    var normalizedDealerCodes = dealerCodes
                        .Where(code => !string.IsNullOrWhiteSpace(code))
                        .Select(code => code.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (normalizedDealerCodes.Length == 0)
                    {
                        return new VehicleSalesChassisSearchVM
                        {
                            ChassisNo = new List<string>(),
                            RegNo = new List<string>(),
                            HasMore = false
                        };
                    }

                    historicalRegistrations = historicalRegistrations.Where(x =>
                        x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode.Trim()));
                    currentRegistrations = currentRegistrations.Where(x =>
                        normalizedDealerCodes.Contains(x.DealerCode.Trim()));
                }

                query = historicalRegistrations
                    .Select(x => x.RegistrationNo!.Trim())
                    .Concat(currentRegistrations.Select(x => x.RegistrationNo.Trim()));
            }
            else
            {
                var sales = _context.DmsVehicleSales
                    .AsNoTracking()
                    .Where(x => x.ChassisNo != null && x.ChassisNo.Trim() != "");

                if (dealerCodes != null)
                {
                    var normalizedDealerCodes = dealerCodes
                        .Where(code => !string.IsNullOrWhiteSpace(code))
                        .Select(code => code.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (normalizedDealerCodes.Length == 0)
                    {
                        return new VehicleSalesChassisSearchVM
                        {
                            ChassisNo = new List<string>(),
                            RegNo = new List<string>(),
                            HasMore = false
                        };
                    }

                    sales = sales.Where(x =>
                        x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode.Trim()));
                }

                query = sales.Select(x => x.ChassisNo!.Trim());
            }

            const int pageSize = 100;
            pageIndex = Math.Clamp(pageIndex, 0, 100000);
            var values = await query
                .Where(value => value.ToLower().Contains(normalizedSearch))
                .Distinct()
                .OrderBy(value => value)
                .Skip(Math.Max(pageIndex, 0) * pageSize)
                .Take(pageSize + 1)
                .ToListAsync();

            return new VehicleSalesChassisSearchVM
            {
                ChassisNo = searchRegistrationNo ? new List<string>() : values.Take(pageSize).ToList(),
                RegNo = searchRegistrationNo ? values.Take(pageSize).ToList() : new List<string>(),
                HasMore = values.Count > pageSize
            };
        }
        //public async Task<List<JobCardlistDetailsViewModel>> GetJobCardListRepairBill(JobCardSearchVM search)
        //{
        //    try
        //    {
        //        var query =
        //            from jh in _context.JobCardHeaders

        //            join c in _context.JobCardCustomers
        //                on jh.Id equals c.JobCardHeaderId into custJoin
        //            from c in custJoin.DefaultIfEmpty()

        //            join vsd in _context.VehicleSaleBillDetails
        //            on c.ChassisNo equals vsd.ChassisNo into vsdJoin
        //            from vsd in vsdJoin.DefaultIfEmpty()

        //            join job in _context.JobTypes
        //                on jh.Jobtype equals job.Id into jobJoin
        //            from job in jobJoin.DefaultIfEmpty()

        //            join sh in _context.ServiceHeads
        //                on jh.Servicehead equals sh.Id into shJoin
        //            from sh in shJoin.DefaultIfEmpty()

        //            join st in _context.ServiceTypes
        //                on jh.Servicetype equals st.Id into stJoin
        //            from st in stJoin.DefaultIfEmpty()

        //            join js in _context.JobSources
        //                on jh.JobSource equals js.Id into jsJoin
        //            from js in jsJoin.DefaultIfEmpty()

        //            join loc in _context.LocationMasters
        //                on jh.Serviceloc equals loc.Loccode into locJoin
        //            from loc in locJoin.DefaultIfEmpty()

        //            join lg in _context.LedgerMasters
        //                on c.CustomerLedgerId equals lg.Id into lgJoin
        //            from lg in lgJoin.DefaultIfEmpty()
        //            join sta in _context.States
        //                on lg.State equals sta.StateId into staJoin
        //            from sta in staJoin.DefaultIfEmpty()

        //            join rb in _context.RepairBillHeaders
        //            on jh.Id equals rb.JobId into repairBillJoin
        //            from rb in repairBillJoin.DefaultIfEmpty()

        //            join fr in _context.Ffirheaders
        //            on jh.Chassisno equals fr.FfirchassisNo into ffirJoin
        //            from fr in ffirJoin.DefaultIfEmpty()


        //            select new
        //            {
        //                jh,
        //                c,
        //                vsd,
        //                job,
        //                sh,
        //                st,
        //                js,
        //                loc,
        //                lg,
        //                sta,
        //                rb,
        //                fr
        //            };


        //        query = query.Where(x => x.jh.IsDelete != true);

        //        query = query.Where(x => !_context.RepairBillHeaders.Any(rbh => rbh.JobId == x.jh.Id && rbh.IsActive == true));

        //        // Dealer Filter
        //        if (!string.IsNullOrWhiteSpace(search.DealerCode))
        //        {
        //            query = query.Where(x =>
        //                x.jh.DealerCode == search.DealerCode);
        //        }

        //        // Date From
        //        if (search.DateFrom.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobinDate >= search.DateFrom.Value);
        //        }

        //        // Date To
        //        if (search.DateTo.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobinDate <= search.DateTo.Value);
        //        }

        //        // Job No
        //        if (search.JobNo.HasValue)
        //        {
        //            query = query.Where(x =>
        //                x.jh.JobNo == search.JobNo.Value);
        //        }

        //        // Register No
        //        if (!string.IsNullOrWhiteSpace(search.RegisterNo))
        //        {
        //            query = query.Where(x =>
        //                x.c != null &&
        //                x.c.RegisterNo.Contains(search.RegisterNo));
        //        }

        //        // Chassis No
        //        if (!string.IsNullOrWhiteSpace(search.ChassisNo))
        //        {
        //            query = query.Where(x =>
        //                x.c != null &&
        //                x.c.ChassisNo.Contains(search.ChassisNo));
        //        }



        //        var jobCardsResult = await query
        //                .Select(x => new JobCardlistDetailsViewModel
        //                {
        //                    Jobtype = x.job != null ? x.job.JobTypeName : null,
        //                    Jobsource = x.js != null ? x.js.JobSourceName : null,
        //                    serviceHead = x.sh != null ? x.sh.ServiceHeadName : null,
        //                    serviceType = x.st != null ? x.st.ServiceTypeName : null,
        //                    Location = x.loc != null ? x.loc.Locname : null,

        //                    PartyName = x.lg != null ? x.lg.LedgerName : null,
        //                    PartyMobileNo = x.lg != null ? x.lg.MobileNumber : null,
        //                    PartyState = x.sta != null ? x.sta.StateName : null,
        //                    CustomerLedgerId = x.lg != null ? x.lg.Id : (int?)null,
        //                    IsMaterialTransfer = x.jh.IsMaterialTransfer,



        //                    JobCardHeader = new JobCardHeaderVM
        //                    {
        //                        Id = x.jh.Id,
        //                        DealerCode = x.jh.DealerCode,
        //                        Jobtype = x.jh.Jobtype,
        //                        Servicehead = x.jh.Servicehead,
        //                        Servicetype = x.jh.Servicetype,
        //                        JobSource = x.jh.JobSource,
        //                        Chassisno = x.jh.Chassisno,
        //                        Couponno = x.jh.Couponno,
        //                        InwardType = x.jh.InwardType,
        //                        Jobprefix = x.jh.Jobprefix,
        //                        JobNo = x.jh.JobNo,
        //                        Vehiclekms = x.jh.Vehiclekms,
        //                        JobinDate = x.jh.JobinDate,
        //                        JobinTime = x.jh.JobinTime,
        //                        EstdelDate = x.jh.EstdelDate,
        //                        EstdelTime = x.jh.EstdelTime,
        //                        InvoiceNo = x.jh.InvoiceNo,
        //                        ManualjobNo = x.jh.ManualjobNo,
        //                        Serviceloc = x.jh.Serviceloc,
        //                        Supervisor = x.jh.Supervisor,
        //                        Technician = x.jh.Technician,
        //                        Jobestmate = x.jh.Jobestmate,
        //                        AirpressureRearTyre = x.jh.AirpressureRearTyre,
        //                        AirpressurefrontTyre = x.jh.AirpressurefrontTyre,
        //                        IsPdiSuccess = x.jh.IsPdiSuccess,
        //                        Observation = x.jh.Observation,
        //                        SupervisorComment = x.jh.SupervisorComment,

        //                        JobStatus =
        //                            x.rb != null && x.rb.RepairbillStatus == "Billed"
        //                                ? "Closed"
        //                            : x.rb != null && x.rb.TotalNetAmount > 0
        //                                ? "Complete"
        //                            : x.jh.IsMaterialTransfer == true
        //                                ? "Material Transfer"
        //                            : x.fr != null && x.fr.Ffirstatus == "Closed"
        //                                ? "FFIR Closed"
        //                            : x.fr != null
        //                                ? "FFIR Created"
        //                            : "Open"
        //                    },

        //                    JobCardCustomer = x.c == null ? null : new JobCardCustomerVM
        //                    {
        //                        Id = x.c.Id,
        //                        JobCardHeaderId = x.c.JobCardHeaderId,
        //                        SaleDate = x.c.SaleDate,
        //                        RegisterNo = x.c.RegisterNo,
        //                        ChassisNo = x.c.ChassisNo,
        //                        ModelName = x.c.ModelName,

        //                        // If SaleDate not available then use LedgerMaster Customer
        //                        CustomerLedgerId =
        //                            x.c.SaleDate == null
        //                                ? x.lg != null ? x.lg.Id : x.c.CustomerLedgerId
        //                                : x.c.CustomerLedgerId,

        //                        CustomerName =
        //                            x.c.SaleDate == null
        //                                ? (x.lg != null ? x.lg.LedgerName : x.c.CustomerName)
        //                                : x.c.CustomerName,

        //                        CustomerMobile =
        //                            x.c.SaleDate == null
        //                                ? (x.lg != null ? x.lg.MobileNumber : x.c.CustomerMobile)
        //                                : x.c.CustomerMobile,

        //                        CustomerAltMobile = x.c.CustomerAltMobile,
        //                        MotorNo = x.c.MotorNo,
        //                        BatteryNo = x.c.BatteryNo,
        //                        InsuranceExpDate = x.vsd.InsExpDate,
        //                        NextserviceDueDate = x.c.NextserviceDueDate,
        //                        RsarenewalDate = x.c.RsarenewalDate,
        //                        Remarks = x.c.Remarks
        //                    }
        //                })
        //            .OrderByDescending(x => x.JobCardHeader.Id)
        //            .ToListAsync();

        //        return jobCardsResult;
        //    }
        //    catch (Exception ex)
        //    {
        //        throw new Exception(
        //    $"GetJobCardListViewAsync Error : {ex.Message} | Inner : {ex.InnerException?.Message}",
        //    ex);
        //    }
        //}

        public async Task<List<JobCardlistDetailsViewModel>> GetJobCardListRepairBill(JobCardSearchVM search)
        {
            try
            {
                var query =
                    from jh in _context.JobCardHeaders

                    join c in _context.JobCardCustomers
                        on jh.Id equals c.JobCardHeaderId into custJoin
                    from c in custJoin.DefaultIfEmpty()

                    join vsd in _context.VehicleSaleBillDetails
                    on c.ChassisNo equals vsd.ChassisNo into vsdJoin
                    from vsd in vsdJoin.DefaultIfEmpty()

                    join job in _context.JobTypes
                        on jh.Jobtype equals job.Id into jobJoin
                    from job in jobJoin.DefaultIfEmpty()

                    join sh in _context.ServiceHeads
                        on jh.Servicehead equals sh.Id into shJoin
                    from sh in shJoin.DefaultIfEmpty()

                    join st in _context.ServiceTypes
                        on jh.Servicetype equals st.Id into stJoin
                    from st in stJoin.DefaultIfEmpty()

                    join js in _context.JobSources
                        on jh.JobSource equals js.Id into jsJoin
                    from js in jsJoin.DefaultIfEmpty()

                    join loc in _context.LocationMasters
                        on jh.Serviceloc equals loc.Loccode into locJoin
                    from loc in locJoin.DefaultIfEmpty()

                    join lg in _context.LedgerMasters
                        on c.CustomerLedgerId equals lg.Id into lgJoin
                    from lg in lgJoin.DefaultIfEmpty()
                    join sta in _context.States
                        on lg.State equals sta.StateId into staJoin
                    from sta in staJoin.DefaultIfEmpty()

                    join rb in _context.RepairBillHeaders
                    on jh.Id equals rb.JobId into repairBillJoin
                    from rb in repairBillJoin.DefaultIfEmpty()

                    join fr in _context.Ffirheaders
                    on jh.Chassisno equals fr.FfirchassisNo into ffirJoin
                    from fr in ffirJoin.DefaultIfEmpty()

                    select new
                    {
                        jh,
                        c,
                        vsd,
                        job,
                        sh,
                        st,
                        js,
                        loc,
                        lg,
                        sta,
                        rb,
                        fr
                    };

                query = query.Where(x => x.jh.IsDelete != true);

                // CHANGED: was checking rb.IsActive == true, a flag DeleteRepairbill
                // never touches — so a job whose repair bill was deleted stayed
                // excluded from this "available to bill" list forever. Now checks
                // IsDelete/RepairbillStatus, which DeleteRepairbill DOES set, so the
                // job reappears here as soon as its repair bill is deleted
                // (Condition 1 / Condition 2 — "Job Card Will be Opened").
                //query = query.Where(x => !_context.RepairBillHeaders.Any(rbh =>
                //    rbh.JobId == x.jh.Id &&
                //    rbh.IsDelete != true &&
                //    rbh.RepairbillStatus == "Billed"));
                query = query.Where(x => !_context.RepairBillHeaders.Any(rbh =>
                  rbh.JobId == x.jh.Id &&
                  rbh.IsDelete != true));

                var dealerCodes = (search.DealerCode ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (dealerCodes.Count > 0)
                {
                    query = query.Where(x => dealerCodes.Contains(x.jh.DealerCode));
                }

                // Date From
                if (search.DateFrom.HasValue)
                {
                    query = query.Where(x =>
                        x.jh.JobinDate >= search.DateFrom.Value);
                }

                // Date To
                if (search.DateTo.HasValue)
                {
                    query = query.Where(x =>
                        x.jh.JobinDate <= search.DateTo.Value);
                }

                // Job No
                if (search.JobNo.HasValue)
                {
                    query = query.Where(x =>
                        x.jh.JobNo == search.JobNo.Value);
                }

                // Register No
                if (!string.IsNullOrWhiteSpace(search.RegisterNo))
                {
                    query = query.Where(x =>
                        x.c != null &&
                        x.c.RegisterNo.Contains(search.RegisterNo));
                }

                // Chassis No
                if (!string.IsNullOrWhiteSpace(search.ChassisNo))
                {
                    query = query.Where(x =>
                        x.c != null &&
                        x.c.ChassisNo.Contains(search.ChassisNo));
                }

                var jobCardsResult = await query
                        .Select(x => new JobCardlistDetailsViewModel
                        {
                            Jobtype = x.job != null ? x.job.JobTypeName : null,
                            Jobsource = x.js != null ? x.js.JobSourceName : null,
                            serviceHead = x.sh != null ? x.sh.ServiceHeadName : null,
                            serviceType = x.st != null ? x.st.ServiceTypeName : null,
                            Location = x.loc != null ? x.loc.Locname : null,

                            PartyName = x.lg != null ? x.lg.LedgerName : null,
                            PartyMobileNo = x.lg != null ? x.lg.MobileNumber : null,
                            PartyState = x.sta != null ? x.sta.StateName : null,
                            CustomerLedgerId = x.lg != null ? x.lg.Id : (int?)null,
                            IsMaterialTransfer = x.jh.IsMaterialTransfer,

                            JobCardHeader = new JobCardHeaderVM
                            {
                                Id = x.jh.Id,
                                DealerCode = x.jh.DealerCode,
                                Jobtype = x.jh.Jobtype,
                                Servicehead = x.jh.Servicehead,
                                Servicetype = x.jh.Servicetype,
                                JobSource = x.jh.JobSource,
                                Chassisno = x.jh.Chassisno,
                                Couponno = x.jh.Couponno,
                                InwardType = x.jh.InwardType,
                                Jobprefix = x.jh.Jobprefix,
                                JobNo = x.jh.JobNo,
                                Vehiclekms = x.jh.Vehiclekms,
                                JobinDate = x.jh.JobinDate,
                                JobinTime = x.jh.JobinTime,
                                EstdelDate = x.jh.EstdelDate,
                                EstdelTime = x.jh.EstdelTime,
                                InvoiceNo = x.jh.InvoiceNo,
                                ManualjobNo = x.jh.ManualjobNo,
                                Serviceloc = x.jh.Serviceloc,
                                Supervisor = x.jh.Supervisor,
                                Technician = x.jh.Technician,
                                Jobestmate = x.jh.Jobestmate,
                                AirpressureRearTyre = x.jh.AirpressureRearTyre,
                                AirpressurefrontTyre = x.jh.AirpressurefrontTyre,
                                IsPdiSuccess = x.jh.IsPdiSuccess,
                                Observation = x.jh.Observation,
                                Priority = x.jh.Priority,   // 30.12.2026
                                SupervisorComment = x.jh.SupervisorComment,

                                // CHANGED: both branches now require rb.IsDelete != true,
                                // same reasoning as GetJobCardListViewAsync above.
                                JobStatus =
                                    x.rb != null && x.rb.IsDelete != true && x.rb.RepairbillStatus == "Billed"
                                        ? "Closed"
                                    : x.rb != null && x.rb.IsDelete != true && x.rb.TotalNetAmount > 0
                                        ? "Complete"
                                    : x.jh.IsMaterialTransfer == true
                                        ? "Material Transfer"        // Condition 1
                                    : x.fr != null && x.fr.Ffirstatus == "Closed"
                                        ? "FFIR Closed"
                                    : x.fr != null
                                        ? "FFIR Created"
                                    : "Open"                          // Condition 2
                            },

                            JobCardCustomer = x.c == null ? null : new JobCardCustomerVM
                            {
                                Id = x.c.Id,
                                JobCardHeaderId = x.c.JobCardHeaderId,
                                SaleDate = x.c.SaleDate,
                                RegisterNo = x.c.RegisterNo,
                                ChassisNo = x.c.ChassisNo,
                                ModelName = x.c.ModelName,

                                CustomerLedgerId =
                                    x.c.SaleDate == null
                                        ? x.lg != null ? x.lg.Id : x.c.CustomerLedgerId
                                        : x.c.CustomerLedgerId,

                                CustomerName =
                                    x.c.SaleDate == null
                                        ? (x.lg != null ? x.lg.LedgerName : x.c.CustomerName)
                                        : x.c.CustomerName,

                                CustomerMobile =
                                    x.c.SaleDate == null
                                        ? (x.lg != null ? x.lg.MobileNumber : x.c.CustomerMobile)
                                        : x.c.CustomerMobile,

                                CustomerAltMobile = x.c.CustomerAltMobile,
                                MotorNo = x.c.MotorNo,
                                BatteryNo = x.c.BatteryNo,
                                InsuranceExpDate = x.vsd.InsExpDate,
                                NextserviceDueDate = x.c.NextserviceDueDate,
                                RsarenewalDate = x.c.RsarenewalDate,
                                Remarks = x.c.Remarks
                            }
                        })
                    .OrderByDescending(x => x.JobCardHeader.Id)
                    .ToListAsync();

                return jobCardsResult;
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"GetJobCardListViewAsync Error : {ex.Message} | Inner : {ex.InnerException?.Message}",
                    ex);
            }
        }
        //public async Task<PagedResponse<object>> GetJobCardByStatus(DateTime? fromDate, DateTime? toDate, int? jobNo, int? manualJobNo, bool isClosed, int pageIndex, int pageSize, string? dealerCode)
        //{
        //    try
        //    {
        //        var query = from jh in _context.JobCardHeaders
        //                    join st in _context.ServiceTypes
        //                        on jh.Servicetype equals st.Id
        //                    join jt in _context.JobTypes
        //                        on jh.Jobtype equals jt.Id
        //                    join sh in _context.ServiceHeads
        //                        on jh.Servicehead equals sh.Id
        //                    join lotDetail in _context.LotinspectionDetails
        //                        on jh.Chassisno equals lotDetail.ChassisNo
        //                    join item in _context.ItemMasters
        //                        on lotDetail.Itemcode equals item.Itemcode
        //                    join rb in _context.RepairBillHeaders
        //                        on jh.Id equals rb.JobId into repairBillGroup
        //                    from rb in repairBillGroup.DefaultIfEmpty()
        //                    join jc in _context.JobCardCustomers
        //                        on jh.Id equals jc.JobCardHeaderId into customerGroup
        //                    from jc in customerGroup.DefaultIfEmpty()

        //                    // NEW — resolves the raw Serviceloc code into a display
        //                    // name, same pattern already used in GetJobCardListViewAsync
        //                    // and GetJobCardForPrint. Left join: a job card with a
        //                    // location code that doesn't match LocationMasters still
        //                    // returns a row, just with LocationName = null.
        //                    join loc in _context.LocationMasters
        //                        on jh.Serviceloc equals loc.Loccode into locJoin
        //                    from loc in locJoin.DefaultIfEmpty()

        //                    where jh.IsDelete != true

        //                    select new
        //                    {
        //                        Id = jh.Id,
        //                        DealerCode = jh.DealerCode,
        //                        JobType = sh.ServiceHeadName,
        //                        ChasisNo = jh.Chassisno,
        //                        ServiceLoc = jh.Serviceloc,
        //                        LocationName = loc != null ? loc.Locname : null,   // NEW
        //                        JobDate = jh.JobinDate,
        //                        JobNo = jh.JobNo,
        //                        ManualJobNo = jh.ManualjobNo,
        //                        CreatedDate = jh.CreatedDate,
        //                        ServiceType = st.ServiceTypeName,
        //                        CustomerName = jc.CustomerName,
        //                        RegistorNo = jc.RegisterNo,
        //                        ModelName = item.Itemdesc,
        //                        Status = rb.RepairbillStatus
        //                    };

        //        if (!string.IsNullOrEmpty(dealerCode))
        //            query = query.Where(x => x.DealerCode == dealerCode);

        //        if (fromDate.HasValue)
        //            query = query.Where(x => x.CreatedDate.Date >= fromDate.Value.Date);

        //        if (toDate.HasValue)
        //            query = query.Where(x => x.CreatedDate.Date <= toDate.Value.Date);

        //        if (jobNo.HasValue && jobNo > 0)
        //            query = query.Where(x => x.JobNo == jobNo.Value);

        //        if (manualJobNo.HasValue && manualJobNo > 0)
        //            query = query.Where(x => x.ManualJobNo == manualJobNo.Value);

        //        if (!isClosed)
        //            query = query.Where(x => x.Status == null || x.Status == "Performa created");

        //        var totalRecords = await query.CountAsync();

        //        var data = await query
        //            .OrderByDescending(x => x.CreatedDate)
        //            .Skip((pageIndex - 1) * pageSize)
        //            .Take(pageSize)
        //            .Cast<object>()
        //            .ToListAsync();

        //        return new PagedResponse<object>
        //        {
        //            Data = data,
        //            TotalRecords = totalRecords,
        //        };
        //    }
        //    catch { throw; }
        //}
        public async Task<PagedResponse<object>> GetJobCardByStatus(DateTime? fromDate, DateTime? toDate, int? jobNo, int? manualJobNo, bool isClosed, int pageIndex, int pageSize, string? dealerCode)
        {
            try
            {
                var query = from jh in _context.JobCardHeaders
                            join st in _context.ServiceTypes
                                on jh.Servicetype equals st.Id
                            join jt in _context.JobTypes
                                on jh.Jobtype equals jt.Id
                            join sh in _context.ServiceHeads
                                on jh.Servicehead equals sh.Id
                            join lotDetail in _context.LotinspectionDetails
                                on jh.Chassisno equals lotDetail.ChassisNo
                            join item in _context.ItemMasters
                                on lotDetail.Itemcode equals item.Itemcode
                            join rb in _context.RepairBillHeaders
                                on jh.Id equals rb.JobId into repairBillGroup
                            from rb in repairBillGroup.DefaultIfEmpty()
                            join jc in _context.JobCardCustomers
                                on jh.Id equals jc.JobCardHeaderId into customerGroup
                            from jc in customerGroup.DefaultIfEmpty()

                            join loc in _context.LocationMasters
                                on jh.Serviceloc equals loc.Loccode into locJoin
                            from loc in locJoin.DefaultIfEmpty()

                            where jh.IsDelete != true

                            select new
                            {
                                Id = jh.Id,
                                DealerCode = jh.DealerCode,
                                JobType = sh.ServiceHeadName,
                                ChasisNo = jh.Chassisno,
                                ServiceLoc = jh.Serviceloc,
                                LocationName = loc != null ? loc.Locname : null,
                                JobDate = jh.JobinDate,
                                JobNo = jh.JobNo,
                                ManualJobNo = jh.ManualjobNo,
                                CreatedDate = jh.CreatedDate,
                                ServiceType = st.ServiceTypeName,
                                CustomerName = jc.CustomerName,
                                RegistorNo = jc.RegisterNo,
                                ModelName = item.Itemdesc,

                                // CHANGED: a soft-deleted repair bill must no longer
                                // report "Billed" (or any status) here — otherwise
                                // isClosed filtering below keeps excluding a job
                                // whose repair bill was deleted.
                                Status = rb != null && rb.IsDelete != true ? rb.RepairbillStatus : null,
                                IsMaterialTransfer = jh.IsMaterialTransfer
                            };

                if (!string.IsNullOrEmpty(dealerCode))
                    query = query.Where(x => x.DealerCode == dealerCode);

                if (fromDate.HasValue)
                    query = query.Where(x => x.CreatedDate.Date >= fromDate.Value.Date);

                if (toDate.HasValue)
                    query = query.Where(x => x.CreatedDate.Date <= toDate.Value.Date);

                if (jobNo.HasValue && jobNo > 0)
                    query = query.Where(x => x.JobNo == jobNo.Value);

                if (manualJobNo.HasValue && manualJobNo > 0)
                    query = query.Where(x => x.ManualJobNo == manualJobNo.Value);

                if (!isClosed)
                    query = query.Where(x => x.Status == null || x.Status == "Performa created");

                var totalRecords = await query.CountAsync();

                var data = await query
                    .OrderByDescending(x => x.CreatedDate)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Cast<object>()
                    .ToListAsync();

                return new PagedResponse<object>
                {
                    Data = data,
                    TotalRecords = totalRecords,
                };
            }
            catch { throw; }
        }
        public async Task<JobCardPrintVM?> GetJobCardForPrint(int jobId)

        {

            var data = await (

                from jh in _context.JobCardHeaders

                where jh.Id == jobId

                join c in _context.JobCardCustomers

                    on jh.Id equals c.JobCardHeaderId into cJoin

                from c in cJoin.DefaultIfEmpty()

                join job in _context.JobTypes on jh.Jobtype equals job.Id into jobJoin

                from job in jobJoin.DefaultIfEmpty()

                join js in _context.JobSources on jh.JobSource equals js.Id into jsJoin

                from js in jsJoin.DefaultIfEmpty()

                join sh in _context.ServiceHeads on jh.Servicehead equals sh.Id into shJoin

                from sh in shJoin.DefaultIfEmpty()

                join st in _context.ServiceTypes on jh.Servicetype equals st.Id into stJoin

                from st in stJoin.DefaultIfEmpty()

                join loc in _context.LocationMasters on jh.Serviceloc equals loc.Loccode into locJoin

                from loc in locJoin.DefaultIfEmpty()

                join dm in _context.DealerMasters on jh.DealerCode equals dm.Dealercode into dmJoin

                from dm in dmJoin.DefaultIfEmpty()

                    // ledger party (real customer / dealer ledger)

                join lg in _context.LedgerMasters on c.CustomerLedgerId equals lg.Id into lgJoin

                from lg in lgJoin.DefaultIfEmpty()

                join sta in _context.States on lg.State equals sta.StateId into staJoin

                from sta in staJoin.DefaultIfEmpty()

                join cty in _context.Cities on lg.City equals cty.CityId into ctyJoin

                from cty in ctyJoin.DefaultIfEmpty()

                    // OEM model + colour via the item that matches the saved model name

                join i in _context.ItemMasters on c.ModelName equals i.Itemname into iJoin

                from i in iJoin.DefaultIfEmpty()

                join o in _context.OemmodelMasters

                    on i.Oemmodelname.Trim().ToLower() equals o.ModelName.Trim().ToLower() into oJoin

                from o in oJoin.DefaultIfEmpty()

                join clr in _context.ColorMasters on i.Colorcode equals clr.Colorcode into clrJoin

                from clr in clrJoin.DefaultIfEmpty()

                select new JobCardPrintVM

                {

                    DealerCode = jh.DealerCode,

                    DealerName = dm != null ? dm.Compname : null,

                    Location = loc != null ? loc.Locname : null,

                    InvoiceNo = jh.InvoiceNo,

                    JobNo = jh.JobNo,

                    JobinDate = jh.JobinDate,

                    EstdelDate = jh.EstdelDate,

                    EstdelTime = jh.EstdelTime,

                    Vehiclekms = jh.Vehiclekms,

                    ManualjobNo = jh.ManualjobNo,

                    Supervisor = jh.Supervisor,

                    Remarks = c != null ? c.Remarks : null,

                    Technician = jh.Technician,

                    Observation = jh.Observation,

                    SupervisorComment = jh.SupervisorComment,

                    Jobtype = job != null ? job.JobTypeName : null,

                    Jobsource = js != null ? js.JobSourceName : null,

                    ServiceHead = sh != null ? sh.ServiceHeadName : null,

                    ServiceType = st != null ? st.ServiceTypeName : null,

                    CustomerName = lg != null ? lg.LedgerName : (c != null ? c.CustomerName : null),

                    CustomerMobile = lg != null ? lg.MobileNumber : (c != null ? c.CustomerMobile : null),

                    CustomerAltMobile = c != null ? c.CustomerAltMobile : null,

                    Address = lg != null ? lg.Address : null,     // adjust to your LedgerMaster column

                    City = cty != null ? cty.CityName : null,

                    Pincode = lg != null ? lg.Pin : null,     // adjust to your LedgerMaster column

                    State = sta != null ? sta.StateName : null,

                    GstNo = lg != null ? lg.Gstno : null,          // adjust to your LedgerMaster column

                    ChassisNo = c != null ? c.ChassisNo : jh.Chassisno,

                    RegisterNo = c != null ? c.RegisterNo : null,

                    ModelName = c != null ? c.ModelName : null,

                    OemModelName = o != null ? o.ModelName : null,

                    Colour = clr != null ? clr.Colorname : null,

                    SaleDate = c != null ? c.SaleDate : null,

                    InsuranceExpDate = c != null ? c.InsuranceExpDate : null,

                }

            ).FirstOrDefaultAsync();

            if (data == null) return null;

            data.Battery = await _context.JobCardBatteryDetails

                .Where(b => b.JobCardHeaderId == jobId)

                .Select(b => new JobCardBatteryVM

                {

                    BatteryMake = b.BatteryMake,

                    BatterySerialNo = b.BatterySerialNo,

                    BatteryOcv = b.BatteryOcv,

                    BatteryCcv = b.BatteryCcv,

                    BatteryDischarge = b.BatteryDischarge,

                    BatteryCapacityAh = b.BatteryCapacityAh,

                    BatteryVoltage = b.BatteryVoltage,

                    MotorDrawing = b.MotorDrawing,

                    ChargerMake = b.ChargerMake,

                    ChargerNo = b.ChargerNo,

                    ConverterNo = b.ConverterNo,

                    ControllerNo = b.ControllerNo,

                    BatteryChemical = b.BatteryChemical,

                    BatteryCapacity = b.BatteryCapacity

                })

                .FirstOrDefaultAsync();

            data.Complaints = await _context.JobCardComplaints

                .Where(cc => cc.JobCardHeaderId == jobId)

                .Select(cc => new JobCardComplaintVM

                {

                    Id = cc.Id,

                    CustomerVoice = cc.CustomerVoice,

                    ComplaintCode = cc.ComplaintCode,

                    Complaint = cc.Complaint

                })

                .ToListAsync();

            return data;

        }
        public async Task<List<IssueTypebasedJobDetails>> GetIssueTypebasedJobDetail(string? dealerCode, int? jobNo, string? serviceloc, DateTime? fromDate, DateTime? toDate, string? b2bJobNo = null)
        {
            try
            {
                //var query =
                //    from rbh in _context.RepairBillHeaders
                //    join jh in _context.JobCardHeaders on rbh.JobId equals jh.Id
                //    join jc in _context.JobCardCustomers on jh.Id equals jc.JobCardHeaderId
                //    join loc in _context.LocationMasters on jh.Serviceloc equals loc.Loccode
                //    join lg in _context.LedgerMasters on jc.CustomerLedgerId equals lg.Id
                //    join jt in _context.JobTypes on jh.Jobtype equals jt.Id
                //    join sh in _context.ServiceHeads on jh.Servicehead equals sh.Id
                //    join st in _context.ServiceTypes on jh.Servicetype equals st.Id
                //    join vs in _context.VehicleSaleBillDetails on jh.Chassisno equals vs.ChassisNo
                //    join ch in _context.ChassisDetails on jh.Chassisno equals ch.ChassisNo

                //    join chb in _context.ChassisBatteryDetails on jh.Chassisno equals chb.ChassisNo into chbGroup
                //    from chb in chbGroup.DefaultIfEmpty()

                //    join ffir in _context.Ffirheaders on jh.Id equals ffir.JobCardHeaderId into ffirGroup
                //    from ffir in ffirGroup.DefaultIfEmpty()

                //    where jh.IsDelete != true
                //          && rbh.IsDelete != true
                //          && rbh.RepairbillStatus == "Billed"
                //          && jh.Jobtype != 2
                //          && _context.RepairBillDetails.Any(d => d.RepairBillId == rbh.Id && d.IssutypeId == 2)
                //    select new { rbh, jh, jc, loc, lg, jt, sh, st, vs, ch, chb, ffir };

                var query =
                    from rbh in _context.RepairBillHeaders
                    join jh in _context.JobCardHeaders on rbh.JobId equals jh.Id
                    join jc in _context.JobCardCustomers on jh.Id equals jc.JobCardHeaderId into jcJ
                    from jc in jcJ.DefaultIfEmpty()
                    join loc in _context.LocationMasters on rbh.LocationCode equals loc.Loccode into locJ
                    from loc in locJ.DefaultIfEmpty()
                    join lg in _context.LedgerMasters on jc.CustomerLedgerId equals lg.Id into lgJ
                    from lg in lgJ.DefaultIfEmpty()
                    join jt in _context.JobTypes on jh.Jobtype equals jt.Id into jtJ
                    from jt in jtJ.DefaultIfEmpty()
                    join sh in _context.ServiceHeads on jh.Servicehead equals sh.Id into shJ
                    from sh in shJ.DefaultIfEmpty()
                    join st in _context.ServiceTypes on jh.Servicetype equals st.Id into stJ
                    from st in stJ.DefaultIfEmpty()
                    join vs in _context.VehicleSaleBillDetails on jh.Chassisno equals vs.ChassisNo into vsJ
                    from vs in vsJ.DefaultIfEmpty()
                    join ch in _context.ChassisDetails on jh.Chassisno equals ch.ChassisNo into chJ
                    from ch in chJ.DefaultIfEmpty()
                    join chb in _context.ChassisBatteryDetails on jh.Chassisno equals chb.ChassisNo into chbGroup
                    from chb in chbGroup.DefaultIfEmpty()
                    join ffir in _context.Ffirheaders on jh.Id equals ffir.JobCardHeaderId into ffirGroup
                    from ffir in ffirGroup.DefaultIfEmpty()
                    where jh.IsDelete != true
                              && rbh.IsDelete != true
                              && rbh.RepairbillStatus == "Billed"
                              && jh.Jobtype != 2
                              && _context.RepairBillDetails.Any(d => d.RepairBillId == rbh.Id && d.IssutypeId == 2)
                        select new { rbh, jh, jc, loc, lg, jt, sh, st, vs, ch, chb, ffir };

                // Dynamic Filters
                var dealerCodes = DMS_BAPL_Utils.Helpers.GetUserInfoFromToken.SplitCodes(dealerCode);
                if (dealerCodes.Count == 1) query = query.Where(x => x.rbh.DealerCode == dealerCodes[0]);
                else if (dealerCodes.Count > 1) query = query.Where(x => dealerCodes.Contains(x.rbh.DealerCode));
                if (jobNo.HasValue && jobNo.Value > 0) query = query.Where(x => x.jh.JobNo == jobNo.Value);
                if (!string.IsNullOrWhiteSpace(serviceloc) && serviceloc.Trim().ToLower() != "null") query = query.Where(x => x.rbh.LocationCode == serviceloc);
                //if (fromDate.HasValue) query = query.Where(x => x.rbh.CreatedDate >= fromDate.Value);
                //if (toDate.HasValue) query = query.Where(x => x.rbh.CreatedDate <= toDate.Value);
                if (fromDate.HasValue) query = query.Where(x => x.rbh.CreatedDate >= fromDate.Value.Date);
                if (toDate.HasValue)
                {
                    var toEnd = toDate.Value.Date.AddDays(1);
                    query = query.Where(x => x.rbh.CreatedDate < toEnd);
                }

                var result = await query
                    //.Select(x => new IssueTypebasedJobDetails
                    //{
                    //    RepairBillHeaderId = x.rbh.Id,
                    //    JobcardId = x.jh.Id,
                    //    JobNo = x.jh.JobNo,
                    //    JobType = x.jt.JobTypeName,
                    //    JobInDate = x.jh.JobinDate,
                    //    JobLocation = x.loc.Locname,
                    //    JobLocationCode = x.loc.Loccode,
                    //    serviceHead = x.sh.ServiceHeadName,
                    //    serviceType = x.st.ServiceTypeName,
                    //    CustomerLedgerId = x.lg.Id,
                    //    CustomerName = x.lg.LedgerName,
                    //    ChassisNo = x.jh.Chassisno,
                    //    ModelName = x.jc.ModelName,
                    //    MotorNo = x.chb != null ? x.chb.MotorNo : null,
                    //    Vehiclekms = x.jh.Vehiclekms,
                    //    RegistrationNo = x.vs.RegNo,
                    //    SaleDate = x.ch.SaleDate,
                    //    FailureDate = x.ffir != null ? x.ffir.FailureDate : null,
                    //    RepairBillNo = x.rbh.BillNo,
                    //    RepairBillDate = x.rbh.CreatedDate
                    //})
                    .Select(x => new IssueTypebasedJobDetails
                    {
                        RepairBillHeaderId = x.rbh.Id,
                        JobcardId = x.jh.Id,
                        JobNo = x.jh.JobNo,
                        Jobprefix = x.jh.Jobprefix,
                        JobCardNumber = null,
                        RecordType = "B2C",
                        DealerCode = x.jh.DealerCode,
                        JobType = x.jt != null ? x.jt.JobTypeName : null,
                        JobInDate = x.jh.JobinDate,
                        JobLocation = x.loc != null ? x.loc.Locname : x.rbh.LocationCode,
                        JobLocationCode = x.rbh.LocationCode,
                        serviceHead = x.sh != null ? x.sh.ServiceHeadName : null,
                        serviceType = x.st != null ? x.st.ServiceTypeName : null,
                        CustomerLedgerId = x.lg != null ? x.lg.Id : 0,
                        CustomerName = x.lg != null ? x.lg.LedgerName : null,
                        ChassisNo = x.jh.Chassisno,
                        ModelName = x.jc != null ? x.jc.ModelName : null,
                        MotorNo = x.chb != null ? x.chb.MotorNo : null,
                        Vehiclekms = x.jh.Vehiclekms,
                        RegistrationNo = x.vs != null ? x.vs.RegNo : null,
                        SaleDate = x.ch != null ? x.ch.SaleDate : null,
                        FailureDate = x.ffir != null ? x.ffir.FailureDate : null,
                        RepairBillNo = x.rbh.BillNo,
                        RepairBillDate = x.rbh.CreatedDate
                    })
                    .ToListAsync();

                            result = result
                .GroupBy(r => r.RepairBillHeaderId)
                .Select(g => g.First())
                .ToList();

                            var b2bJobNumberFilter = !string.IsNullOrWhiteSpace(b2bJobNo)
                                ? b2bJobNo.Trim()
                                : jobNo.HasValue && jobNo.Value > 0 ? jobNo.Value.ToString() : null;
                            var b2bHeadersQuery = _context.RepairBillHeaders
                                .AsNoTracking()
                                .Where(x => x.B2BJobCardId.HasValue
                                    && x.IsDelete != true
                                    && x.RepairbillStatus == "Billed"
                                    && x.RepairBillDetails.Any(d => d.IssutypeId == 2));
                            if (dealerCodes.Count == 1)
                                b2bHeadersQuery = b2bHeadersQuery.Where(x => x.DealerCode == dealerCodes[0]);
                            else if (dealerCodes.Count > 1)
                                b2bHeadersQuery = b2bHeadersQuery.Where(x => dealerCodes.Contains(x.DealerCode));
                            if (!string.IsNullOrWhiteSpace(serviceloc) && serviceloc.Trim().ToLower() != "null")
                                b2bHeadersQuery = b2bHeadersQuery.Where(x => x.LocationCode == serviceloc);
                            if (fromDate.HasValue)
                                b2bHeadersQuery = b2bHeadersQuery.Where(x => x.CreatedDate >= fromDate.Value.Date);
                            if (toDate.HasValue)
                            {
                                var toEnd = toDate.Value.Date.AddDays(1);
                                b2bHeadersQuery = b2bHeadersQuery.Where(x => x.CreatedDate < toEnd);
                            }

                            var b2bHeaders = await b2bHeadersQuery
                                .Select(x => new
                                {
                                    x.Id,
                                    x.B2BJobCardId,
                                    x.B2BJobCardNumber,
                                    x.BillNo,
                                    x.DealerCode,
                                    x.LocationCode,
                                    x.CreatedDate
                                })
                                .ToListAsync();

                            if (b2bHeaders.Count > 0)
                            {
                                var b2bIds = b2bHeaders.Select(x => x.B2BJobCardId!.Value).Distinct().ToList();
                                var b2bCardsById = new Dictionary<Guid, JcsJobCard>();
                                foreach (var idBatch in b2bIds.Chunk(1000))
                                {
                                    var cards = await _jobCardScannerContext.JobCards
                                        .AsNoTracking()
                                        .Include(x => x.Vehicle)
                                        .Include(x => x.Customer)
                                        .Where(x => idBatch.Contains(x.Id))
                                        .ToListAsync();

                                    foreach (var card in cards)
                                        b2bCardsById[card.Id] = card;
                                }

                                foreach (var bill in b2bHeaders)
                                {
                                    b2bCardsById.TryGetValue(bill.B2BJobCardId!.Value, out var card);
                                    var cardNumber = string.IsNullOrWhiteSpace(bill.B2BJobCardNumber)
                                        ? card?.JobCardNumber
                                        : bill.B2BJobCardNumber;
                                    if (!string.IsNullOrWhiteSpace(b2bJobNumberFilter)
                                        && !(cardNumber ?? string.Empty).Contains(b2bJobNumberFilter, StringComparison.OrdinalIgnoreCase))
                                        continue;

                                    result.Add(new IssueTypebasedJobDetails
                                    {
                                        RepairBillHeaderId = bill.Id,
                                        JobcardId = 0,
                                        B2BJobCardId = bill.B2BJobCardId,
                                        JobCardNumber = cardNumber,
                                        RecordType = "B2B",
                                        DealerCode = bill.DealerCode,
                                        JobType = card?.BaplJobType ?? string.Empty,
                                        JobInDate = card == null ? null : DateOnly.FromDateTime(card.CreatedAt),
                                        JobLocation = card?.BaplServiceLocation ?? bill.LocationCode,
                                        JobLocationCode = bill.LocationCode,
                                        serviceHead = card?.BaplServiceHeadName ?? string.Empty,
                                        serviceType = card?.BaplServiceTypeName ?? string.Empty,
                                        CustomerLedgerId = 0,
                                        CustomerName = card?.Customer?.Name ?? string.Empty,
                                        ChassisNo = card?.Vehicle?.Vin ?? string.Empty,
                                        ModelName = card?.Vehicle?.Model ?? string.Empty,
                                        MotorNo = card?.Vehicle?.MotorNo ?? string.Empty,
                                        Vehiclekms = card == null ? null : Convert.ToInt32(card.OdometerAtCheckIn),
                                        RegistrationNo = card?.Vehicle?.RegNo ?? string.Empty,
                                        SaleDate = card?.Vehicle?.PurchaseDate?.ToDateTime(TimeOnly.MinValue),
                                        RepairBillNo = bill.BillNo,
                                        RepairBillDate = bill.CreatedDate
                                    });
                                }
                            }

                if (!result.Any()) return result;

                var headerIds = result.Select(r => r.RepairBillHeaderId).ToList();

                var allDetails = await (
                    from rbd in _context.RepairBillDetails
                    join lm in _context.LabourMasters on rbd.LabourMasterId equals lm.Id into labourGroup
                    from lm in labourGroup.DefaultIfEmpty()
                    join pwm in _context.PartWiseLabourMasters on rbd.PartWiseLabourId equals pwm.Id into partWiseGroup
                    from pwm in partWiseGroup.DefaultIfEmpty()
                    join mt in _context.MaterialTransfers on rbd.MaterialId equals mt.Id into materialGroup
                    from mt in materialGroup.DefaultIfEmpty()
                    join im in _context.ItemMasters on mt.ItemId equals im.Id into itemGroup
                    from im in itemGroup.DefaultIfEmpty()
                    join partItem in _context.ItemMasters on rbd.PartItemId equals (int?)partItem.Id into partItemGroup
                    from partItem in partItemGroup.DefaultIfEmpty()
                    where rbd.RepairBillId.HasValue && headerIds.Contains(rbd.RepairBillId.Value)
                    select new
                    {
                        rbd,
                        lm,
                        pwm,
                        mt,
                        im,
                        partItem
                    }
                ).ToListAsync();

                //foreach (var item in result)
                //{
                //    item.RepairBillDetails = allDetails
                //        .Where(d => d.rbd.RepairBillId.GetValueOrDefault() == item.RepairBillHeaderId)
                //        .Select(d =>
                //        {
                //            bool isLabour = d.rbd.ItemType == "Labour";
                //            bool isPart = d.rbd.ItemType == "Part";

                //            decimal rate = isLabour ? (d.lm?.LabourRate ?? 0) : (d.pwm?.LabourRate ?? 0);
                //            decimal qty = isLabour ? (d.rbd.LabourQty ?? 0) : (d.rbd.PartQty ?? 0);

                //            decimal partRate = isPart ? (d.mt?.ItemRate ?? 0) : 0;
                //            decimal partQty = isPart ? (d.mt?.Quantity ?? 0) : 0;

                //            decimal lineSubtotal = isLabour ? (qty * rate) : (partQty * partRate);
                //            decimal taxAmount = (d.rbd.Igstamount ?? 0) > 0
                //                ? d.rbd.Igstamount.Value
                //                : ((d.rbd.Cgstamount ?? 0) + (d.rbd.Sgstamount ?? 0));

                //            return new IssueTypebasedJobDetails
                //            {
                //                RepairBillDetailsId = d.rbd.Id,
                //                ItemType = d.rbd.ItemType,
                //                MaterialId = d.rbd.MaterialId,
                //                LabourId = d.rbd.LabourMasterId,
                //                PartWiseLabourId = d.rbd.PartWiseLabourId,
                //                PartItemId = d.rbd.PartItemId,

                //                LabourQty = isLabour ? qty : 0,
                //                LabourName = isLabour ? d.lm?.LabourCode : null,
                //                LabourDesc = isLabour ? d.lm?.LabourDescription : null,
                //                LabourRate = isLabour ? rate : 0,

                //                PartLabourQty = !isLabour ? qty : 0,
                //                PartLabourName = !isLabour ? d.pwm?.PartCode : null,
                //                PartLabourDesc = !isLabour ? d.pwm?.PartDescription : null,
                //                PartLabourRate = !isLabour ? rate : 0,

                //                PartitemName = isPart ? (d.im != null ? d.im.Itemcode : "") : "",
                //                PartitemDesc = isPart ? (d.im != null ? d.im.Itemname : "") : "",
                //                PartItemQty = partQty,
                //                PartItemRate = partRate,

                //                IgstAmount = taxAmount,
                //                RowSubTotal = lineSubtotal,
                //                TotalWithTax = lineSubtotal + taxAmount,
                //                ClaimType = "Warranty"
                //            };
                //        }).ToList();
                //}
                foreach (var item in result)
                {
                    item.RepairBillDetails = allDetails
                        .Where(d => d.rbd.RepairBillId.GetValueOrDefault() == item.RepairBillHeaderId
                                 && d.rbd.IssutypeId == 2)
                        .Select(d =>
                        {
                            bool isLabour = d.rbd.ItemType == "Labour";
                            bool isPart = d.rbd.ItemType == "Part";

                            decimal labourQty = isLabour ? (d.rbd.LabourQty ?? 0) : 0;
                            decimal labourRate = isLabour ? (d.rbd.LabourRate ?? 0) : 0;
                            decimal partQty = isPart ? (d.rbd.PartQty ?? 0) : 0;
                            decimal partRate = isPart ? (d.rbd.PartRate ?? d.mt?.ItemRate ?? 0) : 0;

                            decimal lineSubtotal = isLabour ? labourQty * labourRate : partQty * partRate;
                            decimal taxAmount = (d.rbd.Igstamount ?? 0) > 0
                                ? d.rbd.Igstamount.Value
                                : ((d.rbd.Cgstamount ?? 0) + (d.rbd.Sgstamount ?? 0));

                            return new IssueTypebasedJobDetails
                            {
                                RepairBillDetailsId = d.rbd.Id,
                                ItemType = d.rbd.ItemType,
                                MaterialId = d.rbd.MaterialId,
                                LabourId = d.rbd.LabourMasterId,
                                PartWiseLabourId = d.rbd.PartWiseLabourId,
                                PartItemId = d.rbd.PartItemId,

                                LabourQty = labourQty,
                                LabourName = isLabour ? (d.lm?.LabourCode ?? d.pwm?.LabourCode) : null,
                                LabourDesc = isLabour ? (d.lm?.LabourDescription ?? d.pwm?.LabourName) : null,
                                LabourRate = labourRate,

                                PartitemName = isPart ? (d.partItem?.Itemcode ?? d.im?.Itemcode ?? "") : "",
                                PartitemDesc = isPart ? (d.partItem?.Itemdesc ?? d.im?.Itemdesc ?? "") : "",
                                PartItemQty = partQty,
                                PartItemRate = partRate,

                                IgstAmount = taxAmount,
                                RowSubTotal = lineSubtotal,
                                TotalWithTax = lineSubtotal + taxAmount,
                                ClaimType = "Warranty"
                            };
                        }).ToList();
                }

                return result;
            }
            catch (Exception ex)
            {
                throw new Exception("Error while fetching issue type based job details", ex);
            }
        }
        //public async Task<List<IssueTypebasedJobDetails>> GetIssueTypebasedJobDetail(string? dealerCode, int? jobNo, string? serviceloc, DateTime? fromDate, DateTime? toDate)
        //{
        //    try
        //    {
        //        var query =
        //            from rbh in _context.RepairBillHeaders
        //            join jh in _context.JobCardHeaders on rbh.JobId equals jh.Id
        //            join jc in _context.JobCardCustomers on jh.Id equals jc.JobCardHeaderId
        //            join loc in _context.LocationMasters on jh.Serviceloc equals loc.Loccode
        //            join lg in _context.LedgerMasters on jc.CustomerLedgerId equals lg.Id
        //            join jt in _context.JobTypes on jh.Jobtype equals jt.Id
        //            join sh in _context.ServiceHeads on jh.Servicehead equals sh.Id
        //            join st in _context.ServiceTypes on jh.Servicetype equals st.Id
        //            join vs in _context.VehicleSaleBillDetails on jh.Chassisno equals vs.ChassisNo
        //            join ch in _context.ChassisDetails on jh.Chassisno equals ch.ChassisNo

        //            join chb in _context.ChassisBatteryDetails on jh.Chassisno equals chb.ChassisNo into chbGroup
        //            from chb in chbGroup.DefaultIfEmpty()

        //            join ffir in _context.Ffirheaders on jh.Id equals ffir.JobCardHeaderId into ffirGroup
        //            from ffir in ffirGroup.DefaultIfEmpty()

        //            where jh.IsDelete != true
        //             && rbh.IsDelete != true
        //             && rbh.RepairbillStatus == "Billed"
        //             && jh.Jobtype != 2
        //             && _context.RepairBillDetails.Any(d => d.RepairBillId == rbh.Id && d.IssutypeId == 2)
        //                    select new { rbh, jh, jc, loc, lg, jt, sh, st, vs, ch, chb, ffir };

        //        // Dynamic Filters
        //        if (!string.IsNullOrWhiteSpace(dealerCode)) query = query.Where(x => x.rbh.DealerCode == dealerCode);
        //        if (jobNo.HasValue && jobNo.Value > 0) query = query.Where(x => x.jh.JobNo == jobNo.Value);
        //        if (!string.IsNullOrWhiteSpace(serviceloc) && serviceloc.Trim().ToLower() != "null") query = query.Where(x => x.jh.Serviceloc == serviceloc);
        //        if (fromDate.HasValue) query = query.Where(x => x.rbh.CreatedDate >= fromDate.Value);
        //        if (toDate.HasValue) query = query.Where(x => x.rbh.CreatedDate <= toDate.Value);

        //        var result = await query
        //            .Select(x => new IssueTypebasedJobDetails
        //            {
        //                RepairBillHeaderId = x.rbh.Id,
        //                JobcardId = x.jh.Id,
        //                JobNo = x.jh.JobNo,
        //                JobType = x.jt.JobTypeName,
        //                JobInDate = x.jh.JobinDate,
        //                JobLocation = x.loc.Locname,
        //                serviceHead = x.sh.ServiceHeadName,
        //                serviceType = x.st.ServiceTypeName,
        //                CustomerLedgerId = x.lg.Id,
        //                CustomerName = x.lg.LedgerName,
        //                ChassisNo = x.jh.Chassisno,
        //                ModelName = x.jc.ModelName,
        //                MotorNo = x.chb != null ? x.chb.MotorNo : null,
        //                Vehiclekms = x.jh.Vehiclekms,
        //                RegistrationNo = x.vs.RegNo,
        //                SaleDate = x.ch.SaleDate,
        //                FailureDate = x.ffir != null ? x.ffir.FailureDate : null,
        //                RepairBillNo = x.rbh.BillNo,
        //                RepairBillDate = x.rbh.CreatedDate
        //            })
        //            .ToListAsync();

        //        if (!result.Any()) return result;

        //        // 1. Fetch non-null Header IDs from your main result list
        //        var headerIds = result.Select(r => r.RepairBillHeaderId).ToList();

        //        // 2. Fetch all details where the nullable RepairBillId matches your header collection
        //        var allDetails = await (
        //            from rbd in _context.RepairBillDetails
        //            join lm in _context.LabourMasters on rbd.LabourMasterId equals lm.Id into labourGroup
        //            from lm in labourGroup.DefaultIfEmpty()
        //            join pwm in _context.PartWiseLabourMasters on rbd.PartWiseLabourId equals pwm.Id into partWiseGroup
        //            from pwm in partWiseGroup.DefaultIfEmpty()
        //            join mt in _context.MaterialTransfers on rbd.MaterialId equals mt.Id into materialGroup
        //            from mt in materialGroup.DefaultIfEmpty()
        //            join im in _context.ItemMasters on mt.ItemId equals im.Id into itemGroup
        //            from im in itemGroup.DefaultIfEmpty()
        //                // Safely use Value or handle matching on nullable foreign keys
        //            where rbd.RepairBillId.HasValue && headerIds.Contains(rbd.RepairBillId.Value)
        //            select new
        //            {
        //                rbd,
        //                lm,
        //                pwm,
        //                mt,
        //                im
        //            }
        //        ).ToListAsync();

        //        // 3. Map and group the details cleanly in memory
        //        foreach (var item in result)
        //        {
        //            item.RepairBillDetails = allDetails
        //                // Match the values safely using GetValueOrDefault() to handle the int? structure
        //                .Where(d => d.rbd.RepairBillId.GetValueOrDefault() == item.RepairBillHeaderId)
        //                .Select(d =>
        //                {
        //                    bool isLabour = d.rbd.ItemType == "Labour";
        //                    bool isPart = d.rbd.ItemType == "Part";

        //                    decimal rate = isLabour ? (d.lm?.LabourRate ?? 0) : (d.pwm?.LabourRate ?? 0);
        //                    decimal qty = isLabour ? (d.rbd.LabourQty ?? 0) : (d.rbd.PartQty ?? 0);

        //                    decimal partRate = isPart ? (d.mt?.ItemRate ?? 0) : 0;
        //                    decimal partQty = isPart ? (d.mt?.Quantity ?? 0) : 0;

        //                    // Direct, clean amount calculation
        //                    decimal lineSubtotal = isLabour ? (qty * rate) : (partQty * partRate);
        //                    decimal taxAmount = (d.rbd.Igstamount ?? 0) > 0
        //                        ? d.rbd.Igstamount.Value
        //                        : ((d.rbd.Cgstamount ?? 0) + (d.rbd.Sgstamount ?? 0));

        //                    return new IssueTypebasedJobDetails
        //                    {
        //                        RepairBillDetailsId = d.rbd.Id,
        //                        ItemType = d.rbd.ItemType,
        //                        MaterialId = d.rbd.MaterialId,
        //                        LabourId = d.rbd.LabourMasterId,
        //                        PartWiseLabourId = d.rbd.PartWiseLabourId,
        //                        PartItemId = d.rbd.PartItemId,

        //                        // Pure Labour Grid Data
        //                        LabourQty = isLabour ? qty : 0,
        //                        LabourName = isLabour ? d.lm?.LabourCode : null,
        //                        LabourDesc = isLabour ? d.lm?.LabourDescription : null,
        //                        LabourRate = isLabour ? rate : 0,

        //                        // Pure Part Labour Grid Data
        //                        PartLabourQty = !isLabour ? qty : 0,
        //                        PartLabourName = !isLabour ? d.pwm?.PartCode : null,
        //                        PartLabourDesc = !isLabour ? d.pwm?.PartDescription : null,
        //                        PartLabourRate = !isLabour ? rate : 0,

        //                        // Pure Part Inventory Grid Data
        //                        PartitemName = isPart ? (d.im != null ? d.im.Itemcode : "") : "",
        //                        PartitemDesc = isPart ? (d.im != null ? d.im.Itemname : "") : "",
        //                        PartItemQty = partQty,
        //                        PartItemRate = partRate,

        //                        // Calculated values to resolve frontend grid mismatches
        //                        IgstAmount = taxAmount,
        //                        RowSubTotal = lineSubtotal,
        //                        TotalWithTax = lineSubtotal + taxAmount,
        //                        ClaimType = "Warranty"
        //                    };
        //                }).ToList();
        //        }

        //        return result;
        //    }
        //    catch (Exception ex)
        //    {
        //        throw new Exception("Error while fetching issue type based job details", ex);
        //    }
        //}
        //public async Task<bool> GetJobCardStatusById(int id)
        //{
        //    return await _context.RepairBillHeaders
        //        .AnyAsync(x => x.JobId == id && x.RepairbillStatus == "Billed");
        //}

        public async Task<bool> GetJobCardStatusById(int id)
        {
            return await _context.RepairBillHeaders
                .AnyAsync(x => x.JobId == id && x.IsDelete != true && x.RepairbillStatus == "Billed");
        }

        public async Task MarkJobCardAsDeleted(int jobId, string updatedBy)
        {
            try
            {
                var jobCard = await _context.JobCardHeaders.FindAsync(jobId);

                if (jobCard == null)
                    return;

                jobCard.IsDelete = true;
                jobCard.UpdateBy = updatedBy;
                jobCard.UpdatedDate = DateTime.Now;

                await _context.SaveChangesAsync();
            }
            catch
            {
                throw;
            }
        }

        //    public async Task<List<LabourCodeDetails>> GetLabourCodesByPartAndJob(string partCode, int jobId)
        //    {
        //        // Same cityTier derivation GetMaterialedJobCardList already uses —
        //        // PartWiseLabourMasters' rates are city-tier-specific.
        //        var cityTier = await (
        //            from c in _context.JobCardCustomers
        //            join lg in _context.LedgerMasters
        //                on c.CustomerLedgerId equals lg.Id into lgJoin
        //            from lg in lgJoin.DefaultIfEmpty()
        //            join ct in _context.Cities
        //                on lg.City equals ct.CityId into ctJoin
        //            from ct in ctJoin.DefaultIfEmpty()
        //            where c.JobCardHeaderId == jobId
        //            select ct.TierLevel
        //        ).FirstOrDefaultAsync();

        //        return await _context.PartWiseLabourMasters
        //            .Where(pl => pl.PartCode == partCode && pl.CityTier == cityTier)
        //            .Select(pl => new LabourCodeDetails
        //            {
        //                PartwiseLabourId = pl.Id,
        //                LabourCode = pl.LabourCode,
        //                LabourName = pl.LabourName,
        //                LabourRate = pl.LabourRate,
        //                LabourHsnCode = pl.Hsncode,
        //                CityTier = pl.CityTier,
        //                Igst = pl.Igst,
        //                Cgst = pl.Cgst,
        //                Sgst = pl.Sgst
        //            })
        //            .ToListAsync();
        //    }

        //public async Task<List<LabourCodeDetails>> GetLabourCodesByPartAndJob(string partCode, int jobId)
        //{
        //    var cityTier = await (
        //        from c in _context.JobCardCustomers
        //        join lg in _context.LedgerMasters
        //            on c.CustomerLedgerId equals lg.Id into lgJoin
        //        from lg in lgJoin.DefaultIfEmpty()
        //        join ct in _context.Cities
        //            on lg.City equals ct.CityId into ctJoin
        //        from ct in ctJoin.DefaultIfEmpty()
        //        where c.JobCardHeaderId == jobId
        //        select ct.TierLevel
        //    ).FirstOrDefaultAsync();

        //    // Job cha vehicle model (OEM model) kaadh, model match sathi
        //    var itemName = await _context.JobCardCustomers
        //        .Where(c => c.JobCardHeaderId == jobId)
        //        .Select(c => c.ModelName)
        //        .FirstOrDefaultAsync();

        //    var oemModel = ((await _context.ItemMasters
        //        .Where(i => i.Itemname == itemName)
        //        .Select(i => i.Oemmodelname)
        //        .FirstOrDefaultAsync()) ?? "").Trim();

        //    var list = await _context.PartWiseLabourMasters
        //        .Where(pl => pl.PartCode == partCode
        //                  && pl.IsActive == true
        //                  && (pl.CityTier == cityTier || pl.CityTier == 0))
        //        .Select(pl => new LabourCodeDetails
        //        {
        //            PartwiseLabourId = pl.Id,
        //            LabourCode = pl.LabourCode,
        //            LabourName = pl.LabourName,
        //            LabourRate = pl.LabourRate,
        //            LabourHsnCode = pl.Hsncode,
        //            CityTier = pl.CityTier,
        //            Igst = pl.Igst,
        //            Cgst = pl.Cgst,
        //            Sgst = pl.Sgst,
        //            ModelName = pl.ModelName      
        //        })
        //        .ToListAsync();

        //    // Model filter: rikama model = sarvansathi, nahitar match pahije
        //    if (!string.IsNullOrWhiteSpace(oemModel))
        //    {
        //        list = list.Where(x =>
        //            string.IsNullOrWhiteSpace(x.ModelName) ||
        //            oemModel.Contains(x.ModelName.Trim(), StringComparison.OrdinalIgnoreCase) ||
        //            x.ModelName.Trim().Contains(oemModel, StringComparison.OrdinalIgnoreCase))
        //            .ToList();
        //    }

        //    return list;
        //}
        public async Task<List<LabourCodeDetails>> GetLabourCodesByPartAndJob(string partCode, int jobId)
        {
            var cityTier = await (
                from c in _context.JobCardCustomers
                join lg in _context.LedgerMasters
                    on c.CustomerLedgerId equals lg.Id into lgJoin
                from lg in lgJoin.DefaultIfEmpty()
                join ct in _context.Cities
                    on lg.City equals ct.CityId into ctJoin
                from ct in ctJoin.DefaultIfEmpty()
                where c.JobCardHeaderId == jobId
                select ct.TierLevel
            ).FirstOrDefaultAsync();

            var itemName = await _context.JobCardCustomers
                .Where(c => c.JobCardHeaderId == jobId)
                .Select(c => c.ModelName)
                .FirstOrDefaultAsync();
            var jobChassis = await _context.JobCardHeaders.Where(h => h.Id == jobId).Select(h => h.Chassisno).FirstOrDefaultAsync();

            // 02.01.2027 labour of the vehicle's model (the job card model "OOWAH SM CLOUD WHITE (..)" never matched the
            // Item Master name, so every model came) and the city tier; a customer without a city tier got NO labour
            var fitsModel = DMS_BAPL_Data.Helpers.ModelMatch.Filter(
                await DMS_BAPL_Data.Helpers.ModelMatch.VehicleNamesAsync(_context, itemName, jobChassis));
            var rows = DMS_BAPL_Data.Helpers.ModelMatch.PickPartLabour(
                await _context.PartWiseLabourMasters
                    .Where(pl => pl.PartCode == partCode && pl.IsActive != false)
                    .ToListAsync(),
                fitsModel, cityTier);

            return rows.Select(pl => new LabourCodeDetails
            {
                PartwiseLabourId = pl.Id,
                LabourCode = pl.LabourCode,
                LabourName = pl.LabourName,
                LabourRate = pl.LabourRate,
                LabourHsnCode = pl.Hsncode,
                CityTier = pl.CityTier,
                Igst = pl.Igst,
                Cgst = pl.Cgst,
                Sgst = pl.Sgst
            }).ToList();
        }

        public async Task<List<LabourCodeDetails>> GetFreeServiceLabour(int jobId, string? dealerCode)
        {
            var info = await (
                from jh in _context.JobCardHeaders
                join sh in _context.ServiceHeads on jh.Servicehead equals sh.Id
                join st in _context.ServiceTypes on jh.Servicetype equals st.Id
                where jh.Id == jobId
                select new { sh.ServiceHeadName, st.ServiceTypeName }
            ).FirstOrDefaultAsync();

            if (info == null ||
                !(info.ServiceHeadName ?? "").Equals("Free Service", StringComparison.OrdinalIgnoreCase))
                return new List<LabourCodeDetails>();

            var t = (info.ServiceTypeName ?? "").ToLower();
            string? labourCode = t.Contains("1st") ? "SF0M001"
                               : t.Contains("4th") ? "SF0M004"
                               : null;
            if (labourCode == null) return new List<LabourCodeDetails>();

            var cityTier = await (
                from c in _context.JobCardCustomers
                join lg in _context.LedgerMasters on c.CustomerLedgerId equals lg.Id into lgJoin
                from lg in lgJoin.DefaultIfEmpty()
                join ct in _context.Cities on lg.City equals ct.CityId into ctJoin
                from ct in ctJoin.DefaultIfEmpty()
                where c.JobCardHeaderId == jobId
                select ct.TierLevel
            ).FirstOrDefaultAsync();

            var jobModelName = await _context.JobCardCustomers
                .Where(c => c.JobCardHeaderId == jobId)
                .Select(c => c.ModelName)
                .FirstOrDefaultAsync();

            var oemModel = ((await _context.ItemMasters
                .Where(i => i.Itemname == jobModelName)
                .Select(i => i.Oemmodelname)
                .FirstOrDefaultAsync()) ?? "").Trim();

            var rows = await _context.LabourMasters
                .Where(lm => lm.LabourCode == labourCode
                          && lm.IsLabourActive == true
                          && (lm.CityTier == cityTier || lm.CityTier == 0))
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(oemModel))
                rows = rows.Where(x => (x.Oemmodelname ?? "").Trim()
                            .Equals(oemModel, StringComparison.OrdinalIgnoreCase)).ToList();

            return rows.Select(lm => new LabourCodeDetails
            {
                PartwiseLabourId = lm.Id,
                LabourCode = lm.LabourCode,
                LabourName = lm.LabourDescription,
                LabourRate = lm.LabourRate,
                LabourHsnCode = lm.Hsncode,
                CityTier = lm.CityTier,
                Igst = lm.Igst,
                Cgst = lm.Cgst,
                Sgst = lm.Sgst
            }).ToList();
        }
    }
}