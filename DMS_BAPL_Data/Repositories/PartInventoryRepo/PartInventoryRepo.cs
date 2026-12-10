using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.PartInventoryRepo
{
    public partial class PartInventoryRepo : IPartInventoryRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly JobCardScannerDbContext _jobCardScannerContext;

        public PartInventoryRepo(
            BapldmsvadContext context,
            JobCardScannerDbContext jobCardScannerContext)
        {
            _context = context;
            _jobCardScannerContext = jobCardScannerContext;
        }

        async Task<int> IPartInventoryRepo.GetCurrentStockByItem(string itemCode, string? dealerCode, string? dealerLocation)
        {
            var item = await _context.PartsInventories
                .Where(x =>
                    x.ItemCode == itemCode &&
                    x.FinalStockFlag == "Y" &&
                    x.VendorCode == dealerCode &&
                    x.DealerLocation == dealerLocation)
                .Select(x => (int?)x.BatchClosingQty)
                .FirstOrDefaultAsync();

            return item ?? 0;
        }
        public async Task UpdateStock(PartsInventory partsInventory)
        {
            try
            {
                var lastBatch = await _context.PartsInventories
                    .Where(x => x.ItemCode == partsInventory.ItemCode && x.VendorCode == partsInventory.VendorCode && x.DealerLocation == partsInventory.DealerLocation)
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefaultAsync();

                int openingQty = lastBatch?.BatchClosingQty ?? 0;

                int closingQty = partsInventory.TransType switch
                {
                    "P" => openingQty + partsInventory.BatchTransQty, // Purchase
                    "S" => openingQty - partsInventory.BatchTransQty, // Sell
                    "TI" => openingQty + partsInventory.BatchTransQty, // Touch point inward/CounterBill delete
                    "TO" => openingQty - partsInventory.BatchTransQty, // Touch point out
                    "PI" => openingQty - partsInventory.BatchTransQty, // Return the Parts,
                    "SD" => openingQty + partsInventory.BatchTransQty, // Sale Bill is deleted
                    _ => throw new Exception("Invalid transaction type")
                };

                if (closingQty < 0)
                {
                    throw new InvalidOperationException(
                        $"Insufficient stock. " +
                        $"ItemCode: {partsInventory.ItemCode}, " +
                        $"DealerCode: {partsInventory.VendorCode}, " +
                        $"Location: {partsInventory.DealerLocation}, " +
                        $"Available: {openingQty}, " +
                        $"Required: {partsInventory.BatchTransQty}");
                }

                var newRecord = new PartsInventory
                {
                    TransId = Guid.NewGuid().ToString(),
                    ItemCode = partsInventory.ItemCode,
                    VoucherNo = partsInventory.VoucherNo ?? string.Empty,
                    TransType = partsInventory.TransType,
                    BatchNo = lastBatch?.BatchNo ?? "",
                    BatchOpeningQty = openingQty,
                    BatchTransQty = partsInventory.BatchTransQty,
                    BatchClosingQty = closingQty,
                    TransDate = DateOnly.FromDateTime(DateTime.Now),
                    DealerLocation = partsInventory.DealerLocation ?? string.Empty,
                    VendorCode = partsInventory.VendorCode ?? string.Empty,
                    FinalStockFlag = "Y",
                    TotalRate = partsInventory.TransType == "P" &&
                        !string.Equals(partsInventory.Potype, "B2C", StringComparison.OrdinalIgnoreCase) &&
                        partsInventory.TotalRate != 0
                            ? partsInventory.TotalRate
                            : lastBatch?.TotalRate ?? 0,
                    PurchaseRate = partsInventory.TransType == "P" &&
                        !string.Equals(partsInventory.Potype, "B2C", StringComparison.OrdinalIgnoreCase) &&
                        partsInventory.PurchaseRate != 0
                            ? partsInventory.PurchaseRate
                            : lastBatch?.PurchaseRate ?? 0,
                    Potype = partsInventory.Potype ?? string.Empty,
                    PostTransaction = lastBatch?.PostTransaction,
                    CreatedBy = partsInventory.CreatedBy,
                    CreatedDate = partsInventory.CreatedDate
                };

                if (lastBatch != null)
                    lastBatch.FinalStockFlag = "N";

                _context.PartsInventories.Add(newRecord);
            }
            catch
            {
                throw;
            }
        }
        async Task<IEnumerable<object>> IPartInventoryRepo.Get()
        {
            return await _context.PartsInventories
                .AsNoTracking()
                .ToListAsync();

        }
        async Task<IEnumerable<object>> IPartInventoryRepo.GetByItemCode(List<string> itemCodes)
        {
            var items = await _context.PartsInventories
                .Where(x => itemCodes.Contains(x.ItemCode))
                .AsNoTracking()
                .ToListAsync();

            return items;
        }
        async Task<IEnumerable<object>> IPartInventoryRepo.GetPartsByDealerAndDateRange(InventoryFilterViewModel inventoryFilterViewModel)
        {
            var query =
                from pi in _context.PartsInventories
                join im in _context.ItemMasters
                    on pi.ItemCode equals im.Itemcode
                where (string.IsNullOrWhiteSpace(inventoryFilterViewModel.DealerCode)
                        || pi.VendorCode == inventoryFilterViewModel.DealerCode)
                    && (!inventoryFilterViewModel.FromDate.HasValue
                        || pi.TransDate >= DateOnly.FromDateTime(inventoryFilterViewModel.FromDate.Value))
                    && (!inventoryFilterViewModel.ToDate.HasValue
                        || pi.TransDate <= DateOnly.FromDateTime(inventoryFilterViewModel.ToDate.Value))
                select new
                {
                    pi.ItemCode,
                    im.Itemname,
                    im.Itemdesc,
                    im.Hsncode,
                    ItemType = "Parts",
                    GroupName = "Spares",
                    im.Dlrprice,
                    pi.BatchOpeningQty,
                    pi.CreatedDate
                };

            var pageIndex = inventoryFilterViewModel.PageIndex;
            var pageSize = inventoryFilterViewModel.PageSize;

            var items = await query
                .AsNoTracking()
                .OrderBy(x => x.ItemCode)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return items.Select((x, index) => new
            {
                SrNo = ((pageIndex - 1) * pageSize) + index + 1,
                x.ItemCode,
                x.Itemname,
                x.Itemdesc,
                x.Hsncode,
                x.ItemType,
                x.GroupName,
                x.Dlrprice,
                x.BatchOpeningQty,
                x.CreatedDate
            });
        }

        async Task<IReadOnlyList<ItemLedgerEntryViewModel>> IPartInventoryRepo.GetItemLedger(
            ItemLedgerFilterViewModel filter,
            CancellationToken cancellationToken)
        {
            DateOnly? fromDate = filter.FromDate is null
                ? null
                : DateOnly.FromDateTime(filter.FromDate.Value.DateTime);
            DateOnly? toDate = filter.ToDate is null
                ? null
                : DateOnly.FromDateTime(filter.ToDate.Value.DateTime);
            var dealerCodes = (filter.DealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var itemCode = string.IsNullOrWhiteSpace(filter.ItemCode) ? null : filter.ItemCode.Trim();
            var locationCode = string.IsNullOrWhiteSpace(filter.LocationCode)
                ? null
                : filter.LocationCode.Trim();
            var locationDealerCode = string.IsNullOrWhiteSpace(filter.LocationDealerCode)
                ? null
                : filter.LocationDealerCode.Trim();
            static string ReferenceKey(string? dealerCode, string? reference) =>
                $"{dealerCode}\u001f{reference}";
            static string JoinDescription(params string?[] details)
                => string.Join(Environment.NewLine, details
                    .Where(detail => !string.IsNullOrWhiteSpace(detail))
                    .Select(detail => detail!.Trim()));
            static bool HasDocumentNumber(string? documentNumber) =>
                !string.IsNullOrWhiteSpace(documentNumber) &&
                !string.Equals(documentNumber.Trim(), "-", StringComparison.Ordinal);
            static string? PaymentMethodName(string? paymentAccount) =>
                paymentAccount?.Trim().ToUpperInvariant() switch
                {
                    "CASH" => "Cash",
                    "BANK" or "BANK TRANSFER" => "Bank Transfer",
                    "CHEQUE" => "Cheque",
                    "UPI" => "UPI",
                    _ => string.IsNullOrWhiteSpace(paymentAccount) ? null : paymentAccount.Trim()
                };

            var transactions = await _context.PartsInventories
                .AsNoTracking()
                .Where(transaction =>
                    (itemCode == null || transaction.ItemCode == itemCode) &&
                    (!toDate.HasValue || transaction.TransDate <= toDate.Value) &&
                    _context.LocationMasters.Any(location =>
                        location.Loccode == transaction.DealerLocation &&
                        location.Dealercode == transaction.VendorCode &&
                        location.Locareaidno == 2) &&
                    (locationCode == null || transaction.DealerLocation == locationCode) &&
                    (locationDealerCode == null || transaction.VendorCode == locationDealerCode) &&
                    (dealerCodes.Count == 0 ||
                     (transaction.VendorCode != null && dealerCodes.Contains(transaction.VendorCode))))
                .OrderBy(transaction => transaction.TransDate)
                .ThenBy(transaction => transaction.CreatedDate)
                .ThenBy(transaction => transaction.Id)
                .Select(transaction => new
                {
                    transaction.Id,
                    transaction.TransDate,
                    transaction.CreatedDate,
                    transaction.ItemCode,
                    transaction.VendorCode,
                    transaction.DealerLocation,
                    transaction.TransType,
                    transaction.Potype,
                    transaction.VoucherNo,
                    transaction.BatchOpeningQty,
                    transaction.BatchTransQty,
                    transaction.BatchClosingQty,
                    transaction.PurchaseRate
                })
                .ToListAsync(cancellationToken);

            if (transactions.Count == 0)
                return Array.Empty<ItemLedgerEntryViewModel>();

            var locationCodes = transactions
                .Select(transaction => transaction.DealerLocation)
                .Distinct()
                .ToList();
            var locations = await _context.LocationMasters
                .AsNoTracking()
                .Where(location =>
                    locationCodes.Contains(location.Loccode) &&
                    (locationDealerCode == null || location.Dealercode == locationDealerCode) &&
                    (dealerCodes.Count == 0 || dealerCodes.Contains(location.Dealercode)))
                .Select(location => new
                {
                    location.Dealercode,
                    location.Loccode,
                    location.Locname
                })
                .ToListAsync(cancellationToken);
            var locationNames = locations.ToDictionary(
                location => $"{location.Dealercode}\u001f{location.Loccode}",
                location => location.Locname,
                StringComparer.OrdinalIgnoreCase);

            var inRange = transactions
                .Where(transaction => !fromDate.HasValue || transaction.TransDate >= fromDate.Value)
                .ToList();
            var itemCodes = inRange
                .Select(transaction => transaction.ItemCode)
                .Distinct()
                .ToList();
            var itemMasters = await _context.ItemMasters
                .AsNoTracking()
                .Where(candidate =>
                    itemCodes.Contains(candidate.Itemcode) &&
                    (dealerCodes.Count == 0 ||
                     candidate.DealerCode == null ||
                     dealerCodes.Contains(candidate.DealerCode)))
                .Select(candidate => new
                {
                    candidate.Itemcode,
                    candidate.DealerCode,
                    candidate.Itemdesc,
                    candidate.Ipurrate,
                    candidate.Dlrprice,
                    candidate.Custprice
                })
                .ToListAsync(cancellationToken);
            var itemMastersByDealer = itemMasters
                .Where(candidate => !string.IsNullOrWhiteSpace(candidate.DealerCode))
                .GroupBy(
                    candidate => $"{candidate.DealerCode}\u001f{candidate.Itemcode}",
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var itemMastersByCode = itemMasters
                .Where(candidate => string.IsNullOrWhiteSpace(candidate.DealerCode))
                .GroupBy(candidate => candidate.Itemcode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var counterBillMovements = inRange
                .Where(transaction =>
                    string.Equals(transaction.Potype, "COUNTERBILL", StringComparison.OrdinalIgnoreCase) ||
                    (string.IsNullOrWhiteSpace(transaction.Potype) && transaction.TransType == "S"))
                .ToList();
            var billNumbers = counterBillMovements
                .Where(transaction => HasDocumentNumber(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var billHeadersByNumber = billNumbers.Count == 0
                ? new Dictionary<string, (
                    string BillType,
                    string? CashCreditAcc,
                    string? PartyName,
                    string? ChassisNo,
                    decimal BillAmount,
                    string? Remarks)>(
                    StringComparer.OrdinalIgnoreCase)
                : (await _context.CounterBillHeaders
                    .AsNoTracking()
                    .Where(header =>
                        billNumbers.Contains(header.BillNo) &&
                        (dealerCodes.Count == 0 ||
                         (header.DealerCode != null && dealerCodes.Contains(header.DealerCode))))
                    .Select(header => new
                    {
                        header.BillNo,
                        header.DealerCode,
                        header.BillType,
                        header.CashCreditAcc,
                        header.PartyName,
                        header.ChassisNo,
                        header.BillAmount,
                        header.Remarks
                    })
                    .ToListAsync(cancellationToken))
                    .GroupBy(header => ReferenceKey(header.DealerCode, header.BillNo), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group =>
                        {
                            var header = group.First();
                            return (
                                header.BillType,
                                header.CashCreditAcc,
                                header.PartyName,
                                header.ChassisNo,
                                header.BillAmount,
                                header.Remarks);
                        },
                        StringComparer.OrdinalIgnoreCase);
            var counterBillNumberByMovement = new Dictionary<int, string>();
            var movementsWithoutBillNo = counterBillMovements
                .Where(transaction => !HasDocumentNumber(transaction.VoucherNo))
                .ToList();
            if (movementsWithoutBillNo.Count > 0)
            {
                var billCreatedFrom = fromDate?.ToDateTime(TimeOnly.MinValue);
                var billCreatedToExclusive = toDate?.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var legacyBillLines = await (
                    from header in _context.CounterBillHeaders.AsNoTracking()
                    join detail in _context.CounterBillDetails.AsNoTracking()
                        on header.Id equals detail.CounterBillId
                    where itemCodes.Contains(detail.PartCode) &&
                          (dealerCodes.Count == 0 ||
                           (header.DealerCode != null && dealerCodes.Contains(header.DealerCode))) &&
                          (locationCode == null || header.LocCode == locationCode) &&
                          (locationDealerCode == null || header.DealerCode == locationDealerCode) &&
                          (!billCreatedFrom.HasValue || header.CreatedDate >= billCreatedFrom.Value) &&
                          (!billCreatedToExclusive.HasValue || header.CreatedDate < billCreatedToExclusive.Value)
                    select new
                    {
                        header.Id,
                        header.BillNo,
                        header.DealerCode,
                        header.LocCode,
                        header.BillType,
                        header.CashCreditAcc,
                        header.PartyName,
                        header.ChassisNo,
                        header.BillAmount,
                        header.Remarks,
                        header.CreatedDate,
                        detail.PartCode,
                        detail.Qty
                    })
                    .ToListAsync(cancellationToken);
                var groupedLegacyBillLines = legacyBillLines
                    .GroupBy(line => new
                    {
                        line.Id,
                        line.BillNo,
                        line.DealerCode,
                        line.LocCode,
                        line.BillType,
                        line.CashCreditAcc,
                        line.PartyName,
                        line.ChassisNo,
                        line.BillAmount,
                        line.Remarks,
                        line.CreatedDate,
                        line.PartCode
                    })
                    .Select(group => new
                    {
                        group.Key.Id,
                        group.Key.BillNo,
                        group.Key.DealerCode,
                        group.Key.LocCode,
                        group.Key.BillType,
                        group.Key.CashCreditAcc,
                        group.Key.PartyName,
                        group.Key.ChassisNo,
                        group.Key.BillAmount,
                        group.Key.Remarks,
                        group.Key.CreatedDate,
                        group.Key.PartCode,
                        Quantity = group.Sum(line => line.Qty)
                    })
                    .ToList();

                foreach (var movement in movementsWithoutBillNo)
                {
                    var matchingBills = groupedLegacyBillLines
                        .Where(bill =>
                            string.Equals(bill.DealerCode, movement.VendorCode, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(bill.LocCode, movement.DealerLocation, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(bill.PartCode, movement.ItemCode, StringComparison.OrdinalIgnoreCase) &&
                            bill.Quantity == movement.BatchTransQty &&
                            bill.CreatedDate.Date == movement.CreatedDate.Date)
                        .ToList();
                    if (matchingBills.Count != 1)
                        continue;

                    var bill = matchingBills[0];
                    counterBillNumberByMovement[movement.Id] = bill.BillNo;
                    billHeadersByNumber[ReferenceKey(bill.DealerCode, bill.BillNo)] = (
                        bill.BillType,
                        bill.CashCreditAcc,
                        bill.PartyName,
                        bill.ChassisNo,
                        bill.BillAmount,
                        bill.Remarks);
                }
            }

            var vehicleSaleNumbers = inRange
                .Where(transaction =>
                    (transaction.Potype == "VEHICLE_SALE" || transaction.Potype == "VEHICLE_SALE_REVERSAL") &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var vehicleSaleHeadersByNumber = new Dictionary<string, (
                string? CustomerName,
                string? BillingName,
                string? CashAccount,
                string? CustomerType,
                string? SaleType,
                string? FinancierName,
                decimal? TotalAmount,
                string? ChassisNo,
                string? RegistrationNo)>(StringComparer.OrdinalIgnoreCase);
            if (vehicleSaleNumbers.Count > 0)
            {
                var saleHeaders = await _context.VehicleSaleBillHeaders
                    .AsNoTracking()
                    .Where(header =>
                        vehicleSaleNumbers.Contains(header.SaleBillNo) &&
                        (dealerCodes.Count == 0 ||
                         (header.DealerCode != null && dealerCodes.Contains(header.DealerCode))))
                    .Select(header => new
                    {
                        header.Id,
                        header.SaleBillNo,
                        header.DealerCode,
                        header.CustomerName,
                        header.BillingName,
                        header.CashAccount,
                        header.CustomerType,
                        header.SaleType,
                        header.TotalAmount,
                        header.Financier
                    })
                    .ToListAsync(cancellationToken);
                var saleBillIds = saleHeaders.Select(header => header.Id).Distinct().ToList();
                var financierIds = saleHeaders
                    .Where(header => header.Financier.HasValue)
                    .Select(header => header.Financier!.Value)
                    .Distinct()
                    .ToList();
                var financierNames = financierIds.Count == 0
                    ? new Dictionary<int, string?>()
                    : await _context.LedgerMasters
                        .AsNoTracking()
                        .Where(ledger => financierIds.Contains(ledger.Id))
                        .Select(ledger => new { ledger.Id, ledger.LedgerName })
                        .ToDictionaryAsync(ledger => ledger.Id, ledger => ledger.LedgerName, cancellationToken);
                var saleDetailsByBillId = saleBillIds.Count == 0
                    ? new Dictionary<int, (string? ChassisNo, string? RegistrationNo)>()
                    : (await _context.VehicleSaleBillDetails
                        .AsNoTracking()
                        .Where(detail => saleBillIds.Contains(detail.VehicleSaleBillId))
                        .Select(detail => new
                        {
                            detail.VehicleSaleBillId,
                            detail.ChassisNo,
                            detail.RegNo
                        })
                        .ToListAsync(cancellationToken))
                        .GroupBy(detail => detail.VehicleSaleBillId)
                        .ToDictionary(
                            group => group.Key,
                            group => (
                                ChassisNo: string.Join(", ", group
                                    .Select(detail => detail.ChassisNo)
                                    .Where(value => !string.IsNullOrWhiteSpace(value))
                                    .Distinct()),
                                RegistrationNo: string.Join(", ", group
                                    .Select(detail => detail.RegNo)
                                    .Where(value => !string.IsNullOrWhiteSpace(value))
                                    .Distinct())));

                foreach (var header in saleHeaders)
                {
                    saleDetailsByBillId.TryGetValue(header.Id, out var saleDetails);
                    financierNames.TryGetValue(header.Financier ?? 0, out var financierName);
                    vehicleSaleHeadersByNumber[ReferenceKey(header.DealerCode, header.SaleBillNo)] =
                        (header.CustomerName, header.BillingName, header.CashAccount, header.CustomerType,
                        header.SaleType, financierName, header.TotalAmount,
                        saleDetails.ChassisNo, saleDetails.RegistrationNo);
                }
            }

            var purchaseNumbers = inRange
                .Where(transaction =>
                    transaction.TransType == "P" &&
                    transaction.Potype?.StartsWith("PARTS_INWARD:", StringComparison.OrdinalIgnoreCase) == true &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var purchaseDocumentsByMovement = new Dictionary<int, (
                string BillNumber,
                string InvoiceNo,
                string? PartyName,
                string? SourceType,
                string? PoType)>();
            if (purchaseNumbers.Count > 0)
            {
                var purchaseLines = await _context.PartsInwards
                    .AsNoTracking()
                    .Where(line =>
                        purchaseNumbers.Contains(line.InvoiceNo) &&
                        (itemCode == null || line.PartNo == itemCode) &&
                        (locationCode == null || line.LocCode == locationCode) &&
                        (locationDealerCode == null || line.DealerCode == locationDealerCode) &&
                        (dealerCodes.Count == 0 || dealerCodes.Contains(line.DealerCode)))
                    .Select(line => new
                    {
                        line.InvoiceNo,
                        line.PartNo,
                        line.DealerCode,
                        line.LocCode,
                        line.ItemQty,
                        line.PartyName,
                        line.PrefixNo,
                        line.DocumentNo,
                        line.SourceType,
                        line.PoType,
                        line.CreatedDate,
                        line.UpdatedDate,
                        line.InvoiceDate
                    })
                    .ToListAsync(cancellationToken);
                var purchasePartyCodes = purchaseLines
                    .Select(line => line.PartyName)
                    .Where(partyCode => !string.IsNullOrWhiteSpace(partyCode))
                    .Select(partyCode => partyCode!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var purchasePartyNames = purchasePartyCodes.Count == 0
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : (await _context.LedgerMasters
                        .AsNoTracking()
                        .Where(ledger =>
                            ledger.LedgerCode != null &&
                            purchasePartyCodes.Contains(ledger.LedgerCode) &&
                            (dealerCodes.Count == 0 ||
                             (ledger.DealerCode != null && dealerCodes.Contains(ledger.DealerCode))))
                        .Select(ledger => new
                        {
                            ledger.LedgerCode,
                            ledger.DealerCode,
                            ledger.LedgerName
                        })
                        .ToListAsync(cancellationToken))
                    .Where(ledger =>
                        !string.IsNullOrWhiteSpace(ledger.LedgerCode) &&
                        !string.IsNullOrWhiteSpace(ledger.LedgerName))
                    .GroupBy(
                        ledger => ReferenceKey(ledger.DealerCode, ledger.LedgerCode),
                        StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group => group.First().LedgerName!,
                        StringComparer.OrdinalIgnoreCase);
                var groupedPurchaseLines = purchaseLines
                    .GroupBy(line => new
                    {
                        line.InvoiceNo,
                        line.PartNo,
                        line.DealerCode,
                        line.LocCode,
                        MovementDate = (line.UpdatedDate ?? line.CreatedDate ?? line.InvoiceDate).Date
                    })
                    .Select(group => new
                    {
                        group.Key.InvoiceNo,
                        group.Key.PartNo,
                        group.Key.DealerCode,
                        group.Key.LocCode,
                        group.Key.MovementDate,
                        Quantity = group.Sum(line => line.ItemQty),
                        PartyName = group.Select(line => line.PartyName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)),
                        PrefixNo = group.Select(line => line.PrefixNo).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)),
                        DocumentNo = group.Select(line => line.DocumentNo).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)),
                        SourceType = group.Select(line => line.SourceType).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)),
                        PoType = group.Select(line => line.PoType).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                    })
                    .ToList();

                foreach (var transaction in inRange.Where(transaction =>
                    transaction.TransType == "P" &&
                    transaction.Potype?.StartsWith("PARTS_INWARD:", StringComparison.OrdinalIgnoreCase) == true))
                {
                    var matchingPurchases = groupedPurchaseLines
                        .Where(purchase =>
                            purchase.InvoiceNo == transaction.VoucherNo &&
                            purchase.PartNo == transaction.ItemCode &&
                            purchase.DealerCode == transaction.VendorCode &&
                            purchase.LocCode == transaction.DealerLocation &&
                            purchase.Quantity == transaction.BatchTransQty &&
                            purchase.MovementDate == transaction.CreatedDate.Date)
                        .ToList();
                    if (matchingPurchases.Count == 1)
                    {
                        var purchase = matchingPurchases[0];
                        var billNumber = !string.IsNullOrWhiteSpace(purchase.DocumentNo)
                            ? $"{purchase.PrefixNo?.Trim()}{purchase.DocumentNo.Trim()}"
                            : purchase.InvoiceNo;
                        var partyName = purchase.PartyName;
                        if (!string.IsNullOrWhiteSpace(partyName) &&
                            purchasePartyNames.TryGetValue(
                                ReferenceKey(purchase.DealerCode, partyName),
                                out var mappedPartyName))
                        {
                            partyName = mappedPartyName;
                        }

                        purchaseDocumentsByMovement[transaction.Id] =
                            (billNumber, purchase.InvoiceNo, partyName, purchase.SourceType, purchase.PoType);
                    }
                }
            }

            var stockAdjustmentNumbers = inRange
                .Where(transaction =>
                    transaction.TransType == "TI" &&
                    transaction.Potype == "B2C" &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var stockAdjustmentsByMovement = new Dictionary<int, (
                string AdjustmentNo,
                DateTime AdjustmentDate,
                string? Remarks,
                string Status,
                string CreatedBy,
                int CurrentStock,
                int UpdateStock,
                int AdjustmentQuantity,
                int FinalQty)>();
            if (stockAdjustmentNumbers.Count > 0)
            {
                var stockAdjustmentHeaders = await _context.PartStockAdjustments
                    .AsNoTracking()
                    .Where(adjustment =>
                        adjustment.PrefixNo != null &&
                        stockAdjustmentNumbers.Contains(adjustment.PrefixNo) &&
                        (dealerCodes.Count == 0 || dealerCodes.Contains(adjustment.DealerCode)))
                    .Select(adjustment => new
                    {
                        adjustment.Id,
                        adjustment.PrefixNo,
                        adjustment.AdjustmentDate,
                        adjustment.DealerCode,
                        adjustment.LocationCode,
                        adjustment.Remarks,
                        adjustment.Status,
                        adjustment.CreatedBy
                    })
                    .ToListAsync(cancellationToken);
                var adjustmentIds = stockAdjustmentHeaders
                    .Select(adjustment => adjustment.Id)
                    .Distinct()
                    .ToList();
                var stockAdjustmentDetails = adjustmentIds.Count == 0
                    ? new List<PartStockAdjustmentDetail>()
                    : await _context.PartStockAdjustmentDetails
                        .AsNoTracking()
                        .Where(detail =>
                            adjustmentIds.Contains(detail.AdjustmentId) &&
                            itemCodes.Contains(detail.PartNo))
                        .ToListAsync(cancellationToken);

                foreach (var transaction in inRange.Where(transaction =>
                    transaction.TransType == "TI" &&
                    transaction.Potype == "B2C" &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo)))
                {
                    var matchingHeaders = stockAdjustmentHeaders
                        .Where(adjustment =>
                            adjustment.PrefixNo == transaction.VoucherNo &&
                            adjustment.DealerCode == transaction.VendorCode &&
                            adjustment.LocationCode == transaction.DealerLocation)
                        .ToList();
                    if (matchingHeaders.Count != 1)
                        continue;

                    var header = matchingHeaders[0];
                    var matchingDetails = stockAdjustmentDetails
                    .Where(detail =>
                        detail.AdjustmentId == header.Id &&
                        detail.PartNo == transaction.ItemCode)
                        .ToList();
                    if (matchingDetails.Count != 1)
                        continue;

                    var detail = matchingDetails[0];
                    stockAdjustmentsByMovement[transaction.Id] = (
                        header.PrefixNo!,
                        header.AdjustmentDate,
                        header.Remarks,
                        header.Status,
                        header.CreatedBy,
                        detail.CurrentStock,
                        detail.UpdateStock,
                        detail.UpQuantityStg,
                        detail.FinalQty);
                }
            }

            var transferNumbers = inRange
                .Where(transaction =>
                    (transaction.TransType == "TI" || transaction.TransType == "TO") &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var transferByNumber = new Dictionary<string, (
                string? DealerCode,
                string IssuingLocationCode,
                string ReceivingLocationCode,
                string? Remarks)>(
                StringComparer.OrdinalIgnoreCase);
            if (transferNumbers.Count > 0)
            {
                var transferRows = await _context.VehicleStockTransferHeaders
                    .AsNoTracking()
                    .Where(header =>
                        transferNumbers.Contains(header.TransferNo) &&
                        (dealerCodes.Count == 0 ||
                         (header.DealerCode != null && dealerCodes.Contains(header.DealerCode))))
                    .Select(header => new
                    {
                        header.TransferNo,
                        header.DealerCode,
                        header.IssuingLocationCode,
                        header.ReceivingLocationCode,
                        header.Remarks
                    })
                    .ToListAsync(cancellationToken);
                var transferLocationKeys = transferRows
                    .SelectMany(transfer => new[]
                    {
                        ReferenceKey(transfer.DealerCode, transfer.IssuingLocationCode),
                        ReferenceKey(transfer.DealerCode, transfer.ReceivingLocationCode)
                    })
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var transferLocationDealerCodes = transferRows
                    .Select(transfer => transfer.DealerCode)
                    .Where(code => !string.IsNullOrWhiteSpace(code))
                    .Select(code => code!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var transferLocationCodes = transferRows
                    .SelectMany(transfer => new[]
                    {
                        transfer.IssuingLocationCode,
                        transfer.ReceivingLocationCode
                    })
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (transferLocationDealerCodes.Count > 0 && transferLocationCodes.Count > 0)
                {
                    var transferLocations = await _context.LocationMasters
                        .AsNoTracking()
                        .Where(location =>
                            transferLocationDealerCodes.Contains(location.Dealercode) &&
                            transferLocationCodes.Contains(location.Loccode))
                        .Select(location => new
                        {
                            location.Dealercode,
                            location.Loccode,
                            location.Locname
                        })
                        .ToListAsync(cancellationToken);
                    foreach (var location in transferLocations)
                    {
                        var locationKey = ReferenceKey(location.Dealercode, location.Loccode);
                        if (transferLocationKeys.Contains(locationKey))
                            locationNames.TryAdd(locationKey, location.Locname);
                    }
                }
                transferByNumber = transferRows
                    .GroupBy(
                        transfer => ReferenceKey(transfer.DealerCode, transfer.TransferNo),
                        StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group =>
                        {
                            var transfer = group.First();
                            return (
                                transfer.DealerCode,
                                transfer.IssuingLocationCode,
                                transfer.ReceivingLocationCode,
                                transfer.Remarks);
                        },
                        StringComparer.OrdinalIgnoreCase);
            }

            var d2dTransferNumbers = inRange
                .Where(transaction =>
                    (transaction.Potype == "D2D-SOURCE" || transaction.Potype == "D2D-TARGET") &&
                    !string.IsNullOrWhiteSpace(transaction.VoucherNo))
                .Select(transaction => transaction.VoucherNo)
                .Distinct()
                .ToList();
            var d2dCounterparts = d2dTransferNumbers.Count == 0
                ? new List<(string VoucherNo, string ItemCode, string TransType, string? VendorCode, string DealerLocation, int Quantity, DateTime CreatedDate)>()
                : (await _context.PartsInventories
                    .AsNoTracking()
                    .Where(transaction =>
                        itemCodes.Contains(transaction.ItemCode) &&
                        d2dTransferNumbers.Contains(transaction.VoucherNo) &&
                        (transaction.Potype == "D2D-SOURCE" || transaction.Potype == "D2D-TARGET"))
                    .Select(transaction => new
                    {
                        transaction.VoucherNo,
                        transaction.ItemCode,
                        transaction.TransType,
                        transaction.VendorCode,
                        transaction.DealerLocation,
                        Quantity = transaction.BatchTransQty,
                        transaction.CreatedDate
                    })
                    .ToListAsync(cancellationToken))
                    .Select(transaction => (
                        transaction.VoucherNo,
                        transaction.ItemCode,
                        transaction.TransType,
                        transaction.VendorCode,
                        transaction.DealerLocation,
                        transaction.Quantity,
                        transaction.CreatedDate))
                    .ToList();

            var d2dDealerCodes = d2dCounterparts
                .Where(transaction => !string.IsNullOrWhiteSpace(transaction.VendorCode))
                .Select(transaction => transaction.VendorCode!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var d2dLocationCodes = d2dCounterparts
                .Select(transaction => transaction.DealerLocation)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (d2dDealerCodes.Count > 0 && d2dLocationCodes.Count > 0)
            {
                var d2dLocations = await _context.LocationMasters
                    .AsNoTracking()
                    .Where(location =>
                        d2dDealerCodes.Contains(location.Dealercode) &&
                        d2dLocationCodes.Contains(location.Loccode))
                    .Select(location => new
                    {
                        location.Dealercode,
                        location.Loccode,
                        location.Locname
                    })
                    .ToListAsync(cancellationToken);
                foreach (var location in d2dLocations)
                {
                    locationNames.TryAdd(
                        $"{location.Dealercode}\u001f{location.Loccode}",
                        location.Locname);
                }
            }

            var ledgerDealerCodes = transactions
                .Select(transaction => transaction.VendorCode)
                .Concat(d2dCounterparts.Select(transaction => transaction.VendorCode))
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var dealerNames = ledgerDealerCodes.Count == 0
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : (await _context.DealerMasters
                    .AsNoTracking()
                    .Where(dealer => ledgerDealerCodes.Contains(dealer.Dealercode))
                    .Select(dealer => new
                    {
                        dealer.Dealercode,
                        dealer.Compname
                    })
                    .ToListAsync(cancellationToken))
                .GroupBy(dealer => dealer.Dealercode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().Compname,
                    StringComparer.OrdinalIgnoreCase);

            string FormatDealerLocation(string? dealerCode, string? locationCode)
            {
                var dealerName = !string.IsNullOrWhiteSpace(dealerCode) &&
                                 dealerNames.TryGetValue(dealerCode, out var mappedDealerName)
                    ? $"{mappedDealerName} ({dealerCode})"
                    : dealerCode;
                var locationName = !string.IsNullOrWhiteSpace(locationCode) &&
                                   locationNames.TryGetValue(
                                       ReferenceKey(dealerCode, locationCode),
                                       out var mappedLocationName)
                    ? $"{mappedLocationName} ({locationCode})"
                    : locationCode;

                return string.Join(", ", new[]
                    {
                        string.IsNullOrWhiteSpace(dealerName) ? null : $"Dealer: {dealerName}",
                        string.IsNullOrWhiteSpace(locationName) ? null : $"Warehouse: {locationName}"
                    }
                    .Where(detail => !string.IsNullOrWhiteSpace(detail)));
            }

            var jobCardTransactions = inRange
                .Where(transaction =>
                    (transaction.TransType == "S" || transaction.TransType == "PI") &&
                    (transaction.Potype == "B2B" || transaction.Potype == "B2C"))
                .ToList();
            var jobCardDocumentsByMovement = new Dictionary<int, string>();
            var jobCardDescriptionsByMovement = new Dictionary<int, string>();
            if (jobCardTransactions.Count > 0)
            {
                var jobFrom = fromDate?.ToDateTime(TimeOnly.MinValue);
                var jobToExclusive = toDate?.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var materialIssues = await _context.MaterialTransfers
                    .AsNoTracking()
                    .Where(issue =>
                        (itemCode == null || issue.ItemCode == itemCode) &&
                        (issue.JobId != null || issue.B2BJobCardId != null) &&
                        (!jobFrom.HasValue || issue.CreatedDate >= jobFrom.Value) &&
                        (!jobToExclusive.HasValue || issue.CreatedDate < jobToExclusive.Value) &&
                        (dealerCodes.Count == 0 ||
                         (issue.DealerCode != null && dealerCodes.Contains(issue.DealerCode))))
                    .Select(issue => new
                    {
                        issue.JobId,
                        issue.B2BJobCardId,
                        issue.ItemCode,
                        issue.DealerCode,
                        issue.DealerLocation,
                        issue.Quantity,
                        issue.CreatedDate
                    })
                    .ToListAsync(cancellationToken);
                var groupedIssues = materialIssues
                    .Where(issue => issue.JobId.HasValue)
                    .GroupBy(issue => new
                    {
                        issue.JobId,
                        issue.ItemCode,
                        issue.DealerCode,
                        issue.DealerLocation,
                        issue.CreatedDate
                    })
                    .Select(group => new
                    {
                        group.Key.JobId,
                        group.Key.ItemCode,
                        group.Key.DealerCode,
                        group.Key.DealerLocation,
                        group.Key.CreatedDate,
                        Quantity = group.Sum(issue => issue.Quantity)
                    })
                    .ToList();
                var jobIds = groupedIssues
                    .Where(issue => issue.JobId.HasValue)
                    .Select(issue => issue.JobId!.Value)
                    .Distinct()
                    .ToList();
                var jobCardNumbers = await _context.JobCardHeaders
                    .AsNoTracking()
                    .Where(job => jobIds.Contains(job.Id))
                    .Select(job => new
                    {
                        job.Id,
                        job.Jobprefix,
                        JobNumber = job.JobNo ?? job.ManualjobNo
                    })
                    .ToDictionaryAsync(
                        job => job.Id,
                        job => job.JobNumber.HasValue
                            ? $"{job.Jobprefix}{job.JobNumber.Value}"
                            : null,
                        cancellationToken);
                var jobCardCustomers = jobIds.Count == 0
                    ? new List<(int JobCardHeaderId, string? CustomerName, string? ChassisNo, string? RegistrationNo)>()
                    : (await _context.JobCardCustomers
                        .AsNoTracking()
                        .Where(customer => jobIds.Contains(customer.JobCardHeaderId))
                        .Select(customer => new
                        {
                            customer.JobCardHeaderId,
                            customer.CustomerName,
                            customer.ChassisNo,
                            customer.RegisterNo
                        })
                        .ToListAsync(cancellationToken))
                        .Select(customer => (
                            JobCardHeaderId: customer.JobCardHeaderId,
                            CustomerName: customer.CustomerName,
                            ChassisNo: customer.ChassisNo,
                            RegistrationNo: customer.RegisterNo))
                        .ToList();
                var jobCardCustomersById = jobCardCustomers
                    .GroupBy(customer => customer.JobCardHeaderId)
                    .ToDictionary(group => group.Key, group => group.First());

                foreach (var transaction in jobCardTransactions.Where(transaction => transaction.Potype == "B2C"))
                {
                    var matchingIssues = groupedIssues
                        .Where(issue =>
                            issue.ItemCode == transaction.ItemCode &&
                            issue.DealerCode == transaction.VendorCode &&
                            issue.DealerLocation == transaction.DealerLocation &&
                            issue.Quantity == transaction.BatchTransQty &&
                            issue.CreatedDate == transaction.CreatedDate &&
                            issue.JobId.HasValue)
                        .ToList();
                    if (matchingIssues.Count == 1)
                    {
                        var jobId = matchingIssues[0].JobId!.Value;
                        jobCardNumbers.TryGetValue(jobId, out var jobCardNumber);
                        if (!string.IsNullOrWhiteSpace(jobCardNumber))
                            jobCardDocumentsByMovement[transaction.Id] = jobCardNumber;

                        var hasCustomer = jobCardCustomersById.TryGetValue(jobId, out var customer);
                        jobCardDescriptionsByMovement[transaction.Id] = JoinDescription(
                            transaction.TransType == "PI" ? "Job Card Parts Return" : "Job Card Issue",
                            string.IsNullOrWhiteSpace(jobCardNumber) ? null : $"Job Card No: {jobCardNumber}",
                            string.IsNullOrWhiteSpace(hasCustomer ? customer.CustomerName : null)
                                ? null
                                : $"Customer: {customer.CustomerName}",
                            string.IsNullOrWhiteSpace(hasCustomer ? customer.ChassisNo : null)
                                ? null
                                : $"Chassis: {customer.ChassisNo}",
                            string.IsNullOrWhiteSpace(hasCustomer ? customer.RegistrationNo : null)
                                ? null
                                : $"Registration: {customer.RegistrationNo}");
                    }
                }

                var b2bJobCardIds = materialIssues
                    .Where(issue => issue.B2BJobCardId.HasValue)
                    .Select(issue => issue.B2BJobCardId!.Value)
                    .Distinct()
                    .ToList();
                if (b2bJobCardIds.Count > 0)
                {
                    var b2bJobCards = await _jobCardScannerContext.JobCards
                        .AsNoTracking()
                        .Where(job => b2bJobCardIds.Contains(job.Id))
                        .Select(job => new
                        {
                            job.Id,
                            job.JobCardNumber,
                            CustomerName = job.Customer == null ? null : job.Customer.Name,
                            ChassisNo = job.Vehicle == null ? null : job.Vehicle.Vin,
                            RegistrationNo = job.Vehicle == null ? null : job.Vehicle.RegNo
                        })
                        .ToDictionaryAsync(job => job.Id, cancellationToken);

                    foreach (var transaction in jobCardTransactions.Where(transaction => transaction.Potype == "B2B"))
                    {
                        var matchingJobCardIds = materialIssues
                            .Where(issue =>
                                issue.B2BJobCardId.HasValue &&
                                issue.ItemCode == transaction.ItemCode &&
                                issue.DealerCode == transaction.VendorCode &&
                                issue.DealerLocation == transaction.DealerLocation &&
                                issue.Quantity == transaction.BatchTransQty &&
                                issue.CreatedDate == transaction.CreatedDate)
                            .Select(issue => issue.B2BJobCardId!.Value)
                            .Distinct()
                            .ToList();

                        if (matchingJobCardIds.Count != 1 ||
                            !b2bJobCards.TryGetValue(matchingJobCardIds[0], out var jobCard))
                            continue;

                        jobCardDocumentsByMovement[transaction.Id] = jobCard.JobCardNumber;
                        jobCardDescriptionsByMovement[transaction.Id] = JoinDescription(
                            transaction.TransType == "PI" ? "Job Card Parts Return" : "Job Card Issue",
                            $"Job Card No: {jobCard.JobCardNumber}",
                            string.IsNullOrWhiteSpace(jobCard.CustomerName) ? null : $"Customer: {jobCard.CustomerName}",
                            string.IsNullOrWhiteSpace(jobCard.ChassisNo) ? null : $"Chassis: {jobCard.ChassisNo}",
                            string.IsNullOrWhiteSpace(jobCard.RegistrationNo) ? null : $"Registration: {jobCard.RegistrationNo}");
                    }
                }
            }

            var balances = new Dictionary<(string? DealerCode, string? Location, string ItemCode), int>();
            static (string? DealerCode, string? Location, string ItemCode) BalanceKey(
                string? dealerCode,
                string? location,
                string itemCode) => (dealerCode, location, itemCode);

            foreach (var transaction in transactions.Where(transaction =>
                fromDate.HasValue && transaction.TransDate < fromDate.Value))
            {
                balances[BalanceKey(transaction.VendorCode, transaction.DealerLocation, transaction.ItemCode)] =
                    transaction.BatchClosingQty;
            }

            var purchaseRates = new Dictionary<(string? DealerCode, string? Location, string ItemCode), decimal>();
            foreach (var transaction in transactions.Where(transaction =>
                fromDate.HasValue &&
                transaction.TransDate < fromDate.Value &&
                transaction.PurchaseRate > 0))
            {
                purchaseRates[BalanceKey(transaction.VendorCode, transaction.DealerLocation, transaction.ItemCode)] =
                    transaction.PurchaseRate;
            }

            var result = new List<ItemLedgerEntryViewModel>(inRange.Count);
            foreach (var transaction in inRange)
            {
                var key = BalanceKey(
                    transaction.VendorCode,
                    transaction.DealerLocation,
                    transaction.ItemCode);
                if (transaction.PurchaseRate > 0)
                    purchaseRates[key] = transaction.PurchaseRate;

                var locationKey = $"{transaction.VendorCode}\u001f{transaction.DealerLocation}";
                if (!balances.ContainsKey(key))
                    balances[key] = transaction.BatchOpeningQty;
                balances[key] = transaction.BatchClosingQty;

                var delta = transaction.BatchClosingQty - transaction.BatchOpeningQty;
                var purchaseType = transaction.Potype?.Trim().ToUpperInvariant() ?? string.Empty;
                if (purchaseType.Length == 0 &&
                    (counterBillNumberByMovement.ContainsKey(transaction.Id) ||
                     (HasDocumentNumber(transaction.VoucherNo) &&
                      billHeadersByNumber.ContainsKey(
                          ReferenceKey(transaction.VendorCode, transaction.VoucherNo)))))
                {
                    purchaseType = "COUNTERBILL";
                }
                var isStockAdjustment = stockAdjustmentsByMovement.TryGetValue(
                    transaction.Id,
                    out var stockAdjustment);
                string? documentNumber = isStockAdjustment
                    ? stockAdjustment.AdjustmentNo
                    : purchaseType switch
                {
                    "COUNTERBILL" when counterBillNumberByMovement.TryGetValue(
                        transaction.Id,
                        out var legacyCounterBillNumber) => legacyCounterBillNumber,
                    "B2B" or "B2C" when jobCardDocumentsByMovement.TryGetValue(transaction.Id, out var jobCardNumber) =>
                        jobCardNumber,
                    _ when purchaseType.StartsWith("PARTS_INWARD:", StringComparison.OrdinalIgnoreCase) &&
                        transaction.TransType == "P" &&
                        purchaseDocumentsByMovement.TryGetValue(transaction.Id, out var purchaseDocument) =>
                            purchaseDocument.BillNumber,
                    _ => HasDocumentNumber(transaction.VoucherNo) ? transaction.VoucherNo : null
                };
                var description = isStockAdjustment
                    ? JoinDescription(
                        "Transaction: Stock Adjustment",
                        $"Adjustment No: {stockAdjustment.AdjustmentNo}",
                        $"Adjustment Date: {stockAdjustment.AdjustmentDate:dd/MM/yyyy}",
                        $"Stock Before: {stockAdjustment.CurrentStock}",
                        $"Change: {stockAdjustment.AdjustmentQuantity:+0;-0;0}",
                        $"Stock After: {stockAdjustment.FinalQty}",
                        string.IsNullOrWhiteSpace(stockAdjustment.Remarks)
                            ? null
                            : $"Reason: {stockAdjustment.Remarks}",
                        FormatDealerLocation(transaction.VendorCode, transaction.DealerLocation))
                    : purchaseType switch
                {
                    "LOCAL" when transaction.TransType == "P" =>
                        JoinDescription("Local Purchase", documentNumber == null ? null : $"Bill No: {documentNumber}"),
                    _ when purchaseType.StartsWith("PARTS_INWARD:", StringComparison.OrdinalIgnoreCase) &&
                        transaction.TransType == "P" &&
                        purchaseDocumentsByMovement.TryGetValue(transaction.Id, out var purchaseDoc) =>
                            JoinDescription(
                                "Purchase",
                                documentNumber == null ? null : $"Bill No: {documentNumber}",
                                !string.Equals(documentNumber, purchaseDoc.InvoiceNo, StringComparison.OrdinalIgnoreCase)
                                    ? $"Supplier Invoice: {purchaseDoc.InvoiceNo}"
                                    : null,
                                string.IsNullOrWhiteSpace(purchaseDoc.PartyName)
                                    ? null
                                    : $"From: {purchaseDoc.PartyName}",
                                string.IsNullOrWhiteSpace(purchaseDoc.SourceType)
                                    ? null
                                    : $"Source: {purchaseDoc.SourceType}",
                                string.IsNullOrWhiteSpace(purchaseDoc.PoType)
                                    ? null
                                    : $"Purchase Type: {purchaseDoc.PoType}"),
                    "COUNTERBILL" =>
                        billHeadersByNumber.TryGetValue(
                            ReferenceKey(transaction.VendorCode, documentNumber),
                            out var billHeader)
                            ? JoinDescription(
                                transaction.TransType == "S"
                                    ? (string.IsNullOrWhiteSpace(billHeader.BillType) ? "Counter Bill Sale" : billHeader.BillType)
                                    : "Counter Bill Stock Movement",
                                string.IsNullOrWhiteSpace(billHeader.BillType)
                                    ? null
                                    : $"Payment Mode: {billHeader.BillType}",
                                string.Equals(
                                    billHeader.BillType,
                                    "Credit",
                                    StringComparison.OrdinalIgnoreCase)
                                    ? null
                                    : PaymentMethodName(billHeader.CashCreditAcc) is { } paymentMethod
                                        && !string.Equals(
                                            paymentMethod,
                                            billHeader.BillType,
                                            StringComparison.OrdinalIgnoreCase)
                                        ? $"Payment Method: {paymentMethod}"
                                        : null,
                                string.IsNullOrWhiteSpace(billHeader.PartyName)
                                    ? null
                                    : $"{(transaction.TransType == "S" ? "To" : "From")}: {billHeader.PartyName}",
                                string.IsNullOrWhiteSpace(billHeader.ChassisNo)
                                    ? null
                                    : $"Chassis: {billHeader.ChassisNo}",
                                documentNumber == null ? null : $"Bill No: {documentNumber}",
                                $"Bill Amount: {billHeader.BillAmount:N2}",
                                string.IsNullOrWhiteSpace(billHeader.Remarks)
                                    ? null
                                    : $"Details: {billHeader.Remarks}")
                            : JoinDescription(
                                "Counter Bill",
                                documentNumber == null ? null : $"Bill No: {documentNumber}"),
                    "VEHICLE_SALE" when transaction.TransType == "S" =>
                        vehicleSaleHeadersByNumber.TryGetValue(
                            ReferenceKey(transaction.VendorCode, documentNumber),
                            out var saleHeader)
                            ? JoinDescription(
                                "Vehicle Sale",
                                documentNumber == null ? null : $"Bill No: {documentNumber}",
                                string.IsNullOrWhiteSpace(saleHeader.CustomerType)
                                    ? null
                                    : $"Customer Type: {saleHeader.CustomerType}",
                                string.IsNullOrWhiteSpace(saleHeader.CustomerName)
                                    ? null
                                    : $"To: {saleHeader.CustomerName}",
                                string.IsNullOrWhiteSpace(saleHeader.BillingName)
                                    ? null
                                    : $"Billing Name: {saleHeader.BillingName}",
                                string.IsNullOrWhiteSpace(saleHeader.ChassisNo)
                                    ? null
                                    : $"Chassis: {saleHeader.ChassisNo}",
                                string.IsNullOrWhiteSpace(saleHeader.RegistrationNo)
                                    ? null
                                    : $"Registration: {saleHeader.RegistrationNo}",
                                string.IsNullOrWhiteSpace(saleHeader.SaleType)
                                    ? null
                                    : $"Payment Mode: {saleHeader.SaleType}",
                                string.Equals(
                                    saleHeader.SaleType,
                                    "Cash",
                                    StringComparison.OrdinalIgnoreCase) &&
                                PaymentMethodName(saleHeader.CashAccount) is { } paymentMethod &&
                                !string.Equals(
                                    paymentMethod,
                                    saleHeader.SaleType,
                                    StringComparison.OrdinalIgnoreCase)
                                    ? $"Payment Method: {PaymentMethodName(saleHeader.CashAccount)}"
                                    : null,
                                string.Equals(
                                    saleHeader.SaleType,
                                    "Credit",
                                    StringComparison.OrdinalIgnoreCase) &&
                                !string.IsNullOrWhiteSpace(saleHeader.FinancierName)
                                    ? $"Financier: {saleHeader.FinancierName}"
                                    : null,
                                saleHeader.TotalAmount.HasValue
                                    ? $"Total Amount: {saleHeader.TotalAmount.Value:N2}"
                                    : null)
                            : JoinDescription(
                                "Vehicle Sale",
                                documentNumber == null ? null : $"Bill No: {documentNumber}"),
                    "VEHICLE_SALE_REVERSAL" when transaction.TransType == "SD" =>
                        JoinDescription(
                            "Vehicle Sale Reversal",
                            documentNumber == null ? null : $"Bill No: {documentNumber}"),
                    "B2B" when transaction.TransType is "S" or "PI" =>
                        jobCardDescriptionsByMovement.TryGetValue(transaction.Id, out var b2bJobCardDescription)
                            ? b2bJobCardDescription
                            : JoinDescription(
                                transaction.TransType == "PI" ? "Job Card Parts Return" : "Job Card Issue",
                                documentNumber == null ? null : $"Job Card No: {documentNumber}"),
                    "B2C" when transaction.TransType is "S" or "PI" =>
                        jobCardDescriptionsByMovement.TryGetValue(transaction.Id, out var jobCardDescription)
                            ? jobCardDescription
                            : JoinDescription(
                                transaction.TransType == "PI" ? "Job Card Parts Return" : "Job Card Issue",
                                documentNumber == null ? null : $"Job Card No: {documentNumber}"),
                    "B2C" when transaction.TransType == "P" =>
                        JoinDescription(
                            "Lot Inspection Stock Receipt",
                            documentNumber == null ? null : $"Reference: {documentNumber}",
                            $"Quantity Received: {transaction.BatchTransQty}"),
                    _ => transaction.TransType switch
                    {
                        "P" => JoinDescription(
                            "Purchase",
                            documentNumber == null ? null : $"Bill No: {documentNumber}"),
                        "S" => JoinDescription(
                            "Sale / Issue",
                            documentNumber == null ? null : $"Reference: {documentNumber}"),
                        "TI" => JoinDescription(
                            "Stock Transfer In",
                            documentNumber == null ? null : $"Transfer No: {documentNumber}"),
                        "TO" => JoinDescription(
                            "Stock Transfer Out",
                            documentNumber == null ? null : $"Transfer No: {documentNumber}"),
                        "PI" => JoinDescription(
                            "Parts Return",
                            documentNumber == null ? null : $"Reference: {documentNumber}"),
                        "SD" => JoinDescription(
                            "Sale Reversal",
                            documentNumber == null ? null : $"Reference: {documentNumber}"),
                        _ => string.IsNullOrWhiteSpace(transaction.Potype)
                            ? "Inventory Adjustment"
                            : JoinDescription(
                                $"{transaction.Potype} {transaction.TransType}",
                                string.IsNullOrWhiteSpace(transaction.VoucherNo)
                                    ? null
                                    : $"Reference: {transaction.VoucherNo}")
                    }
                };
                var hasLocationTransfer = transferByNumber.TryGetValue(
                    ReferenceKey(transaction.VendorCode, documentNumber),
                    out var transfer) &&
                    purchaseType == "LOCATION_TRANSFER";
                var type = isStockAdjustment
                    ? "Stock adjustment"
                    : purchaseType == "COUNTERBILL"
                        ? "Counter"
                        : purchaseType.StartsWith("D2D-", StringComparison.Ordinal)
                            ? "Part D2D"
                            : purchaseType == "LOCATION_TRANSFER"
                                ? "Part transfer"
                                : (purchaseType is "B2B" or "B2C") &&
                                  (transaction.TransType is "S" or "PI")
                                    ? "Job card"
                                    : (purchaseType == "LOCAL" ||
                                       purchaseType.StartsWith("PARTS_INWARD:", StringComparison.Ordinal))
                                        ? "Purchase"
                                    : "Transaction";
                if (hasLocationTransfer)
                {
                    description = JoinDescription(
                        "Transaction: Location Transfer",
                        $"Transfer No: {documentNumber}",
                        $"From: {FormatDealerLocation(
                            transfer.DealerCode ?? transaction.VendorCode,
                            transfer.IssuingLocationCode)}",
                        $"To: {FormatDealerLocation(
                            transfer.DealerCode ?? transaction.VendorCode,
                            transfer.ReceivingLocationCode)}",
                        $"Quantity: {transaction.BatchTransQty}",
                        string.IsNullOrWhiteSpace(transfer.Remarks)
                            ? null
                            : $"Details: {transfer.Remarks}");
                }

                var isDealerTransfer = false;
                if (transaction.Potype is "D2D-SOURCE" or "D2D-TARGET")
                {
                    var counterpart = d2dCounterparts.FirstOrDefault(candidate =>
                        candidate.VoucherNo == transaction.VoucherNo &&
                        candidate.ItemCode == transaction.ItemCode &&
                        candidate.TransType != transaction.TransType &&
                        candidate.Quantity == transaction.BatchTransQty &&
                        candidate.CreatedDate == transaction.CreatedDate &&
                        candidate.VendorCode != transaction.VendorCode &&
                        (candidate.TransType == "TI" || candidate.TransType == "TO"));
                    if (counterpart.VendorCode != null)
                    {
                        var sourceDealerCode = transaction.Potype == "D2D-SOURCE"
                            ? transaction.VendorCode
                            : counterpart.VendorCode;
                        var sourceLocationCode = transaction.Potype == "D2D-SOURCE"
                            ? transaction.DealerLocation
                            : counterpart.DealerLocation;
                        var destinationDealerCode = transaction.Potype == "D2D-SOURCE"
                            ? counterpart.VendorCode
                            : transaction.VendorCode;
                        var destinationLocationCode = transaction.Potype == "D2D-SOURCE"
                            ? counterpart.DealerLocation
                            : transaction.DealerLocation;
                        description = JoinDescription(
                            "Transaction: Dealer Transfer",
                            string.IsNullOrWhiteSpace(transaction.VoucherNo)
                                ? null
                                : $"Transfer No: {transaction.VoucherNo}",
                            $"From: {FormatDealerLocation(sourceDealerCode, sourceLocationCode)}",
                            $"To: {FormatDealerLocation(destinationDealerCode, destinationLocationCode)}",
                            $"Quantity: {transaction.BatchTransQty}");
                        isDealerTransfer = true;
                    }
                }
                if (!isStockAdjustment && !hasLocationTransfer && !isDealerTransfer)
                {
                    var movementLocation = FormatDealerLocation(
                        transaction.VendorCode,
                        transaction.DealerLocation);
                    description = JoinDescription(
                        $"Transaction: {description}",
                        string.IsNullOrWhiteSpace(movementLocation) ? null : $"At: {movementLocation}");
                }

                var balance = locationCode != null && locationDealerCode != null
                    ? transaction.BatchClosingQty
                    : balances
                        .Where(entry => string.Equals(
                            entry.Key.ItemCode,
                            transaction.ItemCode,
                            StringComparison.OrdinalIgnoreCase))
                        .Sum(entry => (decimal)entry.Value);

                var itemMasterKey = $"{transaction.VendorCode}\u001f{transaction.ItemCode}";
                var itemMaster = itemMastersByDealer.TryGetValue(itemMasterKey, out var dealerItemMaster)
                    ? dealerItemMaster
                    : itemMastersByCode.TryGetValue(transaction.ItemCode, out var defaultItemMaster)
                        ? defaultItemMaster
                        : null;
                var itemRate = purchaseRates.TryGetValue(key, out var previousPurchaseRate)
                    ? previousPurchaseRate
                    : itemMaster is null
                        ? 0
                        : itemMaster.Dlrprice > 0
                            ? itemMaster.Dlrprice
                            : itemMaster.Ipurrate;

                result.Add(new ItemLedgerEntryViewModel(
                    transaction.Id,
                    new DateTimeOffset(transaction.TransDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                    transaction.ItemCode,
                    itemMaster?.Itemdesc ?? string.Empty,
                    description,
                    type,
                    documentNumber,
                    transaction.VendorCode,
                    transaction.DealerLocation,
                    locationNames.TryGetValue(locationKey, out var locationName) ? locationName : null,
                    Math.Max(delta, 0),
                    Math.Max(-delta, 0),
                    balance,
                    itemRate,
                    itemMaster?.Custprice ?? 0));
            }

            return result;
        }
    }
}