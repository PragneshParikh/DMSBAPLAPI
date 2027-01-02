using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Drawing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.RepoBillingRepo
{
    public partial class RepoBillingRepo : IRepoBillingRepo
    {

        private readonly BapldmsvadContext _context;

        private static string ToRoman(int number)
        {
            return number switch
            {
                1 => "I",
                2 => "II",
                3 => "III",
                4 => "IV",
                5 => "V",
                6 => "VI",
                7 => "VII",
                8 => "VIII",
                9 => "IX",
                10 => "X",
                _ => string.Empty
            };
        }

        private static JsonResult CreateEmptyRepoBillingResult() =>
            new(new
            {
                DealerDetails = new List<DealerInfoViewModel>(),
                PartyDetails = new List<PartyDetailsViewModel>(),
                VehicleDetails = (VehicleDetailsViewModel)null
            });

        public RepoBillingRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        // ------------------------------------------------------------------------------------------------------------
        // 01.01.2027 Vehicle Info Update / Repo Billing find every vehicle the job card finds:
        //  - a dealer also opens a vehicle sold by another dealer when his dealership serviced it (DMS job card or
        //    dbo.ServicehistoryNewDMS), as on the job card;
        //  - a vehicle known only from service history (dbo.ServicehistoryNewDMS: old DMS / JobCardScanner) is shown
        //    from its latest service record;
        //  - insurance = newest sale bill detail (VDN form) or dbo.ChassisInsurance; the slot changed last per
        //    component type is returned (LatestBatterySlot ...), the one the job card shows.
        // ------------------------------------------------------------------------------------------------------------
        private sealed class ShLatestRow
        {
            public string? DealerCode { get; set; }
            public string? CompName { get; set; }
            public string? Location { get; set; }
            public string? Model { get; set; }
            public string? RegNo { get; set; }
            public string? EngineNo { get; set; }
            public string? ChassisNo { get; set; }
            public string? BatterySerialNo1 { get; set; }
            public string? PartyName { get; set; }
            public string? MobileNumber { get; set; }
            public DateTime? SaleDate { get; set; }
        }

        private async Task<bool> ServicedByDealerAsync(string chassisNo, string[] dealerCodes)
        {
            var ch = chassisNo.Trim();
            if (await _context.JobCardHeaders.AsNoTracking().AnyAsync(j => j.Chassisno == ch && j.DealerCode != null && dealerCodes.Contains(j.DealerCode)))
                return true;
            try
            {
                var json = System.Text.Json.JsonSerializer.Serialize(dealerCodes);
                var n = await _context.Database.SqlQuery<int>($@"
                    SELECT COUNT(1) AS Value FROM dbo.ServicehistoryNewDMS s
                    WHERE s.ChassisNo = {ch} AND s.DealerCode IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({json}))").FirstOrDefaultAsync();
                return n > 0;
            }
            catch { return false; }
        }

        private async Task ApplyLiveMasterAsync(VehicleDetailsViewModel? vehicle)
        {
            if (vehicle == null || string.IsNullOrWhiteSpace(vehicle.ChassisNo)) return;
            var key = DMS_BAPL_Data.Helpers.VehicleMasterHelper.Key(vehicle.ChassisNo);
            var ins = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetInsuranceAsync(_context, new[] { vehicle.ChassisNo });
            if (ins.TryGetValue(key, out var i))
            {
                vehicle.PolicyNo = i.InsNo ?? string.Empty;
                vehicle.InsuranceDate = i.InsStartDate;
                vehicle.PolicyExpiryDate = i.InsExpDate;
                vehicle.InsuranceCompanyId = i.InsuranceLedgerId;
                vehicle.InsuranceCompany = i.InsuranceCompany ?? string.Empty;
            }
            var comp = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetLiveComponentsAsync(_context, new[] { vehicle.ChassisNo });
            if (comp.TryGetValue(key, out var c))
            {
                vehicle.LatestBatterySlot = c.BatterySlot;
                vehicle.LatestMotorSlot = c.MotorSlot;
                vehicle.LatestChargerSlot = c.ChargerSlot;
                vehicle.LatestControllerSlot = c.ControllerSlot;
                vehicle.LatestConverterSlot = c.ConverterSlot;
            }
        }

        private static VehicleDetailsViewModel? VehicleOf(JsonResult r) =>
            r.Value?.GetType().GetProperty("VehicleDetails")?.GetValue(r.Value) as VehicleDetailsViewModel;

        public async Task<JsonResult> GetRepoBillingByChassis(
            string chassis,
            string regNo,
            IReadOnlyCollection<string>? dealerCodes)
        {
            var result = await GetRepoBillingByChassisCore(chassis, regNo, dealerCodes);
            var vehicle = VehicleOf(result);
            if (vehicle == null)
            {
                result = await GetFromServiceHistoryAsync(chassis, regNo, dealerCodes) ?? result;
                vehicle = VehicleOf(result);
            }
            await ApplyLiveMasterAsync(vehicle);
            return result;
        }

        private async Task<JsonResult?> GetFromServiceHistoryAsync(string? chassis, string? regNo, IReadOnlyCollection<string>? dealerCodes)
        {
            var ch = string.Equals(chassis?.Trim(), "null", StringComparison.OrdinalIgnoreCase) ? null : chassis?.Trim();
            var rg = string.Equals(regNo?.Trim(), "null", StringComparison.OrdinalIgnoreCase) ? null : regNo?.Trim();
            if (string.IsNullOrWhiteSpace(ch) && string.IsNullOrWhiteSpace(rg)) return null;
            ch = string.IsNullOrWhiteSpace(ch) ? null : ch;
            var rgNorm = string.IsNullOrWhiteSpace(rg) ? null : rg.Replace(" ", "").Replace("-", "").ToUpper();
            var codes = dealerCodes?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct().ToArray();
            var codesJson = codes == null ? null : System.Text.Json.JsonSerializer.Serialize(codes);
            try
            {
                var row = await _context.Database.SqlQuery<ShLatestRow>($@"
                    SELECT TOP 1 s.DealerCode, s.CompName, s.Location, s.Model, s.RegNo, s.EngineNo,
                           UPPER(LTRIM(RTRIM(s.ChassisNo))) AS ChassisNo, s.BatterySerialNo1, s.PartyName, s.MobileNumber,
                           CAST(s.SaleDate AS datetime2) AS SaleDate
                    FROM dbo.ServicehistoryNewDMS s
                    WHERE s.ChassisNo IS NOT NULL
                      AND ( ({ch} IS NOT NULL AND s.ChassisNo = {ch})
                         OR ({rgNorm} IS NOT NULL AND REPLACE(REPLACE(s.RegNo, ' ', ''), '-', '') = {rgNorm}) )
                      AND ({codesJson} IS NULL OR s.DealerCode IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({codesJson})))
                    ORDER BY s.JobDate DESC, s.Id DESC").FirstOrDefaultAsync();
                if (row == null || string.IsNullOrWhiteSpace(row.ChassisNo)) return null;

                var vehicle = new VehicleDetailsViewModel
                {
                    ChassisNo = row.ChassisNo!,
                    RegNo = row.RegNo ?? string.Empty,
                    EngineNo = row.EngineNo ?? string.Empty,
                    SaleDate = row.SaleDate,
                    ItemCode = string.Empty,
                    ModelName = row.Model ?? string.Empty,
                    ColorName = string.Empty,
                    PolicyNo = string.Empty,
                    InsuranceCompany = string.Empty,
                    FuelType = string.Empty,
                    OwnershipType = string.Empty
                };
                var rows = await _context.ChassisBatteryDetails.AsNoTracking().Where(x => x.ChassisNo == vehicle.ChassisNo).ToListAsync();
                FillComponents(vehicle, rows);
                if (vehicle.Batteries.Count == 0 && !string.IsNullOrWhiteSpace(row.BatterySerialNo1))
                    vehicle.Batteries.Add(new BatteryViewModel { SerialNo = 1, BatteryNo = row.BatterySerialNo1 });

                return new JsonResult(new
                {
                    DealerDetails = new List<DealerInfoViewModel>
                    {
                        new DealerInfoViewModel { DealerCode = row.DealerCode ?? string.Empty, DealerName = row.CompName ?? string.Empty,
                            DealerLocation = row.Location ?? string.Empty, DealerEmail = string.Empty, MobileNo = string.Empty, Email = string.Empty,
                            Address = string.Empty, DealerCity = string.Empty, DealerState = string.Empty, DealerOrder = ToRoman(1) }
                    },
                    PartyDetails = string.IsNullOrWhiteSpace(row.PartyName) ? new List<PartyDetailsViewModel>() : new List<PartyDetailsViewModel>
                    {
                        new PartyDetailsViewModel { PartyName = row.PartyName!, PartyMobile = row.MobileNumber ?? string.Empty, PartyAltMobile = string.Empty,
                            Address1 = string.Empty, Address2 = string.Empty, OwnerOrder = ToRoman(1) }
                    },
                    VehicleDetails = vehicle
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Repo billing - service history fallback skipped: {ex.Message}");
                return null;
            }
        }

        private static void FillComponents(VehicleDetailsViewModel vehicleDetails, List<ChassisBatteryDetail> batteryDetails)
        {
            vehicleDetails.Batteries = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.BatteryNo))
                .GroupBy(x => x.BatteryOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).ThenByDescending(x => x.Id).First())
                .Select(x => new BatteryViewModel { SerialNo = x.BatteryOrderNo ?? 0, BatteryNo = x.BatteryNo, Capacity = x.BatteryCapacity, BatteryMake = x.BatteryMake, ChemicalType = x.BatteryChemical })
                .OrderBy(x => x.SerialNo).ToList();
            List<ComponentViewModel> Map(Func<ChassisBatteryDetail, string?> val, Func<ChassisBatteryDetail, int?> slot) => batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(val(x)))
                .GroupBy(slot)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).ThenByDescending(x => x.Id).First())
                .Select(x => new ComponentViewModel { SerialNo = slot(x) ?? 0, ComponentNo = val(x)! })
                .OrderBy(x => x.SerialNo).ToList();
            vehicleDetails.Chargers = Map(x => x.ChargerNo, x => x.ChargerOrderNo);
            vehicleDetails.Controllers = Map(x => x.ControllerNo, x => x.ControllerOrderNo);
            vehicleDetails.Motors = Map(x => x.MotorNo, x => x.MotorOrderNo);
            vehicleDetails.Converters = Map(x => x.ConverterNo, x => x.ConverterOrderNo);
        }

        private async Task<JsonResult> GetRepoBillingByChassisCore(
            string chassis,
            string regNo,
            IReadOnlyCollection<string>? dealerCodes)
        {
            if (string.Equals(chassis?.Trim(), "null", StringComparison.OrdinalIgnoreCase))
                chassis = string.Empty;
            if (string.Equals(regNo?.Trim(), "null", StringComparison.OrdinalIgnoreCase))
                regNo = string.Empty;

            var normalizedDealerCodes = dealerCodes?
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (dealerCodes != null && normalizedDealerCodes?.Length == 0)
                return CreateEmptyRepoBillingResult();
            var normalizedRegNo = (regNo ?? string.Empty).Trim().ToUpper();

            // 1. Fetch the base vehicle registration and current dealer/party info
            var baseVehicleQuery = (
                from cd in _context.ChassisDetails

                join vd in _context.VehicleSaleBillDetails
                    on cd.ChassisNo equals vd.ChassisNo into vdJoin
                from vd in vdJoin.DefaultIfEmpty()

                join di in _context.DealerMasters
                    on cd.DealerId equals di.Dealercode into DealerInfo
                from di in DealerInfo.DefaultIfEmpty()

                join locdealer in _context.LocationMasters
                    on cd.LocationCode equals locdealer.Loccode into DlrLocInfo
                from locdealer in DlrLocInfo.DefaultIfEmpty()

                join ld in _context.LedgerMasters
                    on cd.LedgerId equals ld.Id into ldJoin
                from ld in ldJoin.DefaultIfEmpty()

                join ic in _context.LedgerMasters
                    on vd.InsuranceLedgerId equals ic.Id into icJoin
                from ic in icJoin.DefaultIfEmpty()

                where ((!string.IsNullOrWhiteSpace(chassis) && cd.ChassisNo == chassis) ||
                       (!string.IsNullOrWhiteSpace(regNo) &&
                           ((cd.RegNo != null && cd.RegNo.Trim().ToUpper() == normalizedRegNo) ||
                            (vd != null && vd.RegNo != null && vd.RegNo.Trim().ToUpper() == normalizedRegNo))))

                select new
                {
                    DealerId = cd.DealerId,
                    ChassisNo = cd.ChassisNo,
                    CurrentDealer = di != null ? new DealerInfoViewModel
                    {
                        DealerCode = di.Dealercode,
                        DealerName = di.Compname,
                        DealerEmail = di.Email,
                        DealerLocation = locdealer != null ? locdealer.Locname : string.Empty,
                        MobileNo = di.Mobile,
                        Address = di.Adress1,
                        Email = di.Email,
                        DealerState = di.State,
                        DealerCity = di.City
                    } : null,
                    CurrentParty = ld != null ? new PartyDetailsViewModel
                    {
                        LedgerId = ld.Id,
                        PartyName = ld.LedgerName ?? string.Empty,
                        PartyMobile = ld.MobileNumber ?? string.Empty,
                        PartyAltMobile = ld.AlternateMobileNo ?? string.Empty,
                        Address1 = ld.Address ?? string.Empty,
                        Address2 = ld.Address2 ?? string.Empty,
                        City = ld.CityNavigation != null ? ld.CityNavigation.CityName : null,
                        State = ld.StateNavigation != null ? ld.StateNavigation.StateName : null,
                        Pin = ld.Pin,
                        Email = ld.EMail,
                    } : null,
                    VehicleDetailsRaw = new VehicleDetailsViewModel
                    {
                        ChassisNo = cd.ChassisNo,
                        RegNo = vd != null && !string.IsNullOrWhiteSpace(vd.RegNo)
                            ? vd.RegNo
                            : cd.RegNo ?? string.Empty,
                        SaleDate = cd.SaleDate,
                        ItemCode = cd.ItemCode,
                        ModelName = vd != null ? vd.ModelName : string.Empty,
                        ColorName = vd != null ? vd.Colour : string.Empty,
                        InsuranceDate = vd != null ? vd.InsStartDate : null,
                        PolicyNo = vd != null ? vd.InsNo : string.Empty,
                        PolicyExpiryDate = vd != null ? vd.InsExpDate : null,
                        InsuranceCompanyId = vd != null ? vd.InsuranceLedgerId : null,
                        InsuranceCompany = ic != null ? ic.LedgerName : string.Empty
                    }
                })
                .AsNoTracking();

            var unscopedVehicleQuery = baseVehicleQuery;
            if (normalizedDealerCodes != null)
                baseVehicleQuery = baseVehicleQuery.Where(x => normalizedDealerCodes.Contains(x.DealerId));

            var baseVehicle = await baseVehicleQuery.FirstOrDefaultAsync();
            // 01.01.2027 sold by another dealer but serviced by this dealership: open it too (as the job card does)
            if (baseVehicle == null && normalizedDealerCodes != null)
            {
                var other = await unscopedVehicleQuery.FirstOrDefaultAsync();
                if (other != null && await ServicedByDealerAsync(other.ChassisNo, normalizedDealerCodes))
                {
                    baseVehicle = other;
                    normalizedDealerCodes = null;
                }
            }

            if (baseVehicle == null)
            {
                var normalizedChassis = (chassis ?? string.Empty).Trim().ToUpper();
                if (normalizedChassis.Length == 0 && normalizedRegNo.Length > 0)
                {
                    var historicalChassisQuery =
                        from sale in _context.DmsVehicleSales.AsNoTracking()
                        join history in _context.JobCardServiceHistories.AsNoTracking()
                            on sale.ChassisNo!.Trim().ToUpper() equals history.ChassisNo.Trim().ToUpper()
                        where sale.ChassisNo != null
                            && history.RegNo != null
                            && history.RegNo.Trim().ToUpper() == normalizedRegNo
                        select new { sale.ChassisNo, sale.DealerCode, sale.InvoiceDate, sale.Id };

                    if (normalizedDealerCodes != null)
                        historicalChassisQuery = historicalChassisQuery.Where(x =>
                            x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode.Trim()));

                    normalizedChassis = await historicalChassisQuery
                        .OrderByDescending(x => x.InvoiceDate)
                        .ThenByDescending(x => x.Id)
                        .Select(x => x.ChassisNo!.Trim().ToUpper())
                        .FirstOrDefaultAsync() ?? string.Empty;
                }

                if (normalizedChassis.Length == 0)
                    return CreateEmptyRepoBillingResult();

                var historicalSalesQuery = _context.DmsVehicleSales
                    .AsNoTracking()
                    .Where(x => x.ChassisNo != null && x.ChassisNo.Trim().ToUpper() == normalizedChassis);
                if (normalizedDealerCodes != null)
                    historicalSalesQuery = historicalSalesQuery.Where(x =>
                        x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode.Trim()));

                var historicalSales = await historicalSalesQuery
                    .OrderBy(x => x.InvoiceDate)
                    .ThenBy(x => x.Id)
                    .ToListAsync();

                if (historicalSales.Count > 0)
                    return await GetHistoricalRepoBillingByChassis(normalizedChassis, historicalSales);

                return CreateEmptyRepoBillingResult();
            }

            var historicalSalesQueryForVehicle = _context.DmsVehicleSales
                .AsNoTracking()
                .Where(x => x.ChassisNo != null &&
                    x.ChassisNo.Trim().ToUpper() == baseVehicle.ChassisNo.Trim().ToUpper());
            if (normalizedDealerCodes != null)
                historicalSalesQueryForVehicle = historicalSalesQueryForVehicle.Where(x =>
                    x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode.Trim()));

            var historicalSalesForVehicle = await historicalSalesQueryForVehicle
                .OrderBy(x => x.InvoiceDate)
                .ThenBy(x => x.Id)
                .ToListAsync();

            var latestHistoricalSale = historicalSalesForVehicle.LastOrDefault();
            if (latestHistoricalSale != null)
            {
                var vehicle = baseVehicle.VehicleDetailsRaw;
                vehicle.SaleDate ??= latestHistoricalSale.InvoiceDate;
                if (string.IsNullOrWhiteSpace(vehicle.ModelName))
                    vehicle.ModelName = latestHistoricalSale.ItemModel ?? latestHistoricalSale.OEMModel ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.ColorName))
                    vehicle.ColorName = latestHistoricalSale.ColorCode ?? string.Empty;
                if (string.IsNullOrWhiteSpace(vehicle.RegNo))
                {
                    vehicle.RegNo = await _context.JobCardServiceHistories
                        .AsNoTracking()
                        .Where(x => x.ChassisNo != null &&
                            x.ChassisNo.Trim().ToUpper() == baseVehicle.ChassisNo.Trim().ToUpper() &&
                            !string.IsNullOrWhiteSpace(x.RegNo))
                        .Select(x => x.RegNo)
                        .FirstOrDefaultAsync() ?? string.Empty;
                }
            }

            // History
            var historyQuery = _context.ChassisDetailsD2dhistories
                .AsNoTracking()
                .Where(x => x.ChassisNo == baseVehicle.ChassisNo);
            if (normalizedDealerCodes != null)
                historyQuery = historyQuery.Where(x =>
                    x.DealerCode != null && normalizedDealerCodes.Contains(x.DealerCode));

            var historyRecords = await (
                from h in historyQuery

                join di in _context.DealerMasters
                    on h.DealerCode equals di.Dealercode into DealerInfo
                from di in DealerInfo.DefaultIfEmpty()

                join locdealer in _context.LocationMasters
                    on h.LocationCode equals locdealer.Loccode into DlrLocInfo
                from locdealer in DlrLocInfo.DefaultIfEmpty()

                join ld in _context.LedgerMasters
                    on h.LedgerId equals ld.Id into ldJoin
                from ld in ldJoin.DefaultIfEmpty()

                orderby h.TransDate

                select new
                {
                    DealerDetails = di != null ? new DealerInfoViewModel
                    {
                        //DealerCode = di.Dealercode,
                        DealerCode = locdealer != null && !string.IsNullOrWhiteSpace(locdealer.Dealercode)
                        ? locdealer.Dealercode : di.Dealercode,
                        DealerName = di.Compname,
                        DealerEmail = di.Email,
                        DealerLocation = locdealer != null ? locdealer.Locname : string.Empty,
                        MobileNo = di.Mobile,
                        Address = di.Adress1,
                        Email = di.Email,
                        DealerState = di.State,
                        DealerCity = di.City
                    } : null,

                    PartyDetails = ld != null ? new PartyDetailsViewModel
                    {
                        PartyName = ld.LedgerName ?? string.Empty,
                        PartyMobile = ld.MobileNumber ?? string.Empty,
                        PartyAltMobile = ld.AlternateMobileNo ?? string.Empty,
                        Address1 = ld.Address ?? string.Empty,
                        Address2 = ld.Address2 ?? string.Empty,
                        City = ld.CityNavigation != null ? ld.CityNavigation.CityName : null,
                        State = ld.StateNavigation != null ? ld.StateNavigation.StateName : null,
                        Pin = ld.Pin,
                        Email = ld.EMail
                    } : null
                })
                .AsNoTracking()
                .ToListAsync();

            var dealerList = new List<DealerInfoViewModel>();
            var partyList = new List<PartyDetailsViewModel>();

            static bool SameParty(PartyDetailsViewModel first, PartyDetailsViewModel second)
            {
                var firstMobile = first.PartyMobile?.Trim();
                var secondMobile = second.PartyMobile?.Trim();
                if (!string.IsNullOrWhiteSpace(firstMobile) && !string.IsNullOrWhiteSpace(secondMobile))
                    return string.Equals(firstMobile, secondMobile, StringComparison.OrdinalIgnoreCase);

                return !string.IsNullOrWhiteSpace(first.PartyName) &&
                    string.Equals(first.PartyName.Trim(), second.PartyName?.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            static string DealerKey(DealerInfoViewModel dealer) =>
                !string.IsNullOrWhiteSpace(dealer.DealerCode)
                    ? $"{dealer.DealerCode.Trim().ToUpperInvariant()}:{dealer.DealerLocation?.Trim().ToUpperInvariant()}"
                    : $"{dealer.DealerName?.Trim().ToUpperInvariant()}:{dealer.DealerLocation?.Trim().ToUpperInvariant()}";

            foreach (var sale in historicalSalesForVehicle)
            {
                if (!string.IsNullOrWhiteSpace(sale.SoldTo))
                {
                    var party = new PartyDetailsViewModel
                    {
                        PartyName = sale.SoldTo,
                        PartyMobile = sale.CusMob ?? string.Empty,
                        PartyAltMobile = string.Empty,
                        Address1 = sale.Address1 ?? string.Empty,
                        Address2 = sale.Address2 ?? string.Empty,
                        City = sale.City,
                        State = sale.State,
                        Pin = sale.Pin,
                        Email = sale.PartyEmail
                    };
                    if (partyList.All(x => !SameParty(x, party)))
                        partyList.Add(party);
                }

                if (!string.IsNullOrWhiteSpace(sale.DealerCode) || !string.IsNullOrWhiteSpace(sale.DealerName))
                {
                    var dealer = new DealerInfoViewModel
                    {
                        DealerCode = sale.DealerCode ?? string.Empty,
                        DealerName = sale.DealerName ?? string.Empty,
                        DealerLocation = sale.Location ?? string.Empty,
                        DealerEmail = string.Empty,
                        MobileNo = string.Empty,
                        Email = string.Empty,
                        Address = string.Empty,
                        DealerCity = sale.LocationCity ?? string.Empty,
                        DealerState = string.Empty
                    };
                    if (dealerList.All(x => DealerKey(x) != DealerKey(dealer)))
                        dealerList.Add(dealer);
                }
            }

            foreach (var history in historyRecords)
            {
                if (history.DealerDetails != null &&
                    dealerList.All(x => DealerKey(x) != DealerKey(history.DealerDetails)))
                    dealerList.Add(history.DealerDetails);

                if (history.PartyDetails != null &&
                    partyList.All(x => !SameParty(x, history.PartyDetails)))
                    partyList.Add(history.PartyDetails);
            }

            if (baseVehicle.CurrentDealer != null)
            {
                var currentDealerKey = DealerKey(baseVehicle.CurrentDealer);
                dealerList.RemoveAll(x => DealerKey(x) == currentDealerKey);
                dealerList.Add(baseVehicle.CurrentDealer);
            }

            if (baseVehicle.CurrentParty != null)
            {
                partyList.RemoveAll(x => SameParty(x, baseVehicle.CurrentParty));
                partyList.Add(baseVehicle.CurrentParty);
            }

            // Assign Owner/Dealer order
            for (int i = 0; i < dealerList.Count; i++)
            {
                dealerList[i].DealerOrder = $"{ToRoman(i + 1)}";
            }

            for (int i = 0; i < partyList.Count; i++)
            {
                partyList[i].OwnerOrder = $"{ToRoman(i + 1)}";
            }

            // Components
            var batteryDetails = await _context.ChassisBatteryDetails
                .AsNoTracking()
                .Where(x => x.ChassisNo == baseVehicle.ChassisNo)
                .ToListAsync();

            var vehicleDetails = baseVehicle.VehicleDetailsRaw;

            vehicleDetails.Batteries = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.BatteryNo))
                .GroupBy(x => x.BatteryOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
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

            vehicleDetails.Chargers = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ChargerNo))
                .GroupBy(x => x.ChargerOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ChargerOrderNo ?? 0,
                    ComponentNo = x.ChargerNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            vehicleDetails.Controllers = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ControllerNo))
                .GroupBy(x => x.ControllerOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ControllerOrderNo ?? 0,
                    ComponentNo = x.ControllerNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            vehicleDetails.Motors = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.MotorNo))
                .GroupBy(x => x.MotorOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.MotorOrderNo ?? 0,
                    ComponentNo = x.MotorNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            vehicleDetails.Converters = batteryDetails
                .Where(x => !string.IsNullOrWhiteSpace(x.ConverterNo))
                .GroupBy(x => x.ConverterOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.ConverterOrderNo ?? 0,
                    ComponentNo = x.ConverterNo
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            return new JsonResult(new
            {
                DealerDetails = dealerList,
                PartyDetails = partyList,
                VehicleDetails = vehicleDetails
            });
        }

        private async Task<JsonResult> GetHistoricalRepoBillingByChassis(
            string chassisNo,
            List<DmsVehicleSale> sales)
        {
            var latestSale = sales[^1];
            var componentRows = await _context.ChassisBatteryDetails
                .AsNoTracking()
                .Where(x => x.ChassisNo == chassisNo)
                .ToListAsync();

            var batteries = componentRows
                .Where(x => !string.IsNullOrWhiteSpace(x.BatteryNo))
                .GroupBy(x => x.BatteryOrderNo)
                .Select(g => g.OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate).First())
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
            if (batteries.Count == 0 && !string.IsNullOrWhiteSpace(latestSale.Battery))
            {
                batteries.Add(new BatteryViewModel
                {
                    SerialNo = 1,
                    BatteryNo = latestSale.Battery,
                    Capacity = latestSale.BatteryCapacity,
                    BatteryMake = latestSale.BatteryMake,
                    ChemicalType = latestSale.BatteryChemical
                });
            }

            var vehicleDetails = new VehicleDetailsViewModel
            {
                ChassisNo = chassisNo,
                RegNo = await _context.JobCardServiceHistories
                    .AsNoTracking()
                    .Where(x => x.ChassisNo != null && x.ChassisNo.Trim().ToUpper() == chassisNo && x.RegNo != null)
                    .Select(x => x.RegNo)
                    .FirstOrDefaultAsync() ?? string.Empty,
                EngineNo = string.Empty,
                SaleDate = latestSale.InvoiceDate,
                ItemCode = string.Empty,
                ModelName = latestSale.ItemModel ?? latestSale.OEMModel ?? string.Empty,
                ColorName = latestSale.ColorCode ?? string.Empty,
                InsuranceDate = null,
                PolicyNo = string.Empty,
                PolicyExpiryDate = null,
                InsuranceCompany = string.Empty,
                InsuranceCompanyId = null,
                FuelType = string.Empty,
                EngineHealthSubscriptionDate = null,
                MonthlySubsidyDate = null,
                OwnershipType = string.Empty,
                Batteries = batteries,
                Chargers = MapHistoricalComponents(
                    componentRows
                        .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                        .Select(x => (x.ChargerOrderNo, x.ChargerNo)),
                    latestSale.ChargerNo),
                Converters = MapHistoricalComponents(
                    componentRows
                        .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                        .Select(x => (x.ConverterOrderNo, x.ConverterNo)),
                    latestSale.Converter),
                Controllers = MapHistoricalComponents(
                    componentRows
                        .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                        .Select(x => (x.ControllerOrderNo, x.ControllerNo)),
                    latestSale.ControllerNo),
                Motors = MapHistoricalComponents(
                    componentRows
                        .OrderByDescending(x => x.UpdatedDate ?? x.CreatedDate)
                        .Select(x => (x.MotorOrderNo, x.MotorNo)),
                    latestSale.MotorNo)
            };

            var dealerDetails = sales
                .Select((sale, index) => new DealerInfoViewModel
                {
                    DealerCode = sale.DealerCode ?? string.Empty,
                    DealerName = sale.DealerName ?? string.Empty,
                    DealerLocation = sale.Location ?? string.Empty,
                    DealerEmail = string.Empty,
                    MobileNo = string.Empty,
                    Email = string.Empty,
                    Address = string.Empty,
                    DealerCity = sale.LocationCity ?? sale.City ?? string.Empty,
                    DealerState = sale.State ?? string.Empty,
                    DealerOrder = ToRoman(index + 1)
                })
                .ToList();

            var partyDetails = sales
                .Select((sale, index) => new PartyDetailsViewModel
                {
                    PartyName = sale.SoldTo ?? string.Empty,
                    PartyMobile = sale.CusMob ?? string.Empty,
                    PartyAltMobile = string.Empty,
                    Address1 = sale.Address1 ?? string.Empty,
                    Address2 = sale.Address2 ?? string.Empty,
                    City = sale.City,
                    State = sale.State,
                    Email = sale.PartyEmail,
                    Pin = sale.Pin,
                    OwnerOrder = ToRoman(index + 1)
                })
                .ToList();

            return new JsonResult(new
            {
                DealerDetails = dealerDetails,
                PartyDetails = partyDetails,
                VehicleDetails = vehicleDetails
            });
        }

        private static List<ComponentViewModel> MapHistoricalComponents(
            IEnumerable<(int? Order, string? Number)> values,
            string? fallback)
        {
            var components = values
                .Where(x => !string.IsNullOrWhiteSpace(x.Number))
                .GroupBy(x => x.Order)
                .Select(g => g.First())
                .Select(x => new ComponentViewModel
                {
                    SerialNo = x.Order ?? 1,
                    ComponentNo = x.Number ?? string.Empty
                })
                .OrderBy(x => x.SerialNo)
                .ToList();

            if (components.Count == 0 && !string.IsNullOrWhiteSpace(fallback))
                components.Add(new ComponentViewModel { SerialNo = 1, ComponentNo = fallback });

            return components;
        }
    }

}

