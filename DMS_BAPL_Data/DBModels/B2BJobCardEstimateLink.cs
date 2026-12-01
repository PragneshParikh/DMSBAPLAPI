namespace DMS_BAPL_Data.DBModels;

public sealed class B2BJobCardEstimateLink
{
    public int Id { get; set; }
    public Guid B2BJobCardId { get; set; }
    public int EstimateId { get; set; }
    public string EstimationNo { get; set; } = null!;
    public string DealerCode { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}
