using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Utils.ViewModels;

/// <summary>Payload for approving or rejecting a B2B Parts Purchase Order.</summary>
public sealed record PartsPoApprovalDecisionRequest
{
    [Required, StringLength(50)]
    public required string PoNumber { get; init; }

    [Required, RegularExpression("^(Approved|Rejected)$")]
    public required string Status { get; init; }

    [StringLength(2000)]
    public string? Reason { get; init; }
}
