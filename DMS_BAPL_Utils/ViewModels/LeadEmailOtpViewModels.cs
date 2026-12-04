using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Utils.ViewModels
{
    public class LeadEmailOtpRequest
    {
        [Range(1, int.MaxValue)]
        public int LeadId { get; set; }

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;
    }

    public class VerifyLeadEmailOtpRequest : LeadEmailOtpRequest
    {
        [Required]
        [RegularExpression(@"^\d{6}$")]
        public string Otp { get; set; } = string.Empty;
    }
}
