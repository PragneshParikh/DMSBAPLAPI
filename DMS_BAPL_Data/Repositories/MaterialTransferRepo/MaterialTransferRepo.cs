using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.InkML;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using MailKit.Search;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.MaterialTransferRepo
{
    public partial class MaterialTransferRepo : IMaterialTransferRepo
    {
        private readonly BapldmsvadContext _context;

        public MaterialTransferRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        async Task<object> IMaterialTransferRepo.Get()
        {
            return await _context.MaterialTransfers
                .ToListAsync();
        }

        async Task<string> IMaterialTransferRepo.GetIssueIdAsync()
        {
            try
            {
                var issueId = (await _context.MaterialTransfers
                .MaxAsync(x => (int?)x.Id) ?? 0) + 1;

                return issueId.ToString();
            }
            catch { throw; }
        }

        async Task<int> IMaterialTransferRepo.InsertMaterials(List<MaterialTransferViewModel> materialTransferViewModels)
        {
            try
            {
                var entities = materialTransferViewModels.Select(k => new MaterialTransfer
                {
                    JobId = k.JobId,
                    B2BJobCardId = k.B2BJobCardId,
                    ItemId = k.ItemId,
                    ItemCode = k.ItemCode,     
                    ItemDesc = k.ItemDesc,
                    RackNo = k.RackNo,
                    Bin = k.Bin,
                    Technician = k.Technician,
                    Ffi = k.Ffi,
                    Quantity = k.Quantity,
                    ItemRate = k.ItemRate,
                    SerialNo = k.SerialNo,
                    Remarks = k.Remarks,
                    ItemReceived = k.ItemReceived,
                    ValidDays = k.ValidDays,
                    IssueType = k.IssueType,
                    MaterialPrefix = k.MaterialPrefix,
                    MaterialIssueNumber = k.MaterialIssueNumber,
                    DealerCode = k.DealerCode,           
                    DealerLocation = k.B2BJobCardId.HasValue ? k.Location : k.DealerLocation,
                    Mrp = k.Mrp,
                    CreatedBy = k.CreatedBy,
                    CreatedDate = k.CreatedDate,
                    UpdatedBy = k.UpdatedBy,
                    UpdatedDate = k.UpdatedDate
                }).ToList();

                await _context.MaterialTransfers.AddRangeAsync(entities);
                var result = await _context.SaveChangesAsync();

                return result;

            }
            catch { throw; }
        }

        async Task<int> IMaterialTransferRepo.DeleteMaterials(List<int> ids)
        {
            try
            {
                var result = await _context.MaterialTransfers
                    .Where(x => ids.Contains(x.Id))
                    .ExecuteDeleteAsync();

                return result;
            }
            catch { throw; }
        }

        async Task<int> IMaterialTransferRepo.UpdateMaterialDetails(List<MaterialTransferViewModel> materialTransferViewModels)
        {
            try
            {
                var entities = materialTransferViewModels.Select(k => new MaterialTransfer
                {
                    Id = k.Id,
                    ItemId = k.ItemId,
                    ItemCode = k.ItemCode,     
                    ItemDesc = k.ItemDesc,
                    JobId = k.JobId,
                    B2BJobCardId = k.B2BJobCardId,
                    MaterialPrefix = k.MaterialPrefix,
                    MaterialIssueNumber = k.MaterialIssueNumber,
                    RackNo = k.RackNo,
                    Bin = k.Bin,
                    Technician = k.Technician,
                    Ffi = k.Ffi,
                    Quantity = k.Quantity,
                    ItemRate = k.ItemRate,
                    SerialNo = k.SerialNo,
                    Remarks = k.Remarks,
                    ItemReceived = k.ItemReceived,
                    ValidDays = k.ValidDays,
                    IssueType = k.IssueType,
                    DealerCode = k.DealerCode,           
                    DealerLocation = k.B2BJobCardId.HasValue ? k.Location : k.DealerLocation,
                    Mrp = k.Mrp,
                    CreatedBy = k.CreatedBy,
                    CreatedDate = k.CreatedDate,
                    UpdatedBy = k.UpdatedBy,
                    UpdatedDate = k.UpdatedDate
                }).ToList();

                _context.MaterialTransfers.UpdateRange(entities);
                return await _context.SaveChangesAsync();
            }
            catch { throw; }
        }

        //async Task<IEnumerable<object>> IMaterialTransferRepo.GetMeterialByJobId(int jobId)
        //{
        //    try
        //    {
        //        var result = from MT in _context.MaterialTransfers

        //                     join IM in _context.ItemMasters
        //                        on MT.ItemId equals IM.Id

        //                     join JCH in _context.JobCardHeaders
        //                        on MT.JobId equals JCH.Id

        //                     //join HTC in _context.HsnwiseTaxCodes
        //                     //   on IM.Hsncode equals HTC.Hsncode

        //                     join DM in _context.DealerMasters
        //                        on JCH.DealerCode equals DM.Dealercode

        //                     join JCC in _context.JobCardCustomers
        //                         on JCH.Id equals JCC.JobCardHeaderId

        //                     join LM in _context.LedgerMasters
        //                        on JCC.CustomerLedgerId equals LM.Id

        //                     join S in _context.States
        //                         on DM.State equals S.StateName

        //                     let taxType = S.StateId == LM.State ? "S" : "O"

        //                     let taxCode = _context.HsnwiseTaxCodes
        //                     .Where(x => x.Hsncode == IM.Hsncode &&
        //                     x.StateFlag == taxType &&
        //                     x.EffectiveDate <= Convert.ToDateTime(JCH.JobinDate))
        //                     .OrderByDescending(x => x.EffectiveDate)
        //                     .FirstOrDefault()

        //                     let taxes = _context.AggregateTaxCodes
        //                     .Where(x => x.AtaxCode == taxCode.AtaxCode)

        //                     let cgstRate = _context.AggregateTaxCodes
        //                     .Where(x => x.AtaxCode == taxCode.AtaxCode &&
        //                     x.TaxCode.StartsWith("CGST"))
        //                     .Sum(x => (decimal?)x.TaxRate) ?? 0

        //                     let sgstRate = _context.AggregateTaxCodes
        //                         .Where(x => x.AtaxCode == taxCode.AtaxCode &&
        //                                     x.TaxCode.StartsWith("SGST"))
        //                         .Sum(x => (decimal?)x.TaxRate) ?? 0

        //                     let igstRate = _context.AggregateTaxCodes
        //                         .Where(x => x.AtaxCode == taxCode.AtaxCode &&
        //                                     x.TaxCode.StartsWith("IGST"))
        //                         .Sum(x => (decimal?)x.TaxRate) ?? 0

        //                     join HTC in _context.HsnwiseTaxCodes
        //                     on new
        //                     {
        //                         HsnCode = IM.Hsncode,
        //                         Type = taxType
        //                     }
        //                     equals new
        //                     {
        //                         HsnCode = HTC.Hsncode,
        //                         Type = HTC.StateFlag
        //                     }

        //                     where MT.JobId == jobId
        //                     select new
        //                     {
        //                         MT.Id,
        //                         MT.ItemId,
        //                         MT.JobId,
        //                         MT.RackNo,
        //                         MT.Bin,
        //                         MT.Technician,
        //                         MT.Ffi,
        //                         MT.Quantity,
        //                         MT.ItemRate,
        //                         MT.SerialNo,
        //                         MT.Remarks,
        //                         MT.ItemReceived,
        //                         MT.ValidDays,
        //                         MT.IssueType,
        //                         MT.MaterialPrefix,
        //                         MT.MaterialIssueNumber,
        //                         MT.CreatedBy,
        //                         MT.CreatedDate,
        //                         MT.UpdatedBy,
        //                         MT.UpdatedDate,
        //                         IM.Itemname,
        //                         IM.Itemcode,
        //                         IM.Itemdesc,
        //                         IM.Dlrprice,
        //                         IM.Custprice,

        //                         HTC.AtaxCode,

        //                         // Percentage
        //                         CGSTPercent = cgstRate,
        //                         SGSTPercent = sgstRate,
        //                         IGSTPercent = igstRate,

        //                         // Tax Amount
        //                         CGSTAmount = Math.Round((MT.ItemRate * MT.Quantity * cgstRate) / 100, 2),
        //                         SGSTAmount = Math.Round((MT.ItemRate * MT.Quantity * sgstRate) / 100, 2),
        //                         IGSTAmount = Math.Round((MT.ItemRate * MT.Quantity * igstRate) / 100, 2),

        //                         Amount = MT.ItemRate * MT.Quantity,
        //                     };

        //        return await result.ToListAsync();
        //    }
        //    catch
        //    {
        //        throw;
        //    }
        //}

        public async Task<IEnumerable<object>> GetMeterialByJobId(int jobId)
        {
            try
            {
                var result =
                    from MT in _context.MaterialTransfers

                    join IM in _context.ItemMasters
                        on MT.ItemId equals IM.Id
                        into itemGroup
                    from IM in itemGroup.DefaultIfEmpty()

                    join JCH in _context.JobCardHeaders
                        on MT.JobId equals (int?)JCH.Id

                    join DM in _context.DealerMasters
                        on JCH.DealerCode equals DM.Dealercode
                        into dealerGroup
                    from DM in dealerGroup.DefaultIfEmpty()

                    join JCC in _context.JobCardCustomers
                        on JCH.Id equals JCC.JobCardHeaderId
                        into customerGroup
                    from JCC in customerGroup.DefaultIfEmpty()

                    join LM in _context.LedgerMasters
                        on (JCC == null ? (int?)null : JCC.CustomerLedgerId) equals (int?)LM.Id
                        into ledgerGroup
                    from LM in ledgerGroup.DefaultIfEmpty()

                    join S in _context.States
                        on (DM == null ? null : DM.State) equals S.StateName
                        into stateGroup
                    from S in stateGroup.DefaultIfEmpty()

                    where MT.JobId == jobId
                          && JCH.IsDelete != true

                    let taxType = S != null && LM != null && S.StateId == LM.State ? "S" : "O"

                    let taxCode = _context.HsnwiseTaxCodes
                    .Where(x =>
                    x.Hsncode == (IM != null ? IM.Hsncode : null) &&
                    x.StateFlag == taxType &&
                    DateOnly.FromDateTime(x.EffectiveDate) <= JCH.JobinDate)
                    .OrderByDescending(x => x.EffectiveDate)
                    .FirstOrDefault()

                    let cgstRate = taxCode == null ? 0 : _context.AggregateTaxCodes
                        .Where(x =>
                            x.AtaxCode == taxCode.AtaxCode &&
                            x.TaxCode.StartsWith("CGST"))
                        .Sum(x => (decimal?)x.TaxRate) ?? 0

                    let sgstRate = taxCode == null ? 0 : _context.AggregateTaxCodes
                        .Where(x =>
                            x.AtaxCode == taxCode.AtaxCode &&
                            x.TaxCode.StartsWith("SGST"))
                        .Sum(x => (decimal?)x.TaxRate) ?? 0

                    let igstRate = taxCode == null ? 0 : _context.AggregateTaxCodes
                        .Where(x =>
                            x.AtaxCode == taxCode.AtaxCode &&
                            x.TaxCode.StartsWith("IGST"))
                        .Sum(x => (decimal?)x.TaxRate) ?? 0

                    select new
                    {
                        MT.Id,
                        MT.ItemId,
                        MT.JobId,
                        MT.RackNo,
                        MT.Bin,
                        MT.Technician,
                        MT.Ffi,
                        MT.Quantity,
                        MT.ItemRate,
                        MT.SerialNo,
                        MT.Remarks,
                        MT.ItemReceived,
                        MT.ValidDays,
                        MT.IssueType,
                        MT.MaterialPrefix,
                        MT.MaterialIssueNumber,
                        MT.CreatedBy,
                        MT.CreatedDate,
                        MT.UpdatedBy,
                        MT.UpdatedDate,

                        Itemname = IM != null ? IM.Itemname : MT.ItemDesc,
                        Itemcode = IM != null ? IM.Itemcode : MT.ItemCode,
                        Itemdesc = IM != null ? IM.Itemdesc : MT.ItemDesc,
                        Dlrprice = IM != null ? IM.Dlrprice : 0,
                        Custprice = IM != null ? IM.Custprice : 0,
                        Hsncode = IM != null ? IM.Hsncode : null,

                        TaxType = taxType,
                        AtaxCode = taxCode != null ? taxCode.AtaxCode : null,

                        //Amount = MT.ItemRate * MT.Quantity,

                        CGSTPercent = cgstRate,
                        SGSTPercent = sgstRate,
                        IGSTPercent = igstRate,

                        GSTPercent = cgstRate + sgstRate + igstRate,

                        CGSTAmount = Math.Round(
                            (MT.ItemRate * MT.Quantity * cgstRate) / 100, 2),

                        SGSTAmount = Math.Round(
                            (MT.ItemRate * MT.Quantity * sgstRate) / 100, 2),

                        IGSTAmount = Math.Round(
                            (MT.ItemRate * MT.Quantity * igstRate) / 100, 2),

                        GSTAmount = Math.Round(
                            (MT.ItemRate * MT.Quantity *
                            (cgstRate + sgstRate + igstRate)) / 100, 2),

                        Amount = Math.Round((MT.ItemRate * MT.Quantity) +
                        ((MT.ItemRate * MT.Quantity * cgstRate) / 100) +
                        ((MT.ItemRate * MT.Quantity * sgstRate) / 100) +
                        ((MT.ItemRate * MT.Quantity * igstRate) / 100), 2)

                    };

                return await result.ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        //async Task<PagedResponse<object>> IMaterialTransferRepo.GetMaterialTransferDetailsByDealer(
        //    string? searchTerm,
        //    string dealerCode,
        //    int pageIndex,
        //    int pageSize)
        //{
        //    try
        //    {
        //        var materialTransferGroup = _context.MaterialTransfers
        //            .GroupBy(x => x.JobId)
        //            .Select(g => new
        //            {
        //                JobId = g.Key,
        //                MaterialIssueNumber = g
        //                .OrderByDescending(x => x.CreatedDate)
        //                .Select(x => x.MaterialIssueNumber)
        //                .FirstOrDefault(),
        //                CreatedDate = g.Max(x => x.CreatedDate)
        //            });

        //        var query =
        //            from MT in materialTransferGroup

        //            join JH in _context.JobCardHeaders
        //                on MT.JobId equals JH.Id

        //            join JC in _context.JobCardCustomers
        //                on JH.Id equals JC.JobCardHeaderId

        //            join U in _context.AspNetUsers
        //                on JH.CreatedBy equals U.Id into userGroup
        //            from U in userGroup.DefaultIfEmpty()

        //            join UM in _context.AspNetUsers
        //                on JH.UpdateBy equals UM.Id into userModGroup
        //            from UM in userModGroup.DefaultIfEmpty()

        //            join RB in _context.RepairBillHeaders
        //                on JH.Id equals RB.JobId into repairBillStatus
        //            from RB in repairBillStatus.DefaultIfEmpty()

        //            where JH.DealerCode == dealerCode

        //            select new
        //            {
        //                JH.Id,
        //                JH.InvoiceNo,
        //                JH.Chassisno,
        //                JH.JobinDate,
        //                JH.JobNo,
        //                JH.Serviceloc,

        //                PreparedBy = U != null ? U.DealerCode : null,
        //                ModifiedBy = UM != null ? UM.DealerCode : null,

        //                JC.CustomerName,
        //                JC.RegisterNo,

        //                MT.MaterialIssueNumber,
        //                MT.CreatedDate,
        //                JobCardStatus = RB.RepairbillStatus == "Billed" ? "Closed" : "Open"
        //            };

        //        if (!string.IsNullOrWhiteSpace(searchTerm))
        //        {
        //            searchTerm = searchTerm.Trim();

        //            query = query.Where(x =>
        //                (x.InvoiceNo != null && x.InvoiceNo.Contains(searchTerm)) ||
        //                (x.Chassisno != null && x.Chassisno.Contains(searchTerm)) ||
        //                (x.JobNo != null && x.JobNo.ToString().Contains(searchTerm)) ||
        //                (x.CustomerName != null && x.CustomerName.Contains(searchTerm)) ||
        //                (x.RegisterNo != null && x.RegisterNo.Contains(searchTerm))
        //            );
        //        }

        //        int totalRecords = await query.CountAsync();

        //        var result = await query
        //            .OrderByDescending(x => x.CreatedDate)
        //            .Skip((pageIndex - 1) * pageSize)
        //            .Take(pageSize)
        //            .ToListAsync();

        //        var data = result.Select((x, index) => new
        //        {
        //            SrNo = ((pageIndex - 1) * pageSize) + index + 1,
        //            x.Id,
        //            x.InvoiceNo,
        //            x.Chassisno,
        //            x.JobinDate,
        //            x.JobNo,
        //            x.Serviceloc,
        //            x.PreparedBy,
        //            x.ModifiedBy,
        //            x.CustomerName,
        //            x.MaterialIssueNumber,
        //            x.CreatedDate,
        //            x.RegisterNo,
        //            x.JobCardStatus
        //        }).Cast<object>().ToList();

        //        return new PagedResponse<object>
        //        {
        //            Data = data,
        //            TotalRecords = totalRecords
        //        };
        //    }
        //    catch
        //    {
        //        throw;
        //    }
        //}

        async Task<PagedResponse<object>> IMaterialTransferRepo.GetMaterialTransferDetailsByDealer(
           string? searchTerm,
           string? dealerCode,
           int pageIndex,
           int pageSize,
           DateTime? fromDate,
           DateTime? toDate)
        {
            try
            {
                var materialTransferGroup = _context.MaterialTransfers
                    .GroupBy(x => x.JobId)
                    .Select(g => new
                    {
                        JobId = g.Key,
                        MaterialIssueNumber = g
                        .OrderByDescending(x => x.CreatedDate)
                        .Select(x => x.MaterialIssueNumber)
                        .FirstOrDefault(),
                        CreatedDate = g.Max(x => x.CreatedDate)
                    });

                var query =
                    from MT in materialTransferGroup

                    join JH in _context.JobCardHeaders
                        on MT.JobId equals (int?)JH.Id

                    join JC in _context.JobCardCustomers
                        on JH.Id equals JC.JobCardHeaderId

                    join U in _context.AspNetUsers
                        on JH.CreatedBy equals U.Id into userGroup
                    from U in userGroup.DefaultIfEmpty()

                    join UM in _context.AspNetUsers
                        on JH.UpdateBy equals UM.Id into userModGroup
                    from UM in userModGroup.DefaultIfEmpty()
                    
                    join RB in _context.RepairBillHeaders.Where(r => r.IsDelete != true)
                        on JH.Id equals RB.JobId into repairBillStatus
                    from RB in repairBillStatus.DefaultIfEmpty()

                        // Empty/null dealerCode = "All Locations" (no dealer filter).
                        // The controller only allows this to reach here for Super Admins.
                    where (string.IsNullOrEmpty(dealerCode) || JH.DealerCode == dealerCode)
                          && JH.IsDelete != true

                    select new
                    {
                        JH.Id,
                        JH.InvoiceNo,
                        JH.Chassisno,
                        JH.JobinDate,
                        JH.JobNo,
                        JH.Serviceloc,

                        PreparedBy = U != null ? U.DealerCode : null,
                        ModifiedBy = UM != null ? UM.DealerCode : null,

                        JC.CustomerName,
                        JC.RegisterNo,

                        MT.MaterialIssueNumber,
                        MT.CreatedDate,
                        JobCardStatus = RB.RepairbillStatus == "Billed" ? "Closed" : "Open"
                    };

                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    searchTerm = searchTerm.Trim();

                    query = query.Where(x =>
                        (x.InvoiceNo != null && x.InvoiceNo.Contains(searchTerm)) ||
                        (x.Chassisno != null && x.Chassisno.Contains(searchTerm)) ||
                        (x.JobNo != null && x.JobNo.ToString().Contains(searchTerm)) ||
                        (x.CustomerName != null && x.CustomerName.Contains(searchTerm)) ||
                        (x.RegisterNo != null && x.RegisterNo.Contains(searchTerm))
                    );
                }

                if (fromDate.HasValue)
                {
                    var from = fromDate.Value.Date;
                    query = query.Where(x => x.CreatedDate >= from);
                }

                if (toDate.HasValue)
                {
                    var toExclusive = toDate.Value.Date.AddDays(1);
                    query = query.Where(x => x.CreatedDate < toExclusive);
                }

                int totalRecords = await query.CountAsync();

                var result = await query
                    .OrderByDescending(x => x.CreatedDate)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                var data = result.Select((x, index) => new
                {
                    SrNo = ((pageIndex - 1) * pageSize) + index + 1,
                    x.Id,
                    x.InvoiceNo,
                    x.Chassisno,
                    x.JobinDate,
                    x.JobNo,
                    x.Serviceloc,
                    x.PreparedBy,
                    x.ModifiedBy,
                    x.CustomerName,
                    x.MaterialIssueNumber,
                    x.CreatedDate,
                    x.RegisterNo,
                    x.JobCardStatus
                }).Cast<object>().ToList();

                return new PagedResponse<object>
                {
                    Data = data,
                    TotalRecords = totalRecords
                };
            }
            catch
            {
                throw;
            }
        }
        async Task<List<MaterialTransferExcelViewModel>> IMaterialTransferRepo.GetMaterialTransferExcelByDealer(string? dealerCode)
        {
            try
            {
                var materialTransferGroup = _context.MaterialTransfers
                    .GroupBy(x => x.JobId)
                    .Select(x => new
                    {
                        JobId = x.Key,
                        CreatedDate = x.Max(y => y.CreatedDate)
                    });

                var query =
                    from MT in materialTransferGroup

                    join JH in _context.JobCardHeaders
                        on MT.JobId equals (int?)JH.Id

                    join JC in _context.JobCardCustomers
                        on JH.Id equals JC.JobCardHeaderId

                    join U in _context.AspNetUsers
                        on JH.CreatedBy equals U.Id into userGroup
                    from U in userGroup.DefaultIfEmpty()

                    join UM in _context.AspNetUsers
                        on JH.UpdateBy equals UM.Id into userModGroup
                    from UM in userModGroup.DefaultIfEmpty()

                        // FIXED: parentheses around the dealer-code condition so IsDelete != true
                        // applies regardless of whether a specific dealer was requested or not.
                        // Previously this method had no IsDelete filter at all — a deleted job
                        // card's material transfer row would still land in the Excel export.
                    where (string.IsNullOrEmpty(dealerCode)
                            || JH.DealerCode == dealerCode)
                          && JH.IsDelete != true

                    select new
                    {
                        JH.InvoiceNo,
                        JH.Chassisno,
                        JH.JobinDate,
                        JH.JobNo,
                        JH.Serviceloc,
                        JH.DealerCode,

                        JC.CustomerName,
                        JC.RegisterNo,

                        MT.CreatedDate
                    };

                var result = await query
                    .OrderByDescending(x => x.CreatedDate)
                    .ToListAsync();

                var data = result.Select(x => new MaterialTransferExcelViewModel
                {
                    InvoiceNo = x.InvoiceNo,
                    Chassisno = x.Chassisno,
                    JobinDate = x.JobinDate,
                    JobNo = x.JobNo,
                    DealerCode = x.DealerCode,
                    Serviceloc = x.Serviceloc,
                    CustomerName = x.CustomerName,
                    RegisterNo = x.RegisterNo
                }).ToList();

                return data;
            }
            catch
            {
                throw;
            }
        }
        async Task<IEnumerable<MaterialTransferViewModel>> IMaterialTransferRepo.GetMeterialTransferByJobId(int jobId)
        {
            var result = await (
                from mt in _context.MaterialTransfers

                join im in _context.ItemMasters
                    on mt.ItemId equals im.Id

                join jch in _context.JobCardHeaders
                    on mt.JobId equals (int?)jch.Id

                where mt.JobId == jobId

                select new MaterialTransferViewModel
                {
                    JobId = mt.JobId,
                    ItemId = mt.ItemId,
                    ItemCode = im.Itemcode,
                    Quantity = mt.Quantity,
                    // CHANGED: sourced from JobCardHeader, not MaterialTransfer's own
                    // DealerCode/DealerLocation columns — those are confirmed blank on
                    // every reversal-affected row, since they're populated from a
                    // ViewModel field distinct from "Location" (the one actually used
                    // when the original outgoing stock transaction was created).
                    // JobCardHeader.DealerCode/Serviceloc are reliably populated and
                    // match what "Location" was always bound to in the UI.
                    DealerCode = jch.DealerCode,
                    DealerLocation = jch.Serviceloc
                }
            ).ToListAsync();

            return result;
        }

        async Task<IEnumerable<MaterialTransferViewModel>> IMaterialTransferRepo.GetMaterialTransferByB2BJobCardId(Guid b2bJobCardId)
        {
            return await (
                from mt in _context.MaterialTransfers.AsNoTracking()
                join im in _context.ItemMasters.AsNoTracking()
                    on mt.ItemId equals im.Id
                where mt.B2BJobCardId == b2bJobCardId
                select new MaterialTransferViewModel
                {
                    Id = mt.Id,
                    JobId = mt.JobId,
                    B2BJobCardId = mt.B2BJobCardId,
                    ItemId = mt.ItemId,
                    ItemCode = im.Itemcode,
                    ItemDesc = im.Itemdesc,
                    HsnCode = im.Hsncode,
                    Cgst = im.Cgst,
                    Sgst = im.Sgst,
                    Igst = im.Igst,
                    Quantity = mt.Quantity,
                    ItemRate = mt.ItemRate,
                    Mrp = mt.Mrp,
                    RackNo = mt.RackNo,
                    Bin = mt.Bin,
                    Technician = mt.Technician,
                    Ffi = mt.Ffi,
                    SerialNo = mt.SerialNo,
                    Remarks = mt.Remarks,
                    ItemReceived = mt.ItemReceived,
                    ValidDays = mt.ValidDays,
                    IssueType = mt.IssueType,
                    MaterialPrefix = mt.MaterialPrefix,
                    MaterialIssueNumber = mt.MaterialIssueNumber,
                    DealerCode = mt.DealerCode,
                    DealerLocation = mt.DealerLocation,
                    Location = mt.DealerLocation,
                    CreatedBy = mt.CreatedBy,
                    CreatedDate = mt.CreatedDate,
                    UpdatedBy = mt.UpdatedBy,
                    UpdatedDate = mt.UpdatedDate
                }
            ).ToListAsync();
        }

        async Task<int> IMaterialTransferRepo.DeleteMaterialsByJobId(int jobId, bool isSuperAdmin)
        {
            try
            {
                if (!isSuperAdmin)
                {
                    var isBilled = await _context.RepairBillHeaders
                        .AnyAsync(x => x.JobId == jobId && x.IsDelete != true && x.RepairbillStatus == "Billed");

                    if (isBilled)
                        throw new InvalidOperationException("This job card has already been billed and its material transfer cannot be deleted.");
                }

                var result = await _context.MaterialTransfers
                    .Where(x => x.JobId == jobId)
                    .ExecuteDeleteAsync();

                // 28.12.2026 the material transfer is gone, so the repair bill built on it goes too (repair bill step
                // empty again): soft-delete the job's live repair bill(s) and clear the job card's invoice number.
                // The job card status is recalculated afterwards (UpdateMaterialTransferStatus -> Open / FFIR).
                if (result > 0)
                {
                    var liveBills = await _context.RepairBillHeaders
                        .Where(x => x.JobId == jobId && x.IsDelete != true)
                        .ToListAsync();
                    foreach (var bill in liveBills)
                    {
                        bill.IsDelete = true;
                        bill.UpdatedDate = DateTime.Now;
                    }
                    var job = await _context.JobCardHeaders.FirstOrDefaultAsync(x => x.Id == jobId);
                    if (job != null && liveBills.Count > 0) job.InvoiceNo = null;
                }

                // ExecuteDeleteAsync bypasses the change tracker, so flush the pending
                // stock-reversal rows staged earlier via IPartInventoryService.UpdateIncoming
                // (and the repair bill / job card changes above).
                await _context.SaveChangesAsync();

                return result;
            }
            catch { throw; }
        }
    }
}
