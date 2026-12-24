namespace DMS_BAPL_Data.DBModels;

public sealed class DcInfoRequest
{
    public int Id { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public string DealerCode { get; set; } = string.Empty;
    public string DealerName { get; set; } = string.Empty;
    public string ChassisNo { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerMobile { get; set; } = string.Empty;
    public DateTimeOffset? SaleDate { get; set; }
    public string VehicleSnapshotJson { get; set; } = string.Empty;
    public int PartGroupId { get; set; }
    public string PartCode { get; set; } = string.Empty;
    public string PartDescription { get; set; } = string.Empty;
    public string Remarks { get; set; } = string.Empty;
    public string CreatedByUserId { get; set; } = string.Empty;
    public string CreatedByName { get; set; } = string.Empty;
    public string CreatedByDesignation { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public int CurrentApprovalStep { get; set; }
    public int CurrentApprovalRound { get; set; } = 1;
    public string? AssignedSuperAdminUserId { get; set; }
    public string? AssignedSuperAdminName { get; set; }
    public string? SuperAdminRemarks { get; set; }
    public string? CurrentApproverUserId { get; set; }
    public string? CurrentApproverName { get; set; }
    public string? CurrentApproverDesignation { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ICollection<DcInfoApprovalStep> ApprovalSteps { get; set; } = new List<DcInfoApprovalStep>();
    public ICollection<DcInfoRequestPart> Parts { get; set; } = new List<DcInfoRequestPart>();
    public ICollection<DcInfoRequestHistory> History { get; set; } = new List<DcInfoRequestHistory>();
    public ICollection<DcInfoChangeRequest> ChangeRequests { get; set; } = new List<DcInfoChangeRequest>();
}

public sealed class DcInfoRequestPart
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public int PartGroupId { get; set; }
    public string PartCode { get; set; } = string.Empty;
    public string PartDescription { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal Rate { get; set; }
    public decimal CgstPercent { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstPercent { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstPercent { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal Amount { get; set; }
    public decimal Mrp { get; set; }
    public DcInfoRequest Request { get; set; } = null!;
}

public sealed class DcInfoRequestHistory
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public int? PartId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? PartCode { get; set; }
    public string? PreviousValue { get; set; }
    public string? NewValue { get; set; }
    public string? Remarks { get; set; }
    public string ActorUserId { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public bool IsPrivate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class DcInfoChangeRequest
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public string Scope { get; set; } = string.Empty;
    public int? PartId { get; set; }
    public string? PartCode { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = string.Empty;
    public string RequestedByUserId { get; set; } = string.Empty;
    public string RequestedByName { get; set; } = string.Empty;
    public string? RequestedByEmployeeCode { get; set; }
    public string RequestedByDesignation { get; set; } = string.Empty;
    public string AssignedSuperAdminUserId { get; set; } = string.Empty;
    public string AssignedSuperAdminName { get; set; } = string.Empty;
    public string? ReviewedByUserId { get; set; }
    public string? ReviewedByName { get; set; }
    public string? ReviewRemarks { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DcInfoRequest Request { get; set; } = null!;
}

public sealed class DcInfoApprovalStep
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public int ApprovalRound { get; set; } = 1;
    public int StepOrder { get; set; }
    public string ApproverUserId { get; set; } = string.Empty;
    public string ApproverName { get; set; } = string.Empty;
    public string ApproverDesignation { get; set; } = string.Empty;
    public string Status { get; set; } = "Waiting";
    public string? Remarks { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
