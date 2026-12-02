using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.ChassisDetailRepo;
using DMS_BAPL_Data.Services.LocationMasterService;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.ChassisDetailsRepo
{
    public partial class ChassisDetailRepo : IChassisDetailRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly ILocationMasterService _locationMasterService;

        public ChassisDetailRepo(BapldmsvadContext context, ILocationMasterService locationMasterService)
        {
            _context = context;
            _locationMasterService = locationMasterService;
        }

        async Task<bool> IChassisDetailRepo.InsertChassis(ChassisDetail chassisDetail)
        {
            try
            {
                var item = await _context.ItemMasters
                        .AsNoTracking()
                        .Where(x => x.Itemcode == chassisDetail.ItemCode)
                        .FirstOrDefaultAsync();

                chassisDetail.ItemName = item.Itemname;

                _context.ChassisDetails
                    .AddAsync(chassisDetail);

                await _context.SaveChangesAsync();

                return true;
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        async Task<List<VehicleStockTransferChassisListViewModel>> IChassisDetailRepo.GetChassisList(string? locationCode)
        {
            try
            {
                var result = await (from cd in _context.ChassisDetails
                                    join im in _context.ItemMasters

                                    on cd.ItemCode equals im.Itemcode into itemInfo
                                    from im in itemInfo.DefaultIfEmpty()

                                    join ld in _context.LotinspectionDetails
                                    on cd.ChassisNo equals ld.ChassisNo
                                    join lh in _context.LotinspectionHeaders
                                    on ld.LotHeaderId equals lh.Id

                                    join cbd in _context.ChassisBatteryDetails.Where(x => x.MotorOrderNo == 1 &&
                                    x.BatteryOrderNo == 1 && x.ChargerOrderNo == 1 && x.ControllerOrderNo == 1 &&
                                    x.ConverterOrderNo == 1) on cd.ChassisNo equals cbd.ChassisNo into ChassisBatteryInfo
                                    from cbd in ChassisBatteryInfo.DefaultIfEmpty()

                                    join vi in _context.VehicleInwards
                                    on cd.ChassisNo equals vi.ChasisNo into VehicleInwardInfo
                                    from vi in VehicleInwardInfo.DefaultIfEmpty()

                                    join clr in _context.ColorMasters
                                    on im.Colorcode equals clr.Colorcode into colourInfo
                                    from clr in colourInfo.DefaultIfEmpty()

                                    where cd.LocationCode == locationCode && cd.SaleDate == null && lh.IsLotInspected == true
                                    select new VehicleStockTransferChassisListViewModel
                                    {
                                        ChassisNo = cd.ChassisNo,
                                        ItemCode = cd.ItemCode,
                                        ModelName = im.Itemname,
                                        Colour = clr.Colorname,
                                        MfgYear = vi.MfgYear,
                                        KeyNo = vi.KeyNo,
                                        BatteryMake = cbd.BatteryMake,
                                        BatteryCapacity = cbd.BatteryCapacity,
                                        BatteryNo = cbd.BatteryNo,
                                        Charger = cbd.ChargerNo,
                                        Convertor = cbd.ConverterNo,
                                        Controller = cbd.ControllerNo,
                                        FameII = vi.Fame2Discount,
                                        MotorNo=cbd.MotorNo,
                                        Rate = vi.Dlrprice
                                    }
                                    ).ToListAsync();
                return result.DistinctBy(i => i.ChassisNo).ToList();
            }
            catch
            {
                throw;
            }
        }

        public async Task<List<ChassisWithRegisterNoViewModel>> GetSoldChassisDetailsList()
        {
            try
            {
                var result = await (
                    from chassis in _context.ChassisDetails
                    join ledger in _context.LedgerMasters
                        on chassis.LedgerId equals ledger.Id into ledgerGroup
                    from ledger in ledgerGroup.DefaultIfEmpty()
                    where chassis.SaleDate.HasValue
                    select new ChassisWithRegisterNoViewModel
                    {
                        CustId = chassis.LedgerId,
                        RegNo = chassis.RegNo,
                        ChassisNo = chassis.ChassisNo,

                        MobileNo = ledger != null ? ledger.MobileNumber : null,
                        PartyName = ledger != null ? ledger.LedgerName : null,
                        PartyState = ledger != null ? ledger.State : null
                    }
                ).ToListAsync();

                return result;
            }
            catch
            {
                throw;
            }
        }

        async Task<bool> IChassisDetailRepo.UpdateNewLedgerForChassis(int ledgerId, string dealerCode, string chassisNo, string userId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var normalizedChassisNo = (chassisNo ?? string.Empty).Trim().ToUpper();
                var chassisDetail = await _context.ChassisDetails
                    .Where(i => i.ChassisNo.Trim().ToUpper() == normalizedChassisNo)
                    .FirstOrDefaultAsync();

                var historicalSale = chassisDetail == null
                    ? await _context.DmsVehicleSales
                        .AsNoTracking()
                        .Where(x => x.ChassisNo != null && x.ChassisNo.Trim().ToUpper() == normalizedChassisNo)
                        .OrderByDescending(x => x.InvoiceDate)
                        .ThenByDescending(x => x.Id)
                        .FirstOrDefaultAsync()
                    : null;

                if (chassisDetail == null && historicalSale == null)
                {
                    await transaction.RollbackAsync();
                    return false;
                }

                var locationDetails = await _locationMasterService.GetDealerPrimaryLocationByAreaId(1, "S1", dealerCode);
                var primaryLocation = locationDetails.FirstOrDefault();
                var locationCode = primaryLocation == null
                    ? null
                    : ((dynamic)primaryLocation).Loccode as string;
                if (string.IsNullOrWhiteSpace(locationCode))
                {
                    locationCode = await _context.LocationMasters
                        .Where(x => x.Dealercode == dealerCode)
                        .OrderBy(x => x.Lineno)
                        .Select(x => x.Loccode)
                        .FirstOrDefaultAsync();
                }

                if (string.IsNullOrWhiteSpace(locationCode))
                    throw new InvalidOperationException($"No active location is configured for dealer {dealerCode}.");

                if (chassisDetail?.LedgerId == ledgerId)
                {
                    await transaction.CommitAsync();
                    return true;
                }

                var now = DateTime.Now;
                if (chassisDetail == null)
                {
                    var modelName = historicalSale!.ItemModel ?? historicalSale.OEMModel ?? string.Empty;
                    var item = await _context.ItemMasters
                        .AsNoTracking()
                        .Where(x => !string.IsNullOrWhiteSpace(modelName) &&
                            (x.Itemname == modelName || x.Oemmodelname == modelName))
                        .Select(x => new { x.Itemcode, x.Itemname, x.Colorcode })
                        .FirstOrDefaultAsync();

                    var chassisRegNo = await _context.JobCardServiceHistories
                        .AsNoTracking()
                        .Where(x => x.ChassisNo != null &&
                            x.ChassisNo.Trim().ToUpper() == normalizedChassisNo &&
                            !string.IsNullOrWhiteSpace(x.RegNo))
                        .Select(x => x.RegNo)
                        .FirstOrDefaultAsync();

                    chassisDetail = new ChassisDetail
                    {
                        LedgerId = null,
                        ChassisNo = historicalSale.ChassisNo!.Trim(),
                        ItemCode = item?.Itemcode ?? string.Empty,
                        ItemName = item?.Itemname ?? modelName,
                        ItemColor = item?.Colorcode ?? historicalSale.ColorCode ?? string.Empty,
                        DealerId = dealerCode,
                        LocationCode = locationCode,
                        SaleDate = historicalSale.InvoiceDate,
                        CreatedBy = userId,
                        CreatedDate = now,
                        UpdatedBy = userId,
                        UpdatedDate = now,
                        RegNo = chassisRegNo
                    };
                    await _context.ChassisDetails.AddAsync(chassisDetail);
                }

                if (chassisDetail.LedgerId.HasValue)
                {
                    await _context.ChassisDetailsD2dhistories.AddAsync(new ChassisDetailsD2dhistory
                    {
                        LedgerId = chassisDetail.LedgerId,
                        ChassisNo = chassisDetail.ChassisNo,
                        ItemCode = chassisDetail.ItemCode,
                        ItemName = chassisDetail.ItemName,
                        ItemColor = chassisDetail.ItemColor,
                        DealerCode = chassisDetail.DealerId,
                        LocationCode = chassisDetail.LocationCode,
                        IssueingDealerCode = null,
                        IssueingDealerLocation = null,
                        SaleDate = chassisDetail.SaleDate ?? now,
                        TransDate = now,
                        CreatedBy = userId,
                        CreatedDate = now,
                        UpdatedBy = chassisDetail.UpdatedBy,
                        UpdatedDate = chassisDetail.UpdatedDate
                    });
                }
                else if (historicalSale != null)
                {
                    var previousLedgerIds = string.IsNullOrWhiteSpace(historicalSale.CusMob)
                        ? new List<int>()
                        : await _context.LedgerMasters
                            .AsNoTracking()
                            .Where(x => x.MobileNumber == historicalSale.CusMob)
                            .Select(x => x.Id)
                            .Distinct()
                            .Take(2)
                            .ToListAsync();

                    await _context.ChassisDetailsD2dhistories.AddAsync(new ChassisDetailsD2dhistory
                    {
                        LedgerId = previousLedgerIds.Count == 1 ? previousLedgerIds[0] : null,
                        ChassisNo = chassisDetail.ChassisNo,
                        ItemCode = chassisDetail.ItemCode,
                        ItemName = chassisDetail.ItemName,
                        ItemColor = chassisDetail.ItemColor,
                        DealerCode = historicalSale.DealerCode ?? dealerCode,
                        LocationCode = historicalSale.LocCode ?? locationCode,
                        IssueingDealerCode = null,
                        IssueingDealerLocation = null,
                        SaleDate = historicalSale.InvoiceDate ?? now,
                        TransDate = now,
                        CreatedBy = userId,
                        CreatedDate = now
                    });
                }

                chassisDetail.LedgerId = ledgerId;
                chassisDetail.DealerId = dealerCode;
                chassisDetail.LocationCode = locationCode;
                chassisDetail.UpdatedBy = userId;
                chassisDetail.UpdatedDate = now;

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

    }
}

