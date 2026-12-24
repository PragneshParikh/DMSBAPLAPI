using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Data.Services.DealerChallan;

/// <summary>Dealer available for a DC Info request.</summary>
public sealed record DcInfoDealerOptionDto(string DealerCode, string DealerName, int AreaOfficeId);

/// <summary>A chassis number available for the selected dealer.</summary>
public sealed record DcInfoChassisOptionDto(string ChassisNo);

/// <summary>An active parts or finished-good item and its item-master pricing.</summary>
public sealed record DcInfoPartOptionDto(
    int PartGroupId,
    string PartCode,
    string? Description,
    decimal Rate,
    decimal Mrp,
    decimal CgstPercent,
    decimal SgstPercent,
    decimal IgstPercent);

/// <summary>A battery associated with a vehicle chassis.</summary>
public sealed record DcInfoBatteryDto(
    int? Position,
    string? SerialNumber,
    string? Make,
    string? Capacity,
    string? ChemicalType);

/// <summary>A motor, controller, charger, or converter associated with a vehicle.</summary>
public sealed record DcInfoComponentDto(int? Position, string? ComponentNumber);

/// <summary>Vehicle and customer details retrieved for a selected chassis.</summary>
public sealed record DcInfoVehicleDto(
    string ChassisNo,
    string? RegistrationNo,
    string? EngineNo,
    DateTimeOffset? SaleDate,
    string? CustomerName,
    string? CustomerMobile,
    string? CustomerAddress,
    string? ModelName,
    string? ColorName,
    IReadOnlyList<DcInfoBatteryDto> Batteries,
    IReadOnlyList<DcInfoComponentDto> Motors,
    IReadOnlyList<DcInfoComponentDto> Controllers,
    IReadOnlyList<DcInfoComponentDto> Chargers,
    IReadOnlyList<DcInfoComponentDto> Converters,
    string? SoldDealerCode,
    string? SoldDealerName,
    string? SoldCustomerName);

public sealed record DcInfoPartLineDto(
    int Id,
    int PartGroupId,
    string PartCode,
    string PartDescription,
    int Quantity,
    decimal Rate,
    decimal CgstPercent,
    decimal CgstAmount,
    decimal SgstPercent,
    decimal SgstAmount,
    decimal IgstPercent,
    decimal IgstAmount,
    decimal Amount,
    decimal Mrp);

public sealed record DcInfoHistoryDto(
    int Id,
    int? PartId,
    string Action,
    string? PartCode,
    string? PreviousValue,
    string? NewValue,
    string? Remarks,
    string ActorName,
    DateTimeOffset CreatedAt);

public sealed record DcInfoSuperAdminOptionDto(string UserId, string Email, string DisplayName);

public sealed record DcInfoSaleInfoDto(
    DateTime? SaleDate,
    string? DealerCode,
    string? DealerName,
    string? CustomerName,
    string? CustomerMobile,
    string? CustomerAddress,
    string? ModelName,
    string? Battery,
    string? BatteryMake,
    string? BatteryCapacity,
    string? BatteryChemical,
    string? Charger,
    string? Controller,
    string? Converter,
    string? Motor);

/// <summary>One approver assigned to a DC Info request.</summary>
public sealed record DcInfoApprovalStepDto(
    int ApprovalRound,
    int StepOrder,
    string ApproverName,
    string ApproverDesignation,
    string Status,
    string? Remarks,
    DateTimeOffset? DecidedAt);

/// <summary>A DC Info request and its current approval state.</summary>
public sealed record DcInfoRequestDto(
    int Id,
    string RequestNumber,
    string Status,
    string DealerCode,
    string DealerName,
    string ChassisNo,
    DcInfoVehicleDto Vehicle,
    int PartGroupId,
    string PartCode,
    string PartDescription,
    string Remarks,
    string CreatedByName,
    string CreatedByDesignation,
    string? CurrentApproverName,
    string? CurrentApproverDesignation,
    bool CanEdit,
    bool CanDecide,
    bool CanManage,
    bool CanRequestChanges,
    string? AssignedSuperAdminUserId,
    string? AssignedSuperAdminName,
    string? SuperAdminRemarks,
    int CurrentApprovalRound,
    DateTimeOffset CreatedAt,
    IReadOnlyList<DcInfoApprovalStepDto> ApprovalSteps,
    IReadOnlyList<DcInfoPartLineDto> Parts,
    IReadOnlyList<DcInfoHistoryDto> History,
    IReadOnlyList<DcInfoChangeRequestDto> ChangeRequests);

/// <summary>A TSM request for a SuperAdmin to edit or delete a DC Info record or part line.</summary>
public sealed record DcInfoChangeRequestDto(
    int Id,
    int RequestId,
    string RequestNumber,
    string Scope,
    int? PartId,
    string? PartCode,
    string Action,
    string Status,
    string Reason,
    string RequestedByName,
    string? RequestedByEmployeeCode,
    string RequestedByDesignation,
    string AssignedSuperAdminUserId,
    string AssignedSuperAdminName,
    DateTimeOffset RequestedAt,
    string? ReviewedByName,
    string? ReviewRemarks,
    DateTimeOffset? ReviewedAt);

/// <summary>Payload for submitting a new DC Info approval request.</summary>
public sealed record CreateDcInfoRequest
{
    [Required, StringLength(100)]
    public required string DealerCode { get; init; }

    [Required, StringLength(100)]
    public required string ChassisNo { get; init; }

    [MinLength(1), MaxLength(100)]
    public required IReadOnlyList<DcInfoPartInput> Parts { get; init; }

    [StringLength(2000)]
    public string? Remarks { get; init; }
}

public sealed record DcInfoPartInput(
    int? Id,
    [Range(1, int.MaxValue)] int PartGroupId,
    [Required, StringLength(100)] string PartCode,
    [Range(1, 100000)] int Quantity);

public sealed record DcInfoSuperAdminReviewRequest(
    [Required, MinLength(1), MaxLength(100)] IReadOnlyList<DcInfoPartInput> Parts,
    [StringLength(2000)] string? Remarks);

/// <summary>Payload for a TSM's part-line or record-level change request.</summary>
public sealed record CreateDcInfoChangeRequest
{
    [Required, RegularExpression("^(Record|Part)$")]
    public required string Scope { get; init; }

    [Range(1, int.MaxValue)]
    public int? PartId { get; init; }

    [Required, RegularExpression("^(Edit|Delete)$")]
    public required string Action { get; init; }

    [Required, StringLength(450)]
    public required string AssignedSuperAdminUserId { get; init; }

    [Required, StringLength(2000)]
    public required string Reason { get; init; }
}

/// <summary>Payload for a SuperAdmin's approval or rejection of a change request.</summary>
public sealed record DcInfoChangeRequestDecision
{
    [Required, RegularExpression("^(Approved|Rejected)$")]
    public required string Status { get; init; }

    [MaxLength(100)]
    public IReadOnlyList<DcInfoPartInput>? Parts { get; init; }

    [StringLength(2000)]
    public string? Remarks { get; init; }
}

/// <summary>Approval decision for a pending DC Info request.</summary>
public sealed record DcInfoDecisionRequest
{
    [Required, RegularExpression("^(Approved|Rejected)$")]
    public required string Status { get; init; }

    [StringLength(2000)]
    public string? Remarks { get; init; }
}

public enum DcInfoDecisionResult
{
    Updated,
    NotFound,
    Forbidden,
    Conflict
}

public enum DcInfoRequestActionResult
{
    Updated,
    NotFound,
    Forbidden,
    Conflict
}

public sealed class DcInfoValidationException(string message) : Exception(message);
public sealed class DcInfoNotFoundException(string message) : Exception(message);
public sealed class DcInfoForbiddenException(string message) : Exception(message);
