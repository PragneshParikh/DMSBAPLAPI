using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DMS_BAPL_Data.DBModels
{
    [Table("B2B_Historical_MaterialTransferDocs", Schema = "dbo")]
    public partial class B2BMaterialTransferDoc
    {
        [Key]
        public Guid Id { get; set; }
        public string? TransferNumber { get; set; }
        public Guid? DealerId { get; set; }
        public Guid? JobCardId { get; set; }
        public string? Location { get; set; }
        public string? TransferType { get; set; }
        public string? IssueType { get; set; }
        public string? PartyName { get; set; }
        public string? Status { get; set; }
        public decimal? TotalAmount { get; set; }
        public string? Remarks { get; set; }
        public Guid? CreatedById { get; set; }
        public DateTime? CreatedAt { get; set; }
        public DateTime? TransferDate { get; set; }
        public Guid? TechnicianId { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}