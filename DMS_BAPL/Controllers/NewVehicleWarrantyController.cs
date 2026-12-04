using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.JobCardScanner;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMSBAPLAPI.Controllers;

/// <summary>One sold vehicle warranty-report row.</summary>
public sealed record NewVehicleWarrantyResponse(
    int Id,
    string DealerCode,
    string DealerName,
    string City,
    string State,
    string ChassisNo,
    string ItemCode,
    string DisplayName,
    string ModelName,
    string CustomerName,
    string? CustomerMobileNo,
    DateOnly? DateOfSale,
    string VehicleType,
    int? VehicleStandardWarrantyMonths,
    int? VehicleStandardWarrantyOdo,
    string? VehicleExtendedWarrantyName,
    int? VehicleExtendedWarrantyMonths,
    decimal? VehicleExtendedWarrantyOdo,
    DateOnly? DateOfStandardWarrantyExpiry,
    DateOnly? DateOfExtendedWarrantyExpiry,
    DateOnly? LastOdoReadingDate,
    int? OdoReadingAsPerLastDate,
    string CurrentWarrantyStatusAsPerDate,
    string CurrentWarrantyStatusAsPerOdo,
    string FinalWarrantyStatus);

/// <summary>A page of current DMS vehicle warranty report rows.</summary>
public sealed record NewVehicleWarrantyListResponse(
    IReadOnlyList<NewVehicleWarrantyResponse> Data,
    int TotalRecords);

/// <summary>Summary of a chassis-keyed warranty import.</summary>
public sealed record NewVehicleWarrantyImportResponse(
    int Inserted,
    int Updated,
    int Skipped,
    string Message);

[Authorize]
[ApiController]
[Route("api/new-vehicle-warranty")]
public sealed class NewVehicleWarrantyController : ControllerBase
{
    private const int PageSizeLimit = 500;
    private const int ImportRowLimit = 5000;
    private const string RequiredSaleStatus = "Invoiced";
    private readonly BapldmsvadContext _context;
    private readonly JobCardScannerDbContext _jobCardScanner;

    public NewVehicleWarrantyController(
        BapldmsvadContext context,
        JobCardScannerDbContext jobCardScanner)
    {
        _context = context;
        _jobCardScanner = jobCardScanner;
    }

    /// <summary>Returns current-DMS sold vehicles, scoped to the signed-in user's dealer access.</summary>
    [HttpGet("list")]
    [ProducesResponseType(typeof(NewVehicleWarrantyListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<NewVehicleWarrantyListResponse>> List(
        [FromQuery] string? dealerCode,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? search,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetDealerScope(dealerCode, out var dealerCodes))
            return Forbid();

        pageIndex = Math.Max(1, pageIndex);
        pageSize = Math.Clamp(pageSize, 1, PageSizeLimit);

        var query = BuildVehicleQuery(dealerCodes, fromDate, toDate, search);
        var totalRecords = await query.CountAsync(cancellationToken);
        var baseRows = await query
            .OrderByDescending(x => x.SaleDate)
            .ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var data = await EnrichRowsAsync(baseRows, cancellationToken);
        return Ok(new NewVehicleWarrantyListResponse(data, totalRecords));
    }

    /// <summary>Exports the filtered current-DMS warranty report as an Excel workbook.</summary>
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Export(
        [FromQuery] string? dealerCode,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? search,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetDealerScope(dealerCode, out var dealerCodes))
            return Forbid();

        var baseRows = await BuildVehicleQuery(dealerCodes, fromDate, toDate, search)
            .OrderByDescending(x => x.SaleDate)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

        var data = new List<NewVehicleWarrantyResponse>(baseRows.Count);
        foreach (var batch in baseRows.Chunk(PageSizeLimit))
            data.AddRange(await EnrichRowsAsync(batch.ToList(), cancellationToken));

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("New Vehicles Warranty");
        var headers = new[]
        {
            "SNo", "Dealer Code", "Dealer Name", "Dealer City", "Dealer State", "Chassis No",
            "Item Code", "Display Name", "Model Name", "Customer Name", "Customer Mobile No",
            "Date of Sale", "Vehicle Type", "Vehicle Standard Warranty (Months)",
            "Vehicle Standard Warranty (ODO Reading)", "Vehicle Extended Warranty Name",
            "Vehicle Extended Warranty (Months)", "Vehicle Extended Warranty (ODO Reading)",
            "Date of Standard Warranty Expiry (as per Date)",
            "Date of Extended Warranty Expiry (as per Date)", "Last ODO Reading Date",
            "ODO Reading as per last date", "Current Warranty Status (As per date)",
            "Current Warranty Status (As per ODO Reading)", "Final Warranty Status"
        };

        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(1, column + 1).Value = headers[column];
            sheet.Cell(1, column + 1).Style.Font.Bold = true;
        }

        for (var index = 0; index < data.Count; index++)
        {
            var row = data[index];
            var excelRow = index + 2;
            var values = new object?[]
            {
                index + 1, row.DealerCode, row.DealerName, row.City, row.State, row.ChassisNo,
                row.ItemCode, row.DisplayName, row.ModelName, row.CustomerName, row.CustomerMobileNo,
                row.DateOfSale?.ToDateTime(TimeOnly.MinValue), row.VehicleType,
                row.VehicleStandardWarrantyMonths, row.VehicleStandardWarrantyOdo,
                row.VehicleExtendedWarrantyName, row.VehicleExtendedWarrantyMonths,
                row.VehicleExtendedWarrantyOdo,
                row.DateOfStandardWarrantyExpiry?.ToDateTime(TimeOnly.MinValue),
                row.DateOfExtendedWarrantyExpiry?.ToDateTime(TimeOnly.MinValue),
                row.LastOdoReadingDate?.ToDateTime(TimeOnly.MinValue), row.OdoReadingAsPerLastDate,
                row.CurrentWarrantyStatusAsPerDate, row.CurrentWarrantyStatusAsPerOdo,
                row.FinalWarrantyStatus
            };

            for (var column = 0; column < values.Length; column++)
                sheet.Cell(excelRow, column + 1).Value = XLCellValue.FromObject(values[column]);
        }

        sheet.SheetView.FreezeRows(1);
        sheet.Row(1).Style.Fill.BackgroundColor = XLColor.LightGray;
        sheet.Columns().AdjustToContents();
        sheet.Columns(12, 12).Style.DateFormat.Format = "dd-mm-yyyy";
        sheet.Columns(19, 21).Style.DateFormat.Format = "dd-mm-yyyy";

        await using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"NewVehiclesWarranty_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    /// <summary>Imports all report data fields from Excel, keyed by chassis.</summary>
    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(NewVehicleWarrantyImportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<NewVehicleWarrantyImportResponse>> Import(
        IFormFile? file,
        [FromQuery] string? dealerCode,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetDealerScope(dealerCode, out var dealerCodes))
            return Forbid();
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Select a non-empty Excel file." });
        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Only .xlsx files are supported." });

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream, cancellationToken);
        stream.Position = 0;

        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is IOException or ArgumentException)
        {
            return BadRequest(new { message = "The selected file is not a valid .xlsx workbook." });
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault(x =>
                string.Equals(x.Name.Trim(), "New Vehicles Warranty", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.FirstOrDefault();
            var headerRow = sheet?.FirstRowUsed();
            if (sheet is null || headerRow is null)
                return BadRequest(new { message = "The Excel sheet is empty." });

            var columns = headerRow.CellsUsed()
                .Where(cell => !string.IsNullOrWhiteSpace(cell.GetString()))
                .GroupBy(cell => NormalizeHeader(cell.GetString()))
                .ToDictionary(group => group.Key, group => group.First().Address.ColumnNumber);
            var chassisColumn = FindColumn(columns, "Chassis No", "Chasis No", "Chassis");
            if (chassisColumn is null)
                return BadRequest(new { message = "The Excel file must contain a 'Chassis No' column." });

            var fieldColumns = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase)
            {
                ["dealerCode"] = FindColumn(columns, "Dealer Code"),
                ["dealerName"] = FindColumn(columns, "Dealer Name"),
                ["city"] = FindColumn(columns, "Dealer City"),
                ["state"] = FindColumn(columns, "Dealer State"),
                ["itemCode"] = FindColumn(columns, "Item Code"),
                ["displayName"] = FindColumn(columns, "Display Name"),
                ["modelName"] = FindColumn(columns, "Model Name"),
                ["customerName"] = FindColumn(columns, "Customer Name"),
                ["customerMobileNo"] = FindColumn(columns, "Customer Mobile No"),
                ["dateOfSale"] = FindColumn(columns, "Date of Sale"),
                ["vehicleType"] = FindColumn(columns, "Vehicle Type"),
                ["standardMonths"] = FindColumn(columns, "Vehicle Standard Warranty (Months)"),
                ["standardOdo"] = FindColumn(columns, "Vehicle Standard Warranty (ODO Reading)"),
                ["extendedName"] = FindColumn(columns, "Vehicle Extended Warranty Name"),
                ["extendedMonths"] = FindColumn(columns, "Vehicle Extended Warranty (Months)"),
                ["extendedOdo"] = FindColumn(columns, "Vehicle Extended Warranty (ODO Reading)"),
                ["standardExpiry"] = FindColumn(columns, "Date of Standard Warranty Expiry (as per Date)"),
                ["extendedExpiry"] = FindColumn(columns, "Date of Extended Warranty Expiry (as per Date)"),
                ["lastOdoDate"] = FindColumn(columns, "Last ODO Reading Date"),
                ["lastOdo"] = FindColumn(columns, "ODO Reading as per last date"),
                ["dateStatus"] = FindColumn(columns, "Current Warranty Status (As per date)"),
                ["odoStatus"] = FindColumn(columns, "Current Warranty Status (As per ODO Reading)"),
                ["finalStatus"] = FindColumn(columns, "Final Warranty Status")
            };
            var missingHeaders = fieldColumns
                .Where(field => field.Value is null)
                .Select(field => field.Key)
                .ToArray();
            if (missingHeaders.Length > 0)
                return BadRequest(new
                {
                    message = $"Excel is missing grid columns: {string.Join(", ", missingHeaders)}."
                });

            var inputs = new List<WarrantyImportRow>();
            var errors = new List<string>();
            foreach (var excelRow in sheet.RowsUsed().Where(row => row.RowNumber() > headerRow.RowNumber()))
            {
                var chassisNo = excelRow.Cell(chassisColumn.Value).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(chassisNo))
                    continue;

                if (!TryReadDate(excelRow, fieldColumns["dateOfSale"], out var dateOfSale) ||
                    !TryReadInt(excelRow, fieldColumns["standardMonths"], out var standardMonths) ||
                    !TryReadInt(excelRow, fieldColumns["standardOdo"], out var standardOdo) ||
                    !TryReadInt(excelRow, fieldColumns["extendedMonths"], out var extendedMonths) ||
                    !TryReadDecimal(excelRow, fieldColumns["extendedOdo"], out var extendedOdo) ||
                    !TryReadDate(excelRow, fieldColumns["standardExpiry"], out var standardExpiry) ||
                    !TryReadDate(excelRow, fieldColumns["extendedExpiry"], out var extendedExpiry) ||
                    !TryReadDate(excelRow, fieldColumns["lastOdoDate"], out var lastOdoDate) ||
                    !TryReadInt(excelRow, fieldColumns["lastOdo"], out var lastOdo))
                {
                    errors.Add($"Row {excelRow.RowNumber()}: date or numeric values are invalid.");
                    continue;
                }

                inputs.Add(new WarrantyImportRow(
                    NormalizeChassis(chassisNo),
                    ReadString(excelRow, fieldColumns["dealerCode"]),
                    ReadString(excelRow, fieldColumns["dealerName"]),
                    ReadString(excelRow, fieldColumns["city"]),
                    ReadString(excelRow, fieldColumns["state"]),
                    ReadString(excelRow, fieldColumns["itemCode"]),
                    ReadString(excelRow, fieldColumns["displayName"]),
                    ReadString(excelRow, fieldColumns["modelName"]),
                    ReadString(excelRow, fieldColumns["customerName"]),
                    ReadString(excelRow, fieldColumns["customerMobileNo"]),
                    dateOfSale,
                    ReadString(excelRow, fieldColumns["vehicleType"]),
                    standardMonths,
                    standardOdo,
                    ReadString(excelRow, fieldColumns["extendedName"]),
                    extendedMonths,
                    extendedOdo,
                    standardExpiry,
                    extendedExpiry,
                    lastOdoDate,
                    lastOdo,
                    ReadString(excelRow, fieldColumns["dateStatus"]),
                    ReadString(excelRow, fieldColumns["odoStatus"]),
                    ReadString(excelRow, fieldColumns["finalStatus"])));
            }

            if (inputs.Count > ImportRowLimit)
                return BadRequest(new { message = $"Import is limited to {ImportRowLimit} chassis per file." });
            if (errors.Count > 0)
                return BadRequest(new { message = string.Join(Environment.NewLine, errors.Take(20)) });
            if (inputs.Count == 0)
                return BadRequest(new { message = "No chassis warranty rows were found." });

            var chassisNumbers = inputs.Select(row => row.ChassisNo)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var allowedChassis = await BuildVehicleQuery(dealerCodes, null, null, null)
                .Where(row => chassisNumbers.Contains(row.ChassisNo.ToUpper()))
                .Select(row => row.ChassisNo.ToUpper())
                .Distinct()
                .ToListAsync(cancellationToken);
            var allowedChassisSet = allowedChassis.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var eligibleInputs = inputs.Where(row => allowedChassisSet.Contains(row.ChassisNo)).ToList();
            var skipped = inputs.Count - eligibleInputs.Count;
            if (eligibleInputs.Count == 0)
                return BadRequest(new { message = "None of the chassis numbers belong to a sold vehicle accessible to your account." });

            var eligibleKeys = eligibleInputs.Select(row => row.ChassisNo)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var existing = await _context.NewVehicleWarrantyOverrides
                .Where(row => eligibleKeys.Contains(row.ChassisNo.ToUpper()))
                .ToDictionaryAsync(row => row.ChassisNo.ToUpper(), StringComparer.OrdinalIgnoreCase, cancellationToken);

            var inserted = 0;
            var updated = 0;
            var now = DateTime.Now;
            var userName = User.FindFirst(ClaimTypes.Name)?.Value
                ?? User.FindFirst("UserName")?.Value
                ?? "System";

            foreach (var input in eligibleInputs)
            {
                if (!existing.TryGetValue(input.ChassisNo, out var entity))
                {
                    entity = new NewVehicleWarrantyOverride
                    {
                        ChassisNo = input.ChassisNo,
                        CreatedDate = now,
                        CreatedBy = userName
                    };
                    _context.NewVehicleWarrantyOverrides.Add(entity);
                    existing.Add(input.ChassisNo, entity);
                    inserted++;
                }
                else
                {
                    updated++;
                    entity.UpdatedDate = now;
                    entity.UpdatedBy = userName;
                }

                entity.HasImportedSnapshot = true;
                entity.DealerCode = input.DealerCode;
                entity.DealerName = input.DealerName;
                entity.City = input.City;
                entity.State = input.State;
                entity.ItemCode = input.ItemCode;
                entity.DisplayName = input.DisplayName;
                entity.ModelName = input.ModelName;
                entity.CustomerName = input.CustomerName;
                entity.CustomerMobileNo = input.CustomerMobileNo;
                entity.DateOfSale = input.DateOfSale?.ToDateTime(TimeOnly.MinValue);
                entity.VehicleType = input.VehicleType;
                entity.VehicleStandardWarrantyMonths = input.StandardMonths;
                entity.VehicleStandardWarrantyOdo = input.StandardOdo;
                entity.VehicleExtendedWarrantyName = input.ExtendedName;
                entity.VehicleExtendedWarrantyMonths = input.ExtendedMonths;
                entity.VehicleExtendedWarrantyOdo = input.ExtendedOdo;
                entity.DateOfStandardWarrantyExpiry = input.StandardExpiry;
                entity.DateOfExtendedWarrantyExpiry = input.ExtendedExpiry;
                entity.LastOdoReadingDate = input.LastOdoDate;
                entity.OdoReadingAsPerLastDate = input.LastOdo;
                entity.CurrentWarrantyStatusAsPerDate = input.DateStatus;
                entity.CurrentWarrantyStatusAsPerOdo = input.OdoStatus;
                entity.FinalWarrantyStatus = input.FinalStatus;
            }

            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new NewVehicleWarrantyImportResponse(
                inserted,
                updated,
                skipped,
                $"Import complete. Inserted: {inserted}, updated: {updated}, skipped: {skipped}."));
        }
    }

    private IQueryable<NewVehicleWarrantyBaseRow> BuildVehicleQuery(
        string[] dealerCodes,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search)
    {
        var query =
            from header in _context.VehicleSaleBillHeaders.AsNoTracking()
            join detail in _context.VehicleSaleBillDetails.AsNoTracking()
                on header.Id equals detail.VehicleSaleBillId
            join item in _context.ItemMasters.AsNoTracking()
                on detail.ItemCode equals item.Itemcode
            join dealer in _context.DealerMasters.AsNoTracking()
                on header.DealerCode equals dealer.Dealercode into dealerGroup
            from dealer in dealerGroup.DefaultIfEmpty()
            let currentLedgerId = _context.ChassisDetails.AsNoTracking()
                .Where(chassis => chassis.ChassisNo == detail.ChassisNo)
                .OrderByDescending(chassis => chassis.UpdatedDate ?? chassis.CreatedDate)
                .ThenByDescending(chassis => chassis.Id)
                .Select(chassis => chassis.LedgerId)
                .FirstOrDefault()
            join currentLedger in _context.LedgerMasters.AsNoTracking()
                on currentLedgerId equals (int?)currentLedger.Id into currentLedgerGroup
            from currentLedger in currentLedgerGroup.DefaultIfEmpty()
            join saleLedger in _context.LedgerMasters.AsNoTracking()
                on header.LedgerId equals (int?)saleLedger.Id into saleLedgerGroup
            from saleLedger in saleLedgerGroup.DefaultIfEmpty()
            let importedSnapshot = _context.NewVehicleWarrantyOverrides.AsNoTracking()
                .Where(snapshot => snapshot.ChassisNo == detail.ChassisNo)
                .Select(snapshot => new { snapshot.HasImportedSnapshot, snapshot.DateOfSale })
                .FirstOrDefault()
            where !header.IsDeleted
                  && header.Status == RequiredSaleStatus
                  && item.Grpidno == 6
                  && detail.ChassisNo != ""
                  && (dealerCodes.Length == 0 || dealerCodes.Contains(header.DealerCode ?? ""))
                  && !_context.VehicleSaleBillDetails.AsNoTracking().Any(otherDetail =>
                      otherDetail.ChassisNo == detail.ChassisNo &&
                      _context.VehicleSaleBillHeaders.AsNoTracking().Any(otherHeader =>
                          otherHeader.Id == otherDetail.VehicleSaleBillId &&
                          !otherHeader.IsDeleted &&
                          otherHeader.Status == RequiredSaleStatus &&
                          (otherHeader.SaleDate > header.SaleDate ||
                           (otherHeader.SaleDate == header.SaleDate &&
                            (otherHeader.Id > header.Id ||
                             (otherHeader.Id == header.Id && otherDetail.Id > detail.Id))))))
            select new NewVehicleWarrantyBaseRow
            {
                Id = detail.Id,
                DealerCode = header.DealerCode ?? "",
                DealerName = dealer == null ? "" : dealer.Compname,
                City = dealer == null ? "" : dealer.City,
                State = dealer == null ? "" : dealer.State,
                ChassisNo = detail.ChassisNo,
                ItemCode = detail.ItemCode ?? item.Itemcode,
                DisplayName = item.Displayname ?? "",
                ModelName = detail.ModelName ?? item.Itemname,
                OemModelName = item.Oemmodelname ?? detail.ModelName ?? item.Itemname,
                CustomerName = currentLedger!.LedgerName ?? saleLedger!.LedgerName
                    ?? header.CustomerName ?? header.BillingName ?? "",
                CustomerMobileNo = currentLedger!.MobileNumber ?? saleLedger!.MobileNumber ?? header.RefMobile,
                SaleDate = importedSnapshot != null && importedSnapshot.HasImportedSnapshot
                    ? importedSnapshot.DateOfSale
                    : header.SaleDate,
                CustomerType = header.CustomerType,
                IsD2d = header.IsD2d,
                StandardWarrantyPeriod = item.WarrantyPeriod,
                StandardWarrantyDurationType = item.WarrantyDurationType,
                StandardWarrantyOdo = item.WarrantyKms
            };

        if (fromDate is DateOnly from)
        {
            var fromDateTime = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.SaleDate.HasValue && row.SaleDate.Value >= fromDateTime);
        }
        if (toDate is DateOnly to)
        {
            var toExclusive = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.SaleDate.HasValue && row.SaleDate.Value < toExclusive);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(row =>
                row.ChassisNo.Contains(term) ||
                row.ItemCode.Contains(term) ||
                row.DisplayName.Contains(term) ||
                row.ModelName.Contains(term) ||
                row.CustomerName.Contains(term) ||
                (row.CustomerMobileNo != null && row.CustomerMobileNo.Contains(term)) ||
                row.DealerName.Contains(term) ||
                row.DealerCode.Contains(term) ||
                _context.NewVehicleWarrantyOverrides.AsNoTracking().Any(snapshot =>
                    snapshot.ChassisNo == row.ChassisNo &&
                    snapshot.HasImportedSnapshot &&
                    ((snapshot.DealerCode != null && snapshot.DealerCode.Contains(term)) ||
                     (snapshot.DealerName != null && snapshot.DealerName.Contains(term)) ||
                     (snapshot.City != null && snapshot.City.Contains(term)) ||
                     (snapshot.State != null && snapshot.State.Contains(term)) ||
                     (snapshot.ItemCode != null && snapshot.ItemCode.Contains(term)) ||
                     (snapshot.DisplayName != null && snapshot.DisplayName.Contains(term)) ||
                     (snapshot.ModelName != null && snapshot.ModelName.Contains(term)) ||
                     (snapshot.CustomerName != null && snapshot.CustomerName.Contains(term)) ||
                     (snapshot.CustomerMobileNo != null && snapshot.CustomerMobileNo.Contains(term)))));
        }

        return query;
    }

    private async Task<List<NewVehicleWarrantyResponse>> EnrichRowsAsync(
        IReadOnlyList<NewVehicleWarrantyBaseRow> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
            return new List<NewVehicleWarrantyResponse>();

        var chassisKeys = rows.Select(row => NormalizeChassis(row.ChassisNo))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var overrides = await _context.NewVehicleWarrantyOverrides.AsNoTracking()
            .Where(row => chassisKeys.Contains(row.ChassisNo.ToUpper()))
            .ToListAsync(cancellationToken);
        var overridesByChassis = overrides.ToDictionary(
            row => NormalizeChassis(row.ChassisNo),
            StringComparer.OrdinalIgnoreCase);

        var invoices = await _context.EbwInvoiceHeaders.AsNoTracking()
            .Where(invoice => chassisKeys.Contains(invoice.ChassisNo.ToUpper())
                && invoice.Status != "Cancelled" && invoice.Status != "Canceled")
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Id)
            .Select(invoice => new EbwWarrantyRow
            {
                ChassisNo = invoice.ChassisNo,
                SchemeId = invoice.SchemeId,
                SchemeName = invoice.SchemeName
            })
            .ToListAsync(cancellationToken);
        var latestInvoiceByChassis = invoices
            .GroupBy(row => NormalizeChassis(row.ChassisNo), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var schemeIds = latestInvoiceByChassis.Values
            .Where(row => row.SchemeId.HasValue)
            .Select(row => row.SchemeId!.Value)
            .Distinct()
            .ToArray();
        var schemes = await _context.ExtendedBatteryWarranties.AsNoTracking()
            .Where(scheme => schemeIds.Contains(scheme.Id))
            .ToDictionaryAsync(scheme => scheme.Id, cancellationToken);

        var oemModelNames = rows.Select(row => NormalizeModelName(row.OemModelName, row.ModelName))
            .Where(name => name.Length > 0)
            .Distinct()
            .ToArray();
        var standardWarrantyRows = await (
            from model in _context.OemmodelMasters.AsNoTracking()
            join warranty in _context.OemmodelWarranties.AsNoTracking()
                on model.Id equals warranty.OemmodelId
            where oemModelNames.Contains(model.ModelName.Trim().ToUpper())
            select new OemStandardWarrantyRow
            {
                OemModelName = model.ModelName,
                EffectiveDate = warranty.EffectiveDate,
                OdoReading = warranty.Odoreading,
                Duration = warranty.Duration,
                DurationType = warranty.DurationType,
                IsB2b = warranty.IsB2b
            }).ToListAsync(cancellationToken);

        var dmsOdoRows = await _context.JobCardHeaders.AsNoTracking()
            .Where(job => job.Chassisno != null
                && chassisKeys.Contains(job.Chassisno.ToUpper())
                && job.IsDelete != true
                && job.Vehiclekms.HasValue
                && job.Vehiclekms >= 0)
            .Select(job => new DmsOdometerRow
            {
                ChassisNo = job.Chassisno!,
                Reading = job.Vehiclekms!.Value,
                ReadingDate = job.JobinDate,
                CreatedDate = job.CreatedDate
            })
            .ToListAsync(cancellationToken);
        var latestOdoByChassis = dmsOdoRows
            .Select(row => new LatestOdometer(
                NormalizeChassis(row.ChassisNo),
                row.Reading,
                row.ReadingDate?.ToDateTime(TimeOnly.MinValue) ?? row.CreatedDate))
            .Concat(await LoadB2bOdometerRowsAsync(chassisKeys, cancellationToken))
            .GroupBy(row => row.ChassisNo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(row => row.ReadingDate).First(),
                StringComparer.OrdinalIgnoreCase);

        var result = new List<NewVehicleWarrantyResponse>(rows.Count);
        foreach (var row in rows)
        {
            var key = NormalizeChassis(row.ChassisNo);
            overridesByChassis.TryGetValue(key, out var warrantyOverride);
            if (warrantyOverride?.HasImportedSnapshot == true)
            {
                var importedSaleDate = warrantyOverride.DateOfSale is DateTime importedDate
                    ? DateOnly.FromDateTime(importedDate)
                    : (DateOnly?)null;
                var importedStandardExpiry = warrantyOverride.DateOfStandardWarrantyExpiry
                    ?? (importedSaleDate is DateOnly importedSaleDateValue
                        && warrantyOverride.VehicleStandardWarrantyMonths is > 0
                            ? importedSaleDateValue.AddMonths(warrantyOverride.VehicleStandardWarrantyMonths.Value)
                            : null);
                var importedExtendedExpiry = ResolveExtendedWarrantyExpiry(
                    importedSaleDate,
                    warrantyOverride.VehicleExtendedWarrantyMonths,
                    warrantyOverride.DateOfExtendedWarrantyExpiry,
                    importedStandardExpiry);
                result.Add(new NewVehicleWarrantyResponse(
                    row.Id,
                    warrantyOverride.DealerCode ?? "",
                    warrantyOverride.DealerName ?? "",
                    warrantyOverride.City ?? "",
                    warrantyOverride.State ?? "",
                    row.ChassisNo,
                    warrantyOverride.ItemCode ?? "",
                    warrantyOverride.DisplayName ?? "",
                    warrantyOverride.ModelName ?? "",
                    warrantyOverride.CustomerName ?? "",
                    warrantyOverride.CustomerMobileNo,
                    importedSaleDate,
                    warrantyOverride.VehicleType ?? "",
                    warrantyOverride.VehicleStandardWarrantyMonths,
                    warrantyOverride.VehicleStandardWarrantyOdo,
                    warrantyOverride.VehicleExtendedWarrantyName,
                    warrantyOverride.VehicleExtendedWarrantyMonths,
                    warrantyOverride.VehicleExtendedWarrantyOdo,
                    importedStandardExpiry,
                    importedExtendedExpiry,
                    warrantyOverride.LastOdoReadingDate,
                    warrantyOverride.OdoReadingAsPerLastDate,
                    warrantyOverride.CurrentWarrantyStatusAsPerDate ?? "",
                    warrantyOverride.CurrentWarrantyStatusAsPerOdo ?? "",
                    warrantyOverride.FinalWarrantyStatus ?? ""));
                continue;
            }

            latestInvoiceByChassis.TryGetValue(key, out var invoice);
            ExtendedBatteryWarranty? scheme = null;
            if (invoice?.SchemeId is int schemeId)
                schemes.TryGetValue(schemeId, out scheme);

            var saleDate = row.SaleDate.HasValue
                ? DateOnly.FromDateTime(row.SaleDate.Value)
                : (DateOnly?)null;
            var isB2b = MapVehicleType(row.CustomerType, row.IsD2d) == "B2B";
            var oemModelName = NormalizeModelName(row.OemModelName, row.ModelName);
            var standardWarranty = standardWarrantyRows
                .Where(warranty => NormalizeModelName(warranty.OemModelName) == oemModelName
                    && (warranty.IsB2b == isB2b || warranty.IsB2b is null)
                    && (saleDate is null
                        || warranty.EffectiveDate.HasValue && warranty.EffectiveDate.Value <= saleDate.Value))
                .OrderByDescending(warranty => warranty.IsB2b == isB2b)
                .ThenByDescending(warranty => warranty.EffectiveDate)
                .FirstOrDefault();
            var standardMonths = warrantyOverride?.VehicleStandardWarrantyMonths
                ?? ToMonths(standardWarranty?.Duration, standardWarranty?.DurationType)
                ?? ToMonths(row.StandardWarrantyPeriod, row.StandardWarrantyDurationType);
            var standardOdo = warrantyOverride?.VehicleStandardWarrantyOdo
                ?? ToWholeOdometer(standardWarranty?.OdoReading)
                ?? row.StandardWarrantyOdo;
            var extendedName = warrantyOverride?.VehicleExtendedWarrantyName ?? invoice?.SchemeName;
            var extendedMonths = warrantyOverride?.VehicleExtendedWarrantyMonths
                ?? ToMonths(scheme?.Duration, scheme?.DurationType);
            var extendedOdo = warrantyOverride?.VehicleExtendedWarrantyOdo
                ?? scheme?.Kms;

            var standardExpiry = warrantyOverride?.DateOfStandardWarrantyExpiry
                ?? (saleDate is DateOnly saleDateValue && standardMonths is > 0
                    ? saleDateValue.AddMonths(standardMonths.Value)
                    : null);
            var hasExtendedWarranty = !string.IsNullOrWhiteSpace(extendedName)
                || extendedMonths.HasValue
                || extendedOdo.HasValue;
            var extendedExpiry = ResolveExtendedWarrantyExpiry(
                saleDate,
                hasExtendedWarranty ? extendedMonths : null,
                warrantyOverride?.DateOfExtendedWarrantyExpiry,
                standardExpiry);
            var statusExpiry = extendedExpiry ?? standardExpiry;

            latestOdoByChassis.TryGetValue(key, out var latestOdo);
            decimal? allowedOdo = standardOdo.HasValue
                ? (decimal)standardOdo.Value + (hasExtendedWarranty ? extendedOdo ?? 0 : 0)
                : null;
            var dateStatus = statusExpiry is DateOnly expiry
                ? (DateOnly.FromDateTime(DateTime.Today) <= expiry ? "Active" : "Expired")
                : "Unknown";
            var odoStatus = latestOdo is not null && allowedOdo.HasValue
                ? (latestOdo.Reading <= allowedOdo.Value ? "Active" : "Expired")
                : "Unknown";
            var finalStatus = dateStatus == "Expired" || odoStatus == "Expired"
                ? "Expired"
                : dateStatus == "Active" && odoStatus == "Active" ? "Active" : "Unknown";

            result.Add(new NewVehicleWarrantyResponse(
                row.Id,
                row.DealerCode,
                row.DealerName,
                row.City,
                row.State,
                row.ChassisNo,
                row.ItemCode,
                row.DisplayName,
                row.ModelName,
                row.CustomerName,
                row.CustomerMobileNo,
                saleDate,
                MapVehicleType(row.CustomerType, row.IsD2d),
                standardMonths,
                standardOdo,
                extendedName,
                extendedMonths,
                extendedOdo,
                standardExpiry,
                extendedExpiry,
                latestOdo is null ? null : DateOnly.FromDateTime(latestOdo.ReadingDate),
                latestOdo?.Reading,
                dateStatus,
                odoStatus,
                finalStatus));
        }

        return result;
    }

    private async Task<List<LatestOdometer>> LoadB2bOdometerRowsAsync(
        string[] chassisKeys,
        CancellationToken cancellationToken)
    {
        var rows = await _jobCardScanner.JobCards.AsNoTracking()
            .Where(job => job.Vehicle != null
                && job.Vehicle.Vin != null
                && chassisKeys.Contains(job.Vehicle.Vin.ToUpper())
                && job.Status != JcsJobCardStatus.Cancelled
                && job.OdometerAtCheckIn > 0)
            .Select(job => new
            {
                ChassisNo = job.Vehicle!.Vin!,
                job.OdometerAtCheckIn,
                job.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new LatestOdometer(
            NormalizeChassis(row.ChassisNo),
            row.OdometerAtCheckIn >= int.MaxValue
                ? int.MaxValue
                : (int)Math.Round(row.OdometerAtCheckIn),
            row.CreatedAt)).ToList();
    }

    private bool TryGetDealerScope(string? requestedDealerCode, out string[] dealerCodes)
    {
        var requested = GetUserInfoFromToken.SplitCodes(requestedDealerCode);
        if (GetUserInfoFromToken.GetUserGroup(HttpContext))
        {
            dealerCodes = requested.ToArray();
            return true;
        }

        var allowed = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
        if (allowed.Count == 0)
        {
            dealerCodes = Array.Empty<string>();
            return false;
        }

        dealerCodes = requested.Count > 0 && requested.All(code =>
            allowed.Contains(code, StringComparer.OrdinalIgnoreCase))
                ? requested.ToArray()
                : allowed.ToArray();
        return true;
    }

    private static string MapVehicleType(string? customerType, bool isD2d)
    {
        if (customerType?.Contains("B2B", StringComparison.OrdinalIgnoreCase) == true
            || customerType?.Contains("Dealer", StringComparison.OrdinalIgnoreCase) == true)
            return "B2B";
        if (customerType?.Contains("B2C", StringComparison.OrdinalIgnoreCase) == true)
            return "B2C";
        return isD2d ? "B2B" : "B2C";
    }

    private static int? ToMonths(int? duration, int? durationType)
    {
        if (!duration.HasValue)
            return null;
        return durationType == 2 ? checked(duration.Value * 12) : duration.Value;
    }

    private static DateOnly? ResolveExtendedWarrantyExpiry(
        DateOnly? saleDate,
        int? extendedMonths,
        DateOnly? importedExpiry,
        DateOnly? standardExpiry)
    {
        var expiry = saleDate.HasValue && extendedMonths is > 0
            ? saleDate.Value.AddMonths(extendedMonths.Value)
            : importedExpiry;

        return expiry.HasValue && standardExpiry.HasValue && expiry.Value < standardExpiry.Value
            ? standardExpiry
            : expiry;
    }

    private static int? ToMonths(decimal? duration, string? durationType)
    {
        if (!duration.HasValue)
            return null;

        var months = durationType?.Trim().ToUpperInvariant() switch
        {
            "MONTH" or "MONTHS" => duration.Value,
            "YEAR" or "YEARS" => duration.Value * 12,
            _ => (decimal?)null
        };
        return months.HasValue
            && months.Value >= 0
            && months.Value <= int.MaxValue
            && decimal.Truncate(months.Value) == months.Value
                ? (int)months.Value
                : null;
    }

    private static int? ToWholeOdometer(decimal? reading) =>
        reading.HasValue
        && reading.Value >= 0
        && reading.Value <= int.MaxValue
        && decimal.Truncate(reading.Value) == reading.Value
            ? (int)reading.Value
            : null;

    private static string NormalizeModelName(string? modelName, string? fallback = null) =>
        !string.IsNullOrWhiteSpace(modelName)
            ? modelName.Trim().ToUpperInvariant()
            : fallback?.Trim().ToUpperInvariant() ?? "";

    private static string NormalizeChassis(string chassisNo) => chassisNo.Trim().ToUpperInvariant();

    private static string NormalizeHeader(string value) =>
        string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static int? FindColumn(Dictionary<string, int> columns, params string[] aliases)
    {
        foreach (var alias in aliases)
        {
            if (columns.TryGetValue(NormalizeHeader(alias), out var column))
                return column;
        }
        return null;
    }

    private static string? ReadString(IXLRow row, int? column)
    {
        if (column is null || row.Cell(column.Value).IsEmpty())
            return null;
        var value = row.Cell(column.Value).GetFormattedString().Trim();
        return value.Length == 0 ? null : value;
    }

    private static bool TryReadInt(IXLRow row, int? column, out int? value)
    {
        value = null;
        if (column is null || row.Cell(column.Value).IsEmpty())
            return true;

        var cell = row.Cell(column.Value);
        if (cell.TryGetValue<double>(out var number)
            && number >= 0
            && number <= int.MaxValue
            && Math.Truncate(number) == number)
        {
            value = (int)number;
            return true;
        }
        if (int.TryParse(cell.GetFormattedString().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= 0)
        {
            value = parsed;
            return true;
        }
        return false;
    }

    private static bool TryReadDecimal(IXLRow row, int? column, out decimal? value)
    {
        value = null;
        if (column is null || row.Cell(column.Value).IsEmpty())
            return true;

        var cell = row.Cell(column.Value);
        if (cell.TryGetValue<double>(out var number)
            && number >= 0
            && number <= (double)decimal.MaxValue)
        {
            value = (decimal)number;
            return true;
        }
        if (decimal.TryParse(cell.GetFormattedString().Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= 0)
        {
            value = parsed;
            return true;
        }
        return false;
    }

    private static bool TryReadDate(IXLRow row, int? column, out DateOnly? value)
    {
        value = null;
        if (column is null || row.Cell(column.Value).IsEmpty())
            return true;

        var cell = row.Cell(column.Value);
        if (cell.TryGetValue<DateTime>(out var dateTime))
        {
            value = DateOnly.FromDateTime(dateTime);
            return true;
        }
        var text = cell.GetFormattedString().Trim();
        var formats = new[] { "dd-MM-yyyy", "d-M-yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy" };
        if (DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            value = parsed;
            return true;
        }
        return false;
    }

    private sealed class NewVehicleWarrantyBaseRow
    {
        public int Id { get; set; }
        public string DealerCode { get; set; } = "";
        public string DealerName { get; set; } = "";
        public string City { get; set; } = "";
        public string State { get; set; } = "";
        public string ChassisNo { get; set; } = "";
        public string ItemCode { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string ModelName { get; set; } = "";
        public string OemModelName { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string? CustomerMobileNo { get; set; }
        public DateTime? SaleDate { get; set; }
        public string? CustomerType { get; set; }
        public bool IsD2d { get; set; }
        public int? StandardWarrantyPeriod { get; set; }
        public int? StandardWarrantyDurationType { get; set; }
        public int? StandardWarrantyOdo { get; set; }
    }

    private sealed class OemStandardWarrantyRow
    {
        public string OemModelName { get; set; } = "";
        public DateOnly? EffectiveDate { get; set; }
        public decimal? OdoReading { get; set; }
        public decimal? Duration { get; set; }
        public string? DurationType { get; set; }
        public bool? IsB2b { get; set; }
    }

    private sealed class EbwWarrantyRow
    {
        public string ChassisNo { get; set; } = "";
        public int? SchemeId { get; set; }
        public string? SchemeName { get; set; }
    }

    private sealed class DmsOdometerRow
    {
        public string ChassisNo { get; set; } = "";
        public int Reading { get; set; }
        public DateOnly? ReadingDate { get; set; }
        public DateTime CreatedDate { get; set; }
    }

    private sealed record LatestOdometer(string ChassisNo, int Reading, DateTime ReadingDate);

    private sealed record WarrantyImportRow(
        string ChassisNo,
        string? DealerCode,
        string? DealerName,
        string? City,
        string? State,
        string? ItemCode,
        string? DisplayName,
        string? ModelName,
        string? CustomerName,
        string? CustomerMobileNo,
        DateOnly? DateOfSale,
        string? VehicleType,
        int? StandardMonths,
        int? StandardOdo,
        string? ExtendedName,
        int? ExtendedMonths,
        decimal? ExtendedOdo,
        DateOnly? StandardExpiry,
        DateOnly? ExtendedExpiry,
        DateOnly? LastOdoDate,
        int? LastOdo,
        string? DateStatus,
        string? OdoStatus,
        string? FinalStatus);
}
