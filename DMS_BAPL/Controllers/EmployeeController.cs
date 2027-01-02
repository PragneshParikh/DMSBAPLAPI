using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.Services.DealerMasterService;
using DMS_BAPL_Data.Services.DesignationService;
using DMS_BAPL_Data.Services.EmployeeMasterService;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Security.Cryptography;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EmployeeController : ControllerBase
    {
        private readonly IEmployeeService _employeeService;
        private readonly ILogger<EmployeeController> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IDataProtector _locationPasswordProtector;
        private readonly IDealerMasterService _dealerMasterService;
        private readonly IDesignationService _designationService;

        public EmployeeController(
            IEmployeeService employeeService, ILogger<EmployeeController> logger, UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager, IDataProtectionProvider dataProtectionProvider,
            IDealerMasterService dealerMasterService, IDesignationService designationService)
        {
            _employeeService = employeeService;
            _logger = logger;
            _userManager = userManager;
            _roleManager = roleManager;
            _locationPasswordProtector = dataProtectionProvider.CreateProtector("LocationPassword.v1");
            _dealerMasterService = dealerMasterService;
            _designationService = designationService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<EmployeeMaster>>> Get()
        {
            try
            {
                var users = await _employeeService.Get();

                if (!User.IsInRole("SuperAdmin"))
                {
                    var callerDealerCode = User.FindFirst("DealerCode")?.Value;

                    if (string.IsNullOrWhiteSpace(callerDealerCode))
                    {
                        return Ok(Enumerable.Empty<EmployeeMaster>());
                    }

                    users = users.Where(u =>
                        string.Equals(u.DealerCode?.Trim(), callerDealerCode.Trim(), StringComparison.OrdinalIgnoreCase));
                }

                return Ok(users);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("paged")]
        public async Task<ActionResult<PagedResponse<EmployeeMaster>>> GetPaged(
            int pageIndex = 0, int pageSize = 50, string? dealerCode = null, string? searchTerm = null)
        {
            try
            {
                var callerDealerCode = User.FindFirst("DealerCode")?.Value;
                if (!User.IsInRole("SuperAdmin"))
                {
                    if (string.IsNullOrWhiteSpace(callerDealerCode))
                        return Ok(new PagedResponse<EmployeeMaster> { Data = new List<EmployeeMaster>(), TotalRecords = 0 });
                    dealerCode = callerDealerCode;
                }
                var result = await _employeeService.GetPaged(pageIndex, pageSize, dealerCode, searchTerm);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("GetById/{Id}")]
        public async Task<ActionResult> GetEmployeeById(int Id)
        {
            try
            {
                var user = await _employeeService.GetEmployeeById(Id);

                if (user == null)
                    return NotFound(new { message = $"Employee with ID {Id} not found." });

                if (!User.IsInRole("SuperAdmin"))
                {
                    var callerDealerCode = User.FindFirst("DealerCode")?.Value;

                    if (string.IsNullOrWhiteSpace(callerDealerCode) ||
                        !string.Equals(user.DealerCode?.Trim(), callerDealerCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                }

                var mappings = await _employeeService.GetRoleMappings(Id);
                string? locationPassword = null;
                if (!string.IsNullOrWhiteSpace(user.LocationPasswordHash))
                {
                    try
                    {
                        locationPassword = _locationPasswordProtector.Unprotect(user.LocationPasswordHash);
                    }
                    catch (CryptographicException ex)
                    {
                        _logger.LogWarning(
                            "Could not decrypt LocationPasswordHash for employee {EmployeeId} — likely saved under the " +
                            "old one-way hash scheme. Admin will need to re-enter the location password once. {Message}",
                            Id, ex.Message);
                    }
                }

                var response = new
                {
                    user.Id,
                    user.EmployeeCode,
                    user.FirstName,
                    user.LastName,
                    user.Gender,
                    user.Mobile,
                    user.EmailId,
                    user.Password,
                    user.Address,
                    user.State,
                    user.City,
                    user.Pincode,
                    user.DateOfJoin,
                    user.Designation,
                    user.Department,
                    user.DealerCode,
                    user.LocationCode,
                    user.ProfileImage,
                    user.Supervisor,
                    user.IsActive,
                    user.Notes,
                    user.CreatedBy,
                    user.CreatedDate,
                    user.UpdatedBy,
                    user.UpdatedDate,
                    user.LocationLoginId,
                    locationPassword,

                    selectedDepartments = mappings.Select(m => m.Category).Distinct().ToList(),
                    roles = mappings.Select(m => m.RoleName).Distinct().ToList(),
                    roleMappings = mappings
                        .Select(m => new { category = m.Category, roleName = m.RoleName, roleId = m.RoleId })
                        .ToList(),
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.Message);
            }
        }

        [HttpPost]
        public async Task<ActionResult> CreateNewUser([FromBody] EmployeeMaster employeeMaster)
        {
            try
            {
                if (User.IsInRole("Dealer"))
                {
                    var callerDealerCode = User.FindFirst("DealerCode")?.Value;
                    if (string.IsNullOrWhiteSpace(callerDealerCode) ||
                        !string.Equals(employeeMaster.DealerCode?.Trim(), callerDealerCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                }

                if (!string.IsNullOrWhiteSpace(employeeMaster.EmailId))
                    employeeMaster.EmailId = employeeMaster.EmailId.Trim().ToLowerInvariant();

                var isMagnemiteDealer = await IsMagnemiteDealerAsync(employeeMaster.DealerCode);
                var designationError = await ValidateDealerEmployeeDesignationAsync(employeeMaster, isMagnemiteDealer);
                if (designationError != null)
                    return BadRequest(new { message = designationError });

                if (isMagnemiteDealer)
                {
                    var policyError = ValidateMagnemiteEmployeeLogin(employeeMaster);
                    if (policyError != null)
                        return BadRequest(new { message = policyError });
                    employeeMaster.LocationLoginId = employeeMaster.EmailId;
                }

                var loginPasswordError = await ValidateLoginPasswordAsync(employeeMaster);
                if (loginPasswordError != null)
                    return BadRequest(new { message = loginPasswordError });

                var saved = await _employeeService.CreateNewUser(employeeMaster);

                if (!string.IsNullOrWhiteSpace(employeeMaster.EmailId))
                    await EnsureEmployeeLogin(employeeMaster);

                return Ok(new { message = "Employee Saved Successfully", data = saved });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.InnerException?.Message ?? ex.Message);
            }
        }

        [HttpPut]
        public async Task<ActionResult> UpdateEmployee([FromBody] EmployeeMaster employeeMaster)
        {
            try
            {
                if (User.IsInRole("Dealer"))
                {
                    var callerDealerCode = User.FindFirst("DealerCode")?.Value;
                    var existingEmployee = await _employeeService.GetEmployeeById(employeeMaster.Id);
                    if (string.IsNullOrWhiteSpace(callerDealerCode) ||
                        existingEmployee == null ||
                        !string.Equals(existingEmployee.DealerCode?.Trim(), callerDealerCode.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(employeeMaster.DealerCode?.Trim(), callerDealerCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                }

                if (!string.IsNullOrWhiteSpace(employeeMaster.EmailId))
                    employeeMaster.EmailId = employeeMaster.EmailId.Trim().ToLowerInvariant();

                var isMagnemiteDealer = await IsMagnemiteDealerAsync(employeeMaster.DealerCode);
                var designationError = await ValidateDealerEmployeeDesignationAsync(employeeMaster, isMagnemiteDealer);
                if (designationError != null)
                    return BadRequest(new { message = designationError });

                if (isMagnemiteDealer)
                {
                    var policyError = ValidateMagnemiteEmployeeLogin(employeeMaster);
                    if (policyError != null)
                        return BadRequest(new { message = policyError });
                    employeeMaster.LocationLoginId = employeeMaster.EmailId;
                }

                var loginPasswordError = await ValidateLoginPasswordAsync(employeeMaster);
                if (loginPasswordError != null)
                    return BadRequest(new { message = loginPasswordError });

                var result = await _employeeService.UpdateEmployee(employeeMaster);

                if (result == 0)
                    return NotFound("Employee Not Found");

                if (!string.IsNullOrWhiteSpace(employeeMaster.EmailId))
                    await EnsureEmployeeLogin(employeeMaster);

                return Ok(new { message = "Employee Updated Successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.InnerException?.Message ?? ex.Message);
            }
        }

        [HttpGet("employeeByDesignation")]
        public async Task<ActionResult<IEnumerable<EmployeeMaster>>> Get(string? dealerCode, string designation)
        {
            try
            {
                var employeeList = await _employeeService.GetEmployeesByDesignation(dealerCode, designation);
                return Ok(employeeList);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("download")]
        public async Task<IActionResult> Download([FromQuery] string? dealerCode = null)
        {
            try
            {
                if (!User.IsInRole("SuperAdmin"))
                {
                    dealerCode = User.FindFirst("DealerCode")?.Value;

                    if (string.IsNullOrWhiteSpace(dealerCode))
                        return Forbid();
                }

                var file = await _employeeService.DownloadEmployeeExcel(dealerCode);

                var fileName = string.IsNullOrWhiteSpace(dealerCode)
                    ? "EmployeeList_All.xlsx"
                    : $"EmployeeList_{dealerCode}.xlsx";

                return File(
                    file,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    fileName
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return BadRequest(ex.Message);
            }
        }



        private async Task EnsureEmployeeLogin(EmployeeMaster emp)
        {
            if (string.IsNullOrWhiteSpace(emp.EmailId))
                return;

            if (!await _roleManager.RoleExistsAsync("Employee"))
                await _roleManager.CreateAsync(new IdentityRole("Employee"));

            var existing = await _userManager.FindByEmailAsync(emp.EmailId!);
            ApplicationUser user;

            if (existing == null)
            {
                user = new ApplicationUser
                {
                    UserName = emp.EmailId,
                    Email = emp.EmailId,
                    EmailConfirmed = true
                };

                if (string.IsNullOrWhiteSpace(emp.Password))
                    throw new InvalidOperationException("A password is required to create a new employee login.");

                var res = await _userManager.CreateAsync(user, emp.Password);

                if (!res.Succeeded)
                    throw new Exception($"Login could not be created: {string.Join(", ", res.Errors.Select(e => e.Description))}");

                await _userManager.AddToRoleAsync(user, "Employee");
            }
            else
            {
                user = existing;

                if (!string.IsNullOrWhiteSpace(emp.Password))
                {
                    var token = await _userManager.GeneratePasswordResetTokenAsync(existing);
                    var res = await _userManager.ResetPasswordAsync(existing, token, emp.Password);

                    if (!res.Succeeded)
                        throw new Exception($"Login password could not be updated: {string.Join(", ", res.Errors.Select(e => e.Description))}");
                }
            }

            await SyncEmployeeFunctionalRoles(user, emp.RoleMappings);
        }

        private async Task<bool> IsMagnemiteDealerAsync(string? dealerCode)
        {
            if (string.IsNullOrWhiteSpace(dealerCode))
                return false;

            var dealer = await _dealerMasterService.GetDealerByCode(dealerCode.Trim());
            return dealer?.Compname?.Contains("MAGNEMITE MOTO LLP", StringComparison.OrdinalIgnoreCase) == true;
        }

        private async Task<string?> ValidateDealerEmployeeDesignationAsync(
            EmployeeMaster employee,
            bool isMagnemiteDealer)
        {
            if (!int.TryParse(employee.Designation, out var designationId))
                return "Select a dealer employee designation.";

            var designation = (await _designationService.Get())
                .FirstOrDefault(item => item.DesignationId == designationId);
            if (designation == null ||
                !(string.Equals(designation.ApplicableTo, "DealerEmployee", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(designation.ApplicableTo, "Both", StringComparison.OrdinalIgnoreCase)))
            {
                return "Select a designation applicable to Dealer Employees.";
            }

            if (!isMagnemiteDealer)
                return null;

            var normalizedName = new string(designation.DesignationName
                .ToLowerInvariant()
                .Where(char.IsLetterOrDigit)
                .ToArray());
            var allowedDesignations = new HashSet<string>(StringComparer.Ordinal)
            {
                "captain",
                "vicecaptain",
                "supervisor",
                "salesexecutive",
                "salesexecutives",
                "serviceengineer"
            };

            return allowedDesignations.Contains(normalizedName)
                ? null
                : "Select Captain, Vice Captain, Supervisor, Sales Executive, or Service Engineer.";
        }

        private static string? ValidateMagnemiteEmployeeLogin(EmployeeMaster employee)
        {
            if (string.IsNullOrWhiteSpace(employee.EmailId))
                return "Employee Email ID is required for Magnemite dealer employees.";

            if (string.IsNullOrWhiteSpace(employee.LocationCode))
                return "At least one dealer location is required for Magnemite dealer employees.";

            if (!string.IsNullOrWhiteSpace(employee.LocationLoginId) &&
                !string.Equals(employee.EmailId.Trim(), employee.LocationLoginId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return "Location Login ID must match the Employee Email ID.";
            }

            return null;
        }

        private async Task<string?> ValidateLoginPasswordAsync(EmployeeMaster employee)
        {
            if (string.IsNullOrWhiteSpace(employee.EmailId) ||
                !string.IsNullOrWhiteSpace(employee.Password))
            {
                return null;
            }

            var existingUser = await _userManager.FindByEmailAsync(employee.EmailId.Trim());
            return existingUser == null
                ? "Set a password before creating a new employee login."
                : null;
        }

        private async Task SyncEmployeeFunctionalRoles(ApplicationUser user, List<RoleMappingDto>? roleMappings)
        {
            var desiredRoleNames = (roleMappings ?? new List<RoleMappingDto>())
                .Where(m => !string.IsNullOrWhiteSpace(m.RoleName))
                .Select(m => m.RoleName.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var currentRoles = await _userManager.GetRolesAsync(user);

            var toRemove = currentRoles
                .Where(r => !r.Equals("Employee", StringComparison.OrdinalIgnoreCase) &&
                            !desiredRoleNames.Contains(r, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (toRemove.Any())
                await _userManager.RemoveFromRolesAsync(user, toRemove);

            foreach (var roleName in desiredRoleNames)
            {
                if (!await _roleManager.RoleExistsAsync(roleName))
                    continue;

                if (!currentRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
                    await _userManager.AddToRoleAsync(user, roleName);
            }
        }
    }
}