using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.DBModels
{
    public class VehicleSaleSyncRequest
    {
        // "INSERT" | "UPDATE" | "DELETE"
        public string Action { get; set; } = string.Empty;

        public string DealerCode { get; set; } = string.Empty;
        public string? DealerName { get; set; }
        public string InvoiceNo { get; set; } = string.Empty;
        public DateTime? InvoiceDate { get; set; }
        public string? Location { get; set; }
        public string? LocCode { get; set; }
        public string? SoldTo { get; set; }
        public string? CusMob { get; set; }
        public string? ChassisNo { get; set; }
        public string? MotorNo { get; set; }
        public string? ItemModel { get; set; }
        public string? OEMModel { get; set; }
        public string? ColorCode { get; set; }
        public string? SaleType { get; set; }
        public string? FinancedBy { get; set; }
        public decimal? NetAmount { get; set; }
        public string? Remarks { get; set; }
        public string? ChangedBy { get; set; }
    }
}
