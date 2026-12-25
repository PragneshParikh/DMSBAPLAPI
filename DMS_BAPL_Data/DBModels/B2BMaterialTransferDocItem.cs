using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DMS_BAPL_Data.DBModels
{
    [Table("B2B_Historical_MaterialTransferDocItems", Schema = "dbo")]
    public partial class B2BMaterialTransferDocItem
    {
        [Key]
        public Guid Id { get; set; }
        public Guid MaterialTransferDocId { get; set; }
        public Guid? PartId { get; set; }
        public string? ItemCode { get; set; }
        public string? ItemDescription { get; set; }
        public decimal? Qty { get; set; }
        public decimal? Rate { get; set; }
        public decimal? Amount { get; set; }
        public string? RackNo { get; set; }
        public string? Bin { get; set; }
        public string? SerialNo { get; set; }
        public decimal? Mrp { get; set; }
        public int? ValidDays { get; set; }
        public bool? ItemReceived { get; set; }
        public string? IssueType { get; set; }
        public string? HsnCode { get; set; }
        public string? DiscountType { get; set; }
        public decimal? DiscountValue { get; set; }
        public string? ItemType { get; set; }
        public Guid? TechnicianId { get; set; }
    }
}