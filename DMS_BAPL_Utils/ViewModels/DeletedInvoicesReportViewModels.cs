using System;
using System.Collections.Generic;

namespace DMS_BAPL_Utils.ViewModels
{
    public class DeletedInvoicesReportFilter
    {
        public string? ModuleType { get; set; }     // "Sell Invoice", "Part Invoice", "D2D", "EBW", "Part D2D"
        public string? DeletedFrom { get; set; }    // "Inward Grid" | "Notification"
        public string? DealerCode { get; set; }
        public string? InvoiceNo { get; set; }
        public DateTime? FromDate { get; set; }     // DeletedDate range
        public DateTime? ToDate { get; set; }       // DeletedDate range
        public string? Search { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 100;
    }

    public class DeletedInvoicesReportRow
    {
        public int SrNo { get; set; }
        public int Id { get; set; }
        public string ModuleType { get; set; } = string.Empty;
        public string DeletedFrom { get; set; } = string.Empty;
        public string InvoiceNo { get; set; } = string.Empty;
        public DateTime? InvoiceDate { get; set; }
        public string? DealerCode { get; set; }
        public string? DealerName { get; set; }
        public string? LocCode { get; set; }
        public int ItemCount { get; set; }
        public decimal? TotalAmount { get; set; }
        public string? RawDetailsJson { get; set; }
        public string? DeletedBy { get; set; }
        public DateTime DeletedDate { get; set; }
    }

    public class DeletedInvoicesReportResponse
    {
        public List<DeletedInvoicesReportRow> Data { get; set; } = new();
        public int TotalRecords { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public int TotalInvoices { get; set; }
        public int TotalItems { get; set; }
        public decimal TotalAmount { get; set; }
    }
}