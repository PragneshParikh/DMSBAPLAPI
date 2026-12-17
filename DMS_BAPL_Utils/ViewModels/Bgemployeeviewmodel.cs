using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Utils.ViewModels
{
    public class BgEmployeeViewModel
    {
        public int Id { get; set; }
        public string? EmployeeCode { get; set; }
        public string? TsmCode { get; set; }
        public string? AreaOfficeId { get; set; }
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string? Gender { get; set; }
        public string? Mobile { get; set; }
        public int? State { get; set; }
        public int? City { get; set; }
        public string? Pincode { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public DateTime? DateOfJoin { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public string? ReportingTo { get; set; }
        public bool IsActive { get; set; }
        public int? Department { get; set; }
        [Required]
        public int? DesignationId { get; set; }
        [StringLength(30)]
        public string? PayrollCode { get; set; }
        public DateTime? DateOfAnniversary { get; set; }
        [StringLength(20)]
        public string? PANNo { get; set; }
        [StringLength(100)]
        public string? Qualification { get; set; }
        [StringLength(15)]
        public string? LedgerCode { get; set; }
        [Range(0, int.MaxValue)]
        public int MethodOfPayment { get; set; }
        [StringLength(70)]
        public string? BankName { get; set; }
        [StringLength(30)]
        public string? IFSCCode { get; set; }
        [StringLength(30)]
        public string? MICRCode { get; set; }
        [StringLength(30)]
        public string? AccountNo { get; set; }
        [RegularExpression("^[YN]$")]
        public string? LoginRequired { get; set; }
        public DateTime? DateOfExit { get; set; }
        [StringLength(30)]
        public string? BaseLocation { get; set; }
        [StringLength(20)]
        public string? ZoneCode { get; set; }
        public int? ProfileId { get; set; }
        public string? EmailId { get; set; }
        public string? Email { get; set; }
        public string? Password { get; set; }
        public string? MappedZones { get; set; }
        public string? MappedZoneIds { get; set; }
        public string? MappedZoneMasterIds { get; set; }
        public string? MappedEmployeeIds { get; set; }
        public string? MappedEmployees { get; set; }
        public string? ProfileImage { get; set; }
        public string? DealerCode { get; set; }
        public string? LocationCode { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? Address1 { get; set; }
        public string? Address2 { get; set; }
        public bool IsAccepted { get; set; }
        public int? ActingManagerEmployeeId { get; set; }
        public DateTimeOffset? ActingManagerEffectiveFrom { get; set; }
        public DateTimeOffset? ActingManagerEffectiveUntil { get; set; }

        // ---- Role / Department selection ----------------------
        public List<string> SelectedDepartments { get; set; } = new();
        public List<string> Roles { get; set; } = new();
        public List<RoleMappingDto> RoleMappings { get; set; } = new();
    }

    public class RoleMappingDto
    {
        public string Category { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;

        public string? RoleId { get; set; }
    }

    public sealed record ActingManagerViewDto(
        int EmployeeId,
        int DelegateEmployeeId,
        string? DelegateName,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveUntil);
}