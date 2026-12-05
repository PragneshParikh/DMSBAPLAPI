using System;

namespace DMS_BAPL_Data.DBModels
{
    public partial class DmsFreeServiceClaimReport
    {
        public long Id { get; set; }
        public string? CompanyName { get; set; }
        public string? DealerCode { get; set; }
        public string? ClaimNo { get; set; }
        public DateTime? ClaimDate { get; set; }
        public string? InvoiceNo { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public string? SupplierName { get; set; }
        public string? Location { get; set; }
        public string? LocCode { get; set; }
        public int? JobNo { get; set; }
        public DateTime? JobDate { get; set; }
        public string? PartyName { get; set; }
        public long? Mobile { get; set; }
        public string? RegNo { get; set; }
        public string? ChassisNumber { get; set; }
        public string? MotorNo { get; set; }
        public int? Kms { get; set; }
        public string? CopnNo { get; set; }
        public string? Model { get; set; }
        public string? JobHead { get; set; }
        public string? JobType { get; set; }
        public string? Supervisor { get; set; }
        public string? Technician { get; set; }
        public DateTime? SaleDate { get; set; }
        public int? DayAfterSaleDate { get; set; }
        public decimal? ClaimRate { get; set; }
        public int? GstPercent { get; set; }
        public decimal? GstAmount { get; set; }
        public string? Remarks { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedDate { get; set; }
    }
}