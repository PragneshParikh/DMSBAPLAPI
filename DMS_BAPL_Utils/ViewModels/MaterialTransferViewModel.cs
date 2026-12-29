using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Utils.ViewModels
{
    public class MaterialTransferViewModel
    {
        public int Id { get; set; }
        public int ItemId { get; set; }
        public string? ItemCode { get; set; }
        public string? ItemDesc { get; set; }
        public string? HsnCode { get; set; }
        public decimal? Cgst { get; set; }
        public decimal? Sgst { get; set; }
        public decimal? Igst { get; set; }
        public int? JobId { get; set; }
        public Guid? B2BJobCardId { get; set; }
        public string? MaterialPrefix { get; set; }
        public int? MaterialIssueNumber { get; set; }
        public int? RackNo { get; set; }
        public int? Bin { get; set; }
        public int Technician { get; set; }
        public int? Ffi { get; set; }
        public int Quantity { get; set; }
        public decimal ItemRate { get; set; }
        public string? SerialNo { get; set; }
        public string? Remarks { get; set; }
        public string? ItemReceived { get; set; }
        public int? ValidDays { get; set; }
        public int IssueType { get; set; }

        public string? Location { get; set; }
        public string? DealerCode { get; set; }
        public string? DealerLocation { get; set; }    // ADDED
        public decimal? Mrp { get; set; }              // ADDED

        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class MaterialTransferDeleteResultViewModel
    {
        public int DeletedCount { get; set; }
        public List<ReversedStockItemViewModel> ReversedItems { get; set; } = new();
    }

    public class ReversedStockItemViewModel
    {
        public string ItemCode { get; set; } = null!;
        public int Quantity { get; set; }
        public string? DealerCode { get; set; }
        public string? DealerLocation { get; set; }

    }
}
