using System.Data;
using System.Text.Json;
using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Data.Services.DealerChallan;

public sealed class DealerChallanRepository(
    BapldmsvadContext dmsDb,
    BAPLdbIdentityContext identityDb) : IDealerChallanRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<DcInfoDealerOptionDto>> GetActiveDealersAsync(
        CancellationToken cancellationToken) =>
        await dmsDb.DealerMasters.AsNoTracking()
            .Where(dealer => dealer.IsActive)
            .OrderBy(dealer => dealer.Dealercode)
            .Select(dealer => new DcInfoDealerOptionDto(
                dealer.Dealercode, dealer.Compname, dealer.Areaofficeid))
            .ToArrayAsync(cancellationToken);

    public async Task<DcInfoDealerOptionDto?> GetActiveDealerAsync(
        string dealerCode,
        CancellationToken cancellationToken) =>
        await dmsDb.DealerMasters.AsNoTracking()
            .Where(dealer => dealer.IsActive && dealer.Dealercode == dealerCode)
            .Select(dealer => new DcInfoDealerOptionDto(
                dealer.Dealercode, dealer.Compname, dealer.Areaofficeid))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetChassisNumbersAsync(
        string dealerCode,
        string search,
        CancellationToken cancellationToken)
    {
        var normalizedDealerCode = dealerCode.Trim();
        var currentStock = dmsDb.ChassisDetails.AsNoTracking()
            .Where(chassis => chassis.DealerId == normalizedDealerCode)
            .Select(chassis => chassis.ChassisNo);
        var soldVehicles =
            from detail in dmsDb.VehicleSaleBillDetails.AsNoTracking()
            join header in dmsDb.VehicleSaleBillHeaders.AsNoTracking()
                on detail.VehicleSaleBillId equals header.Id
            where header.DealerCode == normalizedDealerCode && !header.IsDeleted
            select detail.ChassisNo;
        var historicalSales = dmsDb.DmsVehicleSales.AsNoTracking()
            .Where(sale => sale.DealerCode != null &&
                           sale.DealerCode.Trim() == normalizedDealerCode &&
                           sale.ChassisNo != null &&
                           sale.ChassisNo.Trim() != string.Empty)
            .Select(sale => sale.ChassisNo!.Trim());
        var query = currentStock.Union(soldVehicles).Union(historicalSales);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim();
            query = query.Where(chassisNo => chassisNo.Contains(searchTerm));
        }

        return await query
            .Distinct()
            .OrderBy(chassisNo => chassisNo)
            .Take(100)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<DcInfoSaleInfoDto?> GetLatestSaleInfoAsync(
        string chassisNo,
        CancellationToken cancellationToken)
    {
        var sale =
            await (from detail in dmsDb.VehicleSaleBillDetails.AsNoTracking()
                   join header in dmsDb.VehicleSaleBillHeaders.AsNoTracking()
                       on detail.VehicleSaleBillId equals header.Id
                   join dealer in dmsDb.DealerMasters.AsNoTracking()
                       on header.DealerCode equals dealer.Dealercode into dealerJoin
                   from dealer in dealerJoin.DefaultIfEmpty()
                   join customer in dmsDb.LedgerMasters.AsNoTracking()
                       on header.LedgerId equals customer.Id into customerJoin
                   from customer in customerJoin.DefaultIfEmpty()
                   join city in dmsDb.Cities.AsNoTracking()
                       on customer.City equals city.CityId into cityJoin
                   from city in cityJoin.DefaultIfEmpty()
                   join state in dmsDb.States.AsNoTracking()
                       on customer.State equals state.StateId into stateJoin
                   from state in stateJoin.DefaultIfEmpty()
                   join item in dmsDb.ItemMasters.AsNoTracking()
                       on detail.ItemCode equals item.Itemcode into itemJoin
                   from item in itemJoin.DefaultIfEmpty()
                   where detail.ChassisNo == chassisNo && !header.IsDeleted
                   orderby header.SaleDate descending, header.Id descending
                   select new
                   {
                       header.SaleDate,
                       header.DealerCode,
                       DealerName = dealer == null ? null : dealer.Compname,
                       CustomerName = header.CustomerName ?? (customer == null ? null : customer.LedgerName),
                       CustomerMobile = customer == null
                           ? null
                           : customer.MobileNumber ?? customer.AlternateMobileNo,
                       CustomerAddress1 = customer == null ? null : customer.Address,
                       CustomerAddress2 = customer == null ? null : customer.Address2,
                       CustomerCity = city == null ? null : city.CityName,
                       CustomerState = state == null ? null : state.StateName,
                       CustomerPin = customer == null ? null : customer.Pin,
                       ModelName = item == null ? detail.ModelName : item.Itemname ?? detail.ModelName,
                       detail.Battery,
                       detail.BatteryMake,
                       detail.BatteryCapacity,
                       BatteryChemical = detail.BatteryChemical,
                       Charger = detail.ChargerNo,
                       Controller = detail.ControllerNo,
                       Converter = detail.ConvertorNo,
                       Motor = detail.Vcu
                   }).FirstOrDefaultAsync(cancellationToken);

        DcInfoSaleInfoDto? currentSaleInfo = null;
        if (sale is not null)
        {
            var address = string.Join(", ", new[]
                {
                    sale.CustomerAddress1,
                    sale.CustomerAddress2,
                    sale.CustomerCity,
                    sale.CustomerState,
                    sale.CustomerPin
                }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            currentSaleInfo = new DcInfoSaleInfoDto(
                sale.SaleDate,
                sale.DealerCode,
                sale.DealerName,
                sale.CustomerName,
                sale.CustomerMobile,
                string.IsNullOrWhiteSpace(address) ? null : address,
                sale.ModelName,
                sale.Battery,
                sale.BatteryMake,
                sale.BatteryCapacity,
                sale.BatteryChemical,
                sale.Charger,
                sale.Controller,
                sale.Converter,
                sale.Motor);
        }

        var historicalSale = await dmsDb.DmsVehicleSales.AsNoTracking()
            .Where(item => item.ChassisNo != null &&
                           item.ChassisNo.Trim().ToUpper() == chassisNo.Trim().ToUpper())
            .OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.Id)
            .Select(item => new
            {
                item.InvoiceDate,
                item.DealerCode,
                item.DealerName,
                item.SoldTo,
                item.CusMob,
                item.Address1,
                item.Address2,
                item.City,
                item.State,
                item.Pin,
                item.ItemModel,
                item.OEMModel,
                item.Battery,
                item.BatteryMake,
                item.BatteryCapacity,
                item.BatteryChemical,
                item.ChargerNo,
                item.ChargerNo2,
                item.ControllerNo,
                item.Converter,
                item.VCU
            })
            .FirstOrDefaultAsync(cancellationToken);

        DcInfoSaleInfoDto? historicalSaleInfo = null;
        if (historicalSale is not null)
        {
            var address = string.Join(", ", new[]
                {
                    historicalSale.Address1,
                    historicalSale.Address2,
                    historicalSale.City,
                    historicalSale.State,
                    historicalSale.Pin
                }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            historicalSaleInfo = new DcInfoSaleInfoDto(
                historicalSale.InvoiceDate,
                historicalSale.DealerCode,
                historicalSale.DealerName,
                historicalSale.SoldTo,
                historicalSale.CusMob,
                string.IsNullOrWhiteSpace(address) ? null : address,
                historicalSale.ItemModel ?? historicalSale.OEMModel,
                historicalSale.Battery,
                historicalSale.BatteryMake,
                historicalSale.BatteryCapacity,
                historicalSale.BatteryChemical,
                historicalSale.ChargerNo ?? historicalSale.ChargerNo2,
                historicalSale.ControllerNo,
                historicalSale.Converter,
                historicalSale.VCU);
        }

        if (currentSaleInfo is null)
            return historicalSaleInfo;
        if (historicalSaleInfo?.SaleDate is not { } historicalDate ||
            currentSaleInfo.SaleDate is { } currentDate && currentDate >= historicalDate)
            return currentSaleInfo;
        return historicalSaleInfo;
    }

    public async Task<IReadOnlyList<DcInfoPartOptionDto>> SearchPartOptionsAsync(
        string search,
        CancellationToken cancellationToken)
    {
        var searchTerm = search.Trim();
        var query = dmsDb.ItemMasters.AsNoTracking()
            .Where(item => (item.Grpidno == 1 || item.Grpidno == 6) && item.Status);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(item =>
                item.Itemcode.Contains(searchTerm) ||
                (item.Itemdesc != null && item.Itemdesc.Contains(searchTerm)));
        }

        var items = await query
            .OrderBy(item => item.Itemcode)
            .ThenBy(item => item.Grpidno)
            .Take(100)
            .Select(item => new
            {
                item.Grpidno,
                item.Itemcode,
                item.Itemdesc,
                item.Custprice,
                item.Cgst,
                item.Sgst,
                item.Igst
            })
            .ToArrayAsync(cancellationToken);
        return items.Select(item => ToPartOption(
            item.Grpidno,
            item.Itemcode,
            item.Itemdesc,
            item.Custprice,
            item.Cgst,
            item.Sgst,
            item.Igst)).ToArray();
    }

    public async Task<DcInfoPartOptionDto?> GetPartAsync(
        int partGroupId,
        string partCode,
        CancellationToken cancellationToken)
    {
        var item = await dmsDb.ItemMasters.AsNoTracking()
            .Where(item => item.Grpidno == partGroupId &&
                           (item.Grpidno == 1 || item.Grpidno == 6) &&
                           item.Status &&
                           item.Itemcode == partCode)
            .Select(item => new
            {
                item.Grpidno,
                item.Itemcode,
                item.Itemdesc,
                item.Custprice,
                item.Cgst,
                item.Sgst,
                item.Igst
            })
            .FirstOrDefaultAsync(cancellationToken);
        return item is null
            ? null
            : ToPartOption(
                item.Grpidno,
                item.Itemcode,
                item.Itemdesc,
                item.Custprice,
                item.Cgst,
                item.Sgst,
                item.Igst);
    }

    private static DcInfoPartOptionDto ToPartOption(
        int partGroupId,
        string partCode,
        string? description,
        decimal mrp,
        decimal cgstPercent,
        decimal sgstPercent,
        decimal igstPercent)
    {
        var totalTaxPercent = cgstPercent + sgstPercent;
        if (totalTaxPercent <= 0)
            totalTaxPercent = igstPercent;
        var rate = totalTaxPercent > 0
            ? decimal.Round(mrp / (1 + totalTaxPercent / 100m), 2, MidpointRounding.AwayFromZero)
            : mrp;
        return new DcInfoPartOptionDto(
            partGroupId, partCode, description, rate, mrp, cgstPercent, sgstPercent, igstPercent);
    }

    private static object PartAuditSnapshot(DcInfoRequestPart part) => new
    {
        part.Id,
        part.PartGroupId,
        part.PartCode,
        part.PartDescription,
        part.Quantity,
        part.Rate,
        part.CgstPercent,
        part.CgstAmount,
        part.SgstPercent,
        part.SgstAmount,
        part.IgstPercent,
        part.IgstAmount,
        part.Amount,
        part.Mrp
    };

    private static void CopyPartValues(DcInfoRequestPart target, DcInfoRequestPart source)
    {
        target.PartGroupId = source.PartGroupId;
        target.PartCode = source.PartCode;
        target.PartDescription = source.PartDescription;
        target.Quantity = source.Quantity;
        target.Rate = source.Rate;
        target.CgstPercent = source.CgstPercent;
        target.CgstAmount = source.CgstAmount;
        target.SgstPercent = source.SgstPercent;
        target.SgstAmount = source.SgstAmount;
        target.IgstPercent = source.IgstPercent;
        target.IgstAmount = source.IgstAmount;
        target.Amount = source.Amount;
        target.Mrp = source.Mrp;
    }

    private static void AddPartUpdatedHistory(
        DcInfoRequest request,
        DcInfoRequestPart existing,
        DcInfoRequestPart updated,
        DcInfoChangeRequest changeRequest,
        string actorUserId,
        string actorName,
        DateTimeOffset now)
    {
        var previousValue = JsonSerializer.Serialize(PartAuditSnapshot(existing), JsonOptions);
        var newValue = JsonSerializer.Serialize(PartAuditSnapshot(updated), JsonOptions);
        if (string.Equals(previousValue, newValue, StringComparison.Ordinal))
            return;
        request.History.Add(new DcInfoRequestHistory
        {
            PartId = existing.Id,
            Action = "PartUpdatedBySuperAdmin",
            PartCode = updated.PartCode,
            PreviousValue = previousValue,
            NewValue = newValue,
            Remarks = changeRequest.Reason,
            ActorUserId = actorUserId,
            ActorName = actorName,
            CreatedAt = now
        });
    }

    private static void SetRequestPrimaryPart(
        DcInfoRequest request,
        IEnumerable<DcInfoRequestPart> parts)
    {
        var firstPart = parts.FirstOrDefault()
            ?? throw new InvalidOperationException("A DC Info request must retain at least one part line.");
        request.PartGroupId = firstPart.PartGroupId;
        request.PartCode = firstPart.PartCode;
        request.PartDescription = firstPart.PartDescription;
    }

    public async Task<DcInfoRequest> CreateAsync(
        DcInfoRequest request,
        IReadOnlyList<DcInfoApprovalStep> approvalSteps,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        request.ApprovalSteps = approvalSteps.ToList();
        request.Parts = request.Parts.ToList();
        identityDb.DcInfoRequests.Add(request);
        await identityDb.SaveChangesAsync(cancellationToken);

        request.RequestNumber = $"DC/{request.DealerCode}/{request.CreatedAt:yyyy}/{request.Id}";
        foreach (var part in request.Parts)
        {
            request.History.Add(new DcInfoRequestHistory
            {
                PartId = part.Id,
                Action = "PartAdded",
                PartCode = part.PartCode,
                NewValue = JsonSerializer.Serialize(PartAuditSnapshot(part), JsonOptions),
                ActorUserId = request.CreatedByUserId,
                ActorName = request.CreatedByName,
                CreatedAt = request.CreatedAt
            });
        }
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    public async Task<DcInfoRequestActionResult> UpdatePendingRequestAsync(
        int id,
        string userId,
        int expectedApprovalRound,
        DcInfoRequest changes,
        IReadOnlyList<DcInfoApprovalStep> approvalSteps,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var request = await identityDb.DcInfoRequests
            .Include(item => item.ApprovalSteps)
            .Include(item => item.Parts)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (!string.Equals(request.CreatedByUserId, userId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;
        if (request.Status != "PendingSuperAdmin" || request.CurrentApprovalRound != expectedApprovalRound)
            return DcInfoRequestActionResult.Conflict;
        if (approvalSteps.Count == 0)
            throw new InvalidOperationException("A DC Info request must have at least one approver.");

        foreach (var step in request.ApprovalSteps.Where(step =>
                     step.ApprovalRound == request.CurrentApprovalRound &&
                     (step.Status == "Pending" || step.Status == "Waiting")))
            step.Status = "Skipped";

        var previousAssignedSuperAdmin = new
        {
            request.AssignedSuperAdminUserId,
            request.AssignedSuperAdminName,
            request.SuperAdminRemarks
        };
        var superAdminAssignmentChanged =
            request.AssignedSuperAdminUserId != changes.AssignedSuperAdminUserId;
        var superAdminRemarksChanged =
            !string.Equals(request.SuperAdminRemarks, changes.SuperAdminRemarks, StringComparison.Ordinal);

        request.DealerCode = changes.DealerCode;
        request.DealerName = changes.DealerName;
        request.ChassisNo = changes.ChassisNo;
        request.CustomerName = changes.CustomerName;
        request.CustomerMobile = changes.CustomerMobile;
        request.SaleDate = changes.SaleDate;
        request.VehicleSnapshotJson = changes.VehicleSnapshotJson;
        request.PartGroupId = changes.PartGroupId;
        request.PartCode = changes.PartCode;
        request.PartDescription = changes.PartDescription;
        request.Remarks = changes.Remarks;
        request.AssignedSuperAdminUserId = changes.AssignedSuperAdminUserId;
        request.SuperAdminRemarks = changes.SuperAdminRemarks;
        if (superAdminAssignmentChanged || superAdminRemarksChanged)
        {
            request.History.Add(new DcInfoRequestHistory
            {
                Action = superAdminAssignmentChanged ? "SuperAdminReassigned" : "SuperAdminRemarksUpdated",
                PreviousValue = JsonSerializer.Serialize(previousAssignedSuperAdmin, JsonOptions),
                NewValue = JsonSerializer.Serialize(new
                {
                    changes.AssignedSuperAdminUserId,
                    changes.AssignedSuperAdminName,
                    changes.SuperAdminRemarks
                }, JsonOptions),
                Remarks = changes.SuperAdminRemarks,
                ActorUserId = userId,
                ActorName = request.CreatedByName,
                IsPrivate = true,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        foreach (var oldPart in request.Parts.ToArray())
        {
            request.History.Add(new DcInfoRequestHistory
            {
                PartId = oldPart.Id,
                Action = "PartsReplaced",
                PartCode = oldPart.PartCode,
                PreviousValue = JsonSerializer.Serialize(new
                {
                    oldPart.Id,
                    oldPart.PartGroupId,
                    oldPart.PartCode,
                    oldPart.PartDescription
                }, JsonOptions),
                ActorUserId = userId,
                ActorName = request.CreatedByName,
                CreatedAt = DateTimeOffset.UtcNow
            });
            identityDb.DcInfoRequestParts.Remove(oldPart);
        }
        var addedPartHistory = new List<(DcInfoRequestPart Part, DcInfoRequestHistory History)>();
        foreach (var part in changes.Parts)
        {
            request.Parts.Add(part);
            var history = new DcInfoRequestHistory
            {
                Action = "PartAdded",
                PartCode = part.PartCode,
                NewValue = JsonSerializer.Serialize(part, JsonOptions),
                ActorUserId = userId,
                ActorName = request.CreatedByName,
                CreatedAt = DateTimeOffset.UtcNow
            };
            request.History.Add(history);
            addedPartHistory.Add((part, history));
        }
        request.Status = "PendingSuperAdmin";
        request.CurrentApprovalRound = expectedApprovalRound + 1;
        var firstStep = approvalSteps.OrderBy(step => step.StepOrder).First();
        request.CurrentApprovalStep = firstStep.StepOrder;
        request.CurrentApproverUserId = firstStep.ApproverUserId;
        request.CurrentApproverName = firstStep.ApproverName;
        request.CurrentApproverDesignation = firstStep.ApproverDesignation;
        request.UpdatedAt = DateTimeOffset.UtcNow;

        foreach (var step in approvalSteps)
            request.ApprovalSteps.Add(step);
        request.History.Add(new DcInfoRequestHistory
        {
            Action = "RequestUpdated",
            Remarks = changes.Remarks,
            ActorUserId = userId,
            ActorName = request.CreatedByName,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await identityDb.SaveChangesAsync(cancellationToken);
        foreach (var entry in addedPartHistory)
            entry.History.PartId = entry.Part.Id;
        if (addedPartHistory.Count > 0)
            await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<DcInfoRequestActionResult> CancelPendingRequestAsync(
        int id,
        string userId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var request = await identityDb.DcInfoRequests
            .Include(item => item.ApprovalSteps)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (!string.Equals(request.CreatedByUserId, userId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;
        return DcInfoRequestActionResult.Conflict;
    }

    public async Task<DcInfoRequestActionResult> ReviewRequestAsync(
        int id,
        string actorUserId,
        string actorName,
        IReadOnlyList<DcInfoRequestPart> parts,
        string? remarks,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await identityDb.DcInfoRequests
            .Include(item => item.Parts)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (request.Status != "PendingSuperAdmin")
            return DcInfoRequestActionResult.Conflict;
        if (!string.Equals(request.AssignedSuperAdminUserId, actorUserId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;

        var incomingById = parts.Where(part => part.Id > 0).ToDictionary(part => part.Id);
        if (incomingById.Keys.Any(partId => request.Parts.All(existing => existing.Id != partId)))
            return DcInfoRequestActionResult.Forbidden;

        var now = DateTimeOffset.UtcNow;
        foreach (var existing in request.Parts.ToArray())
        {
            if (!incomingById.TryGetValue(existing.Id, out var updated))
            {
                request.History.Add(new DcInfoRequestHistory
                {
                    PartId = existing.Id,
                    Action = "PartRemoved",
                    PartCode = existing.PartCode,
                    PreviousValue = JsonSerializer.Serialize(PartAuditSnapshot(existing), JsonOptions),
                    Remarks = remarks,
                    ActorUserId = actorUserId,
                    ActorName = actorName,
                    CreatedAt = now
                });
                identityDb.DcInfoRequestParts.Remove(existing);
                continue;
            }

            var previousValue = JsonSerializer.Serialize(PartAuditSnapshot(existing), JsonOptions);
            var newValue = JsonSerializer.Serialize(PartAuditSnapshot(updated), JsonOptions);
            if (string.Equals(previousValue, newValue, StringComparison.Ordinal))
                continue;

            request.History.Add(new DcInfoRequestHistory
            {
                PartId = existing.Id,
                Action = "PartUpdated",
                PartCode = updated.PartCode,
                PreviousValue = previousValue,
                NewValue = newValue,
                Remarks = remarks,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            });
            existing.PartGroupId = updated.PartGroupId;
            existing.PartCode = updated.PartCode;
            existing.PartDescription = updated.PartDescription;
            existing.Quantity = updated.Quantity;
            existing.Rate = updated.Rate;
            existing.CgstPercent = updated.CgstPercent;
            existing.CgstAmount = updated.CgstAmount;
            existing.SgstPercent = updated.SgstPercent;
            existing.SgstAmount = updated.SgstAmount;
            existing.IgstPercent = updated.IgstPercent;
            existing.IgstAmount = updated.IgstAmount;
            existing.Amount = updated.Amount;
            existing.Mrp = updated.Mrp;
        }

        var addedPartHistory = new List<(DcInfoRequestPart Part, DcInfoRequestHistory History)>();
        foreach (var added in parts.Where(part => part.Id == 0))
        {
            var newPart = new DcInfoRequestPart
            {
                RequestId = request.Id,
                PartGroupId = added.PartGroupId,
                PartCode = added.PartCode,
                PartDescription = added.PartDescription,
                Quantity = added.Quantity,
                Rate = added.Rate,
                CgstPercent = added.CgstPercent,
                CgstAmount = added.CgstAmount,
                SgstPercent = added.SgstPercent,
                SgstAmount = added.SgstAmount,
                IgstPercent = added.IgstPercent,
                IgstAmount = added.IgstAmount,
                Amount = added.Amount,
                Mrp = added.Mrp
            };
            identityDb.DcInfoRequestParts.Add(newPart);
            var history = new DcInfoRequestHistory
            {
                Action = "PartAdded",
                PartCode = newPart.PartCode,
                NewValue = JsonSerializer.Serialize(PartAuditSnapshot(newPart), JsonOptions),
                Remarks = remarks,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            };
            request.History.Add(history);
            addedPartHistory.Add((newPart, history));
        }

        if (!string.Equals(request.Remarks, remarks, StringComparison.Ordinal))
        {
            request.History.Add(new DcInfoRequestHistory
            {
                Action = "RequestRemarksUpdated",
                PreviousValue = request.Remarks,
                NewValue = remarks,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            });
            request.Remarks = remarks ?? string.Empty;
        }

        var firstPart = parts.First();
        request.PartGroupId = firstPart.PartGroupId;
        request.PartCode = firstPart.PartCode;
        request.PartDescription = firstPart.PartDescription;
        request.UpdatedAt = now;
        await identityDb.SaveChangesAsync(cancellationToken);
        foreach (var entry in addedPartHistory)
        {
            entry.History.PartId = entry.Part.Id;
            entry.History.NewValue = JsonSerializer.Serialize(PartAuditSnapshot(entry.Part), JsonOptions);
        }
        if (addedPartHistory.Count > 0)
            await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<DcInfoRequestActionResult> ForwardRequestToGeneralManagerAsync(
        int id,
        string actorUserId,
        string actorName,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await identityDb.DcInfoRequests
            .Include(item => item.ApprovalSteps)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (request.Status != "PendingSuperAdmin")
            return DcInfoRequestActionResult.Conflict;
        if (!string.Equals(request.AssignedSuperAdminUserId, actorUserId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;

        var approver = request.ApprovalSteps.FirstOrDefault(step =>
            step.ApprovalRound == request.CurrentApprovalRound &&
            step.Status == "Pending");
        if (approver is null)
            return DcInfoRequestActionResult.Conflict;

        request.Status = "Pending";
        request.CurrentApprovalStep = approver.StepOrder;
        request.CurrentApproverUserId = approver.ApproverUserId;
        request.CurrentApproverName = approver.ApproverName;
        request.CurrentApproverDesignation = approver.ApproverDesignation;
        request.UpdatedAt = DateTimeOffset.UtcNow;
        request.History.Add(new DcInfoRequestHistory
        {
            Action = "ForwardedToGeneralManager",
            ActorUserId = actorUserId,
            ActorName = actorName,
            CreatedAt = request.UpdatedAt
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<DcInfoRequestActionResult> DeleteRequestBySuperAdminAsync(
        int id,
        string actorUserId,
        string actorName,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await identityDb.DcInfoRequests
            .Include(item => item.ApprovalSteps)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (request.Status != "PendingSuperAdmin")
            return DcInfoRequestActionResult.Conflict;
        if (!string.Equals(request.AssignedSuperAdminUserId, actorUserId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;

        var now = DateTimeOffset.UtcNow;
        foreach (var step in request.ApprovalSteps.Where(step =>
                     step.ApprovalRound == request.CurrentApprovalRound &&
                     (step.Status == "Pending" || step.Status == "Waiting")))
            step.Status = "Skipped";
        request.Status = "Cancelled";
        request.CurrentApproverUserId = null;
        request.CurrentApproverName = null;
        request.CurrentApproverDesignation = null;
        request.UpdatedAt = now;
        request.History.Add(new DcInfoRequestHistory
        {
            Action = "RequestDeletedBySuperAdmin",
            ActorUserId = actorUserId,
            ActorName = actorName,
            CreatedAt = now
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<IReadOnlyList<DcInfoRequest>> GetCreatedRequestsAsync(
        string userId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search,
        CancellationToken cancellationToken)
    {
        var query = RequestsWithApprovalSteps()
            .Where(request => request.CreatedByUserId == userId);
        query = ApplyFilters(query, fromDate, toDate, status, search);
        return await query.OrderByDescending(request => request.CreatedAt)
            .Take(500)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DcInfoRequest>> GetApproverRequestsAsync(
        string userId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search,
        CancellationToken cancellationToken)
    {
        var assigned = RequestsWithApprovalSteps().Where(request =>
            request.Status != "PendingSuperAdmin" &&
            request.ApprovalSteps.Any(step =>
                step.ApproverUserId == userId &&
                (request.Status != "Pending" || step.ApprovalRound == request.CurrentApprovalRound)));
        assigned = ApplyFilters(assigned, fromDate, toDate, status, search);
        return await assigned.OrderByDescending(request => request.CreatedAt)
            .Take(500)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DcInfoRequest>> GetAllApprovalRequestsAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search,
        CancellationToken cancellationToken)
    {
        var requests = ApplyFilters(RequestsWithApprovalSteps(), fromDate, toDate, status, search);
        return await requests.OrderByDescending(request => request.CreatedAt)
            .Take(500)
            .ToArrayAsync(cancellationToken);
    }

    public Task<DcInfoRequest?> GetRequestAsync(int id, CancellationToken cancellationToken) =>
        RequestsWithApprovalSteps()
            .FirstOrDefaultAsync(request => request.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DcInfoChangeRequest>> GetPendingChangeRequestsAsync(
        string assignedSuperAdminUserId,
        CancellationToken cancellationToken) =>
        await identityDb.DcInfoChangeRequests.AsNoTracking()
            .Include(changeRequest => changeRequest.Request)
            .Where(changeRequest =>
                changeRequest.AssignedSuperAdminUserId == assignedSuperAdminUserId &&
                changeRequest.Status == "Pending")
            .OrderBy(changeRequest => changeRequest.RequestedAt)
            .Take(500)
            .ToArrayAsync(cancellationToken);

    public Task<DcInfoChangeRequest?> GetChangeRequestAsync(
        int id,
        CancellationToken cancellationToken) =>
        identityDb.DcInfoChangeRequests.AsNoTracking()
            .Include(changeRequest => changeRequest.Request)
                .ThenInclude(request => request.Parts)
            .FirstOrDefaultAsync(changeRequest => changeRequest.Id == id, cancellationToken);

    public async Task<DcInfoRequestActionResult> CreateChangeRequestAsync(
        DcInfoChangeRequest changeRequest,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var request = await identityDb.DcInfoRequests
            .Include(item => item.Parts)
            .FirstOrDefaultAsync(item => item.Id == changeRequest.RequestId, cancellationToken);
        if (request is null)
            return DcInfoRequestActionResult.NotFound;
        if (!string.Equals(request.CreatedByUserId, changeRequest.RequestedByUserId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;
        if (request.Status is not ("Pending" or "PendingSuperAdmin"))
            return DcInfoRequestActionResult.Conflict;
        if (changeRequest.Scope is not ("Record" or "Part") ||
            changeRequest.Action is not ("Edit" or "Delete") ||
            string.IsNullOrWhiteSpace(changeRequest.Reason))
            return DcInfoRequestActionResult.Conflict;

        request.UpdatedAt = changeRequest.RequestedAt;
        await identityDb.SaveChangesAsync(cancellationToken);

        if (changeRequest.Scope == "Part")
        {
            var part = request.Parts.FirstOrDefault(item => item.Id == changeRequest.PartId);
            if (part is null)
                return DcInfoRequestActionResult.Conflict;
            changeRequest.PartCode = part.PartCode;
        }
        else
        {
            changeRequest.PartId = null;
            changeRequest.PartCode = null;
        }

        var hasPendingRequest = await identityDb.DcInfoChangeRequests.AnyAsync(item =>
            item.RequestId == request.Id &&
            item.Status == "Pending" &&
            (changeRequest.Scope == "Record" ||
             item.Scope == "Record" ||
             item.PartId == changeRequest.PartId),
            cancellationToken);
        if (hasPendingRequest)
            return DcInfoRequestActionResult.Conflict;

        request.ChangeRequests.Add(changeRequest);
        request.History.Add(new DcInfoRequestHistory
        {
            PartId = changeRequest.PartId,
            Action = "ChangeRequested",
            PartCode = changeRequest.PartCode,
            NewValue = JsonSerializer.Serialize(new
            {
                changeRequest.Scope,
                changeRequest.Action,
                changeRequest.Status,
                changeRequest.AssignedSuperAdminName
            }, JsonOptions),
            Remarks = changeRequest.Reason,
            ActorUserId = changeRequest.RequestedByUserId,
            ActorName = changeRequest.RequestedByName,
            CreatedAt = changeRequest.RequestedAt
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<DcInfoRequestActionResult> CompleteChangeRequestAsync(
        int id,
        string actorUserId,
        string actorName,
        bool approved,
        IReadOnlyList<DcInfoRequestPart>? parts,
        string? reviewRemarks,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var changeRequest = await identityDb.DcInfoChangeRequests
            .Include(item => item.Request)
                .ThenInclude(request => request.Parts)
            .Include(item => item.Request)
                .ThenInclude(request => request.History)
            .Include(item => item.Request)
                .ThenInclude(request => request.ApprovalSteps)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (changeRequest is null)
            return DcInfoRequestActionResult.NotFound;
        if (changeRequest.Status != "Pending" ||
            !string.Equals(changeRequest.AssignedSuperAdminUserId, actorUserId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;

        var request = changeRequest.Request;
        if (request.Status is not ("Pending" or "PendingSuperAdmin"))
            return DcInfoRequestActionResult.Conflict;

        var now = DateTimeOffset.UtcNow;
        if (approved && changeRequest.Action == "Delete" && changeRequest.Scope == "Record")
        {
            request.Status = "Cancelled";
            request.CurrentApproverUserId = null;
            request.CurrentApproverName = null;
            request.CurrentApproverDesignation = null;
            foreach (var step in request.ApprovalSteps.Where(step =>
                         step.ApprovalRound == request.CurrentApprovalRound &&
                         (step.Status == "Pending" || step.Status == "Waiting")))
                step.Status = "Skipped";
            request.History.Add(new DcInfoRequestHistory
            {
                Action = "RequestDeletedBySuperAdmin",
                Remarks = changeRequest.Reason,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            });
        }
        else if (approved && changeRequest.Action == "Delete" && changeRequest.Scope == "Part")
        {
            var part = request.Parts.FirstOrDefault(item => item.Id == changeRequest.PartId);
            if (part is null || request.Parts.Count <= 1)
                return DcInfoRequestActionResult.Conflict;
            request.History.Add(new DcInfoRequestHistory
            {
                PartId = part.Id,
                Action = "PartRemovedBySuperAdmin",
                PartCode = part.PartCode,
                PreviousValue = JsonSerializer.Serialize(PartAuditSnapshot(part), JsonOptions),
                Remarks = changeRequest.Reason,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            });
            identityDb.DcInfoRequestParts.Remove(part);
            SetRequestPrimaryPart(request, request.Parts.Where(item => item.Id != part.Id));
        }
        else if (approved && changeRequest.Action == "Edit")
        {
            if (parts is null || parts.Count == 0)
                return DcInfoRequestActionResult.Conflict;

            var existingParts = request.Parts.ToDictionary(part => part.Id);
            var incomingById = parts.Where(part => part.Id > 0).ToDictionary(part => part.Id);
            if (incomingById.Keys.Any(partId => !existingParts.ContainsKey(partId)))
                return DcInfoRequestActionResult.Forbidden;

            if (changeRequest.Scope == "Part" &&
                (parts.Count != 1 || parts[0].Id != changeRequest.PartId))
                return DcInfoRequestActionResult.Conflict;

            var addedHistory = new List<(DcInfoRequestPart Part, DcInfoRequestHistory History)>();
            if (changeRequest.Scope == "Part")
            {
                var existing = existingParts[changeRequest.PartId!.Value];
                AddPartUpdatedHistory(request, existing, parts[0], changeRequest, actorUserId, actorName, now);
                CopyPartValues(existing, parts[0]);
            }
            else
            {
                foreach (var existing in request.Parts.ToArray())
                {
                    if (!incomingById.TryGetValue(existing.Id, out var updated))
                    {
                        request.History.Add(new DcInfoRequestHistory
                        {
                            PartId = existing.Id,
                            Action = "PartRemovedBySuperAdmin",
                            PartCode = existing.PartCode,
                            PreviousValue = JsonSerializer.Serialize(PartAuditSnapshot(existing), JsonOptions),
                            Remarks = changeRequest.Reason,
                            ActorUserId = actorUserId,
                            ActorName = actorName,
                            CreatedAt = now
                        });
                        identityDb.DcInfoRequestParts.Remove(existing);
                        continue;
                    }

                    AddPartUpdatedHistory(request, existing, updated, changeRequest, actorUserId, actorName, now);
                    CopyPartValues(existing, updated);
                }

                foreach (var added in parts.Where(part => part.Id == 0))
                {
                    var newPart = new DcInfoRequestPart();
                    CopyPartValues(newPart, added);
                    newPart.RequestId = request.Id;
                    identityDb.DcInfoRequestParts.Add(newPart);
                    var history = new DcInfoRequestHistory
                    {
                        Action = "PartAddedBySuperAdmin",
                        PartCode = newPart.PartCode,
                        NewValue = JsonSerializer.Serialize(PartAuditSnapshot(newPart), JsonOptions),
                        Remarks = changeRequest.Reason,
                        ActorUserId = actorUserId,
                        ActorName = actorName,
                        CreatedAt = now
                    };
                    request.History.Add(history);
                    addedHistory.Add((newPart, history));
                }
            }

            if (changeRequest.Scope == "Record")
            {
                var finalParts = parts.Where(part => part.Id > 0)
                    .Select(part => request.Parts.First(existing => existing.Id == part.Id))
                    .Concat(addedHistory.Select(item => item.Part))
                    .ToArray();
                SetRequestPrimaryPart(request, finalParts);
            }
            else
            {
                SetRequestPrimaryPart(request, request.Parts);
            }

            request.UpdatedAt = now;
            changeRequest.Status = approved ? "Approved" : "Rejected";
            changeRequest.ReviewedByUserId = actorUserId;
            changeRequest.ReviewedByName = actorName;
            changeRequest.ReviewRemarks = reviewRemarks;
            changeRequest.ReviewedAt = now;
            request.History.Add(new DcInfoRequestHistory
            {
                Action = "ChangeRequestApproved",
                PartId = changeRequest.PartId,
                PartCode = changeRequest.PartCode,
                PreviousValue = changeRequest.Scope,
                NewValue = changeRequest.Action,
                Remarks = reviewRemarks,
                ActorUserId = actorUserId,
                ActorName = actorName,
                CreatedAt = now
            });
            await identityDb.SaveChangesAsync(cancellationToken);
            foreach (var entry in addedHistory)
            {
                entry.History.PartId = entry.Part.Id;
                entry.History.NewValue = JsonSerializer.Serialize(PartAuditSnapshot(entry.Part), JsonOptions);
            }
            if (addedHistory.Count > 0)
                await identityDb.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return DcInfoRequestActionResult.Updated;
        }

        changeRequest.Status = approved ? "Approved" : "Rejected";
        changeRequest.ReviewedByUserId = actorUserId;
        changeRequest.ReviewedByName = actorName;
        changeRequest.ReviewRemarks = reviewRemarks;
        changeRequest.ReviewedAt = now;
        request.UpdatedAt = now;
        request.History.Add(new DcInfoRequestHistory
        {
            Action = approved ? "ChangeRequestApproved" : "ChangeRequestRejected",
            PartId = changeRequest.PartId,
            PartCode = changeRequest.PartCode,
            PreviousValue = JsonSerializer.Serialize(new
            {
                changeRequest.Scope,
                changeRequest.Action,
                changeRequest.PartCode
            }, JsonOptions),
            NewValue = approved ? "Applied" : "Rejected",
            Remarks = reviewRemarks ?? changeRequest.Reason,
            ActorUserId = actorUserId,
            ActorName = actorName,
            CreatedAt = now
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoRequestActionResult.Updated;
    }

    public async Task<DcInfoDecisionResult> DecideAsync(
        int id,
        string userId,
        string actorName,
        string actorDesignation,
        bool approved,
        string? remarks,
        CancellationToken cancellationToken)
    {
        await using var transaction = await identityDb.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var request = await identityDb.DcInfoRequests
            .Include(item => item.ApprovalSteps)
            .Include(item => item.History)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null)
            return DcInfoDecisionResult.NotFound;
        if (request.Status != "Pending")
            return DcInfoDecisionResult.Conflict;

        var now = DateTimeOffset.UtcNow;
        var pendingSteps = request.ApprovalSteps.Where(step =>
            step.ApprovalRound == request.CurrentApprovalRound &&
            (step.Status == "Pending" || step.Status == "Waiting")).ToArray();
        if (pendingSteps.Length == 0)
            return DcInfoDecisionResult.Conflict;

        var decisionStep = pendingSteps.FirstOrDefault(step => step.ApproverUserId == userId);
        if (decisionStep is null)
        {
            foreach (var pendingStep in pendingSteps)
                pendingStep.Status = "Skipped";

            decisionStep = new DcInfoApprovalStep
            {
                RequestId = request.Id,
                ApprovalRound = request.CurrentApprovalRound,
                StepOrder = request.ApprovalSteps
                    .Where(step => step.ApprovalRound == request.CurrentApprovalRound)
                    .Select(step => step.StepOrder)
                    .DefaultIfEmpty(0)
                    .Max() + 1,
                ApproverUserId = userId,
                ApproverName = actorName,
                ApproverDesignation = actorDesignation,
                Status = approved ? "Approved" : "Rejected",
                Remarks = remarks,
                DecidedAt = now,
                CreatedAt = now
            };
            request.ApprovalSteps.Add(decisionStep);
        }
        else
        {
            decisionStep.Status = approved ? "Approved" : "Rejected";
            decisionStep.Remarks = remarks;
            decisionStep.DecidedAt = now;
            foreach (var otherStep in pendingSteps.Where(step => step.Id != decisionStep.Id))
                otherStep.Status = "Skipped";
        }

        request.CurrentApprovalStep = decisionStep.StepOrder;
        request.Status = approved ? "Approved" : "Rejected";
        request.CurrentApproverUserId = null;
        request.CurrentApproverName = null;
        request.CurrentApproverDesignation = null;
        request.UpdatedAt = now;
        request.History.Add(new DcInfoRequestHistory
        {
            Action = approved ? "Approved" : "Rejected",
            Remarks = remarks,
            ActorUserId = userId,
            ActorName = actorName,
            CreatedAt = now
        });
        await identityDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DcInfoDecisionResult.Updated;
    }

    private IQueryable<DcInfoRequest> RequestsWithApprovalSteps() =>
        identityDb.DcInfoRequests.AsNoTracking()
            .Include(request => request.ApprovalSteps)
            .Include(request => request.Parts)
            .Include(request => request.History)
            .Include(request => request.ChangeRequests);

    private static IQueryable<DcInfoRequest> ApplyFilters(
        IQueryable<DcInfoRequest> query,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search)
    {
        var normalizedStatus = status?.Trim();
        if (string.Equals(normalizedStatus, "Pending", StringComparison.OrdinalIgnoreCase))
            query = query.Where(request =>
                request.Status == "Pending" || request.Status == "PendingSuperAdmin");
        else if (string.Equals(normalizedStatus, "PendingSuperAdmin", StringComparison.OrdinalIgnoreCase))
            query = query.Where(request => request.Status == "PendingSuperAdmin");
        else if (string.Equals(normalizedStatus, "Approved", StringComparison.OrdinalIgnoreCase))
            query = query.Where(request => request.Status == "Approved");
        else if (string.Equals(normalizedStatus, "Rejected", StringComparison.OrdinalIgnoreCase))
            query = query.Where(request => request.Status == "Rejected");
        else if (string.Equals(normalizedStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            query = query.Where(request => request.Status == "Cancelled");
        return ApplyDateAndSearchFilters(query, fromDate, toDate, search);
    }

    private static IQueryable<DcInfoRequest> ApplyDateAndSearchFilters(
        IQueryable<DcInfoRequest> query,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search)
    {
        if (fromDate.HasValue)
        {
            var from = new DateTimeOffset(
                fromDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromMinutes(330));
            query = query.Where(request => request.CreatedAt >= from);
        }
        if (toDate.HasValue)
        {
            var until = new DateTimeOffset(
                toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromMinutes(330));
            query = query.Where(request => request.CreatedAt < until);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(request =>
                request.RequestNumber.Contains(term) ||
                request.DealerCode.Contains(term) ||
                request.DealerName.Contains(term) ||
                request.ChassisNo.Contains(term) ||
                request.CustomerName.Contains(term) ||
                request.PartCode.Contains(term) ||
                request.Parts.Any(part => part.PartCode.Contains(term)));
        }
        return query;
    }
}
