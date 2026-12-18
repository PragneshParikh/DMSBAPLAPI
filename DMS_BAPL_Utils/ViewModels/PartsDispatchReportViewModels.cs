using System;
using System.Collections.Generic;

namespace DMS_BAPL_Utils.ViewModels
{
    public class PartsDispatchReportFilter
    {
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? DealerCode { get; set; }
        public string? InvoiceNo { get; set; }
        public string? PartNo { get; set; }
        /// <summary>"" | "accepted" | "pending"</summary>
        public string? Status { get; set; }
        /// <summary>"" | "sold" | "unsold"</summary>
        public string? SaleStatus { get; set; }
        /// <summary>"" | "dms" | "erp"</summary>
        public string? Source { get; set; }
        public string? Search { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 100;
    }

    public class PartsDispatchReportRow
    {
        public int SrNo { get; set; }
        public int Id { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public string? InvoiceNo { get; set; }
        public string? DealerCode { get; set; }
        public string? DealerName { get; set; }
        public string? DealerCity { get; set; }
        public string? DealerState { get; set; }
        public string? LocCode { get; set; }
        public string? LocationName { get; set; }
        public string? PartNo { get; set; }
        public string? ItemName { get; set; }
        public string? ItemHsnCode { get; set; }
        public decimal ItemQty { get; set; }
        public decimal ItemRate { get; set; }
        public decimal ItemMrp { get; set; }
        public decimal Amount { get; set; }
        public decimal GstPercent { get; set; }
        public string? PartyName { get; set; }
        public string? PoNumber { get; set; }
        public bool? IsAccepted { get; set; }
        public DateTime? ReceiptDate { get; set; }
        public string? PrefixNo { get; set; }
        public string? DocumentNo { get; set; }
        public string Source { get; set; } = "DMS";
        public bool IsSold { get; set; }
        public DateTime? CreatedDate { get; set; }
    }

    public class PartsDispatchReportResponse
    {
        public List<PartsDispatchReportRow> Data { get; set; } = new();
        public int TotalRecords { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public int TotalAccepted { get; set; }
        public int TotalPending { get; set; }
        public int TotalSold { get; set; }
        public int TotalUnsold { get; set; }
        public int TotalDealers { get; set; }
        public int TotalInvoices { get; set; }
        public decimal TotalQty { get; set; }
        public decimal TotalAmount { get; set; }
    }
}