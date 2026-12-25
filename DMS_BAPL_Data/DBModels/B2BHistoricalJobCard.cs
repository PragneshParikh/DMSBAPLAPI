using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DMS_BAPL_Data.DBModels
{
    [Table("B2B_Historical_JobCards", Schema = "dbo")]
    public class B2BHistoricalJobCard
    {
        [Key]
        public Guid Id { get; set; }

        public string JobCardNumber { get; set; } = string.Empty;
        public Guid DealerId { get; set; }
        public Guid VehicleId { get; set; }
        public Guid CustomerId { get; set; }

        public string Status { get; set; } = string.Empty;
        public string ServiceType { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;

        public Guid? CurrentStageId { get; set; }
        public Guid? ServiceAdvisorId { get; set; }
        public Guid? AssignedTechnicianId { get; set; }

        public double OdometerAtCheckIn { get; set; }
        public int? BatteryLevelAtCheckIn { get; set; }

        public DateTime? ExpectedDeliveryAt { get; set; }
        public DateTime? ActualDeliveryAt { get; set; }
        public DateTime? ClosedAt { get; set; }

        public string TrackingToken { get; set; } = string.Empty;
        public string? CustomerConsentNotes { get; set; }
        public string? CheckInSignatureUrl { get; set; }
        public string? ErpJobCardId { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public Guid? CreatedById { get; set; }

        public string? BaplJobType { get; set; }
        public string? BaplServiceLocation { get; set; }
        public string? BaplSupervisorName { get; set; }
        public string? BaplTechnicianName { get; set; }
        public string? BaplManualJobNo { get; set; }
        public int? BaplJobTypeId { get; set; }
        public int? BaplServiceHeadId { get; set; }
        public string? BaplServiceHeadName { get; set; }
        public int? BaplServiceTypeId { get; set; }
        public string? BaplServiceTypeName { get; set; }
        public string? BaplServiceLocationCode { get; set; }
        public int? BaplJobCardHeaderId { get; set; }
        public string? BaplSyncStatus { get; set; }
        public string? BaplSyncError { get; set; }
        public int? BaplJobSourceId { get; set; }
        public string? BaplJobSourceName { get; set; }
        public string? AssignedTechnicianName { get; set; }
        public int? BaplJobNo { get; set; }
        public string? BaplCouponNo { get; set; }
        public string CreatedFrom { get; set; } = string.Empty;
    }
}