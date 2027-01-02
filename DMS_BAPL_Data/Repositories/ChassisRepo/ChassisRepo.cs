using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.ChassisRepo
{
    public partial class ChassisRepo : IChassisRepo
    {
        private readonly BapldmsvadContext _context;
        public ChassisRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        //public async Task<object> GetChassisDataAsync(string chassisNumber)
        //{
        //    var result = await (from v in _context.VehicleInwards
        //                        join j in _context.JobCardHeaders on v.ChasisNo equals j.Chassisno into cv
        //                        from j in cv.DefaultIfEmpty()
        //                        join c in _context.JobCardCustomers on v.Id equals c.Id into cc
        //                        from c in cc.DefaultIfEmpty()
        //                        join i in _context.ItemMasters on v.ItemCode equals i.Itemcode

        //                        where v.ChasisNo == chassisNumber
        //                        select new
        //                        {
        //                            v.ChasisNo,
        //                            v.MotorNo,
        //                            v.InvoiceNo,
        //                            v.InvoiceDate,
        //                            v.DealerCode,
        //                            v.ColrCode,
        //                            j.IsPdiSuccess,
        //                            c.CustomerName,
        //                            c.SaleDate,
        //                            i.Itemname
        //                        }).FirstOrDefaultAsync();
        //    return result;
        //}

        public async Task<object> GetChassisDataAsync(string chassisNumber)
        {
            var result = await (from cd in _context.ChassisDetails
                                join j in _context.JobCardHeaders on cd.ChassisNo equals j.Chassisno into cv
                                join vi in _context.VehicleInwards on cd.ChassisNo equals vi.ChasisNo into viInfo
                                from vi in viInfo.DefaultIfEmpty()
                                join cb in _context.ChassisBatteryDetails on cd.ChassisNo equals cb.ChassisNo
                                from j in cv.DefaultIfEmpty()
                                join c in _context.JobCardCustomers on cd.Id equals c.Id into cc
                                from c in cc.DefaultIfEmpty()
                                join i in _context.ItemMasters on cd.ItemCode equals i.Itemcode
                                join cl in _context.ColorMasters on i.Colorcode equals cl.Colorcode into itemClr
                                from cl in itemClr.DefaultIfEmpty()
                                join sd in _context.VehicleSaleBillDetails on cd.ChassisNo equals sd.ChassisNo into saleInfo
                                from sd in saleInfo.DefaultIfEmpty()
                                join sh in _context.VehicleSaleBillHeaders on sd.VehicleSaleBillId equals sh.Id into SHInfo
                                from sh in SHInfo.DefaultIfEmpty()
                                join lc in _context.LocationMasters on vi.LocCode equals lc.Loccode into locInfo
                                from lc in locInfo.DefaultIfEmpty()
                                join cust in _context.LedgerMasters on sh.LedgerId equals cust.Id into custInfo
                                from cust in custInfo.DefaultIfEmpty()

                                join st in _context.States on cust.State equals st.StateId into stateInfo
                                from st in stateInfo.DefaultIfEmpty()

                                join ct in _context.Cities on cust.City equals ct.CityId into cityInfo
                                from ct in cityInfo.DefaultIfEmpty()

                                where cd.ChassisNo == chassisNumber
                                select new
                                {
                                    cd.ChassisNo,
                                    cb.MotorNo,
                                    cd.DealerId,
                                    j.IsPdiSuccess,
                                    PDIStatus = j == null ? "PDI Pending" : j.IsPdiSuccess.GetValueOrDefault() ? "YES" : "NO",
                                    c.CustomerName,
                                    c.SaleDate,
                                    i.Itemname,
                                    i.Colorcode,
                                    cl.Colorname,
                                    lc.Locname,

                                    CustomerName2 = cust != null ? cust.LedgerName : null,
                                    MobileNo = cust != null ? cust.MobileNumber : null,
                                    Address = cust != null ? cust.Address : null,
                                    Pincode = cust != null ? cust.Pin : null,
                                    StateName = st != null ? st.StateName : null,
                                    CityName = ct != null ? ct.CityName : null,   // ⚠️ confirm actual property name on City

                                    SaleDate2 = sh != null ? sh.SaleDate : (DateTime?)null,
                                    DealerCode = sh != null ? sh.DealerCode : null,

                                    vi
                                }).FirstOrDefaultAsync();
            return result;
        }

        // Add to ChassisRepo.cs, right after GetChassisDataAsync
        //public async Task<object> GetGlobalChassisDataAsync(string chassisNumber)
        //{
        //    var result = await (from sd in _context.VehicleSaleBillDetails
        //                        join sh in _context.VehicleSaleBillHeaders on sd.VehicleSaleBillId equals sh.Id
        //                        where sd.ChassisNo == chassisNumber && !sh.IsDeleted
        //                        join cust in _context.LedgerMasters on sh.LedgerId equals cust.Id into custInfo
        //                        from cust in custInfo.DefaultIfEmpty()
        //                        join st in _context.States on cust.State equals st.StateId into stateInfo
        //                        from st in stateInfo.DefaultIfEmpty()
        //                        join ct in _context.Cities on cust.City equals ct.CityId into cityInfo
        //                        from ct in cityInfo.DefaultIfEmpty()
        //                        select new
        //                        {
        //                            ChassisNo = sd.ChassisNo,
        //                            SaleDate = sh.SaleDate,
        //                            DealerCode = sh.DealerCode,
        //                            CustomerName = sh.CustomerName ?? (cust != null ? cust.LedgerName : null),
        //                            MobileNo = cust != null ? cust.MobileNumber : null,
        //                            Address = cust != null ? cust.Address : null,
        //                            Pincode = cust != null ? cust.Pin : null,
        //                            StateName = st != null ? st.StateName : null,
        //                            CityName = ct != null ? ct.CityName : null
        //                        }).FirstOrDefaultAsync();

        //    return result;
        //}

        public async Task<object> GetGlobalChassisDataAsync(string chassisNumber)
        {
            chassisNumber = (chassisNumber ?? "").Trim();
            if (chassisNumber == "") return null;

            var row = await (
                from sd in _context.VehicleSaleBillDetails
                join sh in _context.VehicleSaleBillHeaders on sd.VehicleSaleBillId equals sh.Id
                where sd.ChassisNo == chassisNumber && !sh.IsDeleted

                join cd in _context.ChassisDetails on sd.ChassisNo equals cd.ChassisNo into cdInfo
                from cd in cdInfo.DefaultIfEmpty()

                let itemCode = sd.ItemCode ?? (cd != null ? cd.ItemCode : null)

                let histRegNo = _context.JobCardServiceHistories
                    .Where(x => x.ChassisNo == sd.ChassisNo
                             && x.RegNo != null && x.RegNo != "")
                    .Select(x => x.RegNo)
                    .FirstOrDefault()

                join i in _context.ItemMasters on itemCode equals i.Itemcode into itemInfo
                from i in itemInfo.DefaultIfEmpty()

                join cl in _context.ColorMasters on (i != null ? i.Colorcode : null) equals cl.Colorcode into clInfo
                from cl in clInfo.DefaultIfEmpty()

                join cust in _context.LedgerMasters on sh.LedgerId equals cust.Id into custInfo
                from cust in custInfo.DefaultIfEmpty()

                join currentCustomer in _context.LedgerMasters
                    on (cd != null ? cd.LedgerId : null) equals (int?)currentCustomer.Id into currentCustomerInfo
                from currentCustomer in currentCustomerInfo.DefaultIfEmpty()

                join st in _context.States on cust.State equals st.StateId into stateInfo
                from st in stateInfo.DefaultIfEmpty()

                join ct in _context.Cities on cust.City equals ct.CityId into cityInfo
                from ct in cityInfo.DefaultIfEmpty()

                join currentState in _context.States
                    on (currentCustomer != null ? currentCustomer.State : null) equals currentState.StateId into currentStateInfo
                from currentState in currentStateInfo.DefaultIfEmpty()

                join currentCity in _context.Cities
                    on (currentCustomer != null ? currentCustomer.City : null) equals currentCity.CityId into currentCityInfo
                from currentCity in currentCityInfo.DefaultIfEmpty()

                let vc = _context.ChassisBatteryDetails
                            .Where(x => x.ChassisNo == sd.ChassisNo)
                            .OrderByDescending(x => x.CreatedDate)
                            .FirstOrDefault()

                let lot = (from h in _context.LotinspectionHeaders
                           join d in _context.LotinspectionDetails on h.Id equals d.LotHeaderId
                           where d.ChassisNo == sd.ChassisNo && h.IsLotInspected == true
                           select h).FirstOrDefault()

                orderby sh.Id descending     
                select new
                {
                    ChassisNo = sd.ChassisNo,
                    SaleDate = sh.SaleDate,
                    DealerCode = sh.DealerCode,
                    CustomerLedgerId = currentCustomer != null ? currentCustomer.Id : cust != null ? cust.Id : 0,
                    CustomerName = currentCustomer != null ? currentCustomer.LedgerName : sh.CustomerName ?? (cust != null ? cust.LedgerName : null),
                    MobileNo = currentCustomer != null ? currentCustomer.MobileNumber : cust != null ? cust.MobileNumber : null,
                    Address = currentCustomer != null ? currentCustomer.Address : cust != null ? cust.Address : null,
                    Pincode = currentCustomer != null ? currentCustomer.Pin : cust != null ? cust.Pin : null,
                    StateName = currentState != null ? currentState.StateName : st != null ? st.StateName : null,
                    CityName = currentCity != null ? currentCity.CityName : ct != null ? ct.CityName : null,

                    ModelName = i != null ? i.Itemname : sd.ModelName,
                    ColourName = cl != null ? cl.Colorname : null,
                    OemModelName = i != null ? i.Oemmodelname : null,

                    //RegisterNo = (sd.RegNo != null && sd.RegNo.Trim() != "")
                    //                ? sd.RegNo
                    //                : (cd != null ? cd.RegNo : null),
                    RegisterNo =
                        (sd.RegNo != null && sd.RegNo.Trim() != "") ? sd.RegNo
                      : (cd != null && cd.RegNo != null && cd.RegNo.Trim() != "") ? cd.RegNo
                      : histRegNo,
                    InsuranceExpDate = sd.InsExpDate,

                    InvoiceNo = lot != null ? lot.InvoiceNo : null,
                    InwardType = lot != null ? lot.InwardType : null,

                    BatteryNumber = vc != null ? vc.BatteryNo : sd.Battery,
                    ChargerNumber = vc != null ? vc.ChargerNo : sd.ChargerNo,
                    ControllerNo = vc != null ? vc.ControllerNo : sd.ControllerNo,
                    ConverterNo = vc != null ? vc.ConverterNo : sd.ConvertorNo,
                    BatteryMake = vc != null ? vc.BatteryMake : sd.BatteryMake,
                    BatteryCapacity = vc != null ? vc.BatteryCapacity : sd.BatteryCapacity,
                    BatteryChemestry = vc != null ? vc.BatteryChemical : sd.BatteryChemical,
                    MotorNo = vc != null ? vc.MotorNo : null
                }
            ).FirstOrDefaultAsync();

            //if (row == null) return null;
            // 02.01.2027 each fallback on its own: an error in one (e.g. the DMS-sale table) must not hide the others
            if (row == null)
            {
                object? found = null;
                try { found = await GetDmsSaleAsync(chassisNumber); }
                catch (Exception ex) { Console.WriteLine($"Global chassis - DMS sale lookup FAILED for {chassisNumber}: {ex.Message}"); }
                if (found != null) return found;
                try { found = await GetChassisOrHistoryAsync(chassisNumber); }
                catch (Exception ex) { Console.WriteLine($"Global chassis - chassis master lookup FAILED for {chassisNumber}: {ex.Message}"); }
                return found;
            }

            // ---------- 2) OEM model id ----------
            int oemModelId = 0;
            if (!string.IsNullOrWhiteSpace(row.OemModelName))
            {
                var oemName = row.OemModelName.Trim().ToLower();
                oemModelId = await _context.OemmodelMasters
                    .Where(o => o.ModelName.Trim().ToLower() == oemName)
                    .Select(o => o.Id)
                    .FirstOrDefaultAsync();
            }

           
            var w = await _context.OemmodelWarranties
                .Where(x => x.OemmodelId == oemModelId)
                .OrderByDescending(x => x.EffectiveDate)
                .FirstOrDefaultAsync();

            var expireWarrentyDate = w?.EffectiveDate;
            if (w != null && w.EffectiveDate != null)
            {
                var dur = (int)(w.Duration ?? 0);
                expireWarrentyDate =
                    w.DurationType == "MONTH" ? w.EffectiveDate.Value.AddMonths(dur)
                  : w.DurationType == "YEAR" ? w.EffectiveDate.Value.AddYears(dur)
                  : w.EffectiveDate;
            }

            // ---------- 4) Next service due ----------
            var completedServiceCount = await (
                from jh in _context.JobCardHeaders
                join jc in _context.JobCardCustomers on jh.Id equals jc.JobCardHeaderId
                where jc.ChassisNo == chassisNumber && jh.Jobtype != 1 && jh.IsDelete != true
                select jh.Id
            ).CountAsync();

            var next = await _context.ModelwiseServiceSchedules
                .Where(x => x.OemmodelId == oemModelId)
                .OrderBy(x => x.Seqno)
                .Skip(completedServiceCount)
                .FirstOrDefaultAsync();

            DateTime? nextServiceDueDate = null;
            if (next != null)
                nextServiceDueDate = row.SaleDate.Date.AddDays(next.DaysFrom);

            
            var prevKms = await _context.JobCardHeaders
                .Where(j => j.Chassisno == chassisNumber && j.IsDelete != true)
                .OrderByDescending(j => j.CreatedDate)
                .Select(j => j.Vehiclekms)
                .FirstOrDefaultAsync();

        
            return new
            {
                row.ChassisNo,
                row.SaleDate,
                row.DealerCode,
                row.CustomerLedgerId,
                row.CustomerName,
                row.MobileNo,
                row.Address,
                row.Pincode,
                row.StateName,
                row.CityName,

                City = row.CityName,
                State = row.StateName,
                Address1 = row.Address,
                Pin = row.Pincode,

                row.ModelName,
                row.ColourName,
                row.RegisterNo,
                row.InsuranceExpDate,
                row.InvoiceNo,
                row.InwardType,

                row.BatteryNumber,
                row.ChargerNumber,
                row.ControllerNo,
                row.ConverterNo,
                row.BatteryMake,
                row.BatteryCapacity,
                row.BatteryChemestry,
                row.MotorNo,

                OemModelId = oemModelId,
                OdoReading = w?.Odoreading,
                Duration = w?.Duration,
                DurationType = w?.DurationType,
                ExpireWarrentyDate = expireWarrentyDate,

                NextserviceDueDate = nextServiceDueDate,
                VehiclePrevKms = prevKms
            };
        }

        private async Task<object> GetDmsSaleAsync(string chassisNumber)
        {
            var s = await _context.DmsVehicleSales.AsNoTracking()
                .Where(x => x.ChassisNo == chassisNumber)
                .OrderByDescending(x => x.InvoiceDate)
                .FirstOrDefaultAsync();

            if (s == null) return null;

            var oemName = (s.OEMModel ?? "").Trim().ToLower();
            var oemModelId = await _context.OemmodelMasters
                .Where(o => o.ModelName.Trim().ToLower() == oemName)
                .Select(o => o.Id)
                .FirstOrDefaultAsync();

            return new
            {
                s.ChassisNo,
                SaleDate = s.InvoiceDate,
                s.DealerCode,
                s.InvoiceNo,
                CustomerName = s.SoldTo,
                MobileNo = s.CusMob,
                CustomerEmail = s.PartyEmail,
                s.Address1,
                s.Address2,
                s.City,
                s.State,
                s.Pin,
                ModelName = s.ItemModel,
                s.MotorNo,
                BatteryNumber = s.Battery,
                s.ChargerNo,
                s.ControllerNo,
                ConverterNo = s.Converter,
                s.BatteryMake,
                s.BatteryCapacity,
                BatteryChemestry = s.BatteryChemical,
                OemModelId = oemModelId
            };
        }
        // ------------------------------------------------------------------------------------------------------------
        // 02.01.2027 global search also finds a vehicle WITHOUT a sale bill / DMS sale: the chassis master (e.g. a
        // company / institutional or B2B fleet vehicle) and the service history (dbo.ServicehistoryNewDMS: old DMS and
        // JobCardScanner job cards). Before, such a chassis showed "No sale record found ... in any dealership".
        // ------------------------------------------------------------------------------------------------------------
        public sealed class GlobalSuggest
        {
            public string? ChassisNo { get; set; }
            public string? RegNo { get; set; }
            public string? CustomerName { get; set; }
            public string? DealerCode { get; set; }
            public DateTime? SaleDate { get; set; }
            public string? ModelName { get; set; }
        }

        private sealed class GlobalShRow
        {
            public string? ChassisNo { get; set; }
            public string? DealerCode { get; set; }
            public string? RegNo { get; set; }
            public string? Model { get; set; }
            public string? PartyName { get; set; }
            public string? MobileNumber { get; set; }
            public string? BatterySerialNo1 { get; set; }
            public DateTime? SaleDate { get; set; }
            public decimal? Kms { get; set; }
        }

        private async Task<object?> GetChassisOrHistoryAsync(string chassisNumber)
        {
            var ch = chassisNumber.Trim();
            var key = ch.Replace(" ", "").Replace("-", "").ToUpper();

            var cd = await (from c in _context.ChassisDetails.AsNoTracking()
                            where c.ChassisNo == ch || (c.RegNo != null && c.RegNo.Replace(" ", "").Replace("-", "") == key)
                            join i in _context.ItemMasters.AsNoTracking() on c.ItemCode equals i.Itemcode into ii
                            from i in ii.DefaultIfEmpty()
                            join l in _context.LedgerMasters.AsNoTracking() on c.LedgerId equals (int?)l.Id into ll
                            from l in ll.DefaultIfEmpty()
                            select new
                            {
                                c.ChassisNo, c.DealerId, c.RegNo, c.SaleDate, c.LedgerId,
                                ModelName = i != null ? i.Itemname : c.ItemName,
                                OemModelName = i != null ? i.Oemmodelname : null,
                                CustomerName = l != null ? l.LedgerName : null,
                                MobileNo = l != null ? l.MobileNumber : null,
                                Address1 = l != null ? l.Address : null,
                                Pin = l != null ? l.Pin : null
                            }).FirstOrDefaultAsync();

            GlobalShRow? sh = null;
            try
            {
                var shKey = cd?.ChassisNo ?? ch;
                sh = await _context.Database.SqlQuery<GlobalShRow>($@"
                    SELECT TOP 1 UPPER(LTRIM(RTRIM(s.ChassisNo))) AS ChassisNo, s.DealerCode, s.RegNo, s.Model, s.PartyName,
                           s.MobileNumber, s.BatterySerialNo1,
                           TRY_CAST(s.SaleDate AS datetime2) AS SaleDate, TRY_CAST(s.KMS AS decimal(18,2)) AS Kms
                    FROM dbo.ServicehistoryNewDMS s
                    -- 02.01.2027 TRY_CAST: one bad KMS / date text used to make the whole lookup fail silently
                    WHERE LTRIM(RTRIM(s.ChassisNo)) = {shKey} OR REPLACE(REPLACE(s.RegNo, ' ', ''), '-', '') = {key}
                    ORDER BY s.JobDate DESC, s.Id DESC").FirstOrDefaultAsync();
            }
            catch (Exception ex) { Console.WriteLine($"Global chassis - service history FAILED for {ch}: {ex.Message}"); }

            if (cd == null && sh == null) return null;

            var chassisNo = cd?.ChassisNo ?? sh!.ChassisNo ?? ch;
            var oemName = (cd?.OemModelName ?? "").Trim().ToLower();
            var oemModelId = oemName == "" ? 0 : await _context.OemmodelMasters
                .Where(o => o.ModelName.Trim().ToLower() == oemName).Select(o => o.Id).FirstOrDefaultAsync();
            var comp = await _context.ChassisBatteryDetails.AsNoTracking().Where(x => x.ChassisNo == chassisNo)
                .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).FirstOrDefaultAsync();
            var prevKms = await _context.JobCardHeaders.Where(j => j.Chassisno == chassisNo && j.IsDelete != true)
                .OrderByDescending(j => j.CreatedDate).Select(j => j.Vehiclekms).FirstOrDefaultAsync();

            return new
            {
                ChassisNo = chassisNo,
                SaleDate = cd?.SaleDate ?? sh?.SaleDate,
                DealerCode = cd?.DealerId ?? sh?.DealerCode,
                CustomerLedgerId = cd?.LedgerId ?? 0,
                CustomerName = cd?.CustomerName ?? sh?.PartyName,
                MobileNo = cd?.MobileNo ?? sh?.MobileNumber,
                Address1 = cd?.Address1,
                Pin = cd?.Pin,
                ModelName = cd?.ModelName ?? sh?.Model,
                RegisterNo = !string.IsNullOrWhiteSpace(cd?.RegNo) ? cd!.RegNo : sh?.RegNo,
                BatteryNumber = comp?.BatteryNo ?? sh?.BatterySerialNo1,
                ChargerNumber = comp?.ChargerNo,
                ControllerNo = comp?.ControllerNo,
                ConverterNo = comp?.ConverterNo,
                MotorNo = comp?.MotorNo,
                BatteryMake = comp?.BatteryMake,
                BatteryCapacity = comp?.BatteryCapacity,
                BatteryChemestry = comp?.BatteryChemical,
                OemModelId = oemModelId,
                VehiclePrevKms = prevKms ?? (sh?.Kms != null ? (int?)Convert.ToInt32(sh.Kms) : null),
                Source = cd != null ? "Chassis master" : "Service history"
            };
        }

        public async Task<object> SearchGlobalChassisListAsync(string term)
        {
            term = (term ?? "").Trim();
            if (term.Length < 3) return new List<object>();

            var rows = await (
                from sd in _context.VehicleSaleBillDetails
                join sh in _context.VehicleSaleBillHeaders on sd.VehicleSaleBillId equals sh.Id
                where !sh.IsDeleted

                join cd in _context.ChassisDetails on sd.ChassisNo equals cd.ChassisNo into cdInfo
                from cd in cdInfo.DefaultIfEmpty()

                    //let regNo = (sd.RegNo != null && sd.RegNo.Trim() != "")
                    //                ? sd.RegNo
                    //                : (cd != null ? cd.RegNo : null)
                let histRegNo = _context.JobCardServiceHistories
                    .Where(x => x.ChassisNo == sd.ChassisNo
                             && x.RegNo != null && x.RegNo != "")
                    .Select(x => x.RegNo)
                    .FirstOrDefault()

                let regNo =
                    (sd.RegNo != null && sd.RegNo.Trim() != "") ? sd.RegNo
                  : (cd != null && cd.RegNo != null && cd.RegNo.Trim() != "") ? cd.RegNo
                  : histRegNo

                where sd.ChassisNo.Contains(term) || (regNo != null && regNo.Contains(term))
                orderby sh.Id descending
                select new
                {
                    sd.ChassisNo,
                    RegNo = regNo,
                    sh.CustomerName,
                    sh.DealerCode,
                    sh.SaleDate,
                    sd.ModelName,
                    BillId = sh.Id
                }
            ).Take(300).ToListAsync();

            var list = rows
                .GroupBy(x => x.ChassisNo)
                .Select(g => g.OrderByDescending(x => x.BillId).First())
                .OrderBy(x => x.ChassisNo)
                .Take(20)
                .Select(x => new GlobalSuggest { ChassisNo = x.ChassisNo, RegNo = x.RegNo, CustomerName = x.CustomerName,
                                                  DealerCode = x.DealerCode, SaleDate = x.SaleDate, ModelName = x.ModelName })
                .ToList();

            // 02.01.2027 vehicles without a sale bill (chassis master / old DMS service history) in the suggestions too
            if (list.Count < 20)
            {
                var have = list.Select(x => (x.ChassisNo ?? "").ToUpper()).ToHashSet();
                try
                {
                    var cds = await _context.ChassisDetails.AsNoTracking()
                        .Where(c => c.ChassisNo.Contains(term) || (c.RegNo != null && c.RegNo.Contains(term)))
                        .OrderBy(c => c.ChassisNo).Take(20)
                        .Select(c => new GlobalSuggest { ChassisNo = c.ChassisNo, RegNo = c.RegNo, DealerCode = c.DealerId,
                                                          SaleDate = c.SaleDate, ModelName = c.ItemName })
                        .ToListAsync();
                    foreach (var c in cds) if (list.Count < 20 && have.Add((c.ChassisNo ?? "").ToUpper())) list.Add(c);
                }
                catch (Exception ex) { Console.WriteLine($"Global chassis list - chassis master skipped: {ex.Message}"); }
                if (list.Count < 20)
                {
                    try
                    {
                        var like = "%" + term + "%";
                        var shs = await _context.Database.SqlQuery<GlobalSuggest>($@"
                            SELECT TOP 20 x.ChassisNo, x.RegNo, x.PartyName AS CustomerName, x.DealerCode, x.SaleDate, x.Model AS ModelName
                            FROM (SELECT UPPER(LTRIM(RTRIM(s.ChassisNo))) AS ChassisNo, s.RegNo, s.PartyName, s.DealerCode,
                                         TRY_CAST(s.SaleDate AS datetime2) AS SaleDate, s.Model,
                                         ROW_NUMBER() OVER (PARTITION BY UPPER(LTRIM(RTRIM(s.ChassisNo))) ORDER BY s.JobDate DESC, s.Id DESC) rn
                                  FROM dbo.ServicehistoryNewDMS s
                                  WHERE s.ChassisNo LIKE {like} OR s.RegNo LIKE {like}) x
                            WHERE x.rn = 1 ORDER BY x.ChassisNo").ToListAsync();
                        foreach (var s in shs) if (list.Count < 20 && have.Add((s.ChassisNo ?? "").ToUpper())) list.Add(s);
                    }
                    catch (Exception ex) { Console.WriteLine($"Global chassis list - service history skipped: {ex.Message}"); }
                }
            }
            return list;
        }

        public async Task<string> ImportChassisExcelAsync(IFormFile file)
        {
            try
            {
                if (file == null || file.Length == 0)
                    return "Invalid file";

                using var stream =
                    new MemoryStream();

                await file.CopyToAsync(stream);

                using var workbook =
                    new XLWorkbook(stream);

                var worksheet =
                    workbook.Worksheet(1);

                var rows =
                    worksheet.RowsUsed().Skip(1);

                foreach (var row in rows)
                {
                    var chassisNo =
                        row.Cell(1).GetString().Trim();

                    if (string.IsNullOrEmpty(chassisNo))
                        continue;

                    var vehicle =
                        await _context.VehicleInwards
                            .FirstOrDefaultAsync(x =>
                                x.ChasisNo == chassisNo);

                    if (vehicle == null)
                        continue;

                    vehicle.BatteryNo =
                        row.Cell(2).GetString();

                    vehicle.MotorNo =
                        row.Cell(3).GetString();

                    vehicle.ChargerNo =
                        row.Cell(4).GetString();

                    vehicle.ControllerNo =
                        row.Cell(5).GetString();

                    vehicle.Converter =
                        row.Cell(6).GetString();

                    vehicle.Vcu =
                        row.Cell(7).GetString();

                    vehicle.BatteryCapacity =
                        row.Cell(8).GetString();

                    vehicle.BatteryChemistry =
                        row.Cell(9).GetString();

                    vehicle.BatteryMake =
                        row.Cell(10).GetString();
                }

                await _context.SaveChangesAsync();

                return "Excel imported successfully";
            }
            catch (Exception ex)
            {
                throw new Exception(
                    "Error importing chassis excel",
                    ex);
            }
        }


    }
}
