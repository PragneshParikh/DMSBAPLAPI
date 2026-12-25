using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DMS_BAPL_Data.DBModels
{
    [Table("B2B_Historical_RepairBillDocItems", Schema = "dbo")]
    public partial class B2BHistoricalRepairBillDocItem
    {
        [Key]
        public Guid Id { get; set; }
        public Guid RepairBillDocId { get; set; }
        public string ItemType { get; set; } = string.Empty;
        public string ItemCode { get; set; } = string.Empty;
        public string ItemDescription { get; set; } = string.Empty;
        public string? HsnCode { get; set; }
        public double Qty { get; set; }
        public decimal Rate { get; set; }
        public decimal CgstPct { get; set; }
        public decimal SgstPct { get; set; }
        public decimal IgstPct { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal CgstAmount { get; set; }
        public decimal SgstAmount { get; set; }
        public decimal IgstAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public string? DiscountType { get; set; }
        public decimal DiscountValue { get; set; }
        public string? IssueType { get; set; }
        public Guid? ExtendedBatteryWarrantySchemeId { get; set; }
        public bool? IsUnderExtendedWarranty { get; set; }
    }
}