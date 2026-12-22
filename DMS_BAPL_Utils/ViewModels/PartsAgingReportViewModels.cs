namespace DMS_BAPL_Utils.ViewModels
{
    public class PartsAgingFilterViewModel
    {
        public string? DealerCode { get; set; }
        public string? LocCode { get; set; }
        public string? InvoiceNo { get; set; }
        public string? PartCode { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? MovementBucket { get; set; } // All | Fast | Medium | Slow
        public DateTime? AsOnDate { get; set; }
    }

    public class StockAgingMovementItemViewModel
    {
        public string DealerCode { get; set; } = string.Empty;
        public string DealerName { get; set; } = string.Empty;
        public string LocCode { get; set; } = string.Empty;
        public string LocationName { get; set; } = string.Empty;
        public string InvoiceNo { get; set; } = string.Empty;
        public string PartCode { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public DateTime InwardDate { get; set; }
        public decimal InwardQty { get; set; }
        public decimal PurchaseRate { get; set; }
        public decimal Sgst { get; set; }
        public decimal Cgst { get; set; }
        public decimal Igst { get; set; }
        public decimal TaxableAmount { get; set; }
        public decimal NetAmount { get; set; }
        public decimal TotalSoldQty { get; set; }
        public DateTime? FirstSaleDate { get; set; }
        public DateTime? LastSaleDate { get; set; }
        public int DaysSinceInward { get; set; }
        public int? InitialNoMovementDays { get; set; }
        public int? DaysSinceLastSale { get; set; }
        public string MovementBucket { get; set; } = "Slow"; // Fast | Medium | Slow
    }

    public class FastSlowMovingPartItemViewModel
    {
        public string DealerCode { get; set; } = string.Empty;
        public string DealerName { get; set; } = string.Empty;
        public string LocCode { get; set; } = string.Empty;
        public string LocationName { get; set; } = string.Empty;
        public string InvoiceNo { get; set; } = string.Empty;
        public string PartCode { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public decimal InwardQty { get; set; }
        public decimal TotalSoldQty { get; set; }
        public DateTime? LastSaleDate { get; set; }
        public int DaysSinceInward { get; set; }
        public int? DaysSinceLastSale { get; set; }
        public string MovementBucket { get; set; } = "Slow";
    }
}