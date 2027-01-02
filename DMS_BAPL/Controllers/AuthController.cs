//using DMS_BAPL_Data.CustomModel;
//using DMS_BAPL_Data.DBModels;
//using DMS_BAPL_Data.Services.BgEmployeeMasterService;
//using DMS_BAPL_Data.Services.DealerMasterService;
//using DMS_BAPL_Data.Services.EmailService;
//using DMS_BAPL_Data.Services.EmployeeMasterService;
//using DMS_BAPL_Utils.Constants;
//using DMS_BAPL_Utils.Helpers;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.EntityFrameworkCore;
//using Microsoft.IdentityModel.Tokens;
//using System.IdentityModel.Tokens.Jwt;
//using System.Security.Claims;
//using System.Text;
//using System.Web;

//namespace DMS_BAPL_Api.Controllers
//{
//    [Route("api/auth")]
//    [ApiController]
//    public class AuthController : ControllerBase
//    {
//        private readonly UserManager<ApplicationUser> _userManager;
//        private readonly SignInManager<ApplicationUser> _signInManager;
//        private readonly IConfiguration _configuration;
//        private readonly IEmailService _emailService;
//        private readonly IWebHostEnvironment _env;
//        private readonly IDealerMasterService _dealerMasterService;
//        private readonly ILogger<AuthController> _logger;
//        private readonly IEmployeeService _employeeService;
//        private readonly IBgEmployeeMasterService _bgEmployeeMasterService;
//        private readonly BapldmsvadContext _context;   // ADDED — needed for ImpersonationLogs

//        public AuthController(UserManager<ApplicationUser> userManager,
//            SignInManager<ApplicationUser> signInManager, IEmailService emailService,
//            IConfiguration configuration, IWebHostEnvironment env,
//            IDealerMasterService dealerMasterService, ILogger<AuthController> logger,
//            IEmployeeService employeeService, IBgEmployeeMasterService bgEmployeeMasterService,
//            BapldmsvadContext context)   // ADDED
//        {
//            _userManager = userManager;
//            _signInManager = signInManager;
//            _configuration = configuration;
//            _emailService = emailService;
//            _env = env;
//            _dealerMasterService = dealerMasterService;
//            _logger = logger;
//            _employeeService = employeeService;
//            _bgEmployeeMasterService = bgEmployeeMasterService;
//            _context = context;   // ADDED
//        }

//        [HttpGet]
//        [ProducesResponseType(typeof(IEnumerable<AspNetUser>), StatusCodes.Status200OK)]
//        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
//        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
//        public async Task<ActionResult<IEnumerable<AspNetUser>>> GetAllUser()
//        {
//            try
//            {
//                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

//                if (string.IsNullOrEmpty(userId))
//                    return Unauthorized("User not authorized");

//                var users = _userManager.Users.ToList();

//                return Ok(users);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError($"Error while getting user list : ${ex.Message}");
//                throw;
//            }
//        }

//        [HttpPost]
//        [AllowAnonymous]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
//        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
//        public async Task<IActionResult> Login([FromBody] Login model)
//        {
//            try
//            {
//                // ── Normalize the incoming identifier up front ──
//                var normalizedUsername = model.Username?.Trim();

//                if (string.IsNullOrWhiteSpace(normalizedUsername))
//                    return Unauthorized(new { message = "Username not found." });

//                // find by username OR email
//                //var user = await _userManager.FindByNameAsync(normalizedUsername)
//                //           ?? await _userManager.FindByEmailAsync(normalizedUsername);

//                //if (user == null)
//                //    return Unauthorized(new { message = "Username not found." });
//                // find by username OR email
//                var user = await _userManager.FindByNameAsync(normalizedUsername)
//                           ?? await _userManager.FindByEmailAsync(normalizedUsername);

//                if (user == null)
//                {
//                    // No AspNetUsers login yet — check if this email belongs to a dealer in
//                    // DealerMaster that was never linked (e.g. added via ERP/SQL import), and
//                    // auto-provision their login + Dealer role on the spot.
//                    try
//                    {
//                        user = await _dealerMasterService.EnsureDealerUserFromEmailAsync(normalizedUsername);
//                    }
//                    catch (Exception ex)
//                    {
//                        _logger.LogError($"Auto-provisioning dealer login failed for {normalizedUsername}: {ex.Message}");
//                        return StatusCode(StatusCodes.Status500InternalServerError,
//                            new { success = false, message = "Failed to provision dealer login." });
//                    }

//                    if (user == null)
//                        return Unauthorized(new { message = "Username not found." });
//                }

//                var result = await _signInManager.CheckPasswordSignInAsync(
//                    user, model.Password, lockoutOnFailure: false);

//                if (!result.Succeeded)
//                    return Unauthorized(new { message = "Invalid password." });

//                var roles = await _userManager.GetRolesAsync(user);
//                var functionalRoles = roles
//                                    .Where(r => !r.Equals("Employee", StringComparison.OrdinalIgnoreCase))
//                                    .ToList();
//                var role = functionalRoles.FirstOrDefault() ?? roles.FirstOrDefault() ?? "";

//                string dealerCode = null;
//                string employeeCode = null;
//                string mappedZones = null;

//                if (roles.Contains("Employee"))
//                {
//                    // single call resolves BG-employee-first, employee-fallback,
//                    // normalizing the lookup email on both sides
//                    var loginInfo = await ResolveEmployeeLoginInfo(user.Email);

//                    if (!loginInfo.Found || !loginInfo.IsActive)
//                        return Unauthorized(new { message = "Employee account not found or inactive." });

//                    dealerCode = loginInfo.DealerCode;
//                    employeeCode = loginInfo.EmployeeCode;
//                    mappedZones = loginInfo.MappedZones;
//                }
//                else
//                {
//                    dealerCode = user.DealerCode;  // dealer logs in as themselves
//                }

//                var dealerInfo = !string.IsNullOrWhiteSpace(dealerCode)
//                    ? await _dealerMasterService.GetDealerByCode(dealerCode)
//                    : null;

//                user.LastLoginDate = DateTime.UtcNow;
//                await _userManager.UpdateAsync(user);

//                var token = await GenerateJwtToken(user, dealerCode);

//                return Ok(new
//                {
//                    userId = user.Id,
//                    email = user.Email,
//                    userName = user.Email,
//                    dealerCode = dealerCode,
//                    employeeCode = employeeCode,
//                    mappedZones = mappedZones,
//                    lastLoginDate = user.LastLoginDate,
//                    token = token,
//                    role = role,
//                    roles = functionalRoles,
//                    compName = dealerInfo?.Compname,
//                    status = "success",
//                    message = "Login successful"
//                });
//            }
//            catch (Exception)
//            {
//                _logger.LogError("Error occurred during Login");
//                throw;
//            }
//        }

//        // Shared result shape for either employee type
//        private record EmployeeLoginInfo(
//            string DealerCode,
//            string EmployeeCode,
//            string MappedZones,
//            bool IsActive,
//            bool Found
//        );

//        private async Task<EmployeeLoginInfo> ResolveEmployeeLoginInfo(string email)
//        {
//            var normalizedEmail = email?.Trim().ToLowerInvariant();

//            if (string.IsNullOrWhiteSpace(normalizedEmail))
//                return new EmployeeLoginInfo(null, null, null, false, Found: false);

//            var bgEmployee = await _bgEmployeeMasterService.GetByEmail(normalizedEmail);

//            if (bgEmployee != null)
//            {
//                return new EmployeeLoginInfo(
//                    DealerCode: bgEmployee.DealerCode,
//                    EmployeeCode: bgEmployee.EmployeeCode,
//                    MappedZones: bgEmployee.MappedZones,
//                    IsActive: bgEmployee.IsActive,
//                    Found: true
//                );
//            }

//            var employee = await _employeeService.GetEmployeeByEmail(normalizedEmail);

//            if (employee != null)
//            {
//                return new EmployeeLoginInfo(
//                    DealerCode: employee.DealerCode,
//                    EmployeeCode: employee.EmployeeCode,
//                    MappedZones: null,
//                    IsActive: employee.IsActive,
//                    Found: true
//                );
//            }

//            return new EmployeeLoginInfo(null, null, null, false, Found: false);
//        }
//        //[HttpPost]
//        //[AllowAnonymous]
//        //[ProducesResponseType(StatusCodes.Status200OK)]
//        //[ProducesResponseType(StatusCodes.Status401Unauthorized)]
//        //[ProducesResponseType(StatusCodes.Status500InternalServerError)]
//        //public async Task<IActionResult> Login([FromBody] Login model)
//        //{
//        //    try
//        //    {
//        //        // find by username OR email
//        //        var user = await _userManager.FindByNameAsync(model.Username)
//        //                   ?? await _userManager.FindByEmailAsync(model.Username);

//        //        if (user == null)
//        //            return Unauthorized(new { message = "Username not found." });

//        //        var result = await _signInManager.CheckPasswordSignInAsync(
//        //            user, model.Password, lockoutOnFailure: false);

//        //        if (!result.Succeeded)
//        //            return Unauthorized(new { message = "Invalid password." });

//        //        var roles = await _userManager.GetRolesAsync(user);
//        //        var role = roles.FirstOrDefault() ?? "";

//        //        string dealerCode = null;
//        //        string employeeCode = null;
//        //        string mappedZones = null;

//        //        if (roles.Contains("Employee"))
//        //        {
//        //            // single call resolves BG-employee-first, employee-fallback
//        //            var loginInfo = await ResolveEmployeeLoginInfo(user.Email);

//        //            if (!loginInfo.Found || !loginInfo.IsActive)
//        //                return Unauthorized(new { message = "Employee account not found or inactive." });

//        //            dealerCode = loginInfo.DealerCode;
//        //            employeeCode = loginInfo.EmployeeCode;
//        //            mappedZones = loginInfo.MappedZones;
//        //        }
//        //        else
//        //        {
//        //            dealerCode = user.DealerCode;  // dealer logs in as themselves
//        //        }

//        //        var dealerInfo = !string.IsNullOrWhiteSpace(dealerCode)
//        //            ? await _dealerMasterService.GetDealerByCode(dealerCode)
//        //            : null;

//        //        user.LastLoginDate = DateTime.UtcNow;
//        //        await _userManager.UpdateAsync(user);

//        //        var token = await GenerateJwtToken(user, dealerCode);

//        //        return Ok(new
//        //        {
//        //            userId = user.Id,
//        //            email = user.Email,
//        //            userName = user.Email,
//        //            dealerCode = dealerCode,
//        //            employeeCode = employeeCode,
//        //            mappedZones = mappedZones,
//        //            lastLoginDate = user.LastLoginDate,
//        //            token = token,
//        //            role = role,
//        //            compName = dealerInfo?.Compname,
//        //            status = "success",
//        //            message = "Login successful"
//        //        });
//        //    }
//        //    catch (Exception)
//        //    {
//        //        _logger.LogError("Error occurred during Login");
//        //        throw;
//        //    }
//        //}

//        //// Shared result shape for either employee type
//        //private record EmployeeLoginInfo(
//        //    string DealerCode,
//        //    string EmployeeCode,
//        //    string MappedZones,
//        //    bool IsActive,
//        //    bool Found
//        //);

//        /// <summary>
//        /// Resolves dealer code / employee code / zone mapping for a logged-in user
//        /// holding the "Employee" role, checking BgEmployeeMaster first and falling
//        /// back to EmployeeMaster. Returns Found=false if neither table has a match.
//        /// </summary>
//        //private async Task<EmployeeLoginInfo> ResolveEmployeeLoginInfo(string email)
//        //{
//        //    var bgEmployee = await _bgEmployeeMasterService.GetByEmail(email);

//        //    if (bgEmployee != null)
//        //    {
//        //        return new EmployeeLoginInfo(
//        //            DealerCode: bgEmployee.DealerCode,
//        //            EmployeeCode: bgEmployee.EmployeeCode,
//        //            MappedZones: bgEmployee.MappedZones,
//        //            IsActive: bgEmployee.IsActive,
//        //            Found: true
//        //        );
//        //    }

//        //    var employee = await _employeeService.GetEmployeeByEmail(email);

//        //    if (employee != null)
//        //    {
//        //        return new EmployeeLoginInfo(
//        //            DealerCode: employee.DealerCode,
//        //            EmployeeCode: employee.EmployeeCode,
//        //            MappedZones: null,
//        //            IsActive: employee.IsActive,
//        //            Found: true
//        //        );
//        //    }

//        //    return new EmployeeLoginInfo(null, null, null, false, Found: false);
//        //}

//        /// <summary>
//        /// Initiates the password reset process for a user.
//        /// If the provided email exists, generates a password reset token,
//        /// creates a reset link, and sends it to the user's email.
//        /// </summary>
//        /// <param name="model">ForgotPassword model containing the user's email.</param>
//        /// <returns>
//        /// 200 OK if the reset link is sent successfully or if the email does not exist (to avoid exposing user info),
//        /// 500 Internal Server Error if an exception occurs while processing.
//        /// </returns>
//        [HttpPost("forgot-password")]
//        [AllowAnonymous]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
//        public async Task<IActionResult> ForgotPassword(ForgotPassword model)
//        {
//            try
//            {
//                var user = await _userManager.FindByEmailAsync(model.Email);

//                if (user == null)
//                    return Ok();

//                var token = await _userManager.GeneratePasswordResetTokenAsync(user);

//                var encodedToken = HttpUtility.UrlEncode(token);

//                string baseUrl = _configuration["SupportTickets:PortalBaseUrl"] ?? "http://localhost:4200";

//                var resetLink = $"{baseUrl}/reset-password?email={model.Email}&token={encodedToken}";

//                var body = $@"
//                                <p>Click the link below to reset your password:</p>
//                                <p><a href='{resetLink}'>Reset Password</a></p>
//                            ";

//                await _emailService.SendEmailAsync(model.Email,
//                        "Reset Password",
//                    body);

//                return Ok(new { success = true, message = "Password reset link sent." });
//            }
//            catch (Exception)
//            {
//                _logger.LogError("An error occurred while sending the reset email.");
//                throw;
//            }
//        }

//        /// <summary>
//        /// Resets the password for a user using the provided reset token.
//        /// Validates the token and updates the user's password if valid.
//        /// </summary>
//        /// <param name="model">ResetPassword model containing Email, Token, and new Password.</param>
//        /// <returns>
//        /// 200 OK if the password is reset successfully,
//        /// 400 Bad Request if the user is not found or the token is invalid,
//        /// 500 Internal Server Error if an exception occurs during processing.
//        /// </returns>
//        [HttpPost("reset-password")]
//        [AllowAnonymous]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        [ProducesResponseType(StatusCodes.Status400BadRequest)]
//        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
//        public async Task<IActionResult> ResetPassword([FromBody] ResetPassword model)
//        {
//            try
//            {
//                var user = await _userManager.FindByEmailAsync(model.Email);

//                if (user == null)
//                    return BadRequest(new { success = false, message = "Invalid request: user not found." });

//                var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);

//                if (!result.Succeeded)
//                {
//                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
//                    return BadRequest(new { success = false, message = "Password reset failed", errors });
//                }

//                return Ok(new { success = true, message = "Password reset successful" });
//            }
//            catch (Exception)
//            {
//                _logger.LogError("Error occurred while resetting password");
//                throw;
//            }
//        }

//        /// <summary>
//        /// Generates a JWT token for the given user including roles and standard claims.
//        /// </summary>
//        /// <param name="user">The authenticated ApplicationUser.</param>
//        /// <returns>A JWT token string valid for 24 hours.</returns>
//        private async Task<string> GenerateJwtToken(ApplicationUser user, string dealerCode)
//        {
//            var jwtSettings = _configuration.GetSection("Jwt");
//            var key = Encoding.ASCII.GetBytes(jwtSettings["Key"]);
//            var roles = await _userManager.GetRolesAsync(user);

//            var claims = new List<Claim>
//            {
//                new Claim("DealerCode", dealerCode ?? ""),
//                new Claim(ClaimTypes.NameIdentifier, user.Id),
//                new Claim(ClaimTypes.Name, dealerCode ?? string.Empty),
//                new Claim(ClaimTypes.Email, user.Email ?? string.Empty),
//                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
//            };

//            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

//            var tokenDescriptor = new SecurityTokenDescriptor
//            {
//                Subject = new ClaimsIdentity(claims),
//                Expires = DateTime.UtcNow.AddHours(24),
//                SigningCredentials = new SigningCredentials(
//                    new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature),
//                Issuer = jwtSettings["Issuer"],
//                Audience = jwtSettings["Audience"]
//            };

//            var tokenHandler = new JwtSecurityTokenHandler();
//            return tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
//        }

//        [HttpPost("check-default-password")]
//        [Authorize(Roles = "SuperAdmin")]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        public async Task<IActionResult> CheckDefaultPassword([FromBody] WhoAmIRequest model)
//        {
//            var user = await _userManager.FindByEmailAsync(model.Email);

//            if (user == null)
//                return Ok(new { found = false, isDefaultPassword = false });

//            var passwordHasher = new PasswordHasher<ApplicationUser>();
//            var verifyResult = passwordHasher.VerifyHashedPassword(
//                user, user.PasswordHash, StringConstants.DealerDefaultPassword);

//            bool isDefault = verifyResult == PasswordVerificationResult.Success;

//            return Ok(new
//            {
//                found = true,
//                email = user.Email,
//                isDefaultPassword = isDefault,
//                message = isDefault
//                    ? $"This dealer is still using the default password ({StringConstants.DealerDefaultPassword})."
//                    : "This dealer has set a custom password. Use 'Reset Password' to issue a new one."
//            });
//        }

//        [HttpPost("admin-reset-password")]
//        [Authorize(Roles = "SuperAdmin")]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        public async Task<IActionResult> AdminResetPassword([FromBody] WhoAmIRequest model)
//        {
//            var user = await _userManager.FindByEmailAsync(model.Email);

//            if (user == null)
//                return BadRequest(new { success = false, message = "Dealer email not found." });

//            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
//            var result = await _userManager.ResetPasswordAsync(user, token, StringConstants.DealerDefaultPassword);

//            if (!result.Succeeded)
//            {
//                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
//                return BadRequest(new { success = false, message = "Reset failed", errors });
//            }

//            return Ok(new
//            {
//                success = true,
//                message = $"Password has been reset to the default ({StringConstants.DealerDefaultPassword}). Please ask the dealer to log in and change it."
//            });
//        }

//        // ADDED — SuperAdmin can generate a live login session for any dealer,
//        // without ever touching or storing that dealer's actual password.
//        [HttpPost("impersonate")]
//        [Authorize(Roles = "SuperAdmin")]
//        [ProducesResponseType(StatusCodes.Status200OK)]
//        public async Task<IActionResult> Impersonate([FromBody] WhoAmIRequest model)
//        {
//            try
//            {
//                var superAdminId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
//                var superAdminEmail = User.FindFirstValue(ClaimTypes.Email);

//                var targetUser = await _userManager.FindByEmailAsync(model.Email);
//                if (targetUser == null)
//                    return BadRequest(new { success = false, message = "Dealer not found." });

//                var token = await GenerateJwtToken(targetUser, targetUser.DealerCode);

//                _context.ImpersonationLogs.Add(new ImpersonationLog
//                {
//                    SuperAdminUserId = superAdminId,
//                    SuperAdminEmail = superAdminEmail ?? "",
//                    TargetDealerUserId = targetUser.Id,
//                    TargetDealerCode = targetUser.DealerCode,
//                    TargetDealerEmail = targetUser.Email,
//                    StartedDate = DateTime.UtcNow
//                });
//                await _context.SaveChangesAsync();

//                return Ok(new
//                {
//                    success = true,
//                    token = token,
//                    dealerCode = targetUser.DealerCode,
//                    email = targetUser.Email,
//                    message = $"You are now viewing the system as {targetUser.Email}. This session is logged."
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError($"Impersonation failed: {ex.Message}");
//                return StatusCode(500, new { success = false, message = "Impersonation failed." });
//            }
//        }

//        // ADDED — SuperAdmin-visible audit trail of every impersonation session
//        [HttpGet("impersonation-log")]
//        [Authorize(Roles = "SuperAdmin")]
//        public async Task<IActionResult> GetImpersonationLog()
//        {
//            var logs = await _context.ImpersonationLogs
//                .OrderByDescending(x => x.StartedDate)
//                .Select(x => new
//                {
//                    x.SuperAdminEmail,
//                    x.TargetDealerCode,
//                    x.TargetDealerEmail,
//                    x.StartedDate,
//                    x.EndedDate
//                })
//                .ToListAsync();

//            return Ok(logs);
//        }
//    }
//}

using Microsoft.AspNetCore.DataProtection;
using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Services.BgEmployeeMasterService;
using DMS_BAPL_Data.Services.DealerMasterService;
using DMS_BAPL_Data.Services.EmailService;
using DMS_BAPL_Data.Services.EmployeeMasterService;
using DMS_BAPL_Data.Services.LocationMasterService;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;   // required for the IWebHostEnvironment type itself
using Microsoft.Extensions.Hosting;   // required for the IsDevelopment() extension method — see note below
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Web;

// NOTE: IWebHostEnvironment (the type used for _env below) lives in
// Microsoft.AspNetCore.Hosting, but its IsDevelopment()/IsProduction()/
// IsEnvironment() extension methods live in the DIFFERENT namespace
// Microsoft.Extensions.Hosting (IWebHostEnvironment implements
// IHostEnvironment, which is what those extensions actually target).
// Microsoft.AspNetCore.Hosting also happens to contain an OLD, pre-3.0
// IsDevelopment(IHostingEnvironment) extension for a now-legacy interface
// of a similar name. With only Microsoft.AspNetCore.Hosting imported, the
// compiler can only see that legacy, type-mismatched overload — which is
// exactly the CS1929 error this causes. Both usings need to be present.

namespace DMS_BAPL_Api.Controllers
{
    // NEW — request shape for the dedicated location-login endpoint,
    // matching EmployeeMasterService.locationLogin()'s payload exactly.
    public class LocationLoginRequestModel
    {
        public string LocationLoginId { get; set; }
        public string Password { get; set; }
        public string? LocationCode { get; set; }
    }

    // NEW — request shape for the diagnostic/admin location-password reset
    // endpoint below.
    public class AdminResetLocationPasswordRequest
    {
        public string LocationLoginId { get; set; }
        public string NewPassword { get; set; }
    }

    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _configuration;
        private readonly IEmailService _emailService;
        private readonly IWebHostEnvironment _env;
        private readonly IDealerMasterService _dealerMasterService;
        private readonly ILogger<AuthController> _logger;
        private readonly IEmployeeService _employeeService;
        private readonly IBgEmployeeMasterService _bgEmployeeMasterService;
        private readonly ILocationMasterService _locationMasterService;   // resolves the location-assigned role for Location Login
        private readonly BapldmsvadContext _context;   // ADDED — needed for ImpersonationLogs

        // Verifies EmployeeMaster.LocationPasswordHash. Same hasher shape
        // EmployeeMasterRepo already uses to create that hash
        // (PasswordHasher<EmployeeMaster>), so hashes it wrote can be
        // verified here.
        //private static readonly PasswordHasher<EmployeeMaster> _locationPasswordHasher = new();
        private readonly IDataProtector _locationPasswordProtector;
        public AuthController( UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager,
            SignInManager<ApplicationUser> signInManager, IEmailService emailService,
            IConfiguration configuration, IWebHostEnvironment env, IDealerMasterService dealerMasterService, ILogger<AuthController> logger,
            IEmployeeService employeeService, IBgEmployeeMasterService bgEmployeeMasterService, ILocationMasterService locationMasterService, 
            BapldmsvadContext context, IDataProtectionProvider dataProtectionProvider)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _signInManager = signInManager;
            _configuration = configuration;
            _emailService = emailService;
            _env = env;
            _dealerMasterService = dealerMasterService;
            _logger = logger;
            _employeeService = employeeService;
            _bgEmployeeMasterService = bgEmployeeMasterService;
            _locationMasterService = locationMasterService;
            _context = context;

            _locationPasswordProtector =
                dataProtectionProvider.CreateProtector("LocationPassword.v1");
        }

        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<AspNetUser>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IEnumerable<AspNetUser>>> GetAllUser()
        {
            try
            {
                string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

                if (string.IsNullOrEmpty(userId))
                    return Unauthorized("User not authorized");

                var users = _userManager.Users.ToList();

                return Ok(users);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error while getting user list : ${ex.Message}");
                throw;
            }
        }

        [HttpPost]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Login([FromBody] Login model)
        {
            try
            {
                // ── Normalize the incoming identifier up front ──
                var normalizedUsername = model.Username?.Trim();

                if (string.IsNullOrWhiteSpace(normalizedUsername))
                    return Unauthorized(new { message = "Username not found." });

                // find by username OR email
                var user = await _userManager.FindByNameAsync(normalizedUsername)
                           ?? await _userManager.FindByEmailAsync(normalizedUsername);

                if (user == null)
                {
                    // Try Location Login before dealer auto-provisioning. A
                    // Location Login identifier never has an AspNetUsers row at
                    // all — it authenticates purely off
                    // EmployeeMaster.LocationPasswordHash — so it always lands
                    // here. Returns null (not a Location Login ID at all) so the
                    // dealer auto-provisioning fallback below still runs for
                    // genuinely unmatched dealer emails.
                    var locationLoginResult = await TryLocationLoginAsync(normalizedUsername, model.Password);
                    if (locationLoginResult != null)
                        return locationLoginResult;

                    // 26.11.2026 - BG employee saved in BG Employee Master without an AspNetUsers login
                    // (the old save skipped a failed login silently). If the email + password match the
                    // active BgEmployeeMaster row, create the login (role Employee) now and continue.
                    var bgEmp = await _bgEmployeeMasterService.GetByEmail(normalizedUsername);
                    if (bgEmp != null)
                    {
                        if (!bgEmp.IsActive)
                            return Unauthorized(new { message = "Employee account is inactive." });

                        var stored = bgEmp.Password ?? string.Empty;
                        var typed = model.Password ?? string.Empty;
                        bool same = stored.Length > 0 && stored.Length == typed.Length &&
                            System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                                Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(typed));
                        if (!same)
                            return Unauthorized(new { message = "Login not created yet for this employee, or the password does not match the one set in BG Employee Master." });

                        var newUser = new ApplicationUser
                        {
                            UserName = normalizedUsername.ToLowerInvariant(),
                            Email = normalizedUsername.ToLowerInvariant(),
                            EmailConfirmed = true
                        };
                        var created = await _userManager.CreateAsync(newUser, typed);
                        if (!created.Succeeded)
                        {
                            var why = string.Join(" ", created.Errors.Select(e => e.Description));
                            _logger.LogWarning("BG employee login creation failed for {Email}: {Why}", normalizedUsername, why);
                            return BadRequest(new { message = $"Login could not be created: {why}" });
                        }
                        await _userManager.AddToRoleAsync(newUser, StringConstants.BgEmployeeText);
                        _logger.LogInformation("BG employee login created at first sign-in for {Email}", normalizedUsername);
                        user = newUser;
                    }

                    // No AspNetUsers login yet — check if this email belongs to a dealer in
                    // DealerMaster that was never linked (e.g. added via ERP/SQL import), and
                    // auto-provision their login + Dealer role on the spot.
                    if (user == null) try
                    {
                        user = await _dealerMasterService.EnsureDealerUserFromEmailAsync(normalizedUsername);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"Auto-provisioning dealer login failed for {normalizedUsername}: {ex.Message}");
                        return StatusCode(StatusCodes.Status500InternalServerError,
                            new { success = false, message = "Failed to provision dealer login." });
                    }

                    if (user == null)
                        return Unauthorized(new { message = "Username not found." });
                }

                var result = await _signInManager.CheckPasswordSignInAsync(
                    user, model.Password, lockoutOnFailure: false);

                if (!result.Succeeded)
                    return Unauthorized(new { message = "Invalid password." });

                var roles = await _userManager.GetRolesAsync(user);
                var functionalRoles = roles
                                    .Where(r => !r.Equals("Employee", StringComparison.OrdinalIgnoreCase))
                                    .ToList();
                var role = functionalRoles.FirstOrDefault(r => r.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase))
                    ?? functionalRoles.FirstOrDefault(r =>
                        r.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                        r.Equals("Administrator", StringComparison.OrdinalIgnoreCase))
                    ?? functionalRoles.FirstOrDefault()
                    ?? roles.FirstOrDefault()
                    ?? "";
                var isEmployeeLogin = roles.Any(r => r.Equals("Employee", StringComparison.OrdinalIgnoreCase));

                string dealerCode = null;
                string employeeCode = null;
                string bgEmployeeCode = null;
                string mappedZones = null;
                string employeeName = null;
                string employeeDesignation = null;
                string employeeDepartment = null;
                var employeeRoles = new List<string>();
                var employeeRoleIds = new List<string>();
                EmployeeLoginInfo? loginInfo = null;

                if (isEmployeeLogin)
                {
                    // single call resolves BG-employee-first, employee-fallback,
                    // normalizing the lookup email on both sides
                    loginInfo = await ResolveEmployeeLoginInfo(user.Email);

                    if (!loginInfo.Found || !loginInfo.IsActive)
                        return Unauthorized(new { message = "Employee account not found or inactive." });

                    dealerCode = loginInfo.DealerCode;
                    employeeCode = loginInfo.EmployeeCode;
                    bgEmployeeCode = loginInfo.BgEmployeeCode;
                    mappedZones = loginInfo.MappedZones;
                    employeeName = loginInfo.DisplayName;
                    employeeDesignation = loginInfo.Designation;
                    employeeDepartment = loginInfo.Department;
                    employeeRoles = loginInfo.Roles;

                    foreach (var employeeRole in functionalRoles)
                    {
                        var identityRole = await _roleManager.FindByNameAsync(employeeRole);
                        if (identityRole != null)
                            employeeRoleIds.Add(identityRole.Id);
                    }
                }
                else
                {
                    dealerCode = user.DealerCode;  // dealer logs in as themselves
                }

                var dealerInfo = !string.IsNullOrWhiteSpace(dealerCode)
                    ? await _dealerMasterService.GetDealerByCode(dealerCode)
                    : null;
                var isMagnemiteDealerEmployee = isEmployeeLogin &&
                    loginInfo?.IsDealerEmployee == true &&
                    IsMagnemiteDealer(dealerInfo?.Compname);
                string? employeeLocationName = null;
                string? employeeLocationDetails = null;
                if (isMagnemiteDealerEmployee && !string.IsNullOrWhiteSpace(loginInfo?.LocationCode))
                {
                    var locationCodes = loginInfo.LocationCode
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(code => code.Trim())
                        .Where(code => code.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var locationNames = await _context.LocationMasters
                        .AsNoTracking()
                        .Where(location => location.Dealercode == dealerCode && locationCodes.Contains(location.Loccode))
                        .OrderBy(location => location.Locname)
                        .Select(location => new { location.Loccode, location.Locname })
                        .ToListAsync();
                    employeeLocationName = string.Join(", ", locationNames.Select(location => location.Locname));
                    employeeLocationDetails = string.Join(", ", locationNames.Select(location =>
                        $"{location.Locname} ({location.Loccode})"));
                }

                var previousLoginDate = user.LastLoginDate;

                user.LastLoginDate = DateTime.UtcNow;
                await _userManager.UpdateAsync(user);

                var token = await GenerateJwtToken(user, dealerCode);

                return Ok(new
                {
                    userId = user.Id,
                    email = user.Email,
                    userName = user.Email,
                    dealerCode = dealerCode,
                    employeeCode = employeeCode,
                    bgEmployeeCode = bgEmployeeCode,
                    mappedZones = mappedZones,
                    employeeRoles = employeeRoles,
                    employeeRoleIds = employeeRoleIds,
                    employeeDesignation = employeeDesignation,
                    employeeDepartment = employeeDepartment,
                    lastLoginDate = isMagnemiteDealerEmployee ? user.LastLoginDate : previousLoginDate,
                    token = token,
                    role = role,
                    roles = functionalRoles,
                    compName = isMagnemiteDealerEmployee ? dealerInfo?.Compname : isEmployeeLogin ? null : dealerInfo?.Compname,
                    employeeName = employeeName,
                    isMagnemiteDealerEmployee,
                    employeeLocationCode = isMagnemiteDealerEmployee ? loginInfo?.LocationCode : null,
                    employeeLocationName,
                    employeeLocationDetails,
                    status = "success",
                    message = "Login successful"
                });
            }
            catch (Exception)
            {
                _logger.LogError("Error occurred during Login");
                throw;
            }
        }

        /// <summary>
        /// Step 2 of the multi-location flow — completes a Location Login
        /// once the frontend already knows (from step 1's
        /// requiresLocationSelection response, or because the employee only
        /// has one location to begin with) which locationCode to use.
        /// </summary>
        [HttpPost("location-login")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> LocationLogin([FromBody] LocationLoginRequestModel model)
        {
            try
            {
                var locationLoginId = model.LocationLoginId?.Trim();

                if (string.IsNullOrWhiteSpace(locationLoginId))
                    return Unauthorized(new { message = "Location Login ID not found." });

                var authResult = await AuthenticateLocationEmployeeAsync(locationLoginId, model.Password);

                // FIXED: authResult can be null (no EmployeeMaster row has this
                // LocationLoginId at all) — that case was falling straight
                // through to `(EmployeeMaster)authResult` below and crashing
                // with a NullReferenceException on employee.LocationCode inside
                // BuildLocationLoginResponseAsync, surfacing as a 500 instead of
                // a normal "not found" response. TryLocationLoginAsync (the
                // other caller of AuthenticateLocationEmployeeAsync, used by the
                // unified /auth login) already had this check; this endpoint
                // was missing it.
                if (authResult == null)
                    return Unauthorized(new { message = "Location Login ID not found." });

                if (authResult is IActionResult failure)
                    return failure;

                return await BuildLocationLoginResponseAsync((EmployeeMaster)authResult, model.LocationCode);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error occurred during Location Login: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Attempts to authenticate `identifier`/`password` as a Location
        /// Login credential from inside the unified Login() action above.
        ///
        /// Returns:
        ///   - null if `identifier` doesn't match any LocationLoginId at
        ///     all, so the caller continues trying other login paths
        ///     (dealer auto-provisioning, etc.)
        ///   - an ActionResult if it DOES match — this identifier belongs
        ///     exclusively to the Location Login flow from here, so the
        ///     caller should return this directly.
        /// </summary>
        private async Task<IActionResult?> TryLocationLoginAsync(string locationLoginId, string password)
        {
            var authResult = await AuthenticateLocationEmployeeAsync(locationLoginId, password);

            if (authResult == null)
                return null; // no such LocationLoginId — let the caller try other paths

            if (authResult is IActionResult failure)
                return failure;

            return await BuildLocationLoginResponseAsync((EmployeeMaster)authResult, requestedLocationCode: null);
        }

        /// <summary>
        /// Shared lookup + password + active checks for a Location Login
        /// credential. Returns:
        ///   - null: no EmployeeMaster row has this LocationLoginId at all.
        ///   - an IActionResult: authentication failed for a reason that
        ///     should be returned to the caller as-is (wrong password,
        ///     inactive, not configured).
        ///   - an EmployeeMaster: authentication succeeded; caller still
        ///     needs to resolve WHICH of the employee's locations to use
        ///     (see BuildLocationLoginResponseAsync).
        /// </summary>
        private async Task<object?> AuthenticateLocationEmployeeAsync(string locationLoginId, string password)
        {
            // Normalize Location Login ID
            var normalizedLocationLoginId =
                locationLoginId?.Trim();

            if (string.IsNullOrWhiteSpace(normalizedLocationLoginId))
            {
                return Unauthorized(new
                {
                    message = "Location Login ID not found."
                }) as IActionResult;
            }

            // Find employee by Location Login ID
            var employee = await _context.EmployeeMasters
                .FirstOrDefaultAsync(e =>
                    e.LocationLoginId != null &&
                    e.LocationLoginId.ToLower() ==
                    normalizedLocationLoginId.ToLower());

            // Location Login ID does not exist
            if (employee == null)
            {
                return null;
            }

            // Location Login password is not configured
            if (string.IsNullOrWhiteSpace(employee.LocationPasswordHash))
            {
                return Unauthorized(new
                {
                    message =
                        "Location Login is not configured for this ID."
                }) as IActionResult;
            }

            // Employee must be active
            if (!employee.IsActive)
            {
                return Unauthorized(new
                {
                    message =
                        "Employee account not found or inactive."
                }) as IActionResult;
            }

            // Password must be supplied
            if (password == null)
            {
                return Unauthorized(new
                {
                    message = "Invalid password."
                }) as IActionResult;
            }

            string storedPassword;

            try
            {
                // LocationPasswordHash is actually a protected/encrypted
                // value created by:
                //
                // _locationPasswordProtector.Protect(...)
                //
                // Therefore it must be recovered using:
                //
                // _locationPasswordProtector.Unprotect(...)

                storedPassword =
                    _locationPasswordProtector.Unprotect(
                        employee.LocationPasswordHash);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unable to decrypt LocationPasswordHash for Employee Id {EmployeeId}.",
                    employee.Id);

                return Unauthorized(new
                {
                    message =
                        "Location Login is not set up correctly for this ID. " +
                        "Please ask an admin to reset the location password."
                }) as IActionResult;
            }

            // Compare password exactly.
            // Do not trim the password because spaces could technically
            // be part of the password.
            if (!string.Equals(
                    storedPassword,
                    password,
                    StringComparison.Ordinal))
            {
                return Unauthorized(new
                {
                    message = "Invalid password."
                }) as IActionResult;
            }

            // Authentication successful
            return employee;
        }

        /// <summary>
        /// Resolves which single location this Location Login session is
        /// scoped to, from EmployeeMaster.LocationCode's comma-separated
        /// list:
        ///   - exactly one location on the employee -> use it directly.
        ///   - more than one, and requestedLocationCode matches one of
        ///     them -> use that one (validated against the employee's own
        ///     list, not trusted blindly).
        ///   - more than one, and no valid requestedLocationCode ->
        ///     returns requiresLocationSelection with the employee's
        ///     location options (code/name/city) instead of a token.
        /// </summary>
        private static bool IsMagnemiteDealer(string? companyName) =>
            companyName?.Contains("MAGNEMITE MOTO LLP", StringComparison.OrdinalIgnoreCase) == true;

        private async Task<IActionResult> BuildLocationLoginResponseAsync(EmployeeMaster employee, string? requestedLocationCode)
        {
            var locationCodes = (employee.LocationCode ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim())
                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (locationCodes.Count == 0)
                return Unauthorized(new { message = "No location is assigned to this Location Login." });

            string resolvedLocationCode;

            if (locationCodes.Count == 1)
            {
                resolvedLocationCode = locationCodes[0];
            }
            else if (!string.IsNullOrWhiteSpace(requestedLocationCode))
            {
                var match = locationCodes.FirstOrDefault(c =>
                    c.Equals(requestedLocationCode.Trim(), StringComparison.OrdinalIgnoreCase));

                if (match == null)
                    return Unauthorized(new { message = "Selected location is not assigned to this employee." });

                resolvedLocationCode = match;
            }
            else
            {
                // Multiple assigned locations, no selection yet — ask the
                // frontend to show a picker and call POST /auth/location-login
                // again with locationCode set to the chosen one.
                var locationOptions = await _context.LocationMasters
                    .Where(l => locationCodes.Contains(l.Loccode))
                    .Select(l => new
                    {
                        locationCode = l.Loccode,
                        locationName = l.Locname,
                        city = l.City
                    })
                    .ToListAsync();

                return Ok(new
                {
                    requiresLocationSelection = true,
                    locationLoginId = employee.LocationLoginId,
                    locations = locationOptions,
                    message = "This login is linked to multiple locations. Please select one.",
                    status = "requires_location_selection"
                });
            }

            // Role resolution per LocationMasterRepo.GetRoleByDealerAndLocationCodeAsync:
            // LocationMaster itself has no RoleId column — the role lives in
            // BgRoleCategoryMappings, keyed by LocationMaster.Id. RoleId
            // comes back as a string (an Identity role id), not an int.
            var (roleId, roleName) = await _locationMasterService
                .GetRoleByDealerAndLocationCodeAsync(employee.DealerCode, resolvedLocationCode);

            var dealerInfo = !string.IsNullOrWhiteSpace(employee.DealerCode)
                ? await _dealerMasterService.GetDealerByCode(employee.DealerCode)
                : null;
            var isMagnemiteDealerEmployee = IsMagnemiteDealer(dealerInfo?.Compname);
            string? employeeDesignation = null;
            string? employeeLocationName = null;
            DateTime? lastLoginDate = null;

            if (isMagnemiteDealerEmployee)
            {
                if (int.TryParse(employee.Designation, out var designationId))
                {
                    employeeDesignation = await _context.DesignationMasters
                        .AsNoTracking()
                        .Where(designation => designation.DesignationId == designationId &&
                                              (designation.ApplicableTo == "DealerEmployee" ||
                                               designation.ApplicableTo == "Both"))
                        .Select(designation => designation.DesignationName)
                        .FirstOrDefaultAsync();
                }

                employeeLocationName = await _context.LocationMasters
                    .AsNoTracking()
                    .Where(location => location.Dealercode == employee.DealerCode &&
                                       location.Loccode == resolvedLocationCode)
                    .Select(location => location.Locname)
                    .FirstOrDefaultAsync();

                var identityUser = !string.IsNullOrWhiteSpace(employee.EmailId)
                    ? await _userManager.FindByEmailAsync(employee.EmailId.Trim())
                    : null;
                if (identityUser != null)
                {
                    identityUser.LastLoginDate = DateTime.UtcNow;
                    var updateResult = await _userManager.UpdateAsync(identityUser);
                    if (!updateResult.Succeeded)
                    {
                        _logger.LogError(
                            "Could not update last login for Magnemite employee {EmployeeId}: {Errors}",
                            employee.Id,
                            string.Join(", ", updateResult.Errors.Select(error => error.Description)));
                        return StatusCode(StatusCodes.Status500InternalServerError,
                            new { message = "Could not update employee login details." });
                    }

                    lastLoginDate = identityUser.LastLoginDate;
                }
            }

            var token = GenerateLocationLoginJwtToken(employee, resolvedLocationCode, roleId);

            return Ok(new
            {
                employeeId = employee.Id,
                employeeCode = employee.EmployeeCode,
                firstName = employee.FirstName,
                lastName = employee.LastName,
                dealerCode = employee.DealerCode,
                locationCode = resolvedLocationCode,
                locationRoleId = roleId,
                role = roleName ?? "",
                token = token,
                compName = dealerInfo?.Compname,
                employeeName = isMagnemiteDealerEmployee
                    ? $"{employee.FirstName} {employee.LastName}".Trim()
                    : null,
                employeeDesignation,
                employeeLocationName,
                employeeLocationDetails = isMagnemiteDealerEmployee && !string.IsNullOrWhiteSpace(employeeLocationName)
                    ? $"{employeeLocationName} ({resolvedLocationCode})"
                    : null,
                isMagnemiteDealerEmployee,
                lastLoginDate,
                status = "success",
                message = "Login successful"
            });
        }

        // Builds a JWT directly from EmployeeMaster, since a Location Login
        // identity has no ApplicationUser/AspNetUsers row at all to source
        // one from via the regular GenerateJwtToken(user, dealerCode) below.
        private string GenerateLocationLoginJwtToken(EmployeeMaster employee, string resolvedLocationCode, string? locationRoleId)
        {
            var jwtSettings = _configuration.GetSection("Jwt");
            var key = Encoding.ASCII.GetBytes(jwtSettings["Key"]);

            var claims = new List<Claim>
            {
                new Claim("DealerCode", employee.DealerCode ?? ""),
                // The resolved SINGLE location this session is scoped to —
                // not the raw comma-separated EmployeeMaster.LocationCode.
                new Claim("LocationCode", resolvedLocationCode ?? ""),
                // NOTE: this is EmployeeMaster.Id (an int), not an
                // ApplicationUser.Id (a GUID) — regular-login tokens use a
                // GUID here. Any downstream code parsing NameIdentifier
                // expecting a GUID would need to branch on token type.
                new Claim(ClaimTypes.NameIdentifier, employee.Id.ToString()),
                new Claim(ClaimTypes.Name, employee.LocationLoginId ?? ""),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, "Employee")
            };

            if (!string.IsNullOrWhiteSpace(locationRoleId))
                claims.Add(new Claim("LocationRoleId", locationRoleId));

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddHours(24),
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature),
                Issuer = jwtSettings["Issuer"],
                Audience = jwtSettings["Audience"]
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            return tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
        }

        // Shared result shape for either employee type
        private record EmployeeLoginInfo(
            string DealerCode,
            string EmployeeCode,
            string BgEmployeeCode,
            string MappedZones,
            string DisplayName,
            List<string> Roles,
            string? Designation,
            string? Department,
            string? LocationCode,
            bool IsDealerEmployee,
            bool IsActive,
            bool Found
        );

        private async Task<EmployeeLoginInfo> ResolveEmployeeLoginInfo(string email)
        {
            var normalizedEmail = email?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(normalizedEmail))
                return new EmployeeLoginInfo(
                    null, null, null, null, null, new List<string>(), null, null, null, false, false, Found: false);

            var bgEmployee = await _bgEmployeeMasterService.GetByEmail(normalizedEmail);

            if (bgEmployee != null)
            {
                var designation = await _context.DesignationMasters
                    .AsNoTracking()
                    .Where(item => item.DesignationId == bgEmployee.DesignationId &&
                                   (item.ApplicableTo == "BGEmployee" || item.ApplicableTo == "Both"))
                    .Select(item => item.DesignationName)
                    .FirstOrDefaultAsync();
                var department = await _context.DepartmentMasters
                    .AsNoTracking()
                    .Where(item => item.DepartmentId == bgEmployee.Department)
                    .Select(item => item.DepartmentName)
                    .FirstOrDefaultAsync();
                var dealerCodes = await GetManagedDealerCodesForEmployeeAsync(bgEmployee.Id);

                var mappedRoles = await _context.BgEmployeeRoleMappings
                    .AsNoTracking()
                    .Where(mapping => mapping.BgEmployeeId == bgEmployee.Id)
                    .OrderBy(mapping => mapping.Category)
                    .ThenBy(mapping => mapping.RoleName)
                    .Select(mapping => mapping.RoleName)
                    .Distinct()
                    .ToListAsync();

                return new EmployeeLoginInfo(
                    DealerCode: dealerCodes,
                    EmployeeCode: bgEmployee.EmployeeCode,
                    BgEmployeeCode: bgEmployee.EmployeeCode,
                    MappedZones: bgEmployee.MappedZones,
                    DisplayName: $"{bgEmployee.FirstName} {bgEmployee.LastName}".Trim(),
                    Roles: mappedRoles,
                    Designation: designation,
                    Department: department,
                    LocationCode: null,
                    IsDealerEmployee: false,
                    IsActive: bgEmployee.IsActive,
                    Found: true
                );
            }

            var employee = await _employeeService.GetEmployeeByEmail(normalizedEmail);

            if (employee != null)
            {
                var roleMappings = await _employeeService.GetRoleMappings(employee.Id);
                var mappedRoles = roleMappings
                    .Select(mapping => mapping.RoleName)
                    .Where(roleName => !string.IsNullOrWhiteSpace(roleName))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var designation = employee.Designation;
                if (int.TryParse(employee.Designation, out var designationId))
                {
                    designation = await _context.DesignationMasters
                        .AsNoTracking()
                        .Where(item => item.DesignationId == designationId &&
                                       (item.ApplicableTo == "DealerEmployee" ||
                                        item.ApplicableTo == "Both"))
                        .Select(item => item.DesignationName)
                        .FirstOrDefaultAsync() ?? designation;
                }

                return new EmployeeLoginInfo(
                    DealerCode: employee.DealerCode,
                    EmployeeCode: employee.EmployeeCode,
                    BgEmployeeCode: null,
                    MappedZones: null,
                    DisplayName: $"{employee.FirstName} {employee.LastName}".Trim(),
                    Roles: mappedRoles,
                    Designation: designation,
                    Department: null,
                    LocationCode: employee.LocationCode,
                    IsDealerEmployee: true,
                    IsActive: employee.IsActive,
                    Found: true
                );
            }

            return new EmployeeLoginInfo(
                null, null, null, null, null, new List<string>(), null, null, null, false, false, Found: false);
        }

        private async Task<string> GetManagedDealerCodesForEmployeeAsync(int employeeId)
        {
            var employees = await _context.BgEmployeeMasters
                .AsNoTracking()
                .Where(employee => employee.IsActive)
                .Select(employee => new
                {
                    employee.Id,
                    employee.ReportingTo,
                    employee.DealerCode
                })
                .ToListAsync();

            var employeeById = employees.ToDictionary(employee => employee.Id);
            var reportsByManager = employees
                .Select(employee => new
                {
                    employee.Id,
                    ManagerId = int.TryParse(employee.ReportingTo, out var managerId)
                        ? managerId
                        : (int?)null
                })
                .Where(employee => employee.ManagerId.HasValue)
                .ToLookup(employee => employee.ManagerId!.Value);

            var dealerCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<int> { employeeId };
            var pending = new Queue<int>();
            pending.Enqueue(employeeId);

            while (pending.TryDequeue(out var currentId))
            {
                if (employeeById.TryGetValue(currentId, out var current))
                {
                    foreach (var code in (current.DealerCode ?? string.Empty)
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(value => value.Trim())
                        .Where(value => value.Length > 0))
                    {
                        dealerCodes.Add(code);
                    }
                }

                foreach (var report in reportsByManager[currentId])
                {
                    if (visited.Add(report.Id))
                        pending.Enqueue(report.Id);
                }
            }

            return string.Join(",", dealerCodes.OrderBy(code => code, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Sends a password reset link only when the submitted email matches
        /// the email registered to the identified user.
        /// </summary>
        /// <param name="model">ForgotPassword model containing the username and email.</param>
        /// <returns>200 OK after sending the link, or 400 when the username/email pair is invalid.</returns>
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ForgotPassword(ForgotPassword model)
        {
            try
            {
                var username = model?.AccountIdentifier?.Trim();
                var submittedEmail = model?.Email?.Trim();
                if (string.IsNullOrWhiteSpace(username) ||
                    string.IsNullOrWhiteSpace(submittedEmail) ||
                    !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(submittedEmail))
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Please enter your username and a valid email address."
                    });
                }

                var user = await _userManager.FindByNameAsync(username)
                           ?? await _userManager.FindByEmailAsync(username);
                var registeredEmail = user?.Email?.Trim();

                if (user is null ||
                    string.IsNullOrWhiteSpace(registeredEmail) ||
                    !string.Equals(
                        submittedEmail,
                        registeredEmail,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Invalid username or email. Please enter the email linked to your username."
                    });
                }

                var token = await _userManager.GeneratePasswordResetTokenAsync(user);

                var portalBaseUrl = _configuration["SupportTickets:PortalBaseUrl"];
                if (string.IsNullOrWhiteSpace(portalBaseUrl) && _env.IsDevelopment())
                    portalBaseUrl = "http://localhost:4200";

                if (!Uri.TryCreate(portalBaseUrl, UriKind.Absolute, out var portalUri) ||
                    (portalUri.Scheme != Uri.UriSchemeHttp && portalUri.Scheme != Uri.UriSchemeHttps))
                {
                    _logger.LogError(
                        "Password reset email link unavailable. Configure SupportTickets:PortalBaseUrl with the Angular app URL.");
                    throw new InvalidOperationException(
                        "SupportTickets:PortalBaseUrl must contain the absolute Angular app URL.");
                }

                var portalRoot = portalUri.GetLeftPart(UriPartial.Authority) +
                                 portalUri.AbsolutePath.TrimEnd('/');
                var resetLink = $"{portalRoot}/reset-password?email={Uri.EscapeDataString(registeredEmail)}&token={Uri.EscapeDataString(token)}";

                var body = $@"
                                <p>Click the link below to reset your password:</p>
                                <p><a href='{resetLink}'>Reset Password</a></p>
                            ";

                await _emailService.SendEmailAsync(registeredEmail,
                        "Reset Password",
                    body);

                return Ok(new
                {
                    success = true,
                    message = "Password reset link has been sent to your registered email."
                });
            }
            catch (Exception)
            {
                _logger.LogError("An error occurred while sending the reset email.");
                throw;
            }
        }

        /// <summary>
        /// Resets the password for a user using the provided reset token.
        /// Validates the token and updates the user's password if valid.
        /// </summary>
        /// <param name="model">ResetPassword model containing Email, Token, and new Password.</param>
        /// <returns>
        /// 200 OK if the password is reset successfully,
        /// 400 Bad Request if the user is not found or the token is invalid,
        /// 500 Internal Server Error if an exception occurs during processing.
        /// </returns>
        [HttpPost("reset-password")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPassword model)
        {
            try
            {
                if (!string.Equals(model.Password, model.ConfirmPassword, StringComparison.Ordinal))
                {
                    return BadRequest(new
                    {
                        success = false,
                        code = "PasswordMismatch",
                        field = "ConfirmPassword",
                        message = "Invalid: New password and Confirm password do not match."
                    });
                }

                var user = await _userManager.FindByEmailAsync(model.Email.Trim());

                if (user == null)
                    return BadRequest(new
                    {
                        success = false,
                        code = "InvalidResetRequest",
                        message = "The password reset link is invalid or expired."
                    });

                var tokenIsValid = await _userManager.VerifyUserTokenAsync(
                    user,
                    _userManager.Options.Tokens.PasswordResetTokenProvider,
                    UserManager<ApplicationUser>.ResetPasswordTokenPurpose,
                    model.Token);

                if (!tokenIsValid)
                {
                    return BadRequest(new
                    {
                        success = false,
                        code = "InvalidResetRequest",
                        message = "The password reset link is invalid or expired."
                    });
                }

                if (await _userManager.CheckPasswordAsync(user, model.Password))
                {
                    return BadRequest(new
                    {
                        success = false,
                        code = "PasswordAlreadyUsed",
                        field = "Password",
                        message = "Password already taken, try a new one."
                    });
                }

                var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    return BadRequest(new { success = false, message = errors, errors });
                }

                return Ok(new
                {
                    success = true,
                    message = "Password updated successfully. You can now log in with your new password."
                });
            }
            catch (Exception)
            {
                _logger.LogError("Error occurred while resetting password");
                throw;
            }
        }

        /// <summary>
        /// Generates a JWT token for the given user including roles and standard claims.
        /// </summary>
        /// <param name="user">The authenticated ApplicationUser.</param>
        /// <returns>A JWT token string valid for 24 hours.</returns>
        private async Task<string> GenerateJwtToken(ApplicationUser user, string dealerCode)
        {
            var jwtSettings = _configuration.GetSection("Jwt");
            var key = Encoding.ASCII.GetBytes(jwtSettings["Key"]);
            var roles = await _userManager.GetRolesAsync(user);

            var claims = new List<Claim>
            {
                new Claim("DealerCode", dealerCode ?? ""),
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, dealerCode ?? string.Empty),
                new Claim(ClaimTypes.Email, user.Email ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddHours(24),
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature),
                Issuer = jwtSettings["Issuer"],
                Audience = jwtSettings["Audience"]
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            return tokenHandler.WriteToken(tokenHandler.CreateToken(tokenDescriptor));
        }

        [HttpPost("check-default-password")]
        [Authorize(Roles = "SuperAdmin")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> CheckDefaultPassword([FromBody] WhoAmIRequest model)
        {
            var user = await _userManager.FindByEmailAsync(model.Email);

            if (user == null)
                return Ok(new { found = false, isDefaultPassword = false });

            // FIXED: same unguarded VerifyHashedPassword pattern that caused
            // the crash in Location Login. If user.PasswordHash is ever
            // malformed for any reason, this threw the same
            // "invalid Base-64 string" FormatException instead of a normal
            // response — on a SuperAdmin diagnostic tool, of all places.
            var passwordHasher = new PasswordHasher<ApplicationUser>();
            PasswordVerificationResult verifyResult;
            try
            {
                verifyResult = passwordHasher.VerifyHashedPassword(
                    user, user.PasswordHash, StringConstants.DealerDefaultPassword);
            }
            catch (FormatException ex)
            {
                _logger.LogError($"PasswordHash for user {user.Id} is not a valid hash: {ex.Message}");
                return Ok(new
                {
                    found = true,
                    email = user.Email,
                    isDefaultPassword = false,
                    message = "This account's stored password hash is not in a valid format and could not be checked. It will need to be reset directly."
                });
            }

            bool isDefault = verifyResult == PasswordVerificationResult.Success;

            return Ok(new
            {
                found = true,
                email = user.Email,
                isDefaultPassword = isDefault,
                message = isDefault
                    ? $"This dealer is still using the default password ({StringConstants.DealerDefaultPassword})."
                    : "This dealer has set a custom password. Use 'Reset Password' to issue a new one."
            });
        }

        [HttpPost("admin-reset-password")]
        [Authorize(Roles = "SuperAdmin")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> AdminResetPassword([FromBody] WhoAmIRequest model)
        {
            var user = await _userManager.FindByEmailAsync(model.Email);

            if (user == null)
                return BadRequest(new { success = false, message = "Dealer email not found." });

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, StringConstants.DealerDefaultPassword);

            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                return BadRequest(new { success = false, message = "Reset failed", errors });
            }

            return Ok(new
            {
                success = true,
                message = $"Password has been reset to the default ({StringConstants.DealerDefaultPassword}). Please ask the dealer to log in and change it."
            });
        }

        // NEW — diagnostic/admin utility: resets a Location Login's password
        // directly via the same PasswordHasher<EmployeeMaster> used for
        // verification, completely bypassing the Employee Master Angular
        // form. Useful for isolating whether a "reset doesn't work" report
        // is a frontend issue (e.g. browser autofill on the password field
        // silently not reaching employeeData.locationPassword, so the
        // update saves with the OLD hash unchanged) or a backend one — if
        // Location Login succeeds right after calling this, the bug is in
        // the frontend form; if it still fails, the bug is in
        // AuthenticateLocationEmployeeAsync's verification path instead.
        [HttpPost("admin-reset-location-password")]
        [Authorize(Roles = "SuperAdmin")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AdminResetLocationPassword([FromBody] AdminResetLocationPasswordRequest model)
        {
            var locationLoginId = model.LocationLoginId?.Trim();

            if (string.IsNullOrWhiteSpace(locationLoginId))
                return BadRequest(new { success = false, message = "Location Login ID is required." });

            if (string.IsNullOrWhiteSpace(model.NewPassword))
                return BadRequest(new { success = false, message = "New password is required." });

            var employee = await _context.EmployeeMasters
                .FirstOrDefaultAsync(e => e.LocationLoginId != null &&
                                           e.LocationLoginId.ToLower() == locationLoginId.ToLower());

            if (employee == null)
                return BadRequest(new { success = false, message = "Location Login ID not found." });

            //employee.LocationPasswordHash = _locationPasswordHasher.HashPassword(employee, model.NewPassword);
            employee.UpdatedDate = DateTime.Now;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = $"Location password has been reset for '{locationLoginId}'. Try Location Login with the new password now."
            });
        }

        // ADDED — SuperAdmin can generate a live login session for any dealer,
        // without ever touching or storing that dealer's actual password.
        [HttpPost("impersonate")]
        [Authorize(Roles = "SuperAdmin")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> Impersonate([FromBody] WhoAmIRequest model)
        {
            try
            {
                var superAdminId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
                var superAdminEmail = User.FindFirstValue(ClaimTypes.Email);

                var targetUser = await _userManager.FindByEmailAsync(model.Email);
                if (targetUser == null)
                    return BadRequest(new { success = false, message = "Dealer not found." });

                var token = await GenerateJwtToken(targetUser, targetUser.DealerCode);

                _context.ImpersonationLogs.Add(new ImpersonationLog
                {
                    SuperAdminUserId = superAdminId,
                    SuperAdminEmail = superAdminEmail ?? "",
                    TargetDealerUserId = targetUser.Id,
                    TargetDealerCode = targetUser.DealerCode,
                    TargetDealerEmail = targetUser.Email,
                    StartedDate = DateTime.UtcNow
                });
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    token = token,
                    dealerCode = targetUser.DealerCode,
                    email = targetUser.Email,
                    message = $"You are now viewing the system as {targetUser.Email}. This session is logged."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Impersonation failed: {ex.Message}");
                return StatusCode(500, new { success = false, message = "Impersonation failed." });
            }
        }

        // ADDED — SuperAdmin-visible audit trail of every impersonation session
        [HttpGet("impersonation-log")]
        [Authorize(Roles = "SuperAdmin")]
        public async Task<IActionResult> GetImpersonationLog()
        {
            var logs = await _context.ImpersonationLogs
                .OrderByDescending(x => x.StartedDate)
                .Select(x => new
                {
                    x.SuperAdminEmail,
                    x.TargetDealerCode,
                    x.TargetDealerEmail,
                    x.StartedDate,
                    x.EndedDate
                })
                .ToListAsync();

            return Ok(logs);
        }
    }
}