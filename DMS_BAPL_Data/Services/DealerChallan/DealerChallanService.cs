using System.Globalization;
using System.Text.Json;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.VehicleInfoRepo;
using DMS_BAPL_Data.Services.SupportTickets;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace DMS_BAPL_Data.Services.DealerChallan;

public sealed class DealerChallanService(
    IDealerChallanRepository repository,
    ISupportTicketRepository employeeRepository,
    IVehicleInfoRepo vehicleInfoRepository,
    UserManager<ApplicationUser> userManager) : IDealerChallanService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly (string Email, string Name)[] SuperAdminAssignees =
    [
        ("VISHAL.RANKAWAT@BGAUSS.COM", "Vishal Rankawat"),
        ("RAKESH.RAGHWANI@BGAUSS.COM", "Rakesh Raghwani"),
        ("VIJAY.MAURYA@BGAUSS.COM", "Vijay Maurya")
    ];

    public async Task<IReadOnlyList<DcInfoDealerOptionDto>> GetDealersAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var actor = await GetActorAsync(userId, cancellationToken);
        var dealers = await repository.GetActiveDealersAsync(cancellationToken);
        if (actor.Employee is null || !IsTerritorySalesManager(actor.Employee.DesignationName))
            return dealers;
        var assignedDealerCodes = ParseMappedDealerCodes(actor.Employee.DealerCode);
        return dealers.Where(dealer => assignedDealerCodes.Contains(dealer.DealerCode)).ToArray();
    }

    public async Task<IReadOnlyList<DcInfoChassisOptionDto>> GetChassisAsync(
        string userId,
        string dealerCode,
        string? search,
        CancellationToken cancellationToken)
    {
        var actor = await GetActorAsync(userId, cancellationToken);
        if (string.IsNullOrWhiteSpace(dealerCode))
            throw new DcInfoValidationException("Select a dealer before searching for chassis numbers.");
        if (search?.Length > 100)
            throw new DcInfoValidationException("Chassis search must be 100 characters or fewer.");
        var dealer = await repository.GetActiveDealerAsync(dealerCode.Trim(), cancellationToken);
        if (dealer is null)
            throw new DcInfoValidationException("The selected dealer was not found or is inactive.");
        EnsureTsmDealerAccess(actor, dealer);

        var chassisNumbers = await repository.GetChassisNumbersAsync(
            dealerCode.Trim(), search ?? string.Empty, cancellationToken);
        return chassisNumbers.Select(number => new DcInfoChassisOptionDto(number)).ToArray();
    }

    public async Task<DcInfoVehicleDto> GetVehicleAsync(
        string userId,
        string dealerCode,
        string chassisNo,
        CancellationToken cancellationToken)
    {
        var actor = await GetActorAsync(userId, cancellationToken);
        var dealer = await repository.GetActiveDealerAsync(dealerCode.Trim(), cancellationToken)
            ?? throw new DcInfoValidationException("The selected dealer was not found or is inactive.");
        EnsureTsmDealerAccess(actor, dealer);
        return await GetVehicleDtoAsync(dealerCode, chassisNo, cancellationToken);
    }

    public async Task<IReadOnlyList<DcInfoPartOptionDto>> SearchPartsAsync(
        string userId,
        string? search,
        CancellationToken cancellationToken)
    {
        await GetActorAsync(userId, cancellationToken);
        if (search?.Length > 100)
            throw new DcInfoValidationException("Part search must be 100 characters or fewer.");
        var term = search?.Trim() ?? string.Empty;
        return await repository.SearchPartOptionsAsync(term, cancellationToken);
    }

    public async Task<IReadOnlyList<DcInfoSuperAdminOptionDto>> GetSuperAdminOptionsAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var actor = await GetActorAsync(userId, cancellationToken);
        if (actor.Employee is null || !IsTerritorySalesManager(actor.Employee.DesignationName))
            throw new DcInfoForbiddenException("Only a TSM can request DC Info changes.");

        return await GetAllDesignatedSuperAdminsAsync();
    }

    public async Task<DcInfoRequestDto> CreateAsync(
        string userId,
        CreateDcInfoRequest request,
        CancellationToken cancellationToken)
    {
        var context = await ResolveRequestContextAsync(userId, request, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var approvalSteps = CreateApprovalSteps(context.ApprovalChain, now, 1);
        var remarks = request.Remarks?.Trim() ?? string.Empty;
        var entity = new DcInfoRequest
        {
            DealerCode = context.Dealer.DealerCode,
            DealerName = context.Dealer.DealerName,
            ChassisNo = context.Vehicle.ChassisNo,
            CustomerName = context.Vehicle.CustomerName ?? string.Empty,
            CustomerMobile = context.Vehicle.CustomerMobile ?? string.Empty,
            SaleDate = context.Vehicle.SaleDate,
            VehicleSnapshotJson = JsonSerializer.Serialize(context.Vehicle, JsonOptions),
            PartGroupId = context.Parts[0].PartGroupId,
            PartCode = context.Parts[0].PartCode,
            PartDescription = context.Parts[0].PartDescription,
            Remarks = remarks,
            CreatedByUserId = userId,
            CreatedByName = context.Creator.Employee?.DisplayName ??
                            context.Creator.User?.Email ??
                            context.Creator.User?.UserName ??
                            "SuperAdmin",
            CreatedByDesignation = context.Creator.Employee?.DesignationName ?? "SuperAdmin",
            Status = "Pending",
            CurrentApprovalStep = approvalSteps[0].StepOrder,
            CurrentApprovalRound = 1,
            CurrentApproverUserId = approvalSteps[0].ApproverUserId,
            CurrentApproverName = approvalSteps[0].ApproverName,
            CurrentApproverDesignation = approvalSteps[0].ApproverDesignation,
            CreatedAt = now,
            UpdatedAt = now,
            Parts = context.Parts.ToList(),
            History =
            [
                new DcInfoRequestHistory
                {
                    Action = "RequestCreated",
                    ActorUserId = userId,
                    ActorName = context.Creator.Employee?.DisplayName ?? "TSM",
                    CreatedAt = now
                }
            ]
        };
        var saved = await repository.CreateAsync(entity, approvalSteps, cancellationToken);
        return ToRequestDto(saved, userId);
    }

    public async Task<DcInfoRequestActionResult> UpdateAsync(
        int id,
        string userId,
        CreateDcInfoRequest request,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetRequestAsync(id, cancellationToken);
        if (existing is null)
            return DcInfoRequestActionResult.NotFound;
        if (!string.Equals(existing.CreatedByUserId, userId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;
        return DcInfoRequestActionResult.Conflict;
    }

    public Task<DcInfoRequestActionResult> CancelAsync(
        int id,
        string userId,
        CancellationToken cancellationToken) =>
        repository.CancelPendingRequestAsync(id, userId, cancellationToken);

    public async Task<IReadOnlyList<DcInfoRequestDto>> GetMyRequestsAsync(
        string userId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search,
        CancellationToken cancellationToken)
    {
        ValidateFilters(fromDate, toDate, status, search);
        var requests = await repository.GetCreatedRequestsAsync(
            userId, fromDate, toDate, status, search, cancellationToken);
        var responses = new List<DcInfoRequestDto>(requests.Count);
        foreach (var request in requests)
        {
            responses.Add(await ToRequestDtoWithSaleFallbackAsync(
                request, userId, false, false, cancellationToken));
        }
        return responses;
    }

    public async Task<IReadOnlyList<DcInfoRequestDto>> GetApprovalRequestsAsync(
        string userId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search,
        CancellationToken cancellationToken)
    {
        ValidateFilters(fromDate, toDate, status, search);
        var superAdmin = await GetSuperAdminAsync(userId);
        var employee = await GetWorkflowEmployeeAsync(userId, cancellationToken);
        var finalApprover = employee is not null && IsFinalApprover(employee.DesignationName)
            ? employee
            : null;
        if (superAdmin is null &&
            (employee is null || !IsApprovalViewerDesignation(employee.DesignationName)))
            throw new DcInfoForbiddenException(
                "Only SuperAdmins, General Managers, RSMs, ZSMs, or VPs can view DC Info approvals.");

        var requests = await repository.GetAllApprovalRequestsAsync(
            fromDate, toDate, status, search, cancellationToken);
        var responses = new List<DcInfoRequestDto>(requests.Count);
        foreach (var request in requests)
        {
            responses.Add(await ToRequestDtoWithSaleFallbackAsync(
                request, userId, superAdmin is not null, finalApprover is not null, cancellationToken));
        }
        return responses;
    }

    public async Task<DcInfoRequestDto?> GetRequestAsync(
        int id,
        string userId,
        CancellationToken cancellationToken)
    {
        var request = await repository.GetRequestAsync(id, cancellationToken);
        if (request is null)
            return null;
        var superAdmin = await GetSuperAdminAsync(userId);
        var employee = await GetWorkflowEmployeeAsync(userId, cancellationToken);
        var isApprovalViewer = employee is not null &&
                               IsApprovalViewerDesignation(employee.DesignationName);
        if (request.CreatedByUserId != userId &&
            !request.ApprovalSteps.Any(step => step.ApproverUserId == userId) &&
            superAdmin is null &&
            !isApprovalViewer)
            throw new DcInfoForbiddenException("You do not have access to this DC Info request.");
        var finalApprover = employee is not null && IsFinalApprover(employee.DesignationName)
            ? employee
            : null;
        return await ToRequestDtoWithSaleFallbackAsync(
            request, userId, superAdmin is not null, finalApprover is not null, cancellationToken);
    }

    public async Task<IReadOnlyList<DcInfoChangeRequestDto>> GetChangeRequestsAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        if (await GetSuperAdminAsync(userId) is null)
            throw new DcInfoForbiddenException("Only a SuperAdmin can view assigned change requests.");

        var requests = await repository.GetPendingChangeRequestsAsync(userId, cancellationToken);
        return requests.Select(ToChangeRequestDto).ToArray();
    }

    public async Task<DcInfoRequestActionResult> CreateChangeRequestAsync(
        int requestId,
        string userId,
        CreateDcInfoChangeRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await GetActorAsync(userId, cancellationToken);
        if (actor.Employee is null || !IsTerritorySalesManager(actor.Employee.DesignationName))
            throw new DcInfoForbiddenException("Only the TSM who created the request can request changes.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DcInfoValidationException("A reason is required for a change or delete request.");
        if (request.Scope == "Part" && request.PartId is null)
            throw new DcInfoValidationException("Select the part line for an individual part request.");
        if (request.Scope == "Record" && request.PartId is not null)
            throw new DcInfoValidationException("A record-level request cannot include a part line.");

        var assignedSuperAdmin = await GetDesignatedSuperAdminAsync(
                request.AssignedSuperAdminUserId, cancellationToken)
            ?? throw new DcInfoValidationException("Select an active SuperAdmin.");
        var changeRequest = new DcInfoChangeRequest
        {
            RequestId = requestId,
            Scope = request.Scope,
            PartId = request.PartId,
            Action = request.Action,
            Status = "Pending",
            Reason = request.Reason.Trim(),
            RequestedByUserId = userId,
            RequestedByName = actor.Employee.DisplayName,
            RequestedByEmployeeCode = actor.Employee.EmployeeCode,
            RequestedByDesignation = actor.Employee.DesignationName,
            AssignedSuperAdminUserId = assignedSuperAdmin.UserId,
            AssignedSuperAdminName = assignedSuperAdmin.DisplayName,
            RequestedAt = DateTimeOffset.UtcNow
        };
        return await repository.CreateChangeRequestAsync(changeRequest, cancellationToken);
    }

    public async Task<DcInfoRequestActionResult> DecideChangeRequestAsync(
        int changeRequestId,
        string userId,
        DcInfoChangeRequestDecision request,
        CancellationToken cancellationToken)
    {
        var superAdmin = await GetSuperAdminAsync(userId)
            ?? throw new DcInfoForbiddenException("Only a SuperAdmin can process change requests.");
        var changeRequest = await repository.GetChangeRequestAsync(changeRequestId, cancellationToken);
        if (changeRequest is null)
            return DcInfoRequestActionResult.NotFound;
        if (!string.Equals(changeRequest.AssignedSuperAdminUserId, userId, StringComparison.Ordinal))
            return DcInfoRequestActionResult.Forbidden;

        var approved = request.Status == "Approved";
        var remarks = request.Remarks?.Trim();
        if (remarks?.Length > 2000)
            throw new DcInfoValidationException("Decision remarks cannot exceed 2000 characters.");

        IReadOnlyList<DcInfoRequestPart>? parts = null;
        if (approved && changeRequest.Action == "Edit")
        {
            if (request.Parts is null || request.Parts.Count is 0 or > 100)
                throw new DcInfoValidationException("An edit approval must include one or more valid part lines.");
            if (changeRequest.Scope == "Part" &&
                (request.Parts.Count != 1 || request.Parts[0].Id != changeRequest.PartId))
                throw new DcInfoValidationException("An individual part edit must update only its requested line.");
            if (request.Parts.GroupBy(part => $"{part.PartGroupId}:{part.PartCode.Trim()}",
                    StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
                throw new DcInfoValidationException("Duplicate part codes are not allowed in one request.");

            var resolvedParts = new List<DcInfoRequestPart>(request.Parts.Count);
            foreach (var input in request.Parts)
            {
                if (input.PartGroupId is not (1 or 6))
                    throw new DcInfoValidationException("Select valid part codes from the parts or finished-goods master.");
                var part = await repository.GetPartAsync(
                        input.PartGroupId, input.PartCode.Trim(), cancellationToken)
                    ?? throw new DcInfoValidationException(
                        $"Part code '{input.PartCode}' is not active in the item master.");
                resolvedParts.Add(new DcInfoRequestPart
                {
                    Id = input.Id ?? 0,
                    RequestId = changeRequest.RequestId,
                    PartGroupId = part.PartGroupId,
                    PartCode = part.PartCode,
                    PartDescription = part.Description ?? string.Empty,
                    Quantity = input.Quantity,
                    Rate = part.Rate,
                    CgstPercent = part.CgstPercent,
                    CgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.CgstPercent),
                    SgstPercent = part.SgstPercent,
                    SgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.SgstPercent),
                    IgstPercent = part.IgstPercent,
                    IgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.IgstPercent),
                    Amount = RoundMoney(part.Rate * input.Quantity),
                    Mrp = part.Mrp
                });
            }
            parts = resolvedParts;
        }

        return await repository.CompleteChangeRequestAsync(
            changeRequestId,
            userId,
            superAdmin.Email ?? superAdmin.UserName ?? "SuperAdmin",
            approved,
            parts,
            remarks,
            cancellationToken);
    }

    public async Task<DcInfoDecisionResult> DecideAsync(
        int id,
        string userId,
        string status,
        string? remarks,
        CancellationToken cancellationToken)
    {
        if (await GetSuperAdminAsync(userId) is not null)
            throw new DcInfoForbiddenException("SuperAdmins cannot approve or reject DC Info requests.");
        var finalApprover = await GetFinalApproverAsync(userId, cancellationToken);
        if (finalApprover is null)
            throw new DcInfoForbiddenException("Only a General Manager or Vice President can approve or reject DC Info requests.");
        var approved = string.Equals(status, "Approved", StringComparison.OrdinalIgnoreCase);
        var rejected = string.Equals(status, "Rejected", StringComparison.OrdinalIgnoreCase);
        if (!approved && !rejected)
            throw new DcInfoValidationException("Status must be Approved or Rejected.");
        var note = remarks?.Trim();
        if (rejected && string.IsNullOrWhiteSpace(note))
            throw new DcInfoValidationException("Remarks are required when rejecting a request.");
        if (note?.Length > 2000)
            throw new DcInfoValidationException("Remarks cannot exceed 2000 characters.");
        return await repository.DecideAsync(
            id,
            userId,
            finalApprover.DisplayName,
            finalApprover.DesignationName,
            approved,
            note,
            cancellationToken);
    }

    public async Task<DcInfoRequestActionResult> ReviewRequestAsync(
        int id,
        string userId,
        DcInfoSuperAdminReviewRequest request,
        CancellationToken cancellationToken)
    {
        var superAdmin = await GetSuperAdminAsync(userId)
            ?? throw new DcInfoForbiddenException("Only a SuperAdmin can edit DC Info requests.");
        if (request.Parts.Count is 0 or > 100)
            throw new DcInfoValidationException("A DC Info request must contain between 1 and 100 part codes.");
        if (request.Parts.GroupBy(part => $"{part.PartGroupId}:{part.PartCode.Trim()}",
                StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new DcInfoValidationException("Duplicate part codes are not allowed in one request.");
        var parts = new List<DcInfoRequestPart>(request.Parts.Count);
        foreach (var input in request.Parts)
        {
            if (input.PartGroupId is not (1 or 6))
                throw new DcInfoValidationException("Select valid part codes from the parts or finished-goods master.");
            var part = await repository.GetPartAsync(
                    input.PartGroupId, input.PartCode.Trim(), cancellationToken)
                ?? throw new DcInfoValidationException(
                    $"Part code '{input.PartCode}' is not active in the item master.");
            parts.Add(new DcInfoRequestPart
            {
                Id = input.Id ?? 0,
                RequestId = id,
                PartGroupId = part.PartGroupId,
                PartCode = part.PartCode,
                PartDescription = part.Description ?? string.Empty,
                Quantity = input.Quantity,
                Rate = part.Rate,
                CgstPercent = part.CgstPercent,
                CgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.CgstPercent),
                SgstPercent = part.SgstPercent,
                SgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.SgstPercent),
                IgstPercent = part.IgstPercent,
                IgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.IgstPercent),
                Amount = RoundMoney(part.Rate * input.Quantity),
                Mrp = part.Mrp
            });
        }

        return await repository.ReviewRequestAsync(
            id,
            userId,
            superAdmin.Email ?? superAdmin.UserName ?? "SuperAdmin",
            parts,
            request.Remarks?.Trim(),
            cancellationToken);
    }

    public async Task<DcInfoRequestActionResult> ForwardRequestToGeneralManagerAsync(
        int id,
        string userId,
        CancellationToken cancellationToken)
    {
        var superAdmin = await GetSuperAdminAsync(userId)
            ?? throw new DcInfoForbiddenException("Only a SuperAdmin can forward a request to the General Manager.");
        return await repository.ForwardRequestToGeneralManagerAsync(
            id, userId, superAdmin.Email ?? superAdmin.UserName ?? "SuperAdmin", cancellationToken);
    }

    public async Task<DcInfoRequestActionResult> DeleteRequestBySuperAdminAsync(
        int id,
        string userId,
        CancellationToken cancellationToken)
    {
        var superAdmin = await GetSuperAdminAsync(userId)
            ?? throw new DcInfoForbiddenException("Only a SuperAdmin can delete a DC Info request.");
        return await repository.DeleteRequestBySuperAdminAsync(
            id, userId, superAdmin.Email ?? superAdmin.UserName ?? "SuperAdmin", cancellationToken);
    }

    private async Task<ApplicationUser?> GetSuperAdminAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is not null && await userManager.IsInRoleAsync(user, "SuperAdmin")
            ? user
            : null;
    }

    private async Task<SupportTicketWorkflowEmployee?> GetFinalApproverAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var employee = await GetWorkflowEmployeeAsync(userId, cancellationToken);
        return employee is not null && IsFinalApprover(employee.DesignationName)
            ? employee
            : null;
    }

    private async Task<SupportTicketWorkflowEmployee?> GetWorkflowEmployeeAsync(
        string userId,
        CancellationToken cancellationToken) =>
        (await employeeRepository.GetWorkflowEmployeesAsync(cancellationToken))
        .FirstOrDefault(candidate => candidate.UserId == userId);

    private static bool IsApprovalViewerDesignation(string designation) =>
        IsGeneralManager(designation) ||
        IsZonalSalesManager(designation) ||
        IsRegionalSalesManager(designation) ||
        IsVicePresident(designation);

    private static bool IsRegionalSalesManager(string designation)
    {
        var role = NormalizeRole(designation);
        return role.EndsWith("RSM", StringComparison.Ordinal) ||
               role.Contains("REGIONALSALESMANAGER", StringComparison.Ordinal);
    }

    private static bool IsVicePresident(string designation)
    {
        var role = NormalizeRole(designation);
        return role == "VP" ||
               role.EndsWith("VP", StringComparison.Ordinal) ||
               role.Contains("VICEPRESIDENT", StringComparison.Ordinal) ||
               role == "NATIONALHEAD";
    }

    private async Task<DcInfoActor> GetActorAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is not null && await userManager.IsInRoleAsync(user, "SuperAdmin"))
            return new DcInfoActor(null, user);

        var employee = (await employeeRepository.GetWorkflowEmployeesAsync(cancellationToken))
            .FirstOrDefault(candidate => candidate.UserId == userId);
        if (employee is null ||
            (SupportTicketCatalog.NormalizeDepartment(employee.DepartmentName) != "SERVICES" &&
             !IsTerritorySalesManager(employee.DesignationName)))
            throw new DcInfoForbiddenException("DC Info is available to assigned TSMs and Services employees only.");
        return new DcInfoActor(employee, user);
    }

    private static void EnsureTsmDealerAccess(
        DcInfoActor actor,
        DcInfoDealerOptionDto dealer)
    {
        if (actor.Employee is null || !IsTerritorySalesManager(actor.Employee.DesignationName))
            return;
        if (!ParseMappedDealerCodes(actor.Employee.DealerCode).Contains(dealer.DealerCode))
            throw new DcInfoForbiddenException("You can access chassis data only for dealers mapped to your TSM account.");
    }

    private static HashSet<string> ParseMappedDealerCodes(string? dealerCodes) =>
        (dealerCodes ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<SupportTicketWorkflowEmployee>> BuildApprovalChainAsync(
        SupportTicketWorkflowEmployee creator,
        CancellationToken cancellationToken)
    {
        var employees = await employeeRepository.GetWorkflowEmployeesAsync(cancellationToken);
        return BuildReportingChain(creator, employees, requireServicesDepartment: true, requireZsmAndGm: false);
    }

    private async Task<IReadOnlyList<SupportTicketWorkflowEmployee>> BuildDealerApprovalChainAsync(
        SupportTicketWorkflowEmployee territorySalesManager,
        CancellationToken cancellationToken)
    {
        var employees = await employeeRepository.GetWorkflowEmployeesAsync(cancellationToken);
        var reportingChain = BuildReportingChain(
            territorySalesManager, employees, requireServicesDepartment: false, requireZsmAndGm: true);
        return [reportingChain[^1]];
    }

    private static IReadOnlyList<SupportTicketWorkflowEmployee> BuildReportingChain(
        SupportTicketWorkflowEmployee start,
        IReadOnlyList<SupportTicketWorkflowEmployee> employees,
        bool requireServicesDepartment,
        bool requireZsmAndGm)
    {
        var chain = new List<SupportTicketWorkflowEmployee>();
        var visited = new HashSet<int> { start.EmployeeId };
        var current = start;

        while (!string.IsNullOrWhiteSpace(current.ReportingTo))
        {
            var managerId = ResolveReportingEmployeeId(current.ReportingTo, employees);
            if (!managerId.HasValue)
                throw new DcInfoValidationException(
                    $"Reporting To value '{current.ReportingTo}' could not be resolved to an active employee.");
            if (!visited.Add(managerId.Value))
                throw new DcInfoValidationException("A cycle was found in the employee Reporting To chain.");
            current = employees.FirstOrDefault(candidate => candidate.EmployeeId == managerId.Value)
                ?? throw new DcInfoValidationException(
                    "The employee Reporting To chain contains a manager who is inactive or missing.");
            if (requireServicesDepartment &&
                SupportTicketCatalog.NormalizeDepartment(current.DepartmentName) != "SERVICES")
                throw new DcInfoValidationException("The approval chain must remain within the Services department.");
            if (string.IsNullOrWhiteSpace(current.UserId))
                throw new DcInfoValidationException(
                    $"The superior '{current.DisplayName}' needs an active application login before requests can be submitted.");

            chain.Add(current);
            if (requireZsmAndGm
                    ? IsGeneralManager(current.DesignationName)
                    : IsFinalApprover(current.DesignationName))
                break;
            if (chain.Count >= 64)
                throw new DcInfoValidationException("The employee Reporting To chain exceeds the supported depth.");
        }

        if (chain.Count == 0 ||
            (requireZsmAndGm
                ? !IsGeneralManager(chain[^1].DesignationName)
                : !IsFinalApprover(chain[^1].DesignationName)))
            throw new DcInfoValidationException(
                requireZsmAndGm
                    ? "The selected dealer's TSM reporting chain must end at an active General Manager."
                    : "The employee's Reporting To chain must end at a VP or General Manager with an active login.");
        if (requireZsmAndGm && !chain.Any(step => IsZonalSalesManager(step.DesignationName)))
            throw new DcInfoValidationException(
                "The selected dealer's TSM reporting chain must include an active ZSM before the General Manager.");
        return chain;
    }

    private static bool IsFinalApprover(string designation)
    {
        var role = NormalizeRole(designation);
        return role == "VP" ||
               role.EndsWith("VP", StringComparison.Ordinal) ||
               IsGeneralManager(designation);
    }

    private static bool IsGeneralManager(string designation)
    {
        var role = NormalizeRole(designation);
        return role.Contains("GENERALMANAGER", StringComparison.Ordinal) &&
               !role.Contains("ASSISTANT", StringComparison.Ordinal) &&
               !role.Contains("DEPUTY", StringComparison.Ordinal);
    }

    private static bool IsZonalSalesManager(string designation)
    {
        var role = NormalizeRole(designation);
        return role.EndsWith("ZSM", StringComparison.Ordinal) ||
               role.Contains("ZONALSALESMANAGER", StringComparison.Ordinal) ||
               role.Contains("ZONESALESMANAGER", StringComparison.Ordinal);
    }

    private static bool IsTerritorySalesManager(string designation)
    {
        var role = NormalizeRole(designation);
        return role == "TSM" || role.Contains("TERRITORYSALESMANAGER", StringComparison.Ordinal);
    }

    private static int? ResolveReportingEmployeeId(
        string? reportingTo,
        IReadOnlyList<SupportTicketWorkflowEmployee> employees)
    {
        var value = reportingTo?.Trim();
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (int.TryParse(value, out var employeeId))
            return employeeId;
        return employees.FirstOrDefault(employee =>
            string.Equals(employee.EmployeeCode, value, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(employee.TsmCode, value, StringComparison.OrdinalIgnoreCase))?.EmployeeId;
    }

    private async Task<DcInfoVehicleDto> GetVehicleDtoAsync(
        string dealerCode,
        string chassisNo,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dealerCode) || string.IsNullOrWhiteSpace(chassisNo))
            throw new DcInfoValidationException("Select a dealer and chassis number.");
        var normalizedDealerCode = dealerCode.Trim();
        var normalizedChassisNo = chassisNo.Trim();
        if (await repository.GetActiveDealerAsync(normalizedDealerCode, cancellationToken) is null)
            throw new DcInfoValidationException("The selected dealer was not found or is inactive.");

        var chassisNumbers = await repository.GetChassisNumbersAsync(
            normalizedDealerCode, normalizedChassisNo, cancellationToken);
        var matchedChassisNo = chassisNumbers.FirstOrDefault(number =>
            string.Equals(number.Trim(), normalizedChassisNo, StringComparison.OrdinalIgnoreCase));
        if (matchedChassisNo is null)
            throw new DcInfoNotFoundException("The selected chassis does not belong to the selected dealer.");

        var sale = await repository.GetLatestSaleInfoAsync(matchedChassisNo.Trim(), cancellationToken);
        var vehicleInfo = await vehicleInfoRepository.GetVehicleInfoByRegNoChassis(
            null, matchedChassisNo.Trim(), normalizedDealerCode);
        if (vehicleInfo?.VehicleDetails is null && sale is null)
            throw new DcInfoNotFoundException(
                "Vehicle and customer details were not found for the selected dealer and chassis.");

        var vehicle = vehicleInfo?.VehicleDetails is null
            ? CreateVehicleFromSale(matchedChassisNo.Trim(), sale!)
            : ToVehicleDto(vehicleInfo);
        if (sale is null)
            return vehicle;

        var batteryDetails = string.IsNullOrWhiteSpace(sale.Battery)
            ? vehicle.Batteries
            : [new DcInfoBatteryDto(1, sale.Battery, sale.BatteryMake, sale.BatteryCapacity, sale.BatteryChemical)];
        return vehicle with
        {
            SaleDate = sale.SaleDate.HasValue ? ToBusinessDate(sale.SaleDate.Value) : vehicle.SaleDate,
            CustomerName = sale.CustomerName ?? vehicle.CustomerName,
            CustomerMobile = sale.CustomerMobile ?? vehicle.CustomerMobile,
            CustomerAddress = sale.CustomerAddress ?? vehicle.CustomerAddress,
            ModelName = sale.ModelName ?? vehicle.ModelName,
            Batteries = batteryDetails,
            Chargers = string.IsNullOrWhiteSpace(sale.Charger)
                ? vehicle.Chargers
                : [new DcInfoComponentDto(1, sale.Charger)],
            Controllers = string.IsNullOrWhiteSpace(sale.Controller)
                ? vehicle.Controllers
                : [new DcInfoComponentDto(1, sale.Controller)],
            Converters = string.IsNullOrWhiteSpace(sale.Converter)
                ? vehicle.Converters
                : [new DcInfoComponentDto(1, sale.Converter)],
            Motors = string.IsNullOrWhiteSpace(sale.Motor)
                ? vehicle.Motors
                : [new DcInfoComponentDto(1, sale.Motor)],
            SoldDealerCode = sale.DealerCode,
            SoldDealerName = sale.DealerName,
            SoldCustomerName = sale.CustomerName
        };
    }

    private static DcInfoVehicleDto CreateVehicleFromSale(
        string chassisNo,
        DcInfoSaleInfoDto sale) =>
        new(
            chassisNo,
            null,
            null,
            sale.SaleDate.HasValue ? ToBusinessDate(sale.SaleDate.Value) : null,
            sale.CustomerName,
            sale.CustomerMobile,
            sale.CustomerAddress,
            sale.ModelName,
            null,
            string.IsNullOrWhiteSpace(sale.Battery)
                ? Array.Empty<DcInfoBatteryDto>()
                : [new DcInfoBatteryDto(1, sale.Battery, sale.BatteryMake, sale.BatteryCapacity, sale.BatteryChemical)],
            string.IsNullOrWhiteSpace(sale.Motor)
                ? Array.Empty<DcInfoComponentDto>()
                : [new DcInfoComponentDto(1, sale.Motor)],
            string.IsNullOrWhiteSpace(sale.Controller)
                ? Array.Empty<DcInfoComponentDto>()
                : [new DcInfoComponentDto(1, sale.Controller)],
            string.IsNullOrWhiteSpace(sale.Charger)
                ? Array.Empty<DcInfoComponentDto>()
                : [new DcInfoComponentDto(1, sale.Charger)],
            string.IsNullOrWhiteSpace(sale.Converter)
                ? Array.Empty<DcInfoComponentDto>()
                : [new DcInfoComponentDto(1, sale.Converter)],
            sale.DealerCode,
            sale.DealerName,
            sale.CustomerName);

    private static DcInfoVehicleDto ToVehicleDto(VehicleInfoViewModel vehicleInfo)
    {
        var vehicle = vehicleInfo.VehicleDetails;
        var party = vehicleInfo.PartyDetails;
        var customerAddress = string.Join(", ", new[]
        {
            party.Address1,
            party.Address2,
            party.City,
            party.State,
            party.Pin
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
        return new DcInfoVehicleDto(
            vehicle.ChassisNo,
            vehicle.RegNo,
            vehicle.EngineNo,
            ToBusinessDate(vehicle.SaleDate),
            string.IsNullOrWhiteSpace(party.PartyName) ? null : party.PartyName,
            string.IsNullOrWhiteSpace(party.PartyMobile) ? party.PartyAltMobile : party.PartyMobile,
            string.IsNullOrWhiteSpace(customerAddress) ? null : customerAddress,
            vehicle.ModelName,
            vehicle.ColorName,
            vehicle.Batteries.Select(battery => new DcInfoBatteryDto(
                battery.SerialNo,
                battery.BatteryNo,
                battery.BatteryMake,
                battery.Capacity,
                battery.ChemicalType)).ToArray(),
            MapComponents(vehicle.Motors),
            MapComponents(vehicle.Controllers),
            MapComponents(vehicle.Chargers),
            MapComponents(vehicle.Converters),
            null,
            null,
            null);
    }

    private static DcInfoRequestDto ToRequestDto(
        DcInfoRequest request,
        string viewerUserId,
        bool isSuperAdmin = false,
        bool isFinalApprover = false)
    {
        var vehicle = JsonSerializer.Deserialize<DcInfoVehicleDto>(request.VehicleSnapshotJson, JsonOptions)
            ?? throw new InvalidOperationException($"DC Info request {request.Id} has an invalid vehicle snapshot.");
        var parts = request.Parts.Count > 0
            ? request.Parts.OrderBy(part => part.Id).Select(part =>
                ToPartLineDto(part)).ToArray()
            : [new DcInfoPartLineDto(
                0, request.PartGroupId, request.PartCode, request.PartDescription,
                1, 0, 0, 0, 0, 0, 0, 0, 0, 0)];
        return new DcInfoRequestDto(
            request.Id,
            request.RequestNumber,
            request.Status,
            request.DealerCode,
            request.DealerName,
            request.ChassisNo,
            vehicle,
            request.PartGroupId,
            request.PartCode,
            request.PartDescription,
            request.Remarks,
            request.CreatedByName,
            request.CreatedByDesignation,
            request.CurrentApproverName,
            request.CurrentApproverDesignation,
            false,
            request.Status == "Pending" &&
            isFinalApprover && !isSuperAdmin,
            isSuperAdmin &&
            request.Status == "PendingSuperAdmin" &&
            request.AssignedSuperAdminUserId == viewerUserId,
            request.CreatedByUserId == viewerUserId &&
            (request.Status is "Pending" or "PendingSuperAdmin"),
            request.AssignedSuperAdminUserId,
            request.AssignedSuperAdminName,
            isSuperAdmin ? request.SuperAdminRemarks : null,
            request.CurrentApprovalRound,
            request.CreatedAt,
            request.ApprovalSteps.OrderBy(step => step.ApprovalRound).ThenBy(step => step.StepOrder)
                .Select(step => new DcInfoApprovalStepDto(
                    step.ApprovalRound,
                    step.StepOrder,
                    step.ApproverName,
                    step.ApproverDesignation,
                    step.Status,
                    step.Remarks,
                    step.DecidedAt))
                .ToArray(),
            parts,
            request.History
                .Where(entry => isSuperAdmin || !entry.IsPrivate)
                .OrderBy(entry => entry.CreatedAt)
                .Select(entry => new DcInfoHistoryDto(
                    entry.Id,
                    entry.PartId,
                    entry.Action,
                    entry.PartCode,
                    entry.PreviousValue,
                    entry.NewValue,
                    entry.Remarks,
                    entry.ActorName,
                    entry.CreatedAt))
                .ToArray(),
            request.ChangeRequests.OrderByDescending(change => change.RequestedAt)
                .Select(ToChangeRequestDto)
                .ToArray());
    }

    private async Task<DcInfoRequestDto> ToRequestDtoWithSaleFallbackAsync(
        DcInfoRequest request,
        string viewerUserId,
        bool isSuperAdmin,
        bool isFinalApprover,
        CancellationToken cancellationToken)
    {
        var response = ToRequestDto(request, viewerUserId, isSuperAdmin, isFinalApprover);
        var vehicle = response.Vehicle;
        if (!string.IsNullOrWhiteSpace(vehicle.SoldDealerName) &&
            !string.IsNullOrWhiteSpace(vehicle.SoldCustomerName))
            return response;

        var sale = await repository.GetLatestSaleInfoAsync(request.ChassisNo, cancellationToken);
        if (sale is null)
            return response;

        var enrichedVehicle = vehicle with
        {
            SaleDate = vehicle.SaleDate ?? ToBusinessDate(sale.SaleDate),
            CustomerName = string.IsNullOrWhiteSpace(vehicle.CustomerName)
                ? sale.CustomerName
                : vehicle.CustomerName,
            CustomerMobile = string.IsNullOrWhiteSpace(vehicle.CustomerMobile)
                ? sale.CustomerMobile
                : vehicle.CustomerMobile,
            CustomerAddress = string.IsNullOrWhiteSpace(vehicle.CustomerAddress)
                ? sale.CustomerAddress
                : vehicle.CustomerAddress,
            ModelName = string.IsNullOrWhiteSpace(vehicle.ModelName)
                ? sale.ModelName
                : vehicle.ModelName,
            SoldDealerCode = string.IsNullOrWhiteSpace(vehicle.SoldDealerCode)
                ? sale.DealerCode
                : vehicle.SoldDealerCode,
            SoldDealerName = string.IsNullOrWhiteSpace(vehicle.SoldDealerName)
                ? sale.DealerName
                : vehicle.SoldDealerName,
            SoldCustomerName = string.IsNullOrWhiteSpace(vehicle.SoldCustomerName)
                ? sale.CustomerName
                : vehicle.SoldCustomerName
        };
        return response with { Vehicle = enrichedVehicle };
    }

    private static DcInfoChangeRequestDto ToChangeRequestDto(DcInfoChangeRequest changeRequest) =>
        new(
            changeRequest.Id,
            changeRequest.RequestId,
            changeRequest.Request.RequestNumber,
            changeRequest.Scope,
            changeRequest.PartId,
            changeRequest.PartCode,
            changeRequest.Action,
            changeRequest.Status,
            changeRequest.Reason,
            changeRequest.RequestedByName,
            changeRequest.RequestedByEmployeeCode,
            changeRequest.RequestedByDesignation,
            changeRequest.AssignedSuperAdminUserId,
            changeRequest.AssignedSuperAdminName,
            changeRequest.RequestedAt,
            changeRequest.ReviewedByName,
            changeRequest.ReviewRemarks,
            changeRequest.ReviewedAt);

    private static DcInfoPartLineDto ToPartLineDto(DcInfoRequestPart part) =>
        new(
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
            part.Mrp);

    private static decimal CalculateTaxAmount(decimal rate, int quantity, decimal percentage) =>
        RoundMoney(rate * quantity * percentage / 100m);

    private static decimal RoundMoney(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    private async Task<DcInfoRequestContext> ResolveRequestContextAsync(
        string userId,
        CreateDcInfoRequest request,
        CancellationToken cancellationToken)
    {
        var creator = await GetActorAsync(userId, cancellationToken);
        if (creator.Employee is null || !IsTerritorySalesManager(creator.Employee.DesignationName))
            throw new DcInfoForbiddenException("Only a TSM can create DC Info requests.");
        var dealerCode = request.DealerCode.Trim();
        var dealer = await repository.GetActiveDealerAsync(dealerCode, cancellationToken)
            ?? throw new DcInfoValidationException("The selected dealer was not found or is inactive.");
        if (!ParseMappedDealerCodes(creator.Employee.DealerCode).Contains(dealer.DealerCode))
            throw new DcInfoForbiddenException("You can submit DC Info only for dealers mapped to your TSM account.");
        var reportingChain = await BuildDealerApprovalChainAsync(creator.Employee, cancellationToken);
        var generalManager = reportingChain.LastOrDefault(step => IsGeneralManager(step.DesignationName));
        var approvalChain = generalManager is null
            ? Array.Empty<SupportTicketWorkflowEmployee>()
            : [generalManager];
        if (approvalChain.Length == 0)
            throw new DcInfoValidationException("No General Manager approver is available for this dealer.");

        if (request.Parts is null || request.Parts.Count is 0 or > 100)
            throw new DcInfoValidationException("Add between 1 and 100 part codes to the DC Info request.");
        if (request.Parts.GroupBy(part => $"{part.PartGroupId}:{part.PartCode.Trim()}",
                StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new DcInfoValidationException("Duplicate part codes are not allowed in one request.");
        var parts = new List<DcInfoRequestPart>(request.Parts.Count);
        foreach (var input in request.Parts)
        {
            if (input.PartGroupId is not (1 or 6))
                throw new DcInfoValidationException("Select valid part codes from the parts or finished-goods master.");
            var part = await repository.GetPartAsync(
                    input.PartGroupId, input.PartCode.Trim(), cancellationToken)
                ?? throw new DcInfoValidationException(
                    $"Part code '{input.PartCode}' is not active in the item master.");
            parts.Add(new DcInfoRequestPart
            {
                Id = 0,
                Quantity = input.Quantity,
                PartGroupId = part.PartGroupId,
                PartCode = part.PartCode,
                PartDescription = part.Description ?? string.Empty,
                Rate = part.Rate,
                CgstPercent = part.CgstPercent,
                CgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.CgstPercent),
                SgstPercent = part.SgstPercent,
                SgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.SgstPercent),
                IgstPercent = part.IgstPercent,
                IgstAmount = CalculateTaxAmount(part.Rate, input.Quantity, part.IgstPercent),
                Amount = RoundMoney(part.Rate * input.Quantity),
                Mrp = part.Mrp
            });
        }

        var vehicle = await GetVehicleDtoAsync(dealerCode, request.ChassisNo, cancellationToken);
        return new DcInfoRequestContext(creator, dealer, approvalChain, parts, vehicle);
    }

    private async Task<DcInfoSuperAdminOptionDto?> GetDesignatedSuperAdminAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var assignees = await GetAllDesignatedSuperAdminsAsync();
        return assignees.FirstOrDefault(assignee => assignee.UserId == userId);
    }

    private async Task<IReadOnlyList<DcInfoSuperAdminOptionDto>> GetAllDesignatedSuperAdminsAsync()
    {
        var options = new List<DcInfoSuperAdminOptionDto>();
        foreach (var assignee in SuperAdminAssignees)
        {
            var user = await userManager.FindByEmailAsync(assignee.Email);
            if (user is null || !await userManager.IsInRoleAsync(user, "SuperAdmin"))
                continue;
            options.Add(new DcInfoSuperAdminOptionDto(user.Id, assignee.Email, assignee.Name));
        }
        return options;
    }

    private static DcInfoApprovalStep[] CreateApprovalSteps(
        IReadOnlyList<SupportTicketWorkflowEmployee> approvalChain,
        DateTimeOffset now,
        int approvalRound) =>
        approvalChain.Select((approver, index) => new DcInfoApprovalStep
        {
            ApprovalRound = approvalRound,
            StepOrder = index + 1,
            ApproverUserId = approver.UserId!,
            ApproverName = approver.DisplayName,
            ApproverDesignation = approver.DesignationName,
            Status = "Pending",
            CreatedAt = now
        }).ToArray();

    private static IReadOnlyList<DcInfoComponentDto> MapComponents(
        IEnumerable<ComponentViewModel> components) =>
        components.Select(component =>
            new DcInfoComponentDto(component.SerialNo, component.ComponentNo)).ToArray();

    private static DateTimeOffset? ToBusinessDate(DateTime? date) =>
        date.HasValue
            ? new DateTimeOffset(
                DateTime.SpecifyKind(date.Value, DateTimeKind.Unspecified),
                TimeSpan.FromMinutes(330))
            : null;

    private static void ValidateFilters(
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        string? search)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate > toDate)
            throw new DcInfoValidationException("From date must be on or before To date.");
        if (!string.IsNullOrWhiteSpace(status) &&
            !new[] { "All", "Pending", "PendingSuperAdmin", "Approved", "Rejected", "Cancelled" }
                .Contains(status.Trim(), StringComparer.OrdinalIgnoreCase))
            throw new DcInfoValidationException("Status must be All, Pending, Approved, Rejected, or Cancelled.");
        if (search?.Length > 100)
            throw new DcInfoValidationException("Search must be 100 characters or fewer.");
    }

    private static string NormalizeRole(string designation) =>
        new((designation ?? string.Empty).Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant).ToArray());

    private sealed record DcInfoActor(
        SupportTicketWorkflowEmployee? Employee,
        ApplicationUser? User);

    private sealed record DcInfoRequestContext(
        DcInfoActor Creator,
        DcInfoDealerOptionDto Dealer,
        IReadOnlyList<SupportTicketWorkflowEmployee> ApprovalChain,
        IReadOnlyList<DcInfoRequestPart> Parts,
        DcInfoVehicleDto Vehicle);
}
