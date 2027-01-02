using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static DMS_BAPL_Utils.ViewModels.RepairBillViewModel;

namespace DMS_BAPL_Utils.ViewModels
{
    public class JobCardViewModel
    {
        public int JobTypeId { get; set; }
        public string? JobtypeName { get; set; }
    }
    public class ServiceDataViewModel
    {
        public string JobTypeName { get; set; }
        public string ServiceHead { get; set; }
        public string ServiceType { get; set; }
    }
    public class ServiceHeadViewModel
    {
        public int ServiceHeadId { get; set; }
        public string? ServiceHeadName { get; set; }
    }
    public class ServiceTypeViewModel
    {
        public int ServiceTypeId { get; set; }
        public string? ServiceTypeName { get; set; }
    }
    public class LotInspectionChassisVM
    {
        public string InvoiceNo { get; set; }
        public string ChassisNumber { get; set; }
        public int? CustomerLedgerId { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerMobile { get; set; }
        public string? CustomerAltMobile { get; set; }
        public string? InwardType { get; set; }
        public string? ModelName { get; set; }
        public string? RegisterNo { get; set; }
        public DateTime? SaleDate { get; set; }
        public DateTime? InsuranceExpDate { get; set; }
        public int? VehiclePrevkms { get;set; }
        public DateTime? NextserviceDueDate { get; set; }
        public DateOnly? RsarenewalDate { get; set; }
        public string BatteryNumber { get; set; }
        public string ControllerNo { get; set; }
        public string ChargerNumber { get; set; }
        public string BatteryMake { get; set; }
        public string BatteryCapacity { get; set; }
        public string BatteryChemestry { get; set; }
        public string ConverterNo { get; set; }
        public string MotorNo { get; set; }
        public decimal? OdoReading { get; set; }

        public decimal? Duration { get; set; }

        public string DurationType { get; set; }
        public DateOnly? EffectiveDate { get; set; }
        public DateOnly? ExpireWarrentyDate { get; set; }
        public int? oemModelId { get; set; }

        public string? CustomerEmail { get; set; }
        public string? Address1 { get; set; }
        public string? Address2 { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Pin { get; set; }

        // 31.12.2026 latest job of the chassis (DMS job card or dbo.ServicehistoryNewDMS): its customer is kept
        public string? LastJobPartyName { get; set; }
        public string? LastJobMobile { get; set; }
        public int? LastJobLedgerId { get; set; }
        public DateTime? LastJobDate { get; set; }
        public string? LastJobSource { get; set; }
        // 31.12.2026 open job card of the chassis (OpenJobInDms = blocks a new job card)
        public string? OpenJobCardNo { get; set; }
        public string? OpenJobOpenedBy { get; set; }
        public DateTime? OpenJobDate { get; set; }
        public string? OpenJobDealer { get; set; }
        public bool OpenJobInDms { get; set; }
        // 01.01.2027 insurance from the VDN form / Vehicle Info Update (job card, estimate)
        public string? InsNo { get; set; }
        public DateTime? InsStartDate { get; set; }
        public int? InsuranceLedgerId { get; set; }
        public string? InsuranceCompany { get; set; }
    }
    public class JobSourceViewModel
    {
        public int JobSourceId { get; set; }
        public string? JobSourceName { get; set; }
    }
    public class JobCardDetailsViewModel
    {
        // Define properties for job card details here
        public JobCardHeaderVM JobCardHeader { get; set; }
        public JobCardBatteryVM JobCardBattery { get; set; }
        public JobCardCustomerVM JobCardCustomer { get; set; }
        public List<JobCardComplaintVM> JobCardComplaint { get; set; }
        public List<PdiChecklistChassiWiseVM> PdiChecklistChassiWise { get; set; }
    }
    public class JobCardHeaderVM
    {
        public int Id { get; set; }
        public int? Jobtype { get; set; }
        public string? InvoiceNo { get; set; }
        public string DealerCode { get; set; }
        public string? Chassisno { get; set; }
        public int? Vehiclekms { get; set; }
        public int? Servicehead { get; set; }
        public int? Servicetype { get; set; }
        public string? Serviceloc { get; set; }
        public string? Couponno { get; set; }
        public string? Jobprefix { get; set; }
        public DateOnly? JobinDate { get; set; }
        public string? JobinTime { get; set; }
        public int? JobNo { get; set; }
        public string? EstimateNo { get; set; }
        public int? ManualjobNo { get; set; }
        public DateOnly? EstdelDate { get; set; }
        public string? EstdelTime { get; set; }
        public int? JobSource { get; set; }
        public string? Supervisor { get; set; }
        public string? Technician { get; set; }
        public int? Jobestmate { get; set; }
        public int? AirpressureRearTyre { get; set; }
        public int? AirpressurefrontTyre { get; set; }
        public string? Observation { get; set; }
        public string? SupervisorComment { get; set; }
        public bool? IsPdiSuccess { get; set; }
        public string? JobStatus { get; set; }
        public string? InwardType { get; set; } 
        /// <summary>B2B priority name (B2BPriorityMaster.PriorityName); 02.01.2027 string, same as the nvarchar column</summary>
        public string? Priority { get; set; }
        public bool? IsDelete { get; set; }
        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? CreationSource { get; set; }
    }
    public class JobCardBatteryVM
    {
        public int Id { get; set; }
        public string DealerCode { get; set; }
        public int JobCardHeaderId { get; set; }
        public string? BatteryMake { get; set; }
        public string? BatterySerialNo { get; set; }
        public string? BatteryOcv { get; set; }
        public string? BatteryCcv { get; set; }
        public string? BatteryDischarge { get; set; }
        public string? BatteryCapacityAh { get; set; }
        public string? BatteryVoltage { get; set; }
        public string? MotorDrawing { get; set; }
        public string? ChargerMake { get; set; }
        public string? ChargerNo { get; set; }
        public string? ConverterNo { get; set; }
        public string? ControllerNo { get; set; }
        public string? BatteryChemical { get; set; }
        public string? BatteryCapacity { get; set; }
        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime UpdatedDate { get; set; }
    }
    public class JobCardCustomerVM
    {
        public int Id { get; set; }
        public int JobCardHeaderId { get; set; }
        public int? CustomerLedgerId { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerMobile { get; set; }
        public string? CustomerAltMobile { get; set; }
        public string? Email { get; set; }
        public string? Address1 { get; set; }
        public string? Address2 { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Pin { get; set; }
        public string? ModelName { get; set; }
        public string? ChassisNo { get; set; }
        public string? RegisterNo { get; set; }
        public string? MotorNo { get; set; }
        public string? BatteryNo { get; set; }
        public DateTime? SaleDate { get; set; }
        public DateTime? InsuranceExpDate { get; set; }
        public DateTime? NextserviceDueDate { get; set; }
        public DateTime? RsarenewalDate { get; set; }
        public string? Remarks { get; set; }
        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime UpdatedDate { get; set; }
    }
    public class JobCardComplaintVM
    {
        public int Id { get; set; }
        public string DealerCode { get; set; }
        public int JobCardHeaderId { get; set; }
        public string? CustomerVoice { get; set; }
        public string? ComplaintCode { get; set; }
        public string? Complaint { get; set; }
        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime UpdatedDate { get; set; }
    }

    public class PdiChecklistChassiWiseVM
    {
        public int Id { get; set; }
        public int PdichecklistMasterId { get; set; }
        public int? JobCardMasterId { get; set; }
        public int? OemModelId { get; set; }
        public bool? IsStatus { get; set; }
        public string? Remarks { get; set; }
        public string CreatedBy { get; set; } = null!;
        public DateTime CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime UpdatedDate { get; set; }
    }
    public class JobCardListViewModel
    {
        public int? JobNo { get; set; }
        public DateOnly? JobInDate { get; set; }
        public DateOnly? JobStatus { get; set; }
        public string InvoiceNo { get; set; }
        public int? ManualJobNo { get; set; }
        public string Joblocation { get; set; }
        public string Jobtype { get; set; }
        public string Jobsource { get; set; }
        public string Complaint { get; set; }
        public string Supervisor { get; set; }
        public string RegisterNo { get; set; }
        public string ChassisNo { get; set; }
        public string ModelName { get; set; }
        public string ModelType { get; set; }
        public string serviceHead { get; set; }
        public string serviceType { get; set; }
        public string CustomerName { get; set; }
        public string MobileNo { get; set; }
    }

    public class JobCardWarrentydetailsVM
    {
        public decimal? OdoReading { get; set; }
        public decimal? Duration { get; set; }
        public string DurationType { get; set; }
        public DateOnly? EffectiveDate { get; set; }
        public DateOnly? ExpireWarrentyDate { get; set; }
    }

    public class UpdateJobCardVM
    {
        public JobCardHeaderVM JobCardHeader { get; set; }
        public JobCardBatteryVM JobCardBattery { get; set; }
        public JobCardCustomerVM JobCardCustomer { get; set; }
        public List<JobCardComplaintVM> JobCardComplaint { get; set; }
        public List<PdiChecklistChassiWiseVM> PdiChecklistChassiWise { get; set; }
    }

    public class UpdateSaleDetailsVM
    {
        public string ChassisNo { get; set; }
        public string? RegisterNo { get; set; }
        public DateTime? SaleDate { get; set; }
        public string? CustomerLedgerId { get; set; }
        public int? VehoicleSaleBillId { get; set; }
        public DateTime? InsuranceExpDate { get; set; }
    }

    public class JobCardSearchModel
    {
        public string? DealerCode { get; set; }
        public DateOnly? FromDate { get; set; }
        public DateOnly? ToDate { get; set; }
        public string? ServiceLocation { get; set; }
        public int? JobNo { get; set; }
        public string? CustomerName { get; set; }
        public string? ChassisNo { get; set; }
    }

    public class ServiceHistoryViewModel
    {
        public int srno { get; set; }
        public int? serviceseq { get; set; }
        public string? serviceHead { get; set; }
        public string? serviceType { get; set; }
        public string? ChassisNo { get; set; }
        public string? DealerName { get; set; }
        public DateTime? DueDate { get; set; }
        public DateTime? GraceDate { get; set; }
        public DateOnly? ClaimDate { get; set; }
        public string? ServiceStatus { get; set; }
    }
    public class ComplaintVM
    {
        public int Id { get; set; }
        public string CustomerVoice { get; set; }
        public string ComplaintCode { get; set; }
        public string Complaint { get; set; }
    }
    public class CIRJobcardViewModel
    {
        public int? JobNo { get; set; }
        public string? ChassisNo { get; set; }
        public string? LocationName { get; set; }
        public int? JobCardCustomerId { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerMobile { get; set; }
        public string? ModelName { get; set; }
        public int? Vehiclekms { get; set; }
        public string? RegisterNo { get; set; }
        public string? MotorNo { get; set; }
        public string? BatteryNo { get; set; }
        public string? BatteryType { get; set; }
        public string? Observation { get; set; }
        public DateOnly? JobDate { get; set; }
        public string? Technician { get; set; }
        public string? ServiceHead { get; set; }
        public string? ServiceType { get; set; }
        public string? DealerCode { get; set; }
        public List<ComplaintVM> Complaints { get; set; }
        public string? actionTaken { get; set; }
        public DateTime? VehicleSaleDate { get; set; }
        public string? Serviceloc { get; set; }
        public long CIRNo { get; set; }
    }
    public class JobCardSearchVM
    {
        public string? DealerCode { get; set; }
        public DateOnly? DateFrom { get; set; }
        public DateOnly? DateTo { get; set; }
        public int? JobNo { get; set; }
        public string? serviceLocation { get; set; }
        public string? RegisterNo { get; set; }
        public string? ChassisNo { get; set; }
    }
    public class MaterialedJobCardListVM
    {
        public int? MaterialTransferId { get; set; }
        public int? ItemId { get; set; }
        public string? PartCode { get; set; }
        public string? PartDesc { get; set; }
        public int? PartQty { get; set; }
        public decimal? PartRate { get; set; }
        public string? PartHsnCode { get; set; }
        public decimal? PartMRP { get; set; }
        public decimal? Igst { get; set; }
        public decimal? Cgst { get; set; }
        public decimal? Sgst { get; set; }
        public decimal? CgstAmount { get; set; }
        public decimal? SgstAmount { get; set; }
        public decimal? IgstAmount { get; set; }
        public int? IssueType { get; set; }

        public List<LabourCodeDetails> LabourCodeDetailslist { get; set; }

    }

    public class LabourCodeDetails
    {
        public int PartwiseLabourId { get; set; }
        public int LabourId { get; set; }
        public string? LabourCode { get; set; }
        public string? LabourName { get; set; }
        public decimal? LabourRate { get; set; }
        public string? LabourHsnCode { get; set; }
        public int? CityTier { get; set; }
        public decimal? Igst { get; set; }
        public decimal? Cgst { get; set; }
        public decimal? Sgst { get; set; }
    }
    public class JobCardlistDetailsViewModel
    {
        // Define properties for job card details here
        public string Jobtype { get; set; }
        public string Jobsource { get; set; }
        public string serviceHead { get; set; }
        public string serviceType { get; set; }
        public string Complaint { get; set; }
        public string Location { get; set; }
        public string PartyName { get; set; }
        public string PartyMobileNo { get; set; }
        public string PartyState { get; set; }
        public bool? IsMaterialTransfer { get; set; }
        public int? DealerLedgerId { get; set; }
        public int? CustomerLedgerId { get; set; }
        public string? RepairBillStatus { get; set; }
        public JobCardHeaderVM JobCardHeader { get; set; }
        public JobCardBatteryVM JobCardBattery { get; set; }
        public JobCardCustomerVM JobCardCustomer { get; set; }
        public List<JobCardComplaintVM> JobCardComplaint { get; set; }
        public List<PdiChecklistChassiWiseVM> PdiChecklistChassiWise { get; set; }
    }
    public class JobCardPrintVM
    {
        // header
        public string? DealerCode { get; set; }
        public string? DealerName { get; set; }
        public string? Location { get; set; }
        public string? InvoiceNo { get; set; }
        public int? JobNo { get; set; }
        public DateOnly? JobinDate { get; set; }
        public DateOnly? EstdelDate { get; set; }
        public string? EstdelTime { get; set; }
        public int? Vehiclekms { get; set; }
        public int? ManualjobNo { get; set; }
        public string? Supervisor { get; set; }
        public string? Technician { get; set; }
        public string? Observation { get; set; }
        public string? SupervisorComment { get; set; }
        public string? Remarks { get; set; }
        public string? Jobtype { get; set; }
        public string? Jobsource { get; set; }
        public string? ServiceHead { get; set; }
        public string? ServiceType { get; set; }

        // customer (ledger party)
        public string? CustomerName { get; set; }
        public string? CustomerMobile { get; set; }
        public string? CustomerAltMobile { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? Pincode { get; set; }
        public string? State { get; set; }
        public string? GstNo { get; set; }

        // vehicle
        public string? ChassisNo { get; set; }
        public string? RegisterNo { get; set; }
        public string? ModelName { get; set; }
        public string? OemModelName { get; set; }
        public string? Colour { get; set; }
        public DateTime? SaleDate { get; set; }
        public DateTime? InsuranceExpDate { get; set; }

        // battery
        public JobCardBatteryVM? Battery { get; set; }
        public List<JobCardComplaintVM> Complaints { get; set; } = new();
    }
    public class InspectedChassisListVM
    {
        public List<string>? ChassisNo { get; set; } = new();
    }

    public class VehicleSalesChassisSearchVM
    {
        public List<string> ChassisNo { get; set; } = new();
        public List<string> RegNo { get; set; } = new();
        public bool HasMore { get; set; }
    }

    public class IssueTypebasedJobDetails
    {
        public int RepairBillHeaderId { get; set; }
        public int RepairBillDetailsId { get; set; }
        public int? CustomerLedgerId { get; set; }
        public int? MaterialId { get; set; }
        public int? PartItemId { get; set; }
        public int? LabourId { get; set; }
        public int? PartWiseLabourId { get; set; }
        public int JobcardId { get; set; }
        public int? JobNo { get; set; }
        public string? Jobprefix { get; set; }
        public Guid? B2BJobCardId { get; set; }
        public string? JobCardNumber { get; set; }
        public string RecordType { get; set; } = "B2C";
        public string JobType { get; set; }
        public DateOnly? JobInDate { get; set; }
        public string JobLocation { get; set; }
        public string? JobLocationCode { get; set; }
        public string? DealerCode { get; set; }
        public string serviceHead { get; set; }
        public string serviceType { get; set; }
        public string CustomerName { get; set; }
        public string ChassisNo { get; set; }
        public string ModelName { get; set; }
        public string MotorNo { get; set; }
        public int? Vehiclekms { get; set; }
        public string RegistrationNo { get; set; }
        public DateTime? SaleDate { get; set; }
        public DateTime? FailureDate { get; set; }
        public int RepairBillNo { get; set; }
        public DateTime? RepairBillDate { get; set; }
        public decimal PartMRP { get; set; }
        public string? ItemType { get; set; }
        public int? IssueTypeId { get; set; }
        public string? LabourName { get; set; }
        public string? PartLabourName { get; set; }
        public string? PartitemName { get; set; }
        public string? LabourDesc { get; set; }
        public string? PartLabourDesc { get; set; }
        public string? PartitemDesc { get; set; }
        public decimal PartItemQty { get; set; }
        public decimal? PartItemRate { get; set; }
        public decimal? PartLabourQty { get; set; }
        public decimal? LabourQty { get; set; }
        public decimal? LabourRate { get; set; }
        public decimal? PartLabourRate { get; set; }

        public decimal? IgstAmount { get; set; }
        public decimal? RowSubTotal { get; set; }
        public decimal? TotalWithTax { get; set; }
        public string? ClaimType { get; set; }
        public string? DealerObservation { get; set; }

        public string? RootCauseAnalysis { get; set; }

        public List<IssueTypebasedJobDetails> RepairBillDetails { get; set; }
    }

}
