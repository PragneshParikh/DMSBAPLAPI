namespace DMS_BAPL_Data.DBModels;

public partial class NewVehicleWarrantyOverride
{
    public int Id { get; set; }
    public string ChassisNo { get; set; } = null!;
    public bool HasImportedSnapshot { get; set; }
    public string? DealerCode { get; set; }
    public string? DealerName { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? ItemCode { get; set; }
    public string? DisplayName { get; set; }
    public string? ModelName { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerMobileNo { get; set; }
    public DateTime? DateOfSale { get; set; }
    public string? VehicleType { get; set; }
    public int? VehicleStandardWarrantyMonths { get; set; }
    public int? VehicleStandardWarrantyOdo { get; set; }
    public string? VehicleExtendedWarrantyName { get; set; }
    public int? VehicleExtendedWarrantyMonths { get; set; }
    public decimal? VehicleExtendedWarrantyOdo { get; set; }
    public DateOnly? DateOfStandardWarrantyExpiry { get; set; }
    public DateOnly? DateOfExtendedWarrantyExpiry { get; set; }
    public DateOnly? LastOdoReadingDate { get; set; }
    public int? OdoReadingAsPerLastDate { get; set; }
    public string? CurrentWarrantyStatusAsPerDate { get; set; }
    public string? CurrentWarrantyStatusAsPerOdo { get; set; }
    public string? FinalWarrantyStatus { get; set; }
    public DateTime CreatedDate { get; set; }
    public string CreatedBy { get; set; } = null!;
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}
