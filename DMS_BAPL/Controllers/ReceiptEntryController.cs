using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.EmailService;
using DMS_BAPL_Data.Services.ReceiptEntryService;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReceiptEntryController : ControllerBase
    {
        private static readonly object OtpCacheLock = new();
        private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(10);
        private readonly IReceiptEntryService _receiptEntryService;
        private readonly IEmailService _emailService;
        private readonly IMemoryCache _cache;
        private readonly ILogger<ReceiptEntryController> _logger;

        public ReceiptEntryController(
            IReceiptEntryService receiptEntryService,
            IEmailService emailService,
            IMemoryCache cache,
            ILogger<ReceiptEntryController> logger)
        {
            _receiptEntryService = receiptEntryService;
            _emailService = emailService;
            _cache = cache;
            _logger = logger;
        }

        /// <summary>
        /// Retreives the next receipt no sequence
        /// </summary>
        /// <returns>Next receipt No</returns>
        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpGet("getNextReceiptNo")]
        public async Task<IActionResult> GetNextReceiptNo()
        {
            try
            {
                var receiptNo = await _receiptEntryService.GenerateNextReceiptNoAsync();
                return Ok(receiptNo);

            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpGet("getReceiptEntryList")]
        public async Task<IActionResult> GetReceiptEntryListAsync([FromQuery] ReceiptFilterViewModel filter)
        {
            try
            {
                var result = await _receiptEntryService.GetReceiptEntryListAsync(filter);
                return Ok(result);
            }

            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }

        }

        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpGet("ledgerList")]
        public async Task<IActionResult> GetLedgerMasterDetailsByTypeAsync(string ledgerType)
        {
            try
            {
                var result = await _receiptEntryService.GetLedgerMasterDetailsByTypeAsync(ledgerType);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpPost("addReceiptEntry")]
        public async Task<IActionResult> AddReceiptEntryAsync(ReceiptEntryViewModel receiptEntry)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                string dealer = GetUserInfoFromToken.GetDealerCode(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return BadRequest(StringConstants.UserUnauthorized);

                if (string.Equals(receiptEntry.SaleType, "Against Lead", StringComparison.OrdinalIgnoreCase))
                {
                    if (receiptEntry.LeadId is null || string.IsNullOrWhiteSpace(receiptEntry.LeadEmail))
                        return BadRequest(new { message = "A lead email must be verified before saving this receipt." });

                    var verifiedKey = VerifiedEmailCacheKey(userId, receiptEntry.LeadId.Value, receiptEntry.LeadEmail);
                    if (!_cache.TryGetValue(verifiedKey, out bool isVerified) || !isVerified)
                        return BadRequest(new { message = "Verify the lead email before saving this receipt." });
                }

                var result = await _receiptEntryService.AddReceiptEntryAsync(receiptEntry,userId,dealer);
                if (result != null)
                {
                    if (receiptEntry.LeadId is not null && !string.IsNullOrWhiteSpace(receiptEntry.LeadEmail))
                        _cache.Remove(VerifiedEmailCacheKey(userId, receiptEntry.LeadId.Value, receiptEntry.LeadEmail));
                    return Ok(true);
                }

                return BadRequest(false);

            }

            catch (Exception ex)
            {

                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [HttpPost("sendLeadEmailOtp")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
        public async Task<IActionResult> SendLeadEmailOtp([FromBody] LeadEmailOtpRequest request)
        {
            var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { message = "User not authorized." });

            var email = NormalizeEmail(request.Email);
            var challengeKey = OtpCacheKey(userId, request.LeadId, email);
            var cooldownKey = $"receipt-lead-otp-cooldown:{userId}:{email}";
            var rateKey = $"receipt-lead-otp-rate:{userId}:{email}";
            lock (OtpCacheLock)
            {
                if (_cache.TryGetValue(cooldownKey, out _))
                    return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Wait one minute before requesting another code." });

                var sentCount = _cache.Get<int>(rateKey);
                if (sentCount >= 3)
                    return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many verification codes requested. Try again in an hour." });

                _cache.Set(cooldownKey, true, TimeSpan.FromMinutes(1));
                _cache.Set(rateKey, sentCount + 1, TimeSpan.FromHours(1));
                _cache.Remove(challengeKey);
                _cache.Remove(VerifiedEmailCacheKey(userId, request.LeadId, email));
            }

            var otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var expiresAt = DateTimeOffset.UtcNow.Add(OtpLifetime);
            var challenge = new LeadEmailOtpChallenge(HashOtp(userId, request.LeadId, email, otp), 0, expiresAt);
            var safeEmail = WebUtility.HtmlEncode(email);

            try
            {
                await _emailService.SendEmailAsync(
                    email,
                    "BGauss DMS lead email verification",
                    $"<p>Your BGauss DMS verification code is <strong>{otp}</strong>.</p>" +
                    $"<p>This code is valid for 10 minutes and was requested for {safeEmail}.</p>");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send receipt lead email verification code.");
                _cache.Remove(cooldownKey);
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Unable to send the verification code." });
            }

            _cache.Set(challengeKey, challenge, new MemoryCacheEntryOptions { AbsoluteExpiration = expiresAt });
            return Ok(new { message = "Verification code sent." });
        }

        [HttpPost("verifyLeadEmailOtp")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
        public IActionResult VerifyLeadEmailOtp([FromBody] VerifyLeadEmailOtpRequest request)
        {
            var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { message = "User not authorized." });

            var email = NormalizeEmail(request.Email);
            var challengeKey = OtpCacheKey(userId, request.LeadId, email);
            lock (OtpCacheLock)
            {
                if (!_cache.TryGetValue(challengeKey, out LeadEmailOtpChallenge? challenge) ||
                    challenge is null || challenge.ExpiresAt <= DateTimeOffset.UtcNow)
                {
                    _cache.Remove(challengeKey);
                    return BadRequest(new { message = "The code is invalid or expired. Request a new one." });
                }

                if (challenge.Attempts >= 5)
                {
                    _cache.Remove(challengeKey);
                    return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many incorrect codes. Request a new one." });
                }

                var submittedHash = HashOtp(userId, request.LeadId, email, request.Otp);
                if (!CryptographicOperations.FixedTimeEquals(challenge.CodeHash, submittedHash))
                {
                    challenge.Attempts++;
                    if (challenge.Attempts >= 5)
                    {
                        _cache.Remove(challengeKey);
                        return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many incorrect codes. Request a new one." });
                    }

                    _cache.Set(challengeKey, challenge, new MemoryCacheEntryOptions { AbsoluteExpiration = challenge.ExpiresAt });
                    return BadRequest(new { message = "The verification code is incorrect." });
                }

                _cache.Remove(challengeKey);
                _cache.Set(VerifiedEmailCacheKey(userId, request.LeadId, email), true, TimeSpan.FromMinutes(30));
            }

            return Ok(new { verified = true });
        }


        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpPut("editReceiptEntry")]

        public async Task<IActionResult?> UpdateReceiptEntryAsync(int id, ReceiptEntryViewModel receiptEntry)
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                var result = await _receiptEntryService.UpdateReceiptEntryAsync(id, receiptEntry, userId);
                if (result!=null)
                    return Ok(true);

                return BadRequest(false);

            }
            catch (Exception ex)
            {

                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
                ;
            }

        }

        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpGet("receiptById")]

        public async Task<IActionResult> GetReceiptByIdAsync(int id)
        {
            try
            {
                var result = await _receiptEntryService.GetReceiptByIdAsync(id);
                return Ok(result);  
            }
            catch (Exception ex)
            {

                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [HttpGet("checkReceiptExist")]
        public async Task<IActionResult> GetLMSLeadByMoborBookingId(string? mobileNo, string? bookingId,string? recType,string? dealerCode)
        {
            try
            {
                var item = await _receiptEntryService.CheckReceiptExist(mobileNo, bookingId,recType,dealerCode);
                return Ok(item);
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }


        [HttpGet("download")]
        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> downloadExcel()
        {
            try
            {

                var file = await _receiptEntryService.downloadReceiptExcel();

                return File(
                    file,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "ReceiptEntry.xlsx"
                );
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [ProducesResponseType(typeof(IEnumerable<RoleWiseMenuRight>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [HttpGet("getAllReceiptList")]
        public async Task<IActionResult> GetReceiptEntryListAsyncWithSearch(string? dealerCode,string? searchTerm, DateOnly? fromDate, DateOnly? toDate)
        {
            try
            {
                var result = await _receiptEntryService.GetReceiptEntryListAsyncWithSearch(dealerCode, searchTerm,fromDate, toDate);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

        private static string OtpCacheKey(string userId, int leadId, string email) =>
            $"receipt-lead-otp:{userId}:{leadId}:{email}";

        private static string VerifiedEmailCacheKey(string userId, int leadId, string email) =>
            $"receipt-lead-email-verified:{userId}:{leadId}:{NormalizeEmail(email)}";

        private static byte[] HashOtp(string userId, int leadId, string email, string otp) =>
            SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}|{leadId}|{email}|{otp}"));

        private sealed class LeadEmailOtpChallenge(byte[] codeHash, int attempts, DateTimeOffset expiresAt)
        {
            public byte[] CodeHash { get; } = codeHash;
            public int Attempts { get; set; } = attempts;
            public DateTimeOffset ExpiresAt { get; } = expiresAt;
        }
    }
}
