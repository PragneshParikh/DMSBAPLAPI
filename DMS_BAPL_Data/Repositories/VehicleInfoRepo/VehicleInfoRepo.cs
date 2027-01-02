using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.VehicleInfoRepo
{
    public class VehicleInfoRepo : IVehicleInfoRepo
    {
        private readonly BapldmsvadContext _context;
        public VehicleInfoRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        public async Task<VehicleInfoViewModel?> GetVehicleInfoByRegNoChassis(string? regNo, string? chassisNo, string? dealerCode)
        {
            var vehicleInfo = await (
                from cd in _context.ChassisDetails

                join vd in _context.VehicleSaleBillDetails
                    on cd.ChassisNo equals vd.ChassisNo into vdJoin
                from vd in vdJoin.DefaultIfEmpty()

                join sh in _context.VehicleSaleBillHeaders
                    on vd.VehicleSaleBillId equals sh.Id into shJoin
                from sh in shJoin.DefaultIfEmpty()

                join di in _context.DealerMasters
                    on cd.DealerId equals di.Dealercode into DealerInfo
                from di in DealerInfo.DefaultIfEmpty()

                join locdealer in _context.LocationMasters
                    on cd.LocationCode equals locdealer.Loccode into DlrLocInfo
                from locdealer in DlrLocInfo.DefaultIfEmpty()

                join ld in _context.LedgerMasters
                    on (sh != null && sh.LedgerId.HasValue ? sh.LedgerId : cd.LedgerId) equals (int?)ld.Id into ldJoin
                from ld in ldJoin.DefaultIfEmpty()

                join ic in _context.LedgerMasters
                    on vd.InsuranceLedgerId equals ic.Id into icJoin
                from ic in icJoin.DefaultIfEmpty()

                join im in _context.ItemMasters
                    on vd.ItemCode equals im.Itemcode into ItemInfo
                from im in ItemInfo.DefaultIfEmpty()

                where ((!string.IsNullOrWhiteSpace(chassisNo) && cd.ChassisNo == chassisNo) ||
                (!string.IsNullOrWhiteSpace(regNo) && cd.RegNo != null && cd.RegNo == regNo)) &&
                (string.IsNullOrWhiteSpace(dealerCode) || cd.DealerId == dealerCode)

                select new VehicleInfoViewModel
                {
                    DealerDetails = new DealerInfoViewModel
                    {
                        DealerCode = di.Dealercode,
                        DealerName = di.Compname,
                        DealerEmail = di.Email,
                        DealerLocation = locdealer.Locname,
                        MobileNo = di.Mobile,
                        Address = di.Adress1,
                        Email = di.Email,
                        DealerState = di.State,
                        DealerCity = di.City
                    },
                    PartyDetails = new PartyDetailsViewModel
                    {
                        LedgerId = ld != null ? ld.Id : null,
                        PartyName = ld != null && ld.LedgerName != null && ld.LedgerName != ""
                            ? ld.LedgerName
                            : sh != null ? sh.CustomerName ?? string.Empty : string.Empty,
                        PartyMobile = ld != null ? ld.MobileNumber : string.Empty,
                        PartyAltMobile = ld != null ? ld.AlternateMobileNo : string.Empty,
                        Address1 = ld != null ? ld.Address : string.Empty,
                        Address2 = ld != null ? ld.Address2 : string.Empty,
                        City = ld != null && ld.CityNavigation != null ? ld.CityNavigation.CityName : null,
                        State = ld != null && ld.StateNavigation != null ? ld.StateNavigation.StateName : null,
                        Pin = ld != null ? ld.Pin : null,
                        Email = ld != null ? ld.EMail : null,
                    },

                    VehicleDetails = new VehicleDetailsViewModel
                    {
                        ChassisNo = cd.ChassisNo,
                        RegNo = vd != null && vd.RegNo != null && vd.RegNo != ""
                            ? vd.RegNo
                            : cd.RegNo ?? string.Empty,
                        SaleDate = sh != null ? sh.SaleDate : cd.SaleDate,
                        ItemCode = cd.ItemCode,
                        ModelName = vd != null && vd.ModelName != null && vd.ModelName != ""
                            ? vd.ModelName
                            : cd.ItemName,
                        ColorName = vd != null && vd.Colour != null && vd.Colour != ""
                            ? vd.Colour
                            : cd.ItemColor,
                        InsuranceDate = vd != null ? vd.InsStartDate : null,
                        PolicyNo = vd != null ? vd.InsNo : string.Empty,
                        PolicyExpiryDate = vd != null ? vd.InsExpDate : null,
                        InsuranceCompanyId = vd != null ? vd.InsuranceLedgerId : null,
                        InsuranceCompany = ic != null ? ic.LedgerName : string.Empty
                    }
                })
                .AsNoTracking()
                .FirstOrDefaultAsync();

            if (vehicleInfo == null)
                return null;

            // 01.01.2027 insurance = newest sale bill detail (VDN form / Vehicle Info Update) or dbo.ChassisInsurance
            var liveIns = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetInsuranceAsync(_context, new[] { vehicleInfo.VehicleDetails.ChassisNo });
            if (liveIns.TryGetValue(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Key(vehicleInfo.VehicleDetails.ChassisNo), out var ins))
            {
                vehicleInfo.VehicleDetails.PolicyNo = ins.InsNo ?? string.Empty;
                vehicleInfo.VehicleDetails.InsuranceDate = ins.InsStartDate;
                vehicleInfo.VehicleDetails.PolicyExpiryDate = ins.InsExpDate;
                vehicleInfo.VehicleDetails.InsuranceCompanyId = ins.InsuranceLedgerId;
                vehicleInfo.VehicleDetails.InsuranceCompany = ins.InsuranceCompany ?? string.Empty;
            }

            var jobCardCustomer = await _context.JobCardCustomers
                .AsNoTracking()
                .Where(customer => customer.ChassisNo == vehicleInfo.VehicleDetails.ChassisNo)
                .OrderByDescending(customer => customer.UpdatedDate ?? customer.CreatedDate)
                .Select(customer => new
                {
                    customer.CustomerName,
                    customer.CustomerMobile,
                    customer.CustomerAltMobile,
                    customer.Address1,
                    customer.Address2,
                    customer.City,
                    customer.State,
                    customer.Pin,
                    customer.ModelName,
                    customer.RegisterNo,
                    customer.MotorNo,
                    customer.SaleDate
                })
                .FirstOrDefaultAsync();

            if (jobCardCustomer != null)
            {
                var party = vehicleInfo.PartyDetails;
                var vehicle = vehicleInfo.VehicleDetails;
                if (string.IsNullOrWhiteSpace(party.PartyName))
                    party.PartyName = jobCardCustomer.CustomerName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.PartyMobile))
                    party.PartyMobile = jobCardCustomer.CustomerMobile ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.PartyAltMobile))
                    party.PartyAltMobile = jobCardCustomer.CustomerAltMobile ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.Address1))
                    party.Address1 = jobCardCustomer.Address1 ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.Address2))
                    party.Address2 = jobCardCustomer.Address2 ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.City))
                    party.City = jobCardCustomer.City;
                if (string.IsNullOrWhiteSpace(party.State))
                    party.State = jobCardCustomer.State;
                if (string.IsNullOrWhiteSpace(party.Pin))
                    party.Pin = jobCardCustomer.Pin;
                if (string.IsNullOrWhiteSpace(vehicle.ModelName))
                    vehicle.ModelName = jobCardCustomer.ModelName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.RegNo))
                    vehicle.RegNo = jobCardCustomer.RegisterNo ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.EngineNo))
                    vehicle.EngineNo = jobCardCustomer.MotorNo ?? string.Empty;
                vehicle.SaleDate ??= jobCardCustomer.SaleDate;
            }

            var jobReportQuery = _context.DmsJobReports
                .AsNoTracking()
                .Where(report => report.ChassisNo == vehicleInfo.VehicleDetails.ChassisNo);
            if (!string.IsNullOrWhiteSpace(dealerCode))
                jobReportQuery = jobReportQuery.Where(report => report.DealerCode == dealerCode);
            var jobReport = await jobReportQuery
                .OrderByDescending(report => report.UpdatedAt ?? report.CreatedAt)
                .Select(report => new
                {
                    report.CustomerName,
                    report.MobileNo,
                    report.City,
                    report.State,
                    report.RegNo,
                    report.EngineNo,
                    report.ItemName,
                    report.SaleDate
                })
                .FirstOrDefaultAsync();

            if (jobReport != null)
            {
                var party = vehicleInfo.PartyDetails;
                var vehicle = vehicleInfo.VehicleDetails;
                if (string.IsNullOrWhiteSpace(party.PartyName))
                    party.PartyName = jobReport.CustomerName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.PartyMobile))
                    party.PartyMobile = jobReport.MobileNo ?? string.Empty;
                if (string.IsNullOrWhiteSpace(party.City))
                    party.City = jobReport.City;
                if (string.IsNullOrWhiteSpace(party.State))
                    party.State = jobReport.State;
                if (string.IsNullOrWhiteSpace(vehicle.RegNo))
                    vehicle.RegNo = jobReport.RegNo ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.EngineNo))
                    vehicle.EngineNo = jobReport.EngineNo ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.ModelName))
                    vehicle.ModelName = jobReport.ItemName ?? string.Empty;
                vehicle.SaleDate ??= jobReport.SaleDate?.ToDateTime(TimeOnly.MinValue);
            }

            var batteryDetails = await _context.ChassisBatteryDetails
                .AsNoTracking()
                .Where(x => x.ChassisNo == vehicleInfo.VehicleDetails.ChassisNo)
                .ToListAsync();

            // Batteries
            vehicleInfo.VehicleDetails.Batteries = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.BatteryNo))
                .GroupBy(x => x.BatteryOrderNo)
                .Select(g => g
                    .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                    .First())
                .Select(x => new BatteryViewModel
                {
                    SerialNo = x.BatteryOrderNo ?? 0,
                    BatteryNo = x.BatteryNo,
                    Capacity = x.BatteryCapacity,
                    BatteryMake = x.BatteryMake,
                    ChemicalType = x.BatteryChemical
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            // Chargers
            vehicleInfo.VehicleDetails.Chargers = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ChargerNo))
                .GroupBy(x => x.ChargerOrderNo)
                .Select(g => g
                    .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                    .First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ChargerOrderNo ?? 0,
                    ComponentNo = x.ChargerNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            // Controllers
            vehicleInfo.VehicleDetails.Controllers = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ControllerNo))
                .GroupBy(x => x.ControllerOrderNo)
                .Select(g => g
                    .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                    .First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ControllerOrderNo ?? 0,
                    ComponentNo = x.ControllerNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            // Motors
            vehicleInfo.VehicleDetails.Motors = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.MotorNo))
                .GroupBy(x => x.MotorOrderNo)
                .Select(g => g
                    .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                    .First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.MotorOrderNo ?? 0,
                    ComponentNo = x.MotorNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            // Converters
            vehicleInfo.VehicleDetails.Converters = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ConverterNo))
                .GroupBy(x => x.ConverterOrderNo)
                .Select(g => g
                    .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                    .First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ConverterOrderNo ?? 0,
                    ComponentNo = x.ConverterNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            return vehicleInfo;
        }

        /// <summary>
        /// 01.01.2027 Vehicle Info Update save. Only a slot whose number really changed is written (before, every save
        /// stamped every slot, so "which battery was changed last" could not be known); each change goes to
        /// dbo.ChassisComponentLog and the job card / estimate then show that slot (e.g. Battery 3 replaced last).
        /// Insurance: the newest sale bill detail (same record as the VDN form) or, without a DMS sale bill,
        /// dbo.ChassisInsurance. Reg No: ChassisDetails + the newest sale bill detail.
        /// </summary>
        public async Task UpdateVehicleInfo(UpdateVehicleInfoViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model?.ChassisNo)) return;
            model.ChassisNo = model.ChassisNo.Trim();
            const string who = "Admin";
            var chassis = await _context.ChassisDetails.FirstOrDefaultAsync(x => x.ChassisNo == model.ChassisNo);
            var saleBill = await (from d in _context.VehicleSaleBillDetails
                                  join h in _context.VehicleSaleBillHeaders on d.VehicleSaleBillId equals h.Id
                                  where d.ChassisNo == model.ChassisNo && !h.IsDeleted
                                  orderby (d.UpdatedDate ?? d.CreatedDate) descending, d.Id descending
                                  select d).FirstOrDefaultAsync();
            var orderRows = new Dictionary<int, ChassisBatteryDetail>();
            var chassisRows = await _context.ChassisBatteryDetails.Where(x => x.ChassisNo == model.ChassisNo).ToListAsync();
            var changes = new List<(string Type, int Slot, string? Old, string? New)>();
            static bool Same(string? a, string? b) => DMS_BAPL_Data.Helpers.VehicleMasterHelper.Norm(a) == DMS_BAPL_Data.Helpers.VehicleMasterHelper.Norm(b);
            static bool SameText(string? a, string? b) => (a ?? "").Trim() == (b ?? "").Trim();

            // Batteries
            foreach (var battery in model.Batteries.Where(x => !string.IsNullOrWhiteSpace(x.BatteryNo)))
            {
                var cur = DMS_BAPL_Data.Helpers.VehicleMasterHelper.Slots(chassisRows, x => x.BatteryNo, x => x.BatteryOrderNo);
                cur.TryGetValue(battery.OrderNo, out var curRow);
                bool noChanged = !Same(curRow?.BatteryNo, battery.BatteryNo);
                bool infoChanged = curRow == null || !SameText(curRow.BatteryCapacity, battery.BatteryCapacity)
                    || !SameText(curRow.BatteryChemical, battery.BatteryChemical) || !SameText(curRow.BatteryMake, battery.BatteryMake);
                if (!noChanged && !infoChanged) continue;

                var row = await GetOrCreateOrderRow(model.ChassisNo, battery.OrderNo, chassisRows, orderRows);
                row.BatteryOrderNo = battery.OrderNo;
                row.BatteryNo = battery.BatteryNo!.Trim();
                row.BatteryCapacity = battery.BatteryCapacity;
                row.BatteryChemical = battery.BatteryChemical;
                row.BatteryMake = battery.BatteryMake;
                row.UpdatedDate = DateTime.Now;
                row.UpdatedBy = who;
                if (noChanged) changes.Add((DMS_BAPL_Data.Helpers.VehicleMasterHelper.Battery, battery.OrderNo, curRow?.BatteryNo, battery.BatteryNo));
                if (battery.OrderNo == 1 && saleBill != null)
                {
                    saleBill.Battery = battery.BatteryNo;
                    saleBill.BatteryCapacity = battery.BatteryCapacity;
                    saleBill.BatteryChemical = battery.BatteryChemical;
                    saleBill.BatteryMake = battery.BatteryMake;
                }
            }

            // Motors / chargers / controllers / converters - same rule: only a changed slot is written and logged
            async Task PutAsync(List<ComponentUpdateViewModel> items, string type,
                Func<ChassisBatteryDetail, string?> get, Action<ChassisBatteryDetail, string> set,
                Func<ChassisBatteryDetail, int?> slot, Action<ChassisBatteryDetail, int> setSlot, Action<string>? saleBillSlot1)
            {
                foreach (var item in items.Where(x => !string.IsNullOrWhiteSpace(x.ComponentNo)))
                {
                    var old = DMS_BAPL_Data.Helpers.VehicleMasterHelper.SlotValue(chassisRows, get, slot, item.OrderNo);
                    if (Same(old, item.ComponentNo)) continue;
                    var row = await GetOrCreateOrderRow(model.ChassisNo, item.OrderNo, chassisRows, orderRows);
                    setSlot(row, item.OrderNo);
                    set(row, item.ComponentNo!.Trim());
                    row.UpdatedDate = DateTime.Now;
                    row.UpdatedBy = who;
                    changes.Add((type, item.OrderNo, old, item.ComponentNo));
                    if (item.OrderNo == 1) saleBillSlot1?.Invoke(item.ComponentNo!.Trim());
                }
            }
            await PutAsync(model.Motors, DMS_BAPL_Data.Helpers.VehicleMasterHelper.Motor, x => x.MotorNo, (x, v) => x.MotorNo = v,
                x => x.MotorOrderNo, (x, n) => x.MotorOrderNo = n, null);
            await PutAsync(model.Chargers, DMS_BAPL_Data.Helpers.VehicleMasterHelper.Charger, x => x.ChargerNo, (x, v) => x.ChargerNo = v,
                x => x.ChargerOrderNo, (x, n) => x.ChargerOrderNo = n, v => { if (saleBill != null) saleBill.ChargerNo = v; });
            await PutAsync(model.Controllers, DMS_BAPL_Data.Helpers.VehicleMasterHelper.Controller, x => x.ControllerNo, (x, v) => x.ControllerNo = v,
                x => x.ControllerOrderNo, (x, n) => x.ControllerOrderNo = n, v => { if (saleBill != null) saleBill.ControllerNo = v; });
            // 31.12.2026 converter slot was written into ControllerOrderNo (converter slot lost) - fixed
            await PutAsync(model.Converters, DMS_BAPL_Data.Helpers.VehicleMasterHelper.Converter, x => x.ConverterNo, (x, v) => x.ConverterNo = v,
                x => x.ConverterOrderNo, (x, n) => x.ConverterOrderNo = n, v => { if (saleBill != null) saleBill.ConvertorNo = v; });

            // Reg No: chassis master + sale bill detail (empty never clears it)
            var regNo = string.IsNullOrWhiteSpace(model.RegNo) ? null : model.RegNo.Trim();
            if (regNo != null && chassis != null && !Same(chassis.RegNo, regNo))
            {
                chassis.RegNo = regNo;
                chassis.UpdatedDate = DateTime.Now;
                chassis.UpdatedBy = who;
            }
            if (regNo != null && saleBill != null && !Same(saleBill.RegNo, regNo))
            {
                saleBill.RegNo = regNo;
                saleBill.UpdatedDate = DateTime.Now;
                saleBill.UpdatedBy = who;
            }

            // Insurance (same record the VDN form writes)
            await DMS_BAPL_Data.Helpers.VehicleMasterHelper.SaveInsuranceAsync(_context, model.ChassisNo,
                string.IsNullOrWhiteSpace(model.InsuranceNo) ? null : model.InsuranceNo.Trim(),
                model.InsuranceStartDate, model.InsuranceExpiryDate, model.InsuranceCompany, who);

            if (!string.IsNullOrWhiteSpace(model.CustomerAltMobile))
            {
                int? ledgerId = chassis?.LedgerId;

                if (ledgerId.HasValue)
                {
                    var ledger = await _context.LedgerMasters
                        .FirstOrDefaultAsync(x => x.Id == ledgerId.Value);

                    if (ledger != null)
                    {
                        ledger.AlternateMobileNo = model.CustomerAltMobile;

                        ledger.UpdatedDate = DateTime.Now;
                        ledger.UpdatedBy = who;
                    }
                }
            }
            await _context.SaveChangesAsync();

            foreach (var c in changes)
                await DMS_BAPL_Data.Helpers.VehicleMasterHelper.LogChangeAsync(_context, model.ChassisNo, c.Type, c.Slot, c.Old, c.New, who, "VehicleInfo");
        }

        private async Task<ChassisBatteryDetail> GetOrCreateOrderRow(
    string chassisNo,
    int orderNo,
    List<ChassisBatteryDetail> chassisRows,
    Dictionary<int, ChassisBatteryDetail> orderRows)
        {
            if (orderRows.TryGetValue(orderNo, out var existingRow))
                return existingRow;

            existingRow = chassisRows
                .Where(x =>
                    x.BatteryOrderNo == orderNo ||
                    x.MotorOrderNo == orderNo ||
                    x.ChargerOrderNo == orderNo ||
                    x.ControllerOrderNo == orderNo ||
                    x.ConverterOrderNo == orderNo)
                .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                .FirstOrDefault();

            if (existingRow != null)
            {
                orderRows[orderNo] = existingRow;
                return existingRow;
            }

            var latest = chassisRows
                .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                .FirstOrDefault();

            var newRow = new ChassisBatteryDetail
            {
                ChassisNo = chassisNo,

                BatteryOrderNo = latest?.BatteryOrderNo,
                BatteryNo = latest?.BatteryNo,
                BatteryCapacity = latest?.BatteryCapacity,
                BatteryChemical = latest?.BatteryChemical,
                BatteryMake = latest?.BatteryMake,

                MotorOrderNo = latest?.MotorOrderNo,
                MotorNo = latest?.MotorNo,

                ChargerOrderNo = latest?.ChargerOrderNo,
                ChargerNo = latest?.ChargerNo,

                ControllerOrderNo = latest?.ControllerOrderNo,
                ControllerNo = latest?.ControllerNo,

                ConverterOrderNo = latest?.ConverterOrderNo,
                ConverterNo = latest?.ConverterNo,

                CreatedDate = DateTime.Now,
                CreatedBy = "Admin"
            };

            _context.ChassisBatteryDetails.Add(newRow);

            chassisRows.Add(newRow);
            orderRows[orderNo] = newRow;

            return newRow;
        }
    }
}
