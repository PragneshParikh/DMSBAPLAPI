using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.VehicleStockTransferRepo
{
    public class VehicleStockTransferRepo : IVehicleStockTransferRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly IHttpContextAccessor _httpContext;
        public VehicleStockTransferRepo(BapldmsvadContext context, IHttpContextAccessor httpContext)
        {
            _context = context;
            _httpContext = httpContext;
        }

        public async Task<int> CreateAsync(VehicleStockTransferCreateEditViewModel model)
        {
            var userId = GetUserInfoFromToken.GetUserIdFromToken(_httpContext.HttpContext);
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var header = new VehicleStockTransferHeader
                {
                    TransferNo = model.TransferNo,
                    TransferDate = model.TransferDate,
                    IssuingLocationCode = model.IssuingLocationCode,
                    IssuingStaffCode = model.IssuingStaffCode,
                    ReceivingLocationCode = model.ReceivingLocationCode,
                    ReceivingStaffCode = model.ReceivingStaffCode,
                    Remarks = model.Remarks,
                    DealerCode = model.DealerCode,
                    TransferTotal = model.TransferTotal,
                    CreatedDate = DateTime.Now,
                    CreatedBy = userId
                };

                _context.VehicleStockTransferHeaders.Add(header);
                await _context.SaveChangesAsync();

                foreach (var item in model.VehicleStockTransferDetailsViewModel)
                {
                    var detail = new VehicleStockTransferDetail
                    {
                        TransferHeaderId = header.Id,
                        ChassisNo = item.ChassisNo,
                        ItemCode = item.ItemCode,
                        ItemRate = item.ItemRate,
                        Margin = item.Margin,
                        ItemAmount = item.ItemAmount,
                        FameIi =item.FameII,
                        CreatedBy = userId,
                        CreatedDate = DateTime.Now
                    };

                    _context.VehicleStockTransferDetails.Add(detail);
                }

                await _context.SaveChangesAsync();

                var chassisNosTransferred = model.VehicleStockTransferDetailsViewModel
                                            .Select(x => x.ChassisNo).ToList();
                var chassisDetailsToUpdate = await _context.ChassisDetails
                                              .Where(i => chassisNosTransferred.Contains(i.ChassisNo))
                                              .ToListAsync();
                foreach (var item in chassisDetailsToUpdate)
                {
                    item.LocationCode = model.ReceivingLocationCode;
                    item.UpdatedDate = DateTime.Now;
                    item.UpdatedBy = userId;
                }
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return header.Id;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<List<VehicleStockTransferListVewModel>> GetVehicleStockTransfer(VehicleStockTransferFilterViewModel filter)
        {
            try
            {
                var query = _context.VehicleStockTransferHeaders.OrderByDescending(i => i.CreatedDate).AsQueryable();

                if (filter.FromDate.HasValue)
                {
                    query = query.Where(x => x.TransferDate >= filter.FromDate.Value);
                }

                if (filter.ToDate.HasValue)
                {
                    query = query.Where(x => x.TransferDate < filter.ToDate.Value.Date.AddDays(1));
                }

                if (!string.IsNullOrWhiteSpace(filter.IssuingLocation))
                {
                    query = query.Where(x => x.IssuingLocationCode == filter.IssuingLocation);
                }

                if (!string.IsNullOrWhiteSpace(filter.ReceivingLocation))
                {
                    query = query.Where(x => x.ReceivingLocationCode == filter.ReceivingLocation);
                }

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                {
                    query = query.Where(x => x.DealerCode == filter.DealerCode);
                }

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    var search = filter.Search.Trim().ToLower();
                    query = query.Where(x =>
                        x.TransferNo.ToLower().Contains(search) ||
                        x.IssuingLocationCode.ToLower().Contains(search) ||
                        x.ReceivingLocationCode.ToLower().Contains(search) ||
                        (x.Remarks ?? "").ToLower().Contains(search) ||
                        _context.VehicleStockTransferDetails.Any(d =>
                            d.TransferHeaderId == x.Id &&
                            (d.ChassisNo.ToLower().Contains(search) ||
                             d.ItemCode.ToLower().Contains(search) ||
                             _context.ItemMasters.Any(item =>
                                 item.Itemcode == d.ItemCode &&
                                 item.Itemname.ToLower().Contains(search)))));
                }

                var result = await (
                    from vh in query

                    join loc in _context.LocationMasters
                        on vh.IssuingLocationCode equals loc.Loccode into issueLocInfo
                    from loc in issueLocInfo.DefaultIfEmpty()

                    join rloc in _context.LocationMasters
                        on vh.ReceivingLocationCode equals rloc.Loccode into recLocInfo
                    from rloc in recLocInfo.DefaultIfEmpty()

                    join isEmp in _context.EmployeeMasters
                        on vh.IssuingStaffCode equals isEmp.EmployeeCode into isEmpInfo
                    from isEmp in isEmpInfo.DefaultIfEmpty()

                    join rcEmp in _context.EmployeeMasters
                        on vh.ReceivingStaffCode equals rcEmp.EmployeeCode into rcEmpInfo
                    from rcEmp in rcEmpInfo.DefaultIfEmpty()

                    join td in _context.VehicleStockTransferDetails
                        on vh.Id equals td.TransferHeaderId into detailGroup

                    select new VehicleStockTransferListVewModel
                    {
                        Id = vh.Id,
                        TransferNo = vh.TransferNo,
                        TransferDate = vh.TransferDate,
                        IssuingLocationCode = vh.IssuingLocationCode,
                        IssuingLocationName = loc != null ? loc.Locname : "",
                        ReceivingLocationCode = vh.ReceivingLocationCode,
                        ReceivingLocationName = rloc != null ? rloc.Locname : "",
                        IssuingStaffCode = vh.IssuingStaffCode,
                        IssuingStaffName = isEmp != null ? (isEmp.FirstName + " " + isEmp.LastName) : "",
                        ReceivingStaffCode = vh.ReceivingStaffCode,
                        ReceivingStaffName = rcEmp != null ? (rcEmp.FirstName + " " + rcEmp.LastName) : "",
                        TransferTotal = vh.TransferTotal,
                        Remarks = vh.Remarks,
                        DealerCode = vh.DealerCode,
                        VehicleStockTransferDetailsViewModel =
                                (from d in detailGroup
                                 join cd in _context.ChassisDetails
                                     on d.ChassisNo equals cd.ChassisNo into chassisInfo
                                 from cd in chassisInfo.DefaultIfEmpty()
                                 join cbd in _context.ChassisBatteryDetails.Where(x =>
                                         x.MotorOrderNo == 1 && x.BatteryOrderNo == 1 &&
                                         x.ChargerOrderNo == 1 && x.ControllerOrderNo == 1 &&
                                         x.ConverterOrderNo == 1)
                                     on cd.ChassisNo equals cbd.ChassisNo into batteryInfo
                                 from cbd in batteryInfo.DefaultIfEmpty()
                                 join im in _context.ItemMasters
                                     on d.ItemCode equals im.Itemcode into itemInfo
                                 from im in itemInfo.DefaultIfEmpty()
                                 join clr in _context.ColorMasters
                                     on im.Colorcode equals clr.Colorcode into colourInfo
                                 from clr in colourInfo.DefaultIfEmpty()
                                 from vi in _context.VehicleInwards.Where(x =>
                                         x.ChasisNo == d.ChassisNo && x.DealerCode == vh.DealerCode)
                                     .OrderByDescending(x => x.Id).Take(1).DefaultIfEmpty()
                                 select new VehicleStockTransferDetailsWithChassisViewModel
                                 {
                                     Id = d.Id,
                                     ChassisNo = d.ChassisNo,
                                     ItemCode = d.ItemCode,
                                     ItemRate = d.ItemRate,
                                     ModelName = im != null ? im.Itemname : "",
                                     Colour = clr != null ? clr.Colorname : "",
                                     MfgYear = vi != null ? vi.MfgYear : null,
                                     KeyNo = vi != null ? vi.KeyNo : "",
                                     BatteryMake = cbd != null ? cbd.BatteryMake : "",
                                     BatteryCapacity = cbd != null ? cbd.BatteryCapacity : "",
                                     BatteryNo = cbd != null ? cbd.BatteryNo : "",
                                     Charger = cbd != null ? cbd.ChargerNo : "",
                                     Convertor = cbd != null ? cbd.ConverterNo : "",
                                     Controller = cbd != null ? cbd.ControllerNo : "",
                                     MotorNo = cbd != null ? cbd.MotorNo : "",
                                     FameII = d.FameIi,
                                     Rate = d.ItemRate,
                                     ItemAmount = d.ItemAmount,
                                     Margin = d.Margin
                                 }).ToList()
                    })
                    .ToListAsync();

                return result.DistinctBy(x => x.Id).ToList();
            }
            catch
            {
                throw;
            }
        }


        public async Task<VehicleStockTransferListVewModel> GetVehicleTransferById(int id)
        {
            try
            {
                var result = await (
                    from vh in _context.VehicleStockTransferHeaders
                    where vh.Id == id

                    join loc in _context.LocationMasters
                        on vh.IssuingLocationCode equals loc.Loccode into issueLocInfo
                    from loc in issueLocInfo.DefaultIfEmpty()

                    join rloc in _context.LocationMasters
                        on vh.ReceivingLocationCode equals rloc.Loccode into recLocInfo
                    from rloc in recLocInfo.DefaultIfEmpty()

                    join isEmp in _context.EmployeeMasters
                        on vh.IssuingStaffCode equals isEmp.EmployeeCode into isEmpInfo
                    from isEmp in isEmpInfo.DefaultIfEmpty()

                    join rcEmp in _context.EmployeeMasters
                        on vh.ReceivingStaffCode equals rcEmp.EmployeeCode into rcEmpInfo
                    from rcEmp in rcEmpInfo.DefaultIfEmpty()

                    join td in _context.VehicleStockTransferDetails
                        on vh.Id equals td.TransferHeaderId into detailGroup

                    select new VehicleStockTransferListVewModel
                    {
                        Id = vh.Id,
                        TransferNo = vh.TransferNo,
                        TransferDate = vh.TransferDate,
                        IssuingLocationCode = vh.IssuingLocationCode,
                        IssuingLocationName = loc != null ? loc.Locname : "",
                        ReceivingLocationCode = vh.ReceivingLocationCode,
                        ReceivingLocationName = rloc != null ? rloc.Locname : "",
                        IssuingStaffCode = vh.IssuingStaffCode,
                        IssuingStaffName = isEmp != null ? isEmp.FirstName + " " + isEmp.LastName : "",
                        ReceivingStaffCode = vh.ReceivingStaffCode,
                        ReceivingStaffName = rcEmp != null ? rcEmp.FirstName + " " + rcEmp.LastName : "",
                        TransferTotal = vh.TransferTotal,
                        Remarks = vh.Remarks,
                        DealerCode = vh.DealerCode,
                        VehicleStockTransferDetailsViewModel =
                        (
                            from d in detailGroup
                            join cd in _context.ChassisDetails
                                on d.ChassisNo equals cd.ChassisNo into chassisInfo
                            from cd in chassisInfo.DefaultIfEmpty()

                            join cbd in _context.ChassisBatteryDetails.Where(x => x.MotorOrderNo == 1 &&
                                   x.BatteryOrderNo == 1 && x.ChargerOrderNo == 1 && x.ControllerOrderNo == 1 &&
                                   x.ConverterOrderNo == 1) on cd.ChassisNo equals cbd.ChassisNo into ChassisBatteryInfo
                            from cbd in ChassisBatteryInfo.DefaultIfEmpty()

                            join im in _context.ItemMasters
                                on d.ItemCode equals im.Itemcode into itemInfo
                            from im in itemInfo.DefaultIfEmpty()

                            join clr in _context.ColorMasters
                                on im.Colorcode equals clr.Colorcode into colourInfo
                            from clr in colourInfo.DefaultIfEmpty()

                            from vi in _context.VehicleInwards.Where(x => x.ChasisNo == d.ChassisNo &&
                            x.DealerCode == vh.DealerCode).OrderByDescending(x => x.Id).Take(1).DefaultIfEmpty()

                            select new VehicleStockTransferDetailsWithChassisViewModel
                            {
                                Id = d.Id,
                                ChassisNo = d.ChassisNo,
                                ItemCode = d.ItemCode,
                                ItemRate = d.ItemRate,
                                ModelName = im != null ? im.Itemname : "",
                                Colour = clr != null ? clr.Colorname : "",
                                MfgYear = vi != null ? vi.MfgYear : null,
                                KeyNo = vi != null ? vi.KeyNo : "",
                                BatteryMake = cbd != null ? cbd.BatteryMake : "",
                                BatteryCapacity = cbd != null ? cbd.BatteryCapacity : "",
                                BatteryNo = cbd != null ? cbd.BatteryNo : "",
                                Charger = cbd != null ? cbd.ChargerNo : "",
                                Convertor = cbd != null ? cbd.ConverterNo : "",
                                Controller = cbd != null ? cbd.ControllerNo : "",
                                FameII = d != null ? d.FameIi : 0,
                                Rate = d.ItemRate,
                                MotorNo = cbd != null ? cbd.MotorNo : "",
                                ItemAmount =d.ItemAmount,
                                Margin =d.Margin
                            }

                        ).ToList()
                    }
                ).FirstOrDefaultAsync();

                return result;
            }
            catch
            {
                throw;
            }
        }

        public async Task<List<VehicleStockExcelViewModel>> GetExcelReportData(DateTime? dateFrom, DateTime? dateTo, string? issuingLocation, string? receivingLocation, string? search, string? dealerCode)
        {
            try
            {
                var source = from d in _context.VehicleStockTransferDetails

                            join h in _context.VehicleStockTransferHeaders
                                on d.TransferHeaderId equals h.Id
                            select new { Detail = d, Header = h };

                if (dateFrom.HasValue)
                    source = source.Where(x => x.Header.TransferDate >= dateFrom.Value.Date);
                if (dateTo.HasValue)
                    source = source.Where(x => x.Header.TransferDate < dateTo.Value.Date.AddDays(1));
                if (!string.IsNullOrWhiteSpace(issuingLocation))
                    source = source.Where(x => x.Header.IssuingLocationCode == issuingLocation);
                if (!string.IsNullOrWhiteSpace(receivingLocation))
                    source = source.Where(x => x.Header.ReceivingLocationCode == receivingLocation);
                if (!string.IsNullOrWhiteSpace(dealerCode))
                    source = source.Where(x => x.Header.DealerCode == dealerCode);

                var query = from row in source
                            join issueLoc in _context.LocationMasters
                                on row.Header.IssuingLocationCode equals issueLoc.Loccode into issueLocInfo
                            from issueLoc in issueLocInfo.DefaultIfEmpty()

                            join receiveLoc in _context.LocationMasters
                                on row.Header.ReceivingLocationCode equals receiveLoc.Loccode into receiveLocInfo
                            from receiveLoc in receiveLocInfo.DefaultIfEmpty()

                            join issueEmp in _context.EmployeeMasters
                                on row.Header.IssuingStaffCode equals issueEmp.EmployeeCode into issueEmpInfo
                            from issueEmp in issueEmpInfo.DefaultIfEmpty()

                            join receiveEmp in _context.EmployeeMasters
                                on row.Header.ReceivingStaffCode equals receiveEmp.EmployeeCode into receiveEmpInfo
                            from receiveEmp in receiveEmpInfo.DefaultIfEmpty()

                            join item in _context.ItemMasters
                                on row.Detail.ItemCode equals item.Itemcode into itemInfo
                            from item in itemInfo.DefaultIfEmpty()

                            join clr in _context.ColorMasters
                                on item.Colorcode equals clr.Colorcode into clrInfo
                            from clr in clrInfo.DefaultIfEmpty()

                            join cbd in _context.ChassisBatteryDetails.Where(x =>
                                    x.MotorOrderNo == 1 && x.BatteryOrderNo == 1 &&
                                    x.ChargerOrderNo == 1 && x.ControllerOrderNo == 1 &&
                                    x.ConverterOrderNo == 1)
                                on row.Detail.ChassisNo equals cbd.ChassisNo into batteryInfo
                            from cbd in batteryInfo.DefaultIfEmpty()

                            from vi in _context.VehicleInwards.Where(x =>
                                    x.ChasisNo == row.Detail.ChassisNo &&
                                    x.DealerCode == row.Header.DealerCode)
                                .OrderByDescending(x => x.Id).Take(1).DefaultIfEmpty()

                            select new VehicleStockExcelViewModel
                            {
                                id = row.Header.Id,
                                DealerCode = row.Header.DealerCode,
                                IssuingLocationCode = row.Header.IssuingLocationCode,
                                ReceivingLocationCode = row.Header.ReceivingLocationCode,
                                TransferNo = row.Header.TransferNo,
                                TransferDate = row.Header.TransferDate,
                                TransferTotal = row.Header.TransferTotal,
                                Remarks = row.Header.Remarks,
                                IssuingLocation = issueLoc != null ? issueLoc.Locname : string.Empty,
                                ReceivingLocation = receiveLoc != null ? receiveLoc.Locname : string.Empty,
                                IssuingStaff = issueEmp != null ? issueEmp.FirstName + " " + issueEmp.LastName : string.Empty,
                                ReceivingStaff = receiveEmp != null ? receiveEmp.FirstName + " " + receiveEmp.LastName : string.Empty,
                                ChassisNo = row.Detail.ChassisNo,
                                ItemCode = row.Detail.ItemCode,
                                ModelName = item != null ? item.Itemname : string.Empty,
                                Colour = clr != null ? clr.Colorname : string.Empty,
                                MfgYear = vi != null ? vi.MfgYear : null,
                                KeyNo = vi != null ? vi.KeyNo : string.Empty,
                                MotorNo = cbd != null ? cbd.MotorNo : string.Empty,
                                BatteryMake = cbd != null ? cbd.BatteryMake : string.Empty,
                                BatteryNo = cbd != null ? cbd.BatteryNo : string.Empty,
                                BatteryCapacity = cbd != null ? cbd.BatteryCapacity : string.Empty,
                                Charger = cbd != null ? cbd.ChargerNo : string.Empty,
                                Controller = cbd != null ? cbd.ControllerNo : string.Empty,
                                ItemRate = row.Detail.ItemRate,
                                Margin = row.Detail.Margin,
                                ItemAmount = row.Detail.ItemAmount,
                                FameII = row.Detail.FameIi
                            };

                if (!string.IsNullOrWhiteSpace(search))
                {
                    search = search.Trim().ToLower();

                    query = query.Where(x =>
                        (x.TransferNo ?? "").ToLower().Contains(search) ||
                        (x.ChassisNo ?? "").ToLower().Contains(search) ||
                        (x.ModelName ?? "").ToLower().Contains(search) ||
                        (x.ItemCode ?? "").ToLower().Contains(search) ||
                        (x.DealerCode ?? "").ToLower().Contains(search) ||
                        (x.IssuingLocation ?? "").ToLower().Contains(search) ||
                        (x.ReceivingLocation ?? "").ToLower().Contains(search) ||
                        (x.IssuingStaff ?? "").ToLower().Contains(search) ||
                        (x.ReceivingStaff ?? "").ToLower().Contains(search));
                }

                return await query.ToListAsync();
            }
            catch
            {
                throw;
            }
        }
    }
}
