using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.DBModels
{
    public partial class DmsVehicleSale
    {
        public int Id { get; set; } // Change type (e.g., long) if your PK isn't int
        public string? DealerName { get; set; }
        public string? DealerCode { get; set; }
        public string? InvoiceNo { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public string? Location { get; set; }
        public string? LocCode { get; set; }
        public string? LocationCity { get; set; }
        public DateTime? CustDOB { get; set; } // Or DateOnly? if your context uses DateOnly
        public string? Gender { get; set; }
        public string? SoldTo { get; set; }
        public string? AccountType { get; set; }
        public string? PartyEmail { get; set; }
        public string? CusMob { get; set; }
        public string? Address1 { get; set; }
        public string? Address2 { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? ExecutiveName { get; set; }
        public string? Pin { get; set; }
        public string? ChassisNo { get; set; }
        public string? MotorNo { get; set; }
        public string? Remarks { get; set; }
        public string? ItemModel { get; set; }
        public string? OEMModel { get; set; }
        public string? ColorCode { get; set; }
        public string? VehicleType { get; set; }
        public string? VehicleGroup { get; set; }
        public string? HSNSACCode { get; set; }
        public string? SaleType { get; set; }
        public string? FinancedBy { get; set; }

        public decimal FinAmount { get; set; }
        public decimal ItemRate { get; set; }
        public decimal InsuAmount { get; set; }
        public decimal RegnAmount { get; set; }
        public decimal AcsryAmount { get; set; }
        public decimal PreGSTDiscAmount { get; set; }
        public string? DiscTypeName { get; set; }
        public decimal PostGSTDisc { get; set; }
        public decimal FameII { get; set; }
        public decimal StateFameII { get; set; }
        public decimal SGSTPer { get; set; }
        public decimal SGSTAmount { get; set; }
        public decimal CGSTPer { get; set; }
        public decimal CGSTAmount { get; set; }
        public decimal IGSTPer { get; set; }
        public decimal IGSTAmount { get; set; }
        public decimal NetAmount { get; set; }

        public string? ReferenceNo { get; set; }
        public string? TotalCount { get; set; }
        public string? Battery { get; set; }
        public string? BatteryChemical { get; set; }
        public string? BatteryCapacity { get; set; }
        public string? BatteryMake { get; set; }
        public string? ChargerNo { get; set; }
        public string? ChargerNo2 { get; set; }
        public string? Converter { get; set; }
        public string? VCU { get; set; }
        public string? ControllerNo { get; set; }
        public string? FameIIRequired { get; set; }
        public string? SegmentName { get; set; }
        public string? InstitutionalName { get; set; }
        public string? SchemeName { get; set; }

        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? RowHash { get; set; }
        public string? UniqueKey { get; set; }
    }
}
