using System;

namespace DMS_BAPL_Data.DBModels;

public partial class DmsDealerInvoiceReport
{
    public int Id { get; set; }
  
    public string? DealerCode { get; set; }
    public string? DealerState { get; set; }
    public DateTime? Date { get; set; }
    public string? BillNo { get; set; }
    public string? Type { get; set; }
    public string? PartyName { get; set; }
    public string? JobNumber { get; set; }
    public DateTime? JobDate { get; set; }
    public string? JobType { get; set; }
    public string? ServiceHead { get; set; }
    public string? ServiceType { get; set; }
    public string? JobSource { get; set; }
    public string? InsuranceParty { get; set; }
    public string? ModelName { get; set; }
    public string? BrandClassification { get; set; }
    public string? ChassisNo { get; set; }
    public decimal? OdoReading { get; set; }
    public string? RegNo { get; set; }
    public string? VehicleType { get; set; }
    public string? Location { get; set; }
    public string? LocationCode { get; set; }
    public string? Item { get; set; }
    public string? Description { get; set; }
    public string? ItemType { get; set; }
    public string? ItemGroup { get; set; }
    public string? IssueType { get; set; }
    public decimal? Qty { get; set; }
    public decimal? Rate { get; set; }
    public decimal? TxblTotal { get; set; }
    public decimal? CgstPercent { get; set; }
    public decimal? CgstAmt { get; set; }
    public decimal? SgstPercent { get; set; }
    public decimal? SgstAmt { get; set; }
    public decimal? IgstPercent { get; set; }
    public decimal? IgstAmt { get; set; }
    public decimal? Discount { get; set; }
    public decimal? Total { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
}