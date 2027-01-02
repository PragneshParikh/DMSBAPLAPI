using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.VehicleInfoRepo;
using DMS_BAPL_Data.Services.EmailService;
using DMS_BAPL_Utils.ViewModels;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DMS_BAPL_Data.Services.SupportTickets;

public sealed class SupportTicketService(
    ISupportTicketRepository repository,
    IEmailService emailService,
    IVehicleInfoRepo vehicleInfoRepo,
    IWebHostEnvironment environment,
    IConfiguration configuration,
    ILogger<SupportTicketService> logger) : ISupportTicketService
{
    private const long MaxFileBytes = 25 * 1024 * 1024;
    private const long MaxTotalFileBytes = 50 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, (string ContentType, string[] AllowedTypes)> FileTypes =
        new Dictionary<string, (string, string[])>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = ("image/jpeg", ["image/jpeg"]),
            [".jpeg"] = ("image/jpeg", ["image/jpeg"]),
            [".png"] = ("image/png", ["image/png"]),
            [".gif"] = ("image/gif", ["image/gif"]),
            [".webp"] = ("image/webp", ["image/webp"]),
            [".pdf"] = ("application/pdf", ["application/pdf"]),
            [".doc"] = ("application/msword", ["application/msword"]),
            [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"]),
            [".xls"] = ("application/vnd.ms-excel", ["application/vnd.ms-excel"]),
            [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"]),
            [".txt"] = ("text/plain", ["text/plain"]),
            [".rtf"] = ("application/rtf", ["application/rtf", "text/rtf"]),
            [".mp4"] = ("video/mp4", ["video/mp4"]),
            [".m4v"] = ("video/x-m4v", ["video/x-m4v", "video/mp4"]),
            [".mov"] = ("video/quicktime", ["video/quicktime"]),
            [".avi"] = ("video/x-msvideo", ["video/x-msvideo", "video/avi"]),
            [".mkv"] = ("video/x-matroska", ["video/x-matroska"]),
            [".webm"] = ("video/webm", ["video/webm"])
        };

    public async Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetDealerChallanDealersAsync(
        string userId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        await EnsureDealerChallanEmployeeAsync(userId, isAdmin, cancellationToken);
        return await repository.GetDealerChallanDealersAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DealerChallanChassisDto>> GetDealerChallanChassisAsync(
        string userId,
        bool isAdmin,
        string dealerCode,
        string? search,
        CancellationToken cancellationToken)
    {
        await EnsureDealerChallanEmployeeAsync(userId, isAdmin, cancellationToken);
        if (string.IsNullOrWhiteSpace(dealerCode))
            throw new SupportTicketValidationException("Select a dealer before searching chassis numbers.");
        if (search?.Length > 100)
            throw new SupportTicketValidationException("Chassis search must be 100 characters or fewer.");
        if (await repository.GetDealerChallanDealerAsync(dealerCode.Trim(), cancellationToken) is null)
            throw new SupportTicketValidationException("The selected dealer was not found.");

        var chassisNumbers = await repository.GetDealerChallanChassisAsync(
            dealerCode.Trim(), search, cancellationToken);
        return chassisNumbers.Select(number => new DealerChallanChassisDto(number)).ToArray();
    }

    public async Task<IReadOnlyList<DealerChallanPartOptionDto>> SearchDealerChallanPartsAsync(
        string userId,
        bool isAdmin,
        string search,
        CancellationToken cancellationToken)
    {
        await EnsureDealerChallanEmployeeAsync(userId, isAdmin, cancellationToken);
        if (string.IsNullOrWhiteSpace(search))
            return [];
        if (search.Length > 100)
            throw new SupportTicketValidationException("Part search must be 100 characters or fewer.");

        var searchTerm = search.Trim();
        if (searchTerm.Length < 2)
            return [];

        return await repository.SearchDealerChallanPartsAsync(searchTerm, cancellationToken);
    }

    public async Task<DealerChallanVehicleDto?> GetDealerChallanVehicleAsync(
        string userId,
        bool isAdmin,
        string dealerCode,
        string chassisNo,
        CancellationToken cancellationToken)
    {
        await EnsureDealerChallanEmployeeAsync(userId, isAdmin, cancellationToken);
        if (string.IsNullOrWhiteSpace(dealerCode) || string.IsNullOrWhiteSpace(chassisNo))
            throw new SupportTicketValidationException("Select a dealer and chassis number.");
        var matchedChassisNo = (await repository.GetDealerChallanChassisAsync(
                dealerCode.Trim(), chassisNo.Trim(), cancellationToken))
            .FirstOrDefault(number => string.Equals(
                number.Trim(), chassisNo.Trim(), StringComparison.OrdinalIgnoreCase));
        if (matchedChassisNo is null)
            return null;

        var vehicle = await vehicleInfoRepo.GetVehicleInfoByRegNoChassis(
            null, matchedChassisNo.Trim(), dealerCode.Trim());
        return vehicle?.VehicleDetails is null ? null : ToDealerChallanVehicleDto(vehicle.VehicleDetails);
    }

    public async Task<CreateSupportTicketResponse> CreateDealerChallanAsync(
        string userId,
        string displayName,
        CreateDealerChallanRequest request,
        CancellationToken cancellationToken)
    {
        var employees = await repository.GetWorkflowEmployeesAsync(cancellationToken);
        var creator = employees.FirstOrDefault(employee => employee.UserId == userId)
            ?? throw new SupportTicketValidationException("The employee login is not mapped to BG Employee Master.");
        if (SupportTicketCatalog.NormalizeDepartment(creator.DepartmentName) != "SERVICES")
            throw new SupportTicketValidationException("Only Services employees can submit DC Info requests.");

        var chain = GetReportingChain(creator, employees);
        var generalManager = chain.FirstOrDefault(employee =>
            SupportTicketCatalog.NormalizeDepartment(employee.DepartmentName) == "SERVICES" &&
            NormalizeDesignation(employee.DesignationName).Contains("GENERALMANAGER", StringComparison.Ordinal));
        if (generalManager is null || string.IsNullOrWhiteSpace(generalManager.UserId))
            throw new SupportTicketValidationException(
                "No General Manager with an active login was found in the employee's Reporting To chain.");

        var dealerCode = request.DealerCode.Trim();
        var dealer = await repository.GetDealerAsync(dealerCode, cancellationToken)
            ?? throw new SupportTicketValidationException("The selected dealer was not found or is inactive.");
        var chassisNo = request.ChassisNo.Trim();
        if (!(await repository.GetDealerChallanChassisAsync(dealerCode, chassisNo, cancellationToken))
            .Contains(chassisNo, StringComparer.OrdinalIgnoreCase))
            throw new SupportTicketValidationException("The selected chassis does not belong to this dealer.");
        var vehicle = await vehicleInfoRepo.GetVehicleInfoByRegNoChassis(null, chassisNo, dealerCode);
        if (vehicle?.VehicleDetails is null)
            throw new SupportTicketValidationException("Vehicle details were not found for the selected dealer and chassis.");

        var partCode = request.PartCode.Trim();
        var item = await repository.GetDealerChallanItemAsync(request.PartGroupId, partCode, cancellationToken)
            ?? throw new SupportTicketValidationException("The selected part code is not active in the selected group.");
        var snapshot = ToDealerChallanSnapshot(dealer, vehicle.VehicleDetails, item);
        var remarks = request.Remarks?.Trim() ?? string.Empty;
        if (remarks.Length > 2000)
            throw new SupportTicketValidationException("Remarks cannot exceed 2000 characters.");

        var now = DateTimeOffset.UtcNow;
        var ticketId = Guid.NewGuid();
        var ticket = new SupportTicket
        {
            Id = ticketId,
            DealerCode = dealer.Dealercode,
            DealerName = dealer.Compname,
            DealerContactName = dealer.Contactperson,
            DealerPhone = dealer.Mobile,
            DealerEmail = dealer.Email,
            ContactPersonName = creator.DisplayName,
            ContactPersonMobile = creator.PhoneNumber ?? string.Empty,
            Category = "Services",
            Subcategory = "DC Info",
            TeamName = "SERVICES",
            Priority = "Medium",
            Remarks = remarks,
            Status = "Open",
            CreatedByUserId = userId,
            AssignedSuperAdminUserId = generalManager.UserId,
            CreatedAt = now,
            UpdatedAt = now
        };
        var approval = new SupportTicketApprovalRequest
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            RequestedByUserId = userId,
            RequestedByDisplayName = displayName,
            CurrentApproverUserId = generalManager.UserId,
            CurrentLevel = SupportTicketCatalog.GetHierarchyOrder(
                generalManager.DepartmentName, generalManager.DesignationName),
            Reason = "Dealer Challan approval requested.",
            Status = "Pending",
            CreatedAt = now,
            UpdatedAt = now
        };
        var accessUserIds = chain
            .Where(employee => !string.IsNullOrWhiteSpace(employee.UserId))
            .Select(employee => employee.UserId!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        await repository.CreateDealerChallanAsync(
            ticket,
            new SupportTicketDealerChallanDetail
            {
                TicketId = ticketId,
                SnapshotJson = JsonSerializer.Serialize(snapshot),
                CreatedAt = now
            },
            approval,
            accessUserIds,
            displayName,
            cancellationToken);

        var view = await repository.GetTicketAsync(ticketId, userId, cancellationToken)
            ?? throw new InvalidOperationException("The Dealer Challan ticket was saved but could not be reloaded.");
        return new CreateSupportTicketResponse(
            Map(view),
            new SupportTicketNotificationDto(
                "notSent",
                0,
                0,
                "DC Info notifications are in-app only; no email was sent."));
    }

    public async Task<SupportTicketLookupsDto> GetLookupsAsync(
        string userId,
        bool isAdmin,
        bool isEmployee,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        SupportTicketDealerDto? dealerDto = null;
        IReadOnlyList<SupportTicketLocationDto> locations = Array.Empty<SupportTicketLocationDto>();
        var isSupportAgent = !isAdmin &&
            (await repository.IsAssignableUserAsync(userId, cancellationToken) ||
             await repository.HasAnyDealerChallanAccessAsync(userId, cancellationToken));
        if (isEmployee && !isAdmin && !isSupportAgent && string.IsNullOrWhiteSpace(dealerCode))
            throw new SupportTicketValidationException(
                "This employee account is not mapped to an active ticket hierarchy. Check the BG Employee Master email, department, designation, and reporting links.");
        if (!isAdmin && !string.IsNullOrWhiteSpace(dealerCode))
        {
            var dealer = await repository.GetDealerAsync(dealerCode, cancellationToken)
                ?? throw new KeyNotFoundException("The authenticated dealer was not found or is inactive.");
            dealerDto = new SupportTicketDealerDto(
                dealer.Dealercode,
                dealer.Compname,
                dealer.Contactperson,
                dealer.Mobile,
                dealer.Email);
            locations = (await repository.GetLocationsAsync(dealer.Dealercode, cancellationToken))
                .Select(location => new SupportTicketLocationDto(
                    location.Loccode,
                    location.Locname,
                    location.Locareaidno == 1 ? "Showroom" : "Workshop",
                    location.City,
                    location.Contpername1,
                    location.Contpermob1 ?? location.Mobileno))
                .ToArray();
        }
        else if (!isAdmin && !isSupportAgent)
        {
            throw new SupportTicketValidationException("A dealer identity is not present in the authenticated token.");
        }

        var categories = (await repository.GetCategoriesAsync(true, cancellationToken))
            .Where(category => category.Subcategories.Count > 0)
            .Select(MapCategoryLookup)
            .ToArray();
        var canAskZsm = isAdmin &&
            FilterConfiguredSupportAdmins(await repository.GetAssignableUsersAsync(cancellationToken))
                .Any(user => user.User.Id.Equals(userId, StringComparison.Ordinal));
        return new SupportTicketLookupsDto(
            dealerDto,
            locations,
            categories,
            SupportTicketCatalog.Priorities,
            SupportTicketCatalog.Statuses,
            isSupportAgent,
            canAskZsm);
    }

    public async Task<IReadOnlyList<SupportTicketDealerOptionDto>> GetDealerOptionsAsync(
        string userId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        return await repository.GetTicketDealerOptionsAsync(
            userId, isAdmin, adminDepartmentScope, cancellationToken);
    }

    public async Task<IReadOnlyList<SupportTicketCategoryMasterDto>> GetCategoryMasterAsync(
        CancellationToken cancellationToken) =>
        (await repository.GetCategoriesAsync(false, cancellationToken))
            .Select(MapCategoryMaster)
            .ToArray();

    public async Task<SupportTicketCategoryMasterDto?> GetCategoryMasterByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var category = (await repository.GetCategoriesAsync(false, cancellationToken))
            .FirstOrDefault(candidate => candidate.Id == id);
        return category is null ? null : MapCategoryMaster(category);
    }

    public async Task<SupportTicketCategoryMasterDto> CreateCategoryAsync(
        string name,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var normalizedName = ValidateMasterName(name, 40, "Category");
        if (await repository.CategoryNameExistsAsync(normalizedName, null, cancellationToken))
            throw new SupportTicketValidationException("A category with this name already exists.");

        var category = new SupportTicketCategoryMaster { Name = normalizedName, IsActive = isActive };
        await repository.AddCategoryAsync(category, cancellationToken);
        return await GetCategoryMasterDtoAsync(category.Id, cancellationToken);
    }

    public async Task<SupportTicketCategoryMasterDto?> UpdateCategoryAsync(
        int id,
        string name,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var category = await repository.GetCategoryByIdAsync(id, cancellationToken);
        if (category is null)
            return null;

        var normalizedName = ValidateMasterName(name, 40, "Category");
        if (await repository.CategoryNameExistsAsync(normalizedName, id, cancellationToken))
            throw new SupportTicketValidationException("A category with this name already exists.");

        var previousName = category.Name;
        category.Name = normalizedName;
        category.IsActive = isActive;
        await repository.UpdateCategoryAsync(category, previousName, cancellationToken);
        return await GetCategoryMasterDtoAsync(id, cancellationToken);
    }

    public async Task<SupportTicketCategoryMasterDto> CreateSubcategoryAsync(
        int categoryId,
        string name,
        string teamName,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var category = await repository.GetCategoryByIdAsync(categoryId, cancellationToken)
            ?? throw new SupportTicketValidationException("The selected category does not exist.");
        var normalizedName = ValidateMasterName(name, 120, "Subcategory");
        var normalizedTeam = NormalizeMasterTeam(teamName);
        if (await repository.SubcategoryNameExistsAsync(categoryId, normalizedName, null, cancellationToken))
            throw new SupportTicketValidationException("A subcategory with this name already exists in this category.");

        await repository.AddSubcategoryAsync(new SupportTicketSubcategoryMaster
        {
            CategoryId = category.Id,
            Name = normalizedName,
            TeamName = normalizedTeam,
            IsActive = isActive
        }, cancellationToken);
        return await GetCategoryMasterDtoAsync(categoryId, cancellationToken);
    }

    public async Task<SupportTicketCategoryMasterDto?> UpdateSubcategoryAsync(
        int id,
        string name,
        string teamName,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var subcategory = await repository.GetSubcategoryByIdAsync(id, cancellationToken);
        if (subcategory is null)
            return null;

        var normalizedName = ValidateMasterName(name, 120, "Subcategory");
        var normalizedTeam = NormalizeMasterTeam(teamName);
        if (await repository.SubcategoryNameExistsAsync(
                subcategory.CategoryId, normalizedName, id, cancellationToken))
            throw new SupportTicketValidationException("A subcategory with this name already exists in this category.");

        subcategory.Name = normalizedName;
        subcategory.TeamName = normalizedTeam;
        subcategory.IsActive = isActive;
        await repository.UpdateSubcategoryAsync(subcategory, cancellationToken);
        return await GetCategoryMasterDtoAsync(subcategory.CategoryId, cancellationToken);
    }

    public async Task<CreateSupportTicketResponse> CreateAsync(
        string userId,
        string displayName,
        string dealerCode,
        CreateSupportTicketCommand command,
        IReadOnlyList<SupportTicketUpload> uploads,
        CancellationToken cancellationToken)
    {
        if (await repository.IsAssignableUserAsync(userId, cancellationToken))
            throw new SupportTicketValidationException("Support staff cannot create dealer support tickets.");
        var dealer = await repository.GetDealerAsync(dealerCode, cancellationToken)
            ?? throw new SupportTicketValidationException("The authenticated dealer was not found or is inactive.");
        var categories = await repository.GetCategoriesAsync(true, cancellationToken);
        var category = categories.FirstOrDefault(candidate =>
            candidate.Name.Equals(command.Category, StringComparison.OrdinalIgnoreCase));
        var subcategory = category?.Subcategories.FirstOrDefault(candidate =>
            candidate.Name.Equals(command.Subcategory, StringComparison.OrdinalIgnoreCase));
        if (category is null || subcategory is null)
            throw new SupportTicketValidationException("Select a valid category and one of its subcategories.");
        if (!SupportTicketCatalog.IsValidTeam(subcategory.TeamName) ||
            !subcategory.TeamName.Equals(command.TeamName, StringComparison.OrdinalIgnoreCase))
            throw new SupportTicketValidationException(
                "The support team must match the selected category and subcategory.");
        if (!SupportTicketCatalog.IsValidPriority(command.Priority))
            throw new SupportTicketValidationException("Priority must be High, Medium, or Low.");
        var contactPersonName = command.ContactPersonName?.Trim() ?? string.Empty;
        if (contactPersonName.Length == 0 || contactPersonName.Length > 150)
            throw new SupportTicketValidationException("A contact person is required and must be at most 150 characters.");
        var contactPersonMobile = command.ContactPersonMobile?.Trim() ?? string.Empty;
        if (contactPersonMobile.Length == 0 || contactPersonMobile.Length > 50)
            throw new SupportTicketValidationException("A contact mobile number is required and must be at most 50 characters.");
        var remarks = command.Remarks?.Trim() ?? string.Empty;
        if (CountWords(remarks) > 1000)
            throw new SupportTicketValidationException("Remarks cannot exceed 1000 words.");
        if (remarks.Length > 250000)
            throw new SupportTicketValidationException("Remarks cannot exceed 250000 characters.");

        LocationMaster? location = null;
        if (!string.IsNullOrWhiteSpace(command.LocationCode))
        {
            location = (await repository.GetLocationsAsync(dealer.Dealercode, cancellationToken))
                .FirstOrDefault(candidate => candidate.Loccode.Equals(
                    command.LocationCode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (location is null)
                throw new SupportTicketValidationException("The selected location does not belong to this dealer.");
        }

        ValidateUploads(uploads);
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var root = GetStorageRoot();
        var attachmentRecords = uploads.Select(upload =>
        {
            var extension = Path.GetExtension(upload.FileName).ToLowerInvariant();
            return new SupportTicketAttachment
            {
                Id = Guid.NewGuid(),
                TicketId = id,
                OriginalFileName = SanitizeFileName(upload.FileName),
                ContentType = FileTypes[extension].ContentType,
                SizeBytes = upload.Content.LongLength,
                StorageKey = Path.Combine(id.ToString("N"), $"{Guid.NewGuid():N}{extension}"),
                CreatedAt = now
            };
        }).ToArray();

        var ticket = new SupportTicket
        {
            Id = id,
            DealerCode = dealer.Dealercode,
            DealerName = dealer.Compname,
            DealerContactName = dealer.Contactperson,
            DealerPhone = dealer.Mobile,
            DealerEmail = dealer.Email,
            ContactPersonName = contactPersonName,
            ContactPersonMobile = contactPersonMobile,
            LocationCode = location?.Loccode,
            LocationName = location?.Locname,
            Category = category.Name,
            Subcategory = subcategory.Name,
            TeamName = SupportTicketCatalog.CanonicalTeam(subcategory.TeamName),
            Priority = SupportTicketCatalog.CanonicalPriority(command.Priority),
            Remarks = remarks,
            Status = "Open",
            CreatedByUserId = userId,
            CreatedAt = now,
            UpdatedAt = now
        };

        var directory = Path.Combine(root, id.ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            for (var index = 0; index < uploads.Count; index++)
            {
                var attachmentPath = GetSafeAttachmentPath(root, attachmentRecords[index].StorageKey);
                await File.WriteAllBytesAsync(attachmentPath, uploads[index].Content, cancellationToken);
            }
            await repository.CreateAsync(ticket, attachmentRecords, displayName, cancellationToken);
        }
        catch
        {
            TryDeleteDirectory(directory);
            throw;
        }

        var hierarchyEmails = await repository.GetHierarchyCcEmailsAsync(ticket, cancellationToken);
        if (hierarchyEmails.Count == 0)
        {
            logger.LogWarning(
                "No hierarchy email recipients were resolved for ticket {TicketNumber}, dealer {DealerCode}, team {TeamName}.",
                ticket.TicketNumber,
                ticket.DealerCode,
                ticket.TeamName);
        }

        var creationRecipients = await GetTicketNotificationRecipientsAsync(
            ticket,
            cancellationToken,
            hierarchyEmails);
        var notification = await NotifyTicketThreadAsync(
            ticket,
            creationRecipients,
            BuildTicketEmailHtml(
                ticket,
                "A new support ticket was created and is awaiting assignment.",
                includeAssignment: false),
            cancellationToken);
        notification = notification with
        {
            Message = $"{notification.Message} " +
                      (hierarchyEmails.Count == 0
                          ? "No mapped Commando/reporting-chain email addresses were resolved."
                          : $"{hierarchyEmails.Count} mapped hierarchy email recipient(s) were included.")
        };

        var view = await repository.GetTicketAsync(ticket.Id, userId, cancellationToken);
        return new CreateSupportTicketResponse(Map(view!), notification);
    }

    public async Task<SupportTicketPageDto> GetPageAsync(
        string userId,
        bool isAdmin,
        bool isEmployee,
        string? dealerCode,
        string? filterDealerCode,
        string? status,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search,
        string? subcategory,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var isSupportAgent = !isAdmin &&
            await repository.IsAssignableUserAsync(userId, cancellationToken);
        var isDealerChallanParticipant = !isAdmin &&
            await repository.HasAnyDealerChallanAccessAsync(userId, cancellationToken);
        if (isEmployee && !isAdmin && !isSupportAgent && !isDealerChallanParticipant)
            throw new SupportTicketValidationException(
                "This employee account is not mapped to an active ticket hierarchy. Check the BG Employee Master email, department, designation, and reporting links.");
        if (!isAdmin && !isSupportAgent && !isDealerChallanParticipant && string.IsNullOrWhiteSpace(dealerCode))
            throw new SupportTicketValidationException("A dealer identity is not present in the authenticated token.");
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
            throw new SupportTicketValidationException("The start date must be on or before the end date.");
        if (!string.IsNullOrWhiteSpace(status) && !SupportTicketCatalog.IsValidStatus(status))
            throw new SupportTicketValidationException("The requested ticket status is invalid.");
        if (search?.Length > 100)
            throw new SupportTicketValidationException("Ticket search must be 100 characters or fewer.");
        if (subcategory?.Length > 120)
            throw new SupportTicketValidationException("Ticket subcategory filter must be 120 characters or fewer.");

        page = Math.Clamp(page, 1, 100000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var result = await repository.GetPageAsync(
            isAdmin,
            adminDepartmentScope,
            isAdmin || isSupportAgent || isDealerChallanParticipant ? null : dealerCode,
            isAdmin || isSupportAgent || isDealerChallanParticipant ? filterDealerCode : null,
            string.IsNullOrWhiteSpace(status) ? null : SupportTicketCatalog.CanonicalStatus(status),
            fromDate,
            toDate,
            string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            string.IsNullOrWhiteSpace(subcategory) ? null : subcategory.Trim(),
            userId,
            page,
            pageSize,
            cancellationToken);
        return new SupportTicketPageDto(
            result.Tickets.Select(Map).ToArray(),
            result.TotalCount,
            page,
            pageSize);
    }

    public async Task<SupportTicketDto?> GetByIdAsync(
        Guid ticketId,
        string userId,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, userId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        return view is null ? null : Map(view);
    }

    public async Task<SupportTicketDto?> UpdateDetailsAsync(
        Guid ticketId,
        UpdateSupportTicketDetailsRequest request,
        string userId,
        string displayName,
        bool isAdmin,
        bool isEmployee,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, userId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;
        if (isEmployee || (!isAdmin && string.IsNullOrWhiteSpace(dealerCode)))
            throw new SupportTicketValidationException("Only a dealer or support administrator can edit ticket details.");
        if (!isAdmin && !view.Ticket.Status.Equals("Open", StringComparison.OrdinalIgnoreCase))
            throw new SupportTicketValidationException("Dealer edits are only available before the ticket is assigned.");

        var contactPersonName = request.ContactPersonName?.Trim() ?? string.Empty;
        var contactPersonMobile = request.ContactPersonMobile?.Trim() ?? string.Empty;
        var remarks = request.Remarks?.Trim() ?? string.Empty;
        if (contactPersonName.Length == 0 || contactPersonName.Length > 150)
            throw new SupportTicketValidationException("A contact person is required and must be at most 150 characters.");
        if (contactPersonMobile.Length == 0 || contactPersonMobile.Length > 50)
            throw new SupportTicketValidationException("A contact mobile number is required and must be at most 50 characters.");
        if (CountWords(remarks) > 1000 || remarks.Length > 250000)
            throw new SupportTicketValidationException("Remarks cannot exceed 1000 words or 250000 characters.");

        view.Ticket.ContactPersonName = contactPersonName;
        view.Ticket.ContactPersonMobile = contactPersonMobile;
        view.Ticket.Remarks = remarks;
        view.Ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await repository.UpdateAsync(
            view.Ticket,
            [MakeHistory(
                view.Ticket,
                "TicketEdited",
                null,
                null,
                userId,
                displayName,
                "Ticket contact details and remarks updated.")],
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, userId, cancellationToken);
        return updated is null ? null : Map(updated);
    }

    public async Task<IReadOnlyList<SupportTicketNotificationItemDto>> GetNotificationsAsync(
        string userId,
        bool isAdmin,
        bool isEmployee,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var isSupportAgent = !isAdmin &&
            await repository.IsAssignableUserAsync(userId, cancellationToken);
        var isDealerChallanParticipant = !isAdmin &&
            await repository.HasAnyDealerChallanAccessAsync(userId, cancellationToken);
        if (!isAdmin && !isSupportAgent && !isDealerChallanParticipant &&
            !isEmployee && string.IsNullOrWhiteSpace(dealerCode))
            return Array.Empty<SupportTicketNotificationItemDto>();

        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var result = await repository.GetPageAsync(
            isAdmin,
            adminDepartmentScope,
            isAdmin || isSupportAgent || isDealerChallanParticipant ? null : dealerCode,
            null,
            null,
            null,
            null,
            null,
            null,
            userId,
            1,
            100,
            cancellationToken);

        return result.Tickets
            .Where(view => view.HasUnreadUpdates && view.UnreadActivityCount > 0)
            .Select(view => new SupportTicketNotificationItemDto(
                view.Ticket.Id,
                view.Ticket.TicketNumber,
                view.Ticket.DealerName,
                view.Ticket.Category,
                view.Ticket.Subcategory,
                view.Ticket.TeamName,
                view.Ticket.Status,
                view.Ticket.UpdatedAt,
                view.UnreadActivityCount,
                GetLatestActivitySummary(view.LatestActivity)))
            .ToArray();
    }

    public async Task<SupportTicketUnreadCountDto> GetUnreadCountAsync(
        string userId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        return new SupportTicketUnreadCountDto(
            await repository.GetUnreadCountAsync(userId, adminDepartmentScope, cancellationToken));
    }

    public async Task<SupportTicketAssignmentOptionsDto?> GetAssignmentOptionsAsync(
        Guid ticketId,
        string actorUserId,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;

        var isDealerChallan = IsDealerChallan(view.Ticket);
        if (!isAdmin && (!isDealerChallan || view.Approval?.CurrentApproverUserId != actorUserId))
            return null;

        var options = isDealerChallan
            ? await repository.GetDealerChallanAssignmentOptionsAsync(
                view.Ticket,
                view.Approval?.CurrentApproverUserId ?? actorUserId,
                cancellationToken)
            : await repository.GetAssignmentOptionsAsync(view.Ticket, cancellationToken);
        var assignees = isDealerChallan ? options.Users : FilterConfiguredSupportAdmins(options.Users);
        return new SupportTicketAssignmentOptionsDto(
            options.DepartmentName,
            options.ZoneNames,
            assignees.Select(user => new SupportTicketAssigneeDto(
                user.User.Id,
                user.DisplayName,
                user.PhoneNumber,
                user.RoleName,
                user.HierarchyOrder)).ToArray(),
            options.HasHierarchyMapping);
    }

    public async Task<IReadOnlyList<SupportTicketAssigneeDto>?> GetActivityRecipientsAsync(
        Guid ticketId,
        string actorUserId,
        bool isAdmin,
        bool forSupportQuestion,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;

        var isHierarchyEmployee = !isAdmin &&
            await repository.IsAssignableUserAsync(actorUserId, cancellationToken);
        var isDealerChallan = IsDealerChallan(view.Ticket);
        var isDealerChallanParticipant = isDealerChallan &&
            await repository.HasDealerChallanAccessAsync(ticketId, actorUserId, cancellationToken);
        if (!isAdmin && !isHierarchyEmployee && !isDealerChallanParticipant)
            throw new SupportTicketValidationException("Only a mapped employee or support administrator can add ticket updates.");
        if (isDealerChallan)
        {
            if (forSupportQuestion)
                throw new SupportTicketValidationException("DC Info remarks are visible to the reporting chain and do not use support questions.");
            return Array.Empty<SupportTicketAssigneeDto>();
        }
        if (forSupportQuestion && !isAdmin)
            throw new SupportTicketValidationException("Only a support administrator can ask the ZSM a question.");
        if (!forSupportQuestion && isAdmin)
            throw new SupportTicketValidationException("Support administrators can only send a question to a mapped ZSM.");
        if (forSupportQuestion &&
            !FilterConfiguredSupportAdmins(await repository.GetAssignableUsersAsync(cancellationToken))
                .Any(user => user.User.Id.Equals(actorUserId, StringComparison.Ordinal)))
            throw new SupportTicketValidationException("Only a configured support administrator can ask the ZSM a question.");

        var recipients = await repository.GetTicketHierarchyRecipientsAsync(
            view.Ticket,
            actorUserId,
            includeAllLevels: forSupportQuestion,
            cancellationToken: cancellationToken);
        return recipients
            .Select(user => new SupportTicketAssigneeDto(
                user.User.Id,
                user.DisplayName,
                user.PhoneNumber,
                user.RoleName,
                user.HierarchyOrder))
            .ToArray();
    }

    public async Task<UpdateSupportTicketResponse?> AddActivityAsync(
        Guid ticketId,
        string activityType,
        string message,
        IReadOnlyList<string> recipientUserIds,
        IReadOnlyList<SupportTicketUpload> uploads,
        string actorUserId,
        string actorDisplayName,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;
        if (string.IsNullOrWhiteSpace(message) || message.Trim().Length > 2000)
            throw new SupportTicketValidationException("A message is required and must be at most 2000 characters.");

        var isHierarchyEmployee = !isAdmin &&
            await repository.IsAssignableUserAsync(actorUserId, cancellationToken);
        var normalizedType = activityType.Trim();
        var isTicketReply = normalizedType == "TicketReply";
        var isDealerChallan = IsDealerChallan(view.Ticket);
        var isDealerChallanParticipant = isDealerChallan &&
            await repository.HasDealerChallanAccessAsync(ticketId, actorUserId, cancellationToken);
        if (!isTicketReply && !isAdmin && !isHierarchyEmployee && !isDealerChallanParticipant)
            throw new SupportTicketValidationException("Only a mapped employee or support administrator can add ticket updates.");
        if (isDealerChallan && normalizedType is not ("EmployeeRemark" or "TicketReply"))
            throw new SupportTicketValidationException("DC Info supports employee remarks and replies only.");

        IReadOnlyList<SupportTicketAssignableUser> allowedRecipients;
        if (isTicketReply)
        {
            if (recipientUserIds.Count != 0)
                throw new SupportTicketValidationException("Ticket replies do not have individual recipients.");
            allowedRecipients = Array.Empty<SupportTicketAssignableUser>();
        }
        else if (normalizedType == "EmployeeRemark")
        {
            if ((isAdmin && !isDealerChallan) || recipientUserIds.Count != 0)
                throw new SupportTicketValidationException("An employee remark does not have recipients.");
            allowedRecipients = Array.Empty<SupportTicketAssignableUser>();
        }
        else if (normalizedType == "AskSuperior" && isHierarchyEmployee)
        {
            allowedRecipients = await repository.GetTicketHierarchyRecipientsAsync(
                view.Ticket, actorUserId, includeAllLevels: false, cancellationToken: cancellationToken);
            if (recipientUserIds.Count == 0 || recipientUserIds.Count > 10)
                throw new SupportTicketValidationException("Select up to 10 mapped managers to ask.");
        }
        else if (normalizedType == "SupportQuestion" && isAdmin)
        {
            if (!FilterConfiguredSupportAdmins(await repository.GetAssignableUsersAsync(cancellationToken))
                    .Any(user => user.User.Id.Equals(actorUserId, StringComparison.Ordinal)))
                throw new SupportTicketValidationException("Only a configured support administrator can ask the ZSM a question.");
            allowedRecipients = await repository.GetTicketHierarchyRecipientsAsync(
                view.Ticket, actorUserId, includeAllLevels: true, cancellationToken: cancellationToken);
            if (recipientUserIds.Count == 0 || recipientUserIds.Count > 10)
                throw new SupportTicketValidationException("Select one or more mapped reporting contacts to ask.");
        }
        else
        {
            throw new SupportTicketValidationException("This update type is not available to your account.");
        }

        var requestedIds = recipientUserIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (requestedIds.Length != recipientUserIds.Count ||
            requestedIds.Any(id => allowedRecipients.All(user => user.User.Id != id)))
            throw new SupportTicketValidationException("One or more selected recipients are outside this ticket's reporting hierarchy.");

        var selectedRecipients = allowedRecipients
            .Where(user => requestedIds.Contains(user.User.Id, StringComparer.Ordinal))
            .ToArray();
        var names = string.Join(", ", selectedRecipients.Select(user => user.DisplayName));
        if (names.Length > 500)
            throw new SupportTicketValidationException("The selected reporting names exceed the activity limit.");
        var eventType = normalizedType switch
        {
            "EmployeeRemark" => "EmployeeRemark",
            "AskSuperior" => "SuperiorQuestion",
            "SupportQuestion" => "SupportQuestion",
            "TicketReply" => "TicketReply",
            _ => throw new SupportTicketValidationException("This update type is not available to your account.")
        };
        ValidateUploads(uploads);
        var now = DateTimeOffset.UtcNow;
        view.Ticket.UpdatedAt = now;
        var history = MakeHistory(
            view.Ticket,
            eventType,
            null,
            string.IsNullOrEmpty(names) ? null : names,
            actorUserId,
            actorDisplayName,
            message.Trim());
        var attachmentRecords = uploads.Select(upload =>
        {
            var extension = Path.GetExtension(upload.FileName).ToLowerInvariant();
            return new SupportTicketAttachment
            {
                Id = Guid.NewGuid(),
                TicketId = view.Ticket.Id,
                OriginalFileName = SanitizeFileName(upload.FileName),
                ContentType = FileTypes[extension].ContentType,
                SizeBytes = upload.Content.LongLength,
                StorageKey = Path.Combine(
                    view.Ticket.Id.ToString("N"),
                    "activities",
                    $"{Guid.NewGuid():N}{extension}"),
                CreatedAt = now
            };
        }).ToArray();
        var storageRoot = GetStorageRoot();
        try
        {
            for (var index = 0; index < attachmentRecords.Length; index++)
            {
                var path = GetSafeAttachmentPath(storageRoot, attachmentRecords[index].StorageKey);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, uploads[index].Content, cancellationToken);
            }
            await repository.AddActivityAsync(
                view.Ticket, history, attachmentRecords, cancellationToken);
        }
        catch
        {
            foreach (var attachment in attachmentRecords)
                TryDeleteFile(GetSafeAttachmentPath(storageRoot, attachment.StorageKey));
            throw;
        }

        var additionalEmails = selectedRecipients
            .Select(user => user.Email)
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Cast<string>();
        var recipients = (await GetTicketNotificationRecipientsAsync(view.Ticket, cancellationToken))
            .Concat(additionalEmails)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var label = normalizedType switch
        {
            "EmployeeRemark" => "employee remark added",
            "AskSuperior" => "a question was sent to the reporting manager",
            "SupportQuestion" => "support asked the reporting contacts a question",
            "TicketReply" => "a reply was added",
            _ => "updated"
        };
        var notification = await NotifyTicketThreadAsync(
            view.Ticket,
            recipients,
            BuildTicketEmailHtml(view.Ticket, $"Ticket {label}.", view.AssignedUser, message.Trim()),
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<SupportTicketDownload?> GetAttachmentAsync(
        Guid ticketId,
        Guid attachmentId,
        string userId,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var ticket = await repository.GetScopedTicketAsync(
            ticketId, userId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (ticket is null)
            return null;
        var attachment = await repository.GetAttachmentAsync(ticketId, attachmentId, cancellationToken);
        if (attachment is null)
            return null;
        var path = GetSafeAttachmentPath(GetStorageRoot(), attachment.StorageKey);
        if (!File.Exists(path))
            return null;
        return new SupportTicketDownload(
            attachment.OriginalFileName,
            attachment.ContentType,
            attachment.SizeBytes,
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous));
    }

    public async Task<UpdateSupportTicketResponse?> AssignAsync(
        Guid ticketId,
        string? assignedUserId,
        string actorUserId,
        string actorDisplayName,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;

        var isDealerChallan = IsDealerChallan(view.Ticket);
        if (!isAdmin && !isDealerChallan)
            throw new SupportTicketValidationException("Only a support administrator can assign this ticket.");
        var requestedAssigneeId = string.IsNullOrWhiteSpace(assignedUserId) ? null : assignedUserId;
        var previousId = view.Ticket.AssignedSuperAdminUserId;
        var previousStatus = view.Ticket.Status;
        SupportTicketAssignableUser? assignee = null;
        if (isDealerChallan)
        {
            if (!isAdmin && view.Approval?.CurrentApproverUserId != actorUserId)
                throw new SupportTicketValidationException("Only the General Manager can assign this Dealer Challan request.");
            if (view.Approval?.Status != "Approved")
                throw new SupportTicketValidationException("The Dealer Challan request must be approved before assignment.");

            var options = await repository.GetDealerChallanAssignmentOptionsAsync(
                view.Ticket,
                view.Approval.CurrentApproverUserId,
                cancellationToken);
            var selectedId = requestedAssigneeId ??
                options.Users.FirstOrDefault(user =>
                    NormalizeDesignation(user.RoleName).Contains("SENIORENGINEER", StringComparison.Ordinal))
                    ?.User.Id;
            if (selectedId is null)
                throw new SupportTicketValidationException(
                    "No Senior Engineer or selected eligible assignee is available under this General Manager.");
            assignee = options.Users.FirstOrDefault(user =>
                user.User.Id.Equals(selectedId, StringComparison.Ordinal));
            if (assignee is null)
                throw new SupportTicketValidationException(
                    "Select a SuperAdmin or direct report of the approving General Manager.");

            var employees = await repository.GetWorkflowEmployeesAsync(cancellationToken);
            var assignedEmployee = employees.FirstOrDefault(employee => employee.UserId == assignee.User.Id);
            var accessIds = assignedEmployee is null
                ? new[] { assignee.User.Id }
                : GetReportingChain(assignedEmployee, employees)
                    .Where(employee => !string.IsNullOrWhiteSpace(employee.UserId))
                    .Select(employee => employee.UserId!)
                    .ToArray();
            await repository.AddDealerChallanAccessAsync(ticketId, accessIds, cancellationToken);
        }

        var statusNeedsAssignmentUpdate =
            isDealerChallan ||
            (requestedAssigneeId is not null &&
             (previousStatus is "Open" or "New" or "Reopened")) ||
            (requestedAssigneeId is null && previousStatus == "Assigned");
        if (!isDealerChallan &&
            string.Equals(previousId, requestedAssigneeId, StringComparison.Ordinal) &&
            !statusNeedsAssignmentUpdate)
            return new UpdateSupportTicketResponse(Map(view), new SupportTicketNotificationDto(
                "notSent", 0, 0, "Ticket assignment was unchanged."));

        if (!isDealerChallan && requestedAssigneeId is not null)
        {
            if (string.Equals(previousId, requestedAssigneeId, StringComparison.Ordinal))
                assignee = view.AssignedUser;
            else
            {
                var options = await repository.GetAssignmentOptionsAsync(view.Ticket, cancellationToken);
                assignee = FilterConfiguredSupportAdmins(options.Users)
                    .FirstOrDefault(user => user.User.Id.Equals(requestedAssigneeId, StringComparison.Ordinal));
            }
            if (assignee is null)
                throw new SupportTicketValidationException(
                    "The selected owner is not one of the configured support administrators.");
        }

        view.Ticket.AssignedSuperAdminUserId = assignee?.User.Id;
        if (isDealerChallan)
            view.Ticket.Status = "Assigned";
        else if (assignee is not null &&
            (previousStatus is "Open" or "New" or "Reopened"))
            view.Ticket.Status = "Assigned";
        else if (assignee is null && previousStatus == "Assigned")
            view.Ticket.Status = "Open";
        view.Ticket.UpdatedAt = DateTimeOffset.UtcNow;

        var history = new List<SupportTicketHistory>
        {
            MakeHistory(
                view.Ticket,
                "AssignmentChanged",
                view.AssignedUser?.DisplayName,
                assignee?.DisplayName,
                actorUserId,
                actorDisplayName)
        };
        if (!previousStatus.Equals(view.Ticket.Status, StringComparison.OrdinalIgnoreCase))
            history.Add(MakeHistory(
                view.Ticket,
                "StatusChanged",
                previousStatus,
                view.Ticket.Status,
                actorUserId,
                actorDisplayName));
        await repository.UpdateAsync(view.Ticket, history, cancellationToken);

        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        var assignmentRecipients = (await GetTicketNotificationRecipientsAsync(view.Ticket, cancellationToken))
            .Append(assignee?.Email ?? string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var notification = await NotifyTicketThreadAsync(
            view.Ticket,
            assignmentRecipients,
            BuildTicketEmailHtml(
                view.Ticket,
                "The ticket assignment was updated.",
                updated?.AssignedUser ?? assignee),
            cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<UpdateSupportTicketResponse?> RequestApprovalAsync(
        Guid ticketId,
        string reason,
        string actorUserId,
        string actorDisplayName,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var view = await repository.GetScopedTicketAsync(
            ticketId,
            actorUserId,
            isAdmin,
            isAdmin ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken) : null,
            dealerCode,
            cancellationToken);
        if (view is null)
            return null;
        if (IsDealerChallan(view.Ticket))
            throw new SupportTicketValidationException("Dealer Challan approval requests are created with the DC Info form.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000)
            throw new SupportTicketValidationException("An approval reason is required and must be at most 2000 characters.");
        if (await repository.GetPendingApprovalAsync(ticketId, cancellationToken) is not null)
            throw new SupportTicketValidationException("This ticket already has an approval request waiting for a decision.");

        var hierarchy = await repository.GetAssignmentOptionsAsync(view.Ticket, cancellationToken);
        var actor = hierarchy.Users.FirstOrDefault(user =>
            user.User.Id.Equals(actorUserId, StringComparison.Ordinal) &&
            user.HierarchyOrder < int.MaxValue);
        if (actor is null)
            throw new SupportTicketValidationException("Only a mapped hierarchy employee can request ticket approval.");

        var nextApprover = hierarchy.Users
            .Where(user => user.HierarchyOrder > actor.HierarchyOrder && user.HierarchyOrder < int.MaxValue)
            .OrderBy(user => user.HierarchyOrder)
            .FirstOrDefault();
        if (nextApprover is null || !IsEmail(nextApprover.Email))
            throw new SupportTicketValidationException("The employee's next-level manager must be mapped and have an email address.");

        var now = DateTimeOffset.UtcNow;
        var approval = new SupportTicketApprovalRequest
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            RequestedByUserId = actorUserId,
            RequestedByDisplayName = actorDisplayName,
            CurrentApproverUserId = nextApprover.User.Id,
            CurrentLevel = nextApprover.HierarchyOrder,
            Reason = reason.Trim(),
            Status = "Pending",
            CreatedAt = now,
            UpdatedAt = now
        };
        view.Ticket.UpdatedAt = now;
        await repository.AddApprovalRequestAsync(
            view.Ticket,
            approval,
            MakeHistory(
                view.Ticket,
                "ApprovalRequested",
                null,
                nextApprover.DisplayName,
                actorUserId,
                actorDisplayName,
                reason.Trim()),
            cancellationToken);

        var notification = await NotifyAssignedUserAsync(
            view.Ticket,
            nextApprover.Email,
            BuildTicketEmailHtml(view.Ticket, "An approval was requested; ticket work is not blocked.", view.AssignedUser, reason),
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<UpdateSupportTicketResponse?> DecideApprovalAsync(
        Guid ticketId,
        string decision,
        string? note,
        string? assignedUserId,
        string actorUserId,
        string actorDisplayName,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var view = await repository.GetScopedTicketAsync(
            ticketId,
            actorUserId,
            isAdmin,
            isAdmin ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken) : null,
            dealerCode,
            cancellationToken);
        if (view is null)
            return null;
        if (note?.Length > 2000)
            throw new SupportTicketValidationException("Approval notes cannot exceed 2000 characters.");

        var isDealerChallan = IsDealerChallan(view.Ticket);
        var approval = await repository.GetPendingApprovalAsync(ticketId, cancellationToken);
        if (approval is null)
            throw new SupportTicketValidationException("There is no pending approval request for this ticket.");
        if ((!isAdmin || isDealerChallan) &&
            !approval.CurrentApproverUserId.Equals(actorUserId, StringComparison.Ordinal))
            throw new SupportTicketValidationException("Only the current approver can decide this request.");

        var isApproved = decision.Equals("Approved", StringComparison.OrdinalIgnoreCase);
        if (!isApproved && !decision.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
            throw new SupportTicketValidationException("Approval decision must be Approved or Rejected.");

        if (isDealerChallan && !isApproved && string.IsNullOrWhiteSpace(note))
            throw new SupportTicketValidationException("A rejection reason is required for Dealer Challan requests.");

        var hierarchy = isDealerChallan
            ? await repository.GetDealerChallanAssignmentOptionsAsync(
                view.Ticket,
                approval.CurrentApproverUserId,
                cancellationToken)
            : await repository.GetAssignmentOptionsAsync(view.Ticket, cancellationToken);
        var currentApprover = isDealerChallan
            ? view.AssignedUser
            : hierarchy.Users.FirstOrDefault(user =>
                user.User.Id.Equals(approval.CurrentApproverUserId, StringComparison.Ordinal));
        var nextApprover = !isDealerChallan && isApproved
            ? hierarchy.Users
                .Where(user => user.HierarchyOrder > approval.CurrentLevel && user.HierarchyOrder < int.MaxValue)
                .OrderBy(user => user.HierarchyOrder)
                .FirstOrDefault()
            : null;
        SupportTicketAssignableUser? dealerChallanAssignee = null;
        var additionalHistory = new List<SupportTicketHistory>();
        IReadOnlyList<string>? addedAccessIds = null;
        var previousStatus = view.Ticket.Status;
        if (isDealerChallan && isApproved)
        {
            var selectedId = string.IsNullOrWhiteSpace(assignedUserId)
                ? hierarchy.Users.FirstOrDefault(user =>
                    SupportTicketCatalog.GetHierarchyOrder("SERVICES", user.RoleName) == 1)
                    ?.User.Id
                : assignedUserId.Trim();
            if (selectedId is null)
                throw new SupportTicketValidationException(
                    "No Senior Engineer is available under this General Manager. Select an eligible assignee.");
            dealerChallanAssignee = hierarchy.Users.FirstOrDefault(user =>
                user.User.Id.Equals(selectedId, StringComparison.Ordinal));
            if (dealerChallanAssignee is null)
                throw new SupportTicketValidationException(
                    "Select a SuperAdmin or direct report of the approving General Manager.");

            var employees = await repository.GetWorkflowEmployeesAsync(cancellationToken);
            var assignedEmployee = employees.FirstOrDefault(employee =>
                employee.UserId == dealerChallanAssignee.User.Id);
            addedAccessIds = assignedEmployee is null
                ? new[] { dealerChallanAssignee.User.Id }
                : GetReportingChain(assignedEmployee, employees)
                    .Where(employee => !string.IsNullOrWhiteSpace(employee.UserId))
                    .Select(employee => employee.UserId!)
                    .ToArray();
            view.Ticket.AssignedSuperAdminUserId = dealerChallanAssignee.User.Id;
            view.Ticket.Status = "Assigned";
            additionalHistory.Add(MakeHistory(
                view.Ticket,
                "AssignmentChanged",
                view.AssignedUser?.DisplayName,
                dealerChallanAssignee.DisplayName,
                actorUserId,
                actorDisplayName));
        }
        else if (isDealerChallan)
        {
            view.Ticket.Status = "Rejected";
        }

        var now = DateTimeOffset.UtcNow;
        if (isApproved && nextApprover is not null)
        {
            if (!IsEmail(nextApprover.Email))
                throw new SupportTicketValidationException("The next-level manager does not have a valid email address.");
            approval.CurrentApproverUserId = nextApprover.User.Id;
            approval.CurrentLevel = nextApprover.HierarchyOrder;
            approval.ResponseNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        }
        else
        {
            approval.Status = isApproved ? "Approved" : "Rejected";
            approval.ResponseNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        }
        approval.UpdatedAt = now;
        view.Ticket.UpdatedAt = now;
        var nextLabel = dealerChallanAssignee?.DisplayName ?? nextApprover?.DisplayName ?? approval.Status;
        if (!previousStatus.Equals(view.Ticket.Status, StringComparison.OrdinalIgnoreCase))
        {
            additionalHistory.Add(MakeHistory(
                view.Ticket,
                "StatusChanged",
                previousStatus,
                view.Ticket.Status,
                actorUserId,
                actorDisplayName));
        }
        await repository.UpdateApprovalRequestAsync(
            view.Ticket,
            approval,
            MakeHistory(
                view.Ticket,
                isApproved ? "ApprovalApproved" : "ApprovalRejected",
                currentApprover?.DisplayName,
                nextLabel,
                actorUserId,
                actorDisplayName,
                note),
            additionalHistory,
            addedAccessIds,
            cancellationToken);

        var recipient = nextApprover?.Email;
        if (recipient is null && approval.Status is ("Approved" or "Rejected"))
        {
            recipient = hierarchy.Users
                .FirstOrDefault(user => user.User.Id.Equals(approval.RequestedByUserId, StringComparison.Ordinal))
                ?.Email;
        }
        var notification = await NotifyAssignedUserAsync(
            view.Ticket,
            isDealerChallan ? null : recipient,
            BuildTicketEmailHtml(
                view.Ticket,
                nextApprover is null
                    ? $"The ticket approval request was {approval.Status.ToLowerInvariant()}."
                    : "The approval request advanced to the next manager.",
                view.AssignedUser,
                note ?? approval.Reason),
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<UpdateSupportTicketResponse?> UpdateStatusAsync(
        Guid ticketId,
        string status,
        string? note,
        string actorUserId,
        string actorDisplayName,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(actorUserId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return null;
        if (IsDealerChallan(view.Ticket))
            throw new SupportTicketValidationException("Dealer Challan status is controlled by its approval and assignment workflow.");
        if (!SupportTicketCatalog.IsValidStatus(status) ||
            status.Equals("Open", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("Assigned", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("Closed", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("New", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("Reopened", StringComparison.OrdinalIgnoreCase))
            throw new SupportTicketValidationException("Select Accepted, Rejected, In Progress, or Resolved.");
        if (note?.Length > 2000)
            throw new SupportTicketValidationException("Status notes cannot exceed 2000 characters.");

        var newStatus = SupportTicketCatalog.CanonicalStatus(status);
        var previousStatus = view.Ticket.Status;
        if (!isAdmin && await repository.IsAssignableUserAsync(actorUserId, cancellationToken))
            throw new SupportTicketValidationException("Employees can add remarks and questions but cannot change ticket status.");
        if (!isAdmin &&
            !string.Equals(view.Ticket.AssignedSuperAdminUserId, actorUserId, StringComparison.Ordinal))
            throw new SupportTicketValidationException("Only the assigned support user can update this ticket.");
        if (previousStatus.Equals(newStatus, StringComparison.OrdinalIgnoreCase))
            return new UpdateSupportTicketResponse(Map(view), new SupportTicketNotificationDto(
                "notSent", 0, 0, "Ticket status was unchanged."));
        if (newStatus == "Rejected" && string.IsNullOrWhiteSpace(note))
            throw new SupportTicketValidationException("A reason is required when rejecting a ticket.");
        if (!IsAllowedStatusTransition(previousStatus, newStatus))
            throw new SupportTicketValidationException(
                $"A ticket cannot move from {previousStatus} to {newStatus}. Follow New → Accepted/Rejected → In Progress → Resolved.");

        view.Ticket.Status = newStatus;
        view.Ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await repository.UpdateAsync(
            view.Ticket,
            [MakeHistory(view.Ticket, "StatusChanged", previousStatus, newStatus, actorUserId, actorDisplayName, note)],
            cancellationToken);
        var notification = await NotifyTicketUpdateAsync(
            view.Ticket,
            view.AssignedUser,
            "status updated",
            note,
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<UpdateSupportTicketResponse?> CloseAsync(
        Guid ticketId,
        string? note,
        string actorUserId,
        string actorDisplayName,
        string dealerCode,
        CancellationToken cancellationToken)
    {
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, false, null, dealerCode, cancellationToken);
        if (view is null)
            return null;
        if (await repository.IsAssignableUserAsync(actorUserId, cancellationToken))
            throw new SupportTicketValidationException("Only a dealer can close this ticket.");
        if (view.Ticket.Status is not ("Open" or "Assigned"))
            throw new SupportTicketValidationException("Only Open or Assigned tickets can be closed by the dealer.");
        if (note?.Length > 2000)
            throw new SupportTicketValidationException("Status notes cannot exceed 2000 characters.");

        var previousStatus = view.Ticket.Status;
        view.Ticket.Status = "Closed";
        view.Ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await repository.UpdateAsync(
            view.Ticket,
            [MakeHistory(
                view.Ticket,
                "DealerClosed",
                previousStatus,
                "Closed",
                actorUserId,
                actorDisplayName,
                string.IsNullOrWhiteSpace(note) ? null : note.Trim())],
            cancellationToken);
        var notification = await NotifyTicketUpdateAsync(
            view.Ticket,
            view.AssignedUser,
            "closed by the dealer",
            note,
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<UpdateSupportTicketResponse?> RequestReopenAsync(
        Guid ticketId,
        string reason,
        string actorUserId,
        string actorDisplayName,
        string dealerCode,
        CancellationToken cancellationToken)
    {
        var view = await repository.GetScopedTicketAsync(
            ticketId, actorUserId, false, null, dealerCode, cancellationToken);
        if (view is null)
            return null;
        if (await repository.IsAssignableUserAsync(actorUserId, cancellationToken))
            throw new SupportTicketValidationException("Only a dealer can request that a ticket be reopened.");
        if (!view.Ticket.Status.Equals("Resolved", StringComparison.OrdinalIgnoreCase) &&
            !view.Ticket.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) &&
            !view.Ticket.Status.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
            throw new SupportTicketValidationException("Only a resolved or rejected ticket can be requested for reopening.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000)
            throw new SupportTicketValidationException("A reopen reason is required and must be at most 2000 characters.");

        var previousStatus = view.Ticket.Status;
        view.Ticket.Status = "Reopened";
        view.Ticket.UpdatedAt = DateTimeOffset.UtcNow;
        await repository.UpdateAsync(
            view.Ticket,
            [MakeHistory(view.Ticket, "ReopenRequested", previousStatus, "Reopened", actorUserId, actorDisplayName, reason.Trim())],
            cancellationToken);
        var notification = await NotifyAssignedUserAsync(
            view.Ticket,
            view.AssignedUser?.Email,
            BuildTicketEmailHtml(
                view.Ticket,
                "The dealer requested that this ticket be reopened.",
                view.AssignedUser,
                reason.Trim()),
            cancellationToken);
        var updated = await repository.GetTicketAsync(ticketId, actorUserId, cancellationToken);
        return new UpdateSupportTicketResponse(Map(updated!), notification);
    }

    public async Task<bool> MarkReadAsync(
        Guid ticketId,
        string userId,
        bool isAdmin,
        string? dealerCode,
        CancellationToken cancellationToken)
    {
        var adminDepartmentScope = isAdmin
            ? await repository.GetAdminDepartmentScopeAsync(userId, cancellationToken)
            : null;
        var view = await repository.GetScopedTicketAsync(
            ticketId, userId, isAdmin, adminDepartmentScope, dealerCode, cancellationToken);
        if (view is null)
            return false;
        await repository.MarkReadAsync(ticketId, userId, cancellationToken);
        return true;
    }

    public async Task<SupportTicketEmailRoutingDto> GetRoutesAsync(CancellationToken cancellationToken) =>
        MapRoutes(await repository.GetRoutesAsync(cancellationToken));

    public async Task<SupportTicketEmailRoutingDto> ReplaceRouteAsync(
        string category,
        string teamName,
        IReadOnlyList<string> emails,
        string actorUserId,
        CancellationToken cancellationToken)
    {
        var categoryMaster = (await repository.GetCategoriesAsync(true, cancellationToken))
            .FirstOrDefault(candidate => candidate.Name.Equals(category, StringComparison.OrdinalIgnoreCase));
        if (categoryMaster is null)
            throw new SupportTicketValidationException("The support category is invalid.");
        var subcategoryTeam = categoryMaster.Subcategories
            .Select(subcategory => subcategory.TeamName)
            .FirstOrDefault(team => team.Equals(teamName, StringComparison.OrdinalIgnoreCase));
        if (subcategoryTeam is null || !SupportTicketCatalog.IsValidTeam(subcategoryTeam))
            throw new SupportTicketValidationException("The selected team is not available for this category.");
        if (string.IsNullOrWhiteSpace(teamName) || teamName.Trim().Length > 120)
            throw new SupportTicketValidationException("A team name is required and must be at most 120 characters.");
        if (emails.Count > 20)
            throw new SupportTicketValidationException("A category can have at most 20 email recipients.");
        var normalizedEmails = emails
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalizedEmails.Any(email => email.Length > 254 || !IsEmail(email)))
            throw new SupportTicketValidationException("One or more recipient email addresses are invalid.");

        await repository.ReplaceRouteAsync(
            categoryMaster.Name,
            SupportTicketCatalog.CanonicalTeam(subcategoryTeam),
            normalizedEmails,
            actorUserId,
            cancellationToken);
        return await GetRoutesAsync(cancellationToken);
    }

    private async Task<SupportTicketNotificationDto> NotifyTicketUpdateAsync(
        SupportTicket ticket,
        SupportTicketAssignableUser? assignedUser,
        string eventLabel,
        string? note,
        CancellationToken cancellationToken)
    {
        var recipients = await GetTicketNotificationRecipientsAsync(ticket, cancellationToken);
        return await NotifyTicketThreadAsync(
            ticket,
            recipients,
            BuildTicketEmailHtml(ticket, $"Ticket {eventLabel}.", assignedUser, note),
            cancellationToken);
    }

    private string BuildTicketEmailHtml(
        SupportTicket ticket,
        string eventDescription,
        SupportTicketAssignableUser? assignedUser = null,
        string? note = null,
        bool includeAssignment = true)
    {
        var rows = new List<(string Label, string? Value)>
        {
            ("Ticket number", ticket.TicketNumber),
            ("Contact person for this issue", ticket.ContactPersonName),
            ("Contact mobile", ticket.ContactPersonMobile),
            ("Dealer", ticket.DealerName),
            ("Dealer code", ticket.DealerCode),
            ("Dealer email", ticket.DealerEmail),
            ("Location", ticket.LocationName ?? ticket.LocationCode ?? "Not specified"),
            ("Category", ticket.Category),
            ("Subcategory", ticket.Subcategory),
            ("Support team", ticket.TeamName),
            ("Priority", ticket.Priority),
            ("Status", ticket.Status),
            ("Remarks", string.IsNullOrWhiteSpace(ticket.Remarks) ? "Not provided" : ticket.Remarks)
        };
        if (includeAssignment && assignedUser is not null)
        {
            rows.Insert(rows.Count - 1, ("Assigned to", assignedUser.DisplayName));
            rows.Insert(rows.Count - 1, ("Assignee mobile", assignedUser.PhoneNumber ?? "Not available"));
        }
        if (!string.IsNullOrWhiteSpace(note))
            rows.Add(("Update details", note.Trim()));

        var tableRows = string.Join(
            string.Empty,
            rows.Select(row =>
                $"<tr><th align=\"left\" style=\"border:1px solid #d5dbe3;padding:8px;background:#f3f5f8;\">" +
                $"{HtmlEncoder.Default.Encode(row.Label)}</th>" +
                $"<td style=\"border:1px solid #d5dbe3;padding:8px;white-space:pre-wrap;\">" +
                $"{HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(row.Value) ? "Not provided" : row.Value)}</td></tr>"));
        var ticketUrl = GetTicketPageUrl(ticket.Id);
        var link = ticketUrl is null
            ? "<p>Open the DMS Support Tickets page and search for this ticket number.</p>"
            : $"<p><a href=\"{HtmlEncoder.Default.Encode(ticketUrl)}\" " +
              "style=\"display:inline-block;padding:10px 16px;background:#1455a3;color:#ffffff;" +
              "text-decoration:none;border-radius:4px;\">View ticket details in DMS</a></p>";

        return $"<p>{HtmlEncoder.Default.Encode(eventDescription)}</p>" +
               "<p>Please contact the person listed as the ticket contact for issue follow-up.</p>" +
               "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" " +
               "style=\"border-collapse:collapse;width:100%;max-width:760px;font-family:Arial,sans-serif;\">" +
               $"<tbody>{tableRows}</tbody></table>{link}" +
               "<p role=\"note\" style=\"margin-top:16px;padding:10px 12px;border-left:4px solid #d6a400;" +
               "background:#fff8df;font-family:Arial,sans-serif;font-size:13px;\">" +
               "<strong>Note:</strong> This is a system-generated email. Please do not reply to this message. " +
               "Use the DMS Support Tickets page for ticket updates.</p>";
    }

    private string? GetTicketPageUrl(Guid ticketId)
    {
        var portalBaseUrl = configuration["SupportTickets:PortalBaseUrl"];
        if (string.IsNullOrWhiteSpace(portalBaseUrl) &&
            environment.EnvironmentName.Equals("Development", StringComparison.OrdinalIgnoreCase))
            portalBaseUrl = "http://localhost:4200";

        if (!Uri.TryCreate(portalBaseUrl, UriKind.Absolute, out var portalUri) ||
            (portalUri.Scheme != Uri.UriSchemeHttp && portalUri.Scheme != Uri.UriSchemeHttps))
        {
            logger.LogWarning(
                "Support ticket email link unavailable. Configure SupportTickets:PortalBaseUrl with the Angular app URL.");
            return null;
        }

        var portalRoot = portalUri.GetLeftPart(UriPartial.Authority) + portalUri.AbsolutePath.TrimEnd('/');
        return $"{portalRoot}/support/tickets?ticketId={Uri.EscapeDataString(ticketId.ToString("D"))}";
    }

    private async Task<SupportTicketNotificationDto> NotifyAssignedUserAsync(
        SupportTicket ticket,
        string? assignedUserEmail,
        string html,
        CancellationToken cancellationToken)
    {
        var recipients = (await GetTicketNotificationRecipientsAsync(ticket, cancellationToken))
            .Append(assignedUserEmail ?? string.Empty);
        return await NotifyTicketThreadAsync(ticket, recipients, html, cancellationToken);
    }

    private string[] GetSuperAdminNotificationEmails() =>
        configuration.GetSection("SupportTickets:SuperAdminNotificationEmails")
            .GetChildren()
            .Select(item => item.Value?.Trim())
            .Where(IsEmail)
            .Select(email => email!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private SupportTicketAssignableUser[] FilterConfiguredSupportAdmins(
        IReadOnlyList<SupportTicketAssignableUser> users)
    {
        var configuredEmails = GetConfiguredSupportAdminAssignees()
            .Select(assignee => NormalizeEmail(assignee.Email))
            .ToHashSet(StringComparer.Ordinal);
        var configuredNames = GetConfiguredSupportAdminAssignees()
            .ToDictionary(assignee => NormalizeEmail(assignee.Email), assignee => assignee.DisplayName);
        return users
            .Where(user => user.RoleName.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                           IsEmail(user.Email) &&
                           configuredEmails.Contains(NormalizeEmail(user.Email!)))
            .Select(user => user with
            {
                DisplayName = configuredNames.GetValueOrDefault(NormalizeEmail(user.Email!)) ?? user.DisplayName
            })
            .ToArray();
    }

    private IReadOnlyList<(string Email, string DisplayName)> GetConfiguredSupportAdminAssignees() =>
        configuration.GetSection("SupportTickets:SuperAdminAssignees")
            .GetChildren()
            .Select(item => (
                Email: item["Email"]?.Trim() ?? string.Empty,
                DisplayName: item["DisplayName"]?.Trim() ?? string.Empty))
            .Where(item => IsEmail(item.Email) && item.DisplayName.Length > 0)
            .ToArray();

    private async Task<string[]> GetTicketNotificationRecipientsAsync(
        SupportTicket ticket,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? hierarchyEmails = null)
    {
        hierarchyEmails ??= await repository.GetHierarchyCcEmailsAsync(ticket, cancellationToken);
        return GetSuperAdminNotificationEmails()
            .Concat(hierarchyEmails)
            .Append(ticket.DealerEmail)
            .Where(IsEmail)
            .Select(email => email!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private async Task<SupportTicketNotificationDto> NotifyTicketThreadAsync(
        SupportTicket ticket,
        IEnumerable<string> recipients,
        string html,
        CancellationToken cancellationToken)
    {
        if (IsDealerChallan(ticket))
            return new SupportTicketNotificationDto(
                "notSent",
                0,
                0,
                "DC Info notifications are in-app only; no email was sent.");

        var addresses = recipients
            .Where(IsEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (addresses.Length == 0)
            return new SupportTicketNotificationDto(
                "notConfigured", 0, 0, "No valid email recipients are configured.");

        var existingThread = string.IsNullOrWhiteSpace(ticket.EmailThreadProvider)
            ? null
            : new EmailThreadReference(
                ticket.EmailThreadProvider,
                ticket.EmailThreadRootId,
                ticket.EmailThreadLatestId,
                ticket.EmailThreadConversationId);
        EmailThreadReference thread;
        try
        {
            thread = await emailService.SendThreadedEmailAsync(
                addresses,
                Array.Empty<string>(),
                $"Support ticket {ticket.TicketNumber}",
                html,
                existingThread,
                configuration["SupportTickets:NoReplyAddress"],
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var cause = exception.GetBaseException();
            var failureCode = cause switch
            {
                System.Net.Http.HttpRequestException httpException when httpException.StatusCode.HasValue =>
                    $"HTTP {(int)httpException.StatusCode.Value}",
                SmtpCommandException smtpException => $"SMTP {smtpException.StatusCode}",
                _ => cause.GetType().Name
            };
            var failureGuidance = cause is System.Net.Http.HttpRequestException
                { StatusCode: System.Net.HttpStatusCode.Forbidden }
                ? "Check Microsoft Graph Mail.ReadWrite and Mail.Send application permissions, admin consent, and access to the configured sender mailbox."
                : "Check the API log for details.";
            logger.LogError(
                exception,
                "Support ticket email send failed for {TicketNumber} ({FailureCode}).",
                ticket.TicketNumber,
                failureCode);
            return new SupportTicketNotificationDto(
                "failed",
                0,
                addresses.Length,
                $"The email provider could not send the notification ({failureCode}) for ticket {ticket.TicketNumber}. {failureGuidance}");
        }

        ticket.EmailThreadProvider = thread.Provider;
        ticket.EmailThreadRootId = thread.RootId;
        ticket.EmailThreadLatestId = thread.LatestId;
        ticket.EmailThreadConversationId = thread.ConversationId;
        try
        {
            await repository.UpdateEmailThreadAsync(ticket, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Email was sent for {TicketNumber}, but its thread reference could not be saved.",
                ticket.TicketNumber);
            return new SupportTicketNotificationDto(
                "sent",
                addresses.Length,
                0,
                "Email was sent, but its thread reference could not be saved; later updates may not appear as replies.");
        }

        return new SupportTicketNotificationDto(
            "sent", addresses.Length, 0, $"Sent one threaded email update to {addresses.Length} recipient(s).");
    }

    private async Task EnsureDealerChallanEmployeeAsync(
        string userId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (isAdmin)
            return;

        var employee = (await repository.GetWorkflowEmployeesAsync(cancellationToken))
            .FirstOrDefault(candidate => candidate.UserId == userId);
        if (employee is null ||
            SupportTicketCatalog.NormalizeDepartment(employee.DepartmentName) != "SERVICES")
            throw new SupportTicketValidationException("DC Info is available to authenticated Services employees only.");
    }

    private static IReadOnlyList<SupportTicketWorkflowEmployee> GetReportingChain(
        SupportTicketWorkflowEmployee employee,
        IReadOnlyList<SupportTicketWorkflowEmployee> employees)
    {
        var chain = new List<SupportTicketWorkflowEmployee> { employee };
        var visited = new HashSet<int> { employee.EmployeeId };
        var current = employee;
        while (!string.IsNullOrWhiteSpace(current.ReportingTo))
        {
            var managerId = ResolveReportingEmployeeId(current.ReportingTo, employees);
            if (!managerId.HasValue)
                throw new SupportTicketValidationException(
                    $"Reporting To value '{current.ReportingTo}' could not be resolved to an active employee.");
            if (!visited.Add(managerId.Value))
                throw new SupportTicketValidationException("A cycle was found in the employee Reporting To chain.");
            current = employees.FirstOrDefault(candidate => candidate.EmployeeId == managerId.Value)
                ?? throw new SupportTicketValidationException(
                    "The employee Reporting To chain contains a manager who is inactive or missing.");
            chain.Add(current);
            if (chain.Count > 64)
                throw new SupportTicketValidationException("The employee Reporting To chain exceeds the supported depth.");
        }
        return chain;
    }

    private static int? ResolveReportingEmployeeId(
        string? reportingTo,
        IReadOnlyList<SupportTicketWorkflowEmployee> employees)
    {
        if (string.IsNullOrWhiteSpace(reportingTo))
            return null;
        var value = reportingTo.Trim();
        if (int.TryParse(value, out var employeeId))
            return employeeId;
        return employees.FirstOrDefault(employee =>
            string.Equals(employee.EmployeeCode, value, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(employee.TsmCode, value, StringComparison.OrdinalIgnoreCase))?.EmployeeId;
    }

    private static string NormalizeDesignation(string? designation) =>
        new((designation ?? string.Empty)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant)
            .ToArray());

    private static bool IsDealerChallan(SupportTicket ticket) =>
        ticket.Category.Equals("Services", StringComparison.OrdinalIgnoreCase) &&
        ticket.Subcategory.Equals("DC Info", StringComparison.OrdinalIgnoreCase);

    private static DealerChallanVehicleDto ToDealerChallanVehicleDto(VehicleDetailsViewModel vehicle) =>
        new(
            vehicle.ChassisNo,
            vehicle.RegNo,
            vehicle.EngineNo,
            ToBusinessDate(vehicle.SaleDate),
            vehicle.ModelName,
            vehicle.ColorName,
            vehicle.Batteries.Select(battery => new DealerChallanBatteryDto(
                battery.SerialNo,
                battery.BatteryNo,
                battery.BatteryMake,
                battery.Capacity,
                battery.ChemicalType)).ToArray(),
            MapComponents(vehicle.Motors),
            MapComponents(vehicle.Chargers),
            MapComponents(vehicle.Controllers),
            MapComponents(vehicle.Converters),
            ToBusinessDate(vehicle.InsuranceDate),
            vehicle.PolicyNo,
            ToBusinessDate(vehicle.PolicyExpiryDate),
            vehicle.InsuranceCompany);

    private static DealerChallanSnapshotDto ToDealerChallanSnapshot(
        DealerMaster dealer,
        VehicleDetailsViewModel vehicle,
        SupportTicketWorkflowItem item)
    {
        var vehicleDto = ToDealerChallanVehicleDto(vehicle);
        return new DealerChallanSnapshotDto(
            dealer.Dealercode,
            dealer.Compname,
            vehicleDto.ChassisNo,
            vehicleDto.RegistrationNo,
            vehicleDto.EngineNo,
            vehicleDto.SaleDate,
            vehicleDto.ModelName,
            vehicleDto.ColorName,
            vehicleDto.Batteries,
            vehicleDto.Motors,
            vehicleDto.Chargers,
            vehicleDto.Controllers,
            vehicleDto.Converters,
            vehicleDto.InsuranceDate,
            vehicleDto.PolicyNo,
            vehicleDto.PolicyExpiryDate,
            vehicleDto.InsuranceCompany,
            item.GroupId,
            item.GroupName,
            item.ItemCode,
            item.ItemDescription);
    }

    private static IReadOnlyList<DealerChallanComponentDto> MapComponents(
        IEnumerable<ComponentViewModel> components) =>
        components.Select(component =>
            new DealerChallanComponentDto(component.SerialNo, component.ComponentNo)).ToArray();

    private static DateTimeOffset? ToBusinessDate(DateTime? date) =>
        date.HasValue
            ? new DateTimeOffset(
                DateTime.SpecifyKind(date.Value, DateTimeKind.Unspecified),
                TimeSpan.FromMinutes(330))
            : null;

    private SupportTicketDto Map(SupportTicketViewData view)
    {
        var ticket = view.Ticket;
        var assignee = view.AssignedUser;
        var configuredSupportDisplayName = assignee is null
            ? null
            : GetConfiguredSupportAdminAssignees()
                .Where(candidate => NormalizeEmail(candidate.Email) ==
                    NormalizeEmail(assignee.Email ?? string.Empty))
                .Select(candidate => candidate.DisplayName)
                .FirstOrDefault();
        return new SupportTicketDto(
            ticket.Id,
            ticket.TicketNumber,
            ticket.DealerCode,
            ticket.DealerName,
            ticket.DealerContactName,
            ticket.DealerPhone,
            ticket.DealerEmail,
            ticket.ContactPersonName,
            ticket.ContactPersonMobile,
            ticket.LocationCode,
            ticket.LocationName,
            ticket.Category,
            ticket.Subcategory,
            ticket.TeamName,
            ticket.Priority,
            ticket.Remarks,
            ticket.Status,
            assignee is null ? null : new SupportTicketAssigneeDetailsDto(
                assignee.User.Id,
                configuredSupportDisplayName ?? assignee.DisplayName,
                assignee.PhoneNumber,
                configuredSupportDisplayName is null ? assignee.RoleName : "DMS Support Team"),
            view.Attachments.Select(attachment => new SupportTicketAttachmentDto(
                attachment.Id,
                attachment.OriginalFileName,
                attachment.ContentType,
                attachment.SizeBytes,
                $"/api/supporttickets/{ticket.Id}/attachments/{attachment.Id}")).ToArray(),
            view.History.Select(history => new SupportTicketHistoryDto(
                history.EventType,
                history.FromValue,
                history.ToValue,
                history.Note,
                history.ChangedByDisplayName,
                history.CreatedAt,
                view.Attachments
                    .Where(attachment => attachment.ActivityHistoryId == history.Id)
                    .Select(attachment => new SupportTicketAttachmentDto(
                        attachment.Id,
                        attachment.OriginalFileName,
                        attachment.ContentType,
                        attachment.SizeBytes,
                        $"/api/supporttickets/{ticket.Id}/attachments/{attachment.Id}"))
                    .ToArray())).ToArray(),
            view.Approval is null ? null : new SupportTicketApprovalDto(
                view.Approval.Id,
                view.Approval.RequestedByDisplayName,
                view.Approval.CurrentApproverUserId,
                view.Approval.CurrentLevel,
                view.Approval.Reason,
                view.Approval.Status,
                view.Approval.ResponseNote,
                view.Approval.CreatedAt,
                view.Approval.UpdatedAt),
            view.HasUnreadUpdates,
            view.UnreadActivityCount,
            ticket.CreatedAt,
            ticket.UpdatedAt,
            view.DealerChallanSnapshotJson is null
                ? null
                : JsonSerializer.Deserialize<DealerChallanSnapshotDto>(view.DealerChallanSnapshotJson)
                  ?? throw new InvalidOperationException(
                      $"Dealer Challan snapshot for ticket {ticket.Id} could not be deserialized."));
    }

    private static string? GetLatestActivitySummary(SupportTicketHistory? activity)
    {
        if (activity is null)
            return null;
        if (!string.IsNullOrWhiteSpace(activity.Note))
            return activity.Note;
        return string.IsNullOrWhiteSpace(activity.ToValue)
            ? activity.EventType
            : $"{activity.EventType}: {activity.ToValue}";
    }

    private static bool IsAllowedStatusTransition(string currentStatus, string newStatus) =>
        currentStatus switch
        {
            "Open" => newStatus == "Rejected",
            "Assigned" => newStatus is "Rejected" or "In Progress",
            "New" => newStatus is "Accepted" or "Rejected",
            "Reopened" => newStatus is "Assigned" or "Rejected",
            "Accepted" => newStatus is "Rejected" or "In Progress",
            "In Progress" => newStatus is "Resolved" or "Rejected",
            _ => false
        };

    private async Task<SupportTicketCategoryMasterDto> GetCategoryMasterDtoAsync(
        int categoryId,
        CancellationToken cancellationToken)
    {
        var category = (await repository.GetCategoriesAsync(false, cancellationToken))
            .FirstOrDefault(candidate => candidate.Id == categoryId)
            ?? throw new InvalidOperationException("The saved support ticket category could not be reloaded.");
        return MapCategoryMaster(category);
    }

    private static SupportTicketCategoryDto MapCategoryLookup(SupportTicketCategoryMaster category)
    {
        var subcategories = category.Subcategories
            .Select(subcategory => new SupportTicketSubcategoryDto(
                subcategory.Name,
                SupportTicketCatalog.CanonicalTeam(subcategory.TeamName)))
            .ToArray();
        return new SupportTicketCategoryDto(
            category.Name,
            subcategories,
            subcategories.Select(subcategory => subcategory.TeamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray());
    }

    private static SupportTicketCategoryMasterDto MapCategoryMaster(SupportTicketCategoryMaster category) =>
        new(
            category.Id,
            category.Name,
            category.IsActive,
            category.Subcategories
                .OrderBy(subcategory => subcategory.Name)
                .Select(subcategory => new SupportTicketSubcategoryMasterDto(
                    subcategory.Id,
                    subcategory.Name,
                    subcategory.TeamName,
                    subcategory.IsActive))
                .ToArray());

    private static string ValidateMasterName(string name, int maximumLength, string label)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0 || normalized.Length > maximumLength)
            throw new SupportTicketValidationException(
                $"{label} name is required and must be at most {maximumLength} characters.");
        return normalized;
    }

    private static string NormalizeMasterTeam(string teamName)
    {
        if (!SupportTicketCatalog.IsValidTeam(teamName))
            throw new SupportTicketValidationException("Select DMS, SALES, or SERVICES as the support team.");
        return SupportTicketCatalog.CanonicalTeam(teamName);
    }

    private static SupportTicketHistory MakeHistory(
        SupportTicket ticket,
        string eventType,
        string? fromValue,
        string? toValue,
        string actorUserId,
        string actorDisplayName,
        string? note = null) =>
        new()
        {
            TicketId = ticket.Id,
            EventType = eventType,
            FromValue = fromValue,
            ToValue = toValue,
            Note = note,
            ChangedByUserId = actorUserId,
            ChangedByDisplayName = actorDisplayName,
            CreatedAt = ticket.UpdatedAt
        };

    private static SupportTicketEmailRoutingDto MapRoutes(IReadOnlyList<SupportTicketEmailRoute> routes)
    {
        var groupedRoutes = routes
            .GroupBy(route => new { route.Category, route.TeamName })
            .Select(group => new SupportTicketEmailRouteDto(
                group.Key.Category,
                group.Key.TeamName,
                group.Select(route => route.EmailAddress).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()))
            .ToArray();
        return new SupportTicketEmailRoutingDto(groupedRoutes);
    }

    private static void ValidateUploads(IReadOnlyList<SupportTicketUpload> uploads)
    {
        if (uploads.Count > 10)
            throw new SupportTicketValidationException("A ticket can include at most 10 attachments.");
        var total = 0L;
        foreach (var upload in uploads)
        {
            if (upload.Content.Length == 0)
                throw new SupportTicketValidationException("Empty attachments are not allowed.");
            if (upload.Content.LongLength > MaxFileBytes)
                throw new SupportTicketValidationException("Each attachment must be 25 MB or smaller.");
            total += upload.Content.LongLength;
            if (total > MaxTotalFileBytes)
                throw new SupportTicketValidationException("The combined attachment size cannot exceed 50 MB.");

            var extension = Path.GetExtension(upload.FileName);
            if (!FileTypes.TryGetValue(extension, out var fileType))
                throw new SupportTicketValidationException($"Attachments with the {extension} extension are not allowed.");
            if (!string.IsNullOrWhiteSpace(upload.ContentType) &&
                upload.ContentType != "application/octet-stream" &&
                !fileType.AllowedTypes.Contains(upload.ContentType, StringComparer.OrdinalIgnoreCase))
                throw new SupportTicketValidationException($"The content type does not match {extension}.");
            if (!HasExpectedSignature(extension, upload.Content))
                throw new SupportTicketValidationException($"The file content does not match {extension}.");
            if (SanitizeFileName(upload.FileName).Length > 255)
                throw new SupportTicketValidationException("Attachment filenames cannot exceed 255 characters.");
        }
    }

    private static bool HasExpectedSignature(string extension, byte[] data)
    {
        bool StartsWith(params byte[] signature) =>
            data.Length >= signature.Length && data.AsSpan(0, signature.Length).SequenceEqual(signature);

        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => StartsWith(0xFF, 0xD8, 0xFF),
            ".png" => StartsWith(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
            ".gif" => StartsWith(0x47, 0x49, 0x46, 0x38),
            ".webp" => data.Length >= 12 && StartsWith(0x52, 0x49, 0x46, 0x46) &&
                       Encoding.ASCII.GetString(data, 8, 4) == "WEBP",
            ".pdf" => StartsWith(0x25, 0x50, 0x44, 0x46, 0x2D),
            ".doc" or ".xls" => StartsWith(0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1),
            ".docx" or ".xlsx" => StartsWith(0x50, 0x4B, 0x03, 0x04),
            ".rtf" => Encoding.ASCII.GetString(data, 0, Math.Min(data.Length, 5)).StartsWith(
                "{\\rtf", StringComparison.OrdinalIgnoreCase),
            ".txt" => !data.AsSpan().Contains((byte)0),
            ".mp4" or ".m4v" or ".mov" => data.Length >= 8 && Encoding.ASCII.GetString(data, 4, 4) == "ftyp",
            ".avi" => data.Length >= 12 && StartsWith(0x52, 0x49, 0x46, 0x46) &&
                      Encoding.ASCII.GetString(data, 8, 4) == "AVI ",
            ".mkv" or ".webm" => StartsWith(0x1A, 0x45, 0xDF, 0xA3),
            _ => false
        };
    }

    private string GetStorageRoot()
    {
        var root = Path.Combine(environment.ContentRootPath, "App_Data", "support-ticket-files");
        Directory.CreateDirectory(root);
        return root;
    }

    private static string GetSafeAttachmentPath(string root, string storageKey)
    {
        var fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(root, storageKey));
        if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid ticket attachment storage key.");
        return fullPath;
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/')).Trim();
        var sanitized = new string(name.Where(character => !char.IsControl(character)).ToArray());
        return sanitized.Length <= 255 ? sanitized : sanitized[..255];
    }

    private static int CountWords(string value) =>
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private static bool IsEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        System.Net.Mail.MailAddress.TryCreate(value, out var address) &&
        address.Address.Equals(value, StringComparison.OrdinalIgnoreCase);

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "Could not clean up ticket attachment files after a failed save.");
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogWarning(exception, "Could not clean up ticket attachment files after a failed save.");
        }
    }

    private void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "Could not clean up ticket reply attachments after a failed save.");
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogWarning(exception, "Could not clean up ticket reply attachments after a failed save.");
        }
    }
}

public sealed class SupportTicketValidationException(string message) : Exception(message);
