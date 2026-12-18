using System;

namespace DMS_BAPL_Data.DBModels
{
    public class DeletedInvoicesLog
    {
        public int Id { get; set; }
        public string ModuleType { get; set; } = string.Empty;      // "Sell Invoice", "Part Invoice", "D2D", "EBW", "Part D2D"
        public string DeletedFrom { get; set; } = string.Empty;     // "Inward Grid" | "Notification"
        public string InvoiceNo { get; set; } = string.Empty;
        public DateTime? InvoiceDate { get; set; }
        public string? DealerCode { get; set; }
        public string? LocCode { get; set; }
        public int ItemCount { get; set; } = 1;
        public decimal? TotalAmount { get; set; }
        public string? RawDetailsJson { get; set; }
        public string? DeletedBy { get; set; }
        public DateTime DeletedDate { get; set; } = DateTime.Now;
    }
}