using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DMS_BAPL_Data.DBModels
{
    [Table("B2B_Historical_RepairBillDocs", Schema = "dbo")]
    public partial class B2BHistoricalRepairBillDoc
    {
        [Key]
        public Guid Id { get; set; }
        public string BillNumber { get; set; } = string.Empty;
        public Guid DealerId { get; set; }
        public Guid? JobCardId { get; set; }
        public Guid? CustomerId { get; set; }
        public Guid? VehicleId { get; set; }
        public string PartyName { get; set; } = string.Empty;
        public string? RegNo { get; set; }
        public string? ChassisNo { get; set; }
        public string? Location { get; set; }
        public string? BillType { get; set; }
        public string? IssueType { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public string? Remarks { get; set; }
        public Guid? CreatedById { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateOnly BillDate { get; set; }
        public string? InsuranceCompanyName { get; set; }
        public string? InsuranceDescription { get; set; }
        public string? SurveyorName { get; set; }
        public string? SurveyorContactNumber { get; set; }
        public string? PolicyNo { get; set; }
        public DateOnly? InsuranceValidTill { get; set; }
        public bool ZeroDepreciation { get; set; }
        public decimal TotalDiscount { get; set; }
        public decimal AmountReceived { get; set; }
        public bool IsDeleted { get; set; }
        public Guid? UpdatedById { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}