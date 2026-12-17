using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Repositories.BgEmployeeMasterRepo;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.ViewModels;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.BgEmployeeMasterService
{
    public class BgEmployeeMasterService : IBgEmployeeMasterService
    {
        private readonly IBgEmployeeMasterRepo _repo;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;

        public BgEmployeeMasterService(
            IBgEmployeeMasterRepo repo,
            UserManager<ApplicationUser> userManager,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration)
        {
            _repo = repo;
            _userManager = userManager;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        }

        // =====================================================
        // TSM ERP LOOKUP (GET, pull)
        // =====================================================

        public async Task<TsmEntryViewModel?> FetchTsmDetailsAsync(string tsmCode)
        {
            if (string.IsNullOrWhiteSpace(tsmCode))
                return null;

            var client = _httpClientFactory.CreateClient("TsmApi");
            var response = await client.GetAsync($"api/erptsmmaster/TSMEntry?tsmcode={Uri.EscapeDataString(tsmCode)}");

            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync();
            var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };

            return System.Text.Json.JsonSerializer.Deserialize<TsmEntryViewModel>(json, options);
        }

        public async Task<List<(string Attempt, int StatusCode, string Body)>> FetchTsmRawAsync(string tsmCode)
        {
            var client = _httpClientFactory.CreateClient("TsmApi");
            var results = new List<(string, int, string)>();

            var attempts = new (string Label, HttpRequestMessage Request)[]
            {
                ("GET-query", new HttpRequestMessage(HttpMethod.Get,
                    $"api/erptsmmaster/TSMEntry?tsmcode={Uri.EscapeDataString(tsmCode)}")),
                ("GET-path", new HttpRequestMessage(HttpMethod.Get,
                    $"api/erptsmmaster/TSMEntry/{Uri.EscapeDataString(tsmCode)}")),
                ("POST-body", new HttpRequestMessage(HttpMethod.Post, "api/erptsmmaster/TSMEntry")
                {
                    Content = new StringContent(
                        System.Text.Json.JsonSerializer.Serialize(new { tsmcode = tsmCode }),
                        Encoding.UTF8, "application/json")
                }),
            };

            foreach (var (label, request) in attempts)
            {
                try
                {
                    var response = await client.SendAsync(request);
                    var body = await response.Content.ReadAsStringAsync();
                    results.Add((label, (int)response.StatusCode, body));
                }
                catch (Exception ex)
                {
                    results.Add((label, 0, ex.Message));
                }
            }

            return results;
        }

        // =====================================================
        // TSM ENTRY CONSUMER (POST, push/upsert)
        // =====================================================

        public async Task<BgEmployeeMaster> ConsumeTsmEntryAsync(TsmEntryPayload payload)
        {
            if (payload == null || string.IsNullOrWhiteSpace(payload.TsmCode))
                throw new ArgumentException("tsmcode is required.");

            var existing = (await _repo.Get())
                .FirstOrDefault(e => e.TsmCode == payload.TsmCode);

            var model = new BgEmployeeViewModel
            {
                Id = existing?.Id ?? 0,
                TsmCode = payload.TsmCode,
                AreaOfficeId = payload.AreaOfficeId,
                Gender = payload.Gender,
                Mobile = payload.MobileNo,
                EmailId = payload.Email?.Trim().ToLowerInvariant(),
                ReportingTo = payload.TsmHeadCode,
                IsActive = payload.EStatus != "N",
                ProfileImage = string.IsNullOrWhiteSpace(payload.Photo) ? existing?.ProfileImage : payload.Photo,
                CreatedBy = existing?.CreatedBy ?? "TSM-Sync",
                UpdatedBy = "TSM-Sync",
                CreatedDate = existing?.CreatedDate ?? DateTime.Now,
                UpdatedDate = DateTime.Now,
                MappedZones = existing?.MappedZones ?? string.Empty,
                MappedZoneIds = existing?.MappedZoneIds ?? string.Empty,
                MappedZoneMasterIds = existing?.MappedZoneMasterIds ?? string.Empty,
                MappedEmployeeIds = existing?.MappedEmployeeIds,
                MappedEmployees = existing?.MappedEmployees,
                Pincode = payload.Pincode ?? existing?.Pincode,
                DealerCode = existing?.DealerCode,
                LocationCode = existing?.LocationCode,
                Department = payload.Department ?? existing?.Department,
                DesignationId = existing?.DesignationId,
                ProfileId = existing?.ProfileId,
                EmployeeCode = !string.IsNullOrWhiteSpace(existing?.EmployeeCode)
                                ? existing!.EmployeeCode
                                : payload.TsmCode,

                Email = existing?.Email,
                Password = !string.IsNullOrWhiteSpace(payload.Pwd) ? payload.Pwd : existing?.Password,

                // ---- NEW ----
                Address1 = payload.Address1 ?? existing?.Address1,
                Address2 = payload.Address2 ?? existing?.Address2,
                IsAccepted = payload.IsAccepted ?? existing?.IsAccepted ?? false,
            };

            // Split tsmname -> firstName/lastName
            var fullName = (payload.TsmName ?? string.Empty).Trim();
            var spaceIdx = fullName.IndexOf(' ');
            if (spaceIdx > -1)
            {
                model.FirstName = fullName.Substring(0, spaceIdx);
                model.LastName = fullName.Substring(spaceIdx + 1);
            }
            else
            {
                model.FirstName = fullName;
                model.LastName = string.Empty;
            }

            // Dates
            model.DateOfJoin = ParseDate(payload.Doa) ?? existing?.DateOfJoin;
            model.DateOfBirth = ParseDate(payload.Dob) ?? existing?.DateOfBirth;
            model.EffectiveDate = ParseDate(payload.Doe) ?? existing?.EffectiveDate;

            // FIXED: payload now sends numeric FK ids directly, no lookup needed.
            model.State = payload.State ?? existing?.State;
            model.City = payload.City ?? existing?.City;

            if (existing != null)
            {
                await Update(model);
                return (await _repo.GetById(existing.Id))!;
            }
            else
            {
                return await Create(model);
            }
        }

        // =====================================================
        // TSM ENTRY UPDATE (PUT, update-only — no implicit insert)
        // =====================================================

        public async Task<BgEmployeeMaster?> UpdateTsmEntryAsync(TsmEntryPayload payload)
        {
            if (payload == null || string.IsNullOrWhiteSpace(payload.TsmCode))
                throw new ArgumentException("tsmcode is required.");

            var existing = (await _repo.Get())
                .FirstOrDefault(e => e.TsmCode == payload.TsmCode);

            // FIXED: previously fell through to Create() with a null
            // EmployeeCode when no match was found. PUT should never
            // create — the caller (controller) turns this into 404.
            if (existing == null)
                return null;

            var model = new BgEmployeeViewModel
            {
                Id = existing.Id,
                TsmCode = payload.TsmCode,
                AreaOfficeId = payload.AreaOfficeId,
                Gender = payload.Gender,
                Mobile = payload.MobileNo,
                EmailId = payload.Email?.Trim().ToLowerInvariant(),
                ReportingTo = payload.TsmHeadCode,
                IsActive = payload.EStatus != "N",
                ProfileImage = string.IsNullOrWhiteSpace(payload.Photo) ? existing.ProfileImage : payload.Photo,
                CreatedBy = existing.CreatedBy,
                UpdatedBy = "TSM-Sync",
                CreatedDate = existing.CreatedDate,
                UpdatedDate = DateTime.Now,
                MappedZones = existing.MappedZones ?? string.Empty,
                MappedZoneIds = existing.MappedZoneIds ?? string.Empty,
                MappedZoneMasterIds = existing.MappedZoneMasterIds ?? string.Empty,
                MappedEmployeeIds = existing.MappedEmployeeIds,
                MappedEmployees = existing.MappedEmployees,
                Pincode = payload.Pincode ?? existing.Pincode,
                DealerCode = existing.DealerCode,
                LocationCode = existing.LocationCode,
                Department = payload.Department ?? existing.Department,
                DesignationId = existing.DesignationId,
                ProfileId = existing.ProfileId,
                EmployeeCode = existing.EmployeeCode,
                Email = existing.Email,
                Password = !string.IsNullOrWhiteSpace(payload.Pwd) ? payload.Pwd : existing.Password,

                // ---- NEW ----
                Address1 = payload.Address1 ?? existing.Address1,
                Address2 = payload.Address2 ?? existing.Address2,
                IsAccepted = payload.IsAccepted ?? existing.IsAccepted,
            };

            // Split tsmname -> firstName/lastName
            var fullName = (payload.TsmName ?? string.Empty).Trim();
            var spaceIdx = fullName.IndexOf(' ');
            model.FirstName = spaceIdx > -1 ? fullName.Substring(0, spaceIdx) : fullName;
            model.LastName = spaceIdx > -1 ? fullName.Substring(spaceIdx + 1) : string.Empty;

            model.DateOfJoin = ParseDate(payload.Doa) ?? existing.DateOfJoin;
            model.DateOfBirth = ParseDate(payload.Dob) ?? existing.DateOfBirth;
            model.EffectiveDate = ParseDate(payload.Doe) ?? existing.EffectiveDate;

            // FIXED: honor payload.State / payload.City directly.
            model.State = payload.State ?? existing.State;
            model.City = payload.City ?? existing.City;

            await Update(model);
            return await _repo.GetById(existing.Id);
        }

        private static DateTime? ParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            return DateTime.TryParseExact(value, "dd/MM/yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var result)
                ? result
                : (DateTime?)null;
        }

        // =====================================================
        // GET / GET BY ID
        // =====================================================

        public async Task<IEnumerable<BgEmployeeMaster>> Get()
        {
            try { return await _repo.Get(); }
            catch { throw; }
        }

        public async Task<BgEmployeeMaster?> GetById(int id)
        {
            try
            {
                var employee = await _repo.GetById(id);
                if (employee is null)
                    return null;
                var acting = await _repo.GetActingManager(id);
                if (acting is not null)
                {
                    employee.ActingManagerEmployeeId = acting.DelegateEmployeeId;
                    employee.ActingManagerName = acting.DelegateName;
                    employee.ActingManagerEffectiveFrom = acting.EffectiveFrom;
                    employee.ActingManagerEffectiveUntil = acting.EffectiveUntil;
                }
                return employee;
            }
            catch { throw; }
        }

        // =====================================================
        // CREATE
        // =====================================================

        public async Task<BgEmployeeMaster> Create(BgEmployeeViewModel model)
        {
            try
            {
                model.EmailId = model.EmailId?.Trim().ToLowerInvariant();
                if (!model.DesignationId.HasValue ||
                    !await _repo.IsActiveDesignationForDepartment(model.Department, model.DesignationId.Value))
                    throw new InvalidOperationException("The selected designation is not active in the selected department.");

                var existingEmployee = await _repo.GetByEmail(model.EmailId);
                if (existingEmployee != null)
                    throw new InvalidOperationException("An employee with this email already exists.");

                // 26.11.2026 - check the password against the Identity rules BEFORE saving anything
                if (!string.IsNullOrWhiteSpace(model.EmailId) && !string.IsNullOrWhiteSpace(model.Password))
                {
                    var pwdError = await ValidatePasswordAsync(model.EmailId, model.Password);
                    if (pwdError != null)
                        throw new InvalidOperationException($"Password not accepted: {pwdError}");
                }

                var entity = MapToEntity(model);
                entity.CreatedBy = model.CreatedBy ?? "admin";
                entity.CreatedDate = DateTime.Now;
                entity.UpdatedBy = model.CreatedBy ?? "admin";
                entity.UpdatedDate = DateTime.Now;
                var savedEmployee = await _repo.Create(entity);

                // 27.11.2026 - take the dealers off other employees only AFTER this employee is saved:
                // a failed save used to leave the other employees without their dealers
                await UnassignConflictingDealers(model.DealerCode, excludeEmployeeId: savedEmployee.Id);

                if (model.RoleMappings?.Any() == true)
                    await _repo.SaveRoleMappings(savedEmployee.Id, model.RoleMappings);
                await _repo.SaveActingManager(
                    savedEmployee.Id,
                    model.ActingManagerEmployeeId,
                    model.ActingManagerEffectiveFrom,
                    model.ActingManagerEffectiveUntil,
                    model.CreatedBy ?? "admin");

                // 26.11.2026 - login creation used to fail silently (only Console.WriteLine), so the
                // employee was saved without an AspNetUsers row and could never log in.
                if (!string.IsNullOrWhiteSpace(savedEmployee.EmailId))
                {
                    var loginError = await EnsureEmployeeLoginAsync(savedEmployee.EmailId, model.Password, resetPassword: false);
                    if (loginError != null)
                        throw new InvalidOperationException($"Employee saved, but the login was not created: {loginError} Fix it and click Update.");
                }

                return savedEmployee;
            }
            catch { throw; }
        }

        // =====================================================
        // UPDATE
        // =====================================================

        public async Task<int> Update(BgEmployeeViewModel model)
        {
            try
            {
                if (!model.DesignationId.HasValue ||
                    !await _repo.IsActiveDesignationForDepartment(model.Department, model.DesignationId.Value))
                    throw new InvalidOperationException("The selected designation is not active in the selected department.");

                var entity = MapToEntity(model);
                entity.UpdatedBy = model.UpdatedBy ?? "admin";
                entity.UpdatedDate = DateTime.Now;

                var result = await _repo.Update(entity);

                // 27.11.2026 - only after this employee saved (see Create)
                if (result > 0)
                    await UnassignConflictingDealers(model.DealerCode, excludeEmployeeId: model.Id);

                await _repo.SaveRoleMappings(model.Id, model.RoleMappings ?? new List<RoleMappingDto>());
                if (result > 0)
                {
                    await _repo.SaveActingManager(
                        model.Id,
                        model.ActingManagerEmployeeId,
                        model.ActingManagerEffectiveFrom,
                        model.ActingManagerEffectiveUntil,
                        model.UpdatedBy ?? "admin");
                }

                // 26.11.2026 - Update never touched the login: an employee saved without a login (or whose
                // login creation failed) could never sign in, and a changed password was never applied.
                if (result > 0 && !string.IsNullOrWhiteSpace(model.EmailId))
                {
                    var loginError = await EnsureEmployeeLoginAsync(model.EmailId.Trim().ToLowerInvariant(), model.Password, resetPassword: true);
                    if (loginError != null)
                        throw new InvalidOperationException($"Employee updated, but the login could not be saved: {loginError}");
                }

                return result;
            }
            catch { throw; }
        }

        // =====================================================
        // LOGIN (AspNetUsers) - 26.11.2026
        // =====================================================

        private async Task<string?> ValidatePasswordAsync(string email, string password)
        {
            var probe = new ApplicationUser { UserName = email, Email = email };
            var errors = new List<string>();
            foreach (var v in _userManager.PasswordValidators)
            {
                var r = await v.ValidateAsync(_userManager, probe, password);
                if (!r.Succeeded) errors.AddRange(r.Errors.Select(e => e.Description));
            }
            return errors.Count == 0 ? null : string.Join(" ", errors.Distinct());
        }

        /// <summary>
        /// Makes sure the employee can log in: creates the AspNetUsers row (role "Employee") when missing,
        /// adds the role when missing, and - when resetPassword and a password is given - sets that password.
        /// Returns null when OK, otherwise the reason.
        /// </summary>
        private async Task<string?> EnsureEmployeeLoginAsync(string email, string? password, bool resetPassword)
        {
            var user = await _userManager.FindByNameAsync(email) ?? await _userManager.FindByEmailAsync(email);

            if (user == null)
            {
                user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                var pwd = !string.IsNullOrWhiteSpace(password) ? password : StringConstants.BgEmployeeDefaultPassword;
                var created = await _userManager.CreateAsync(user, pwd);
                if (!created.Succeeded)
                    return string.Join(" ", created.Errors.Select(e => e.Description));
            }
            else if (resetPassword && !string.IsNullOrWhiteSpace(password) && !await _userManager.CheckPasswordAsync(user, password))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var reset = await _userManager.ResetPasswordAsync(user, token, password);
                if (!reset.Succeeded)
                    return string.Join(" ", reset.Errors.Select(e => e.Description));
            }

            if (!await _userManager.IsInRoleAsync(user, StringConstants.BgEmployeeText))
            {
                var role = await _userManager.AddToRoleAsync(user, StringConstants.BgEmployeeText);
                if (!role.Succeeded)
                    return string.Join(" ", role.Errors.Select(e => e.Description));
            }

            // a locked-out login (too many wrong passwords) is released when the admin saves the employee
            if (await _userManager.IsLockedOutAsync(user))
                await _userManager.SetLockoutEndDateAsync(user, null);

            return null;
        }

        public async Task<int> UpdateStatus(int id, bool isActive)
            => await _repo.UpdateStatus(id, isActive);

        public async Task<int> Delete(int id)
        {
            // 27.11.2026 - the AspNetUsers login stays (other tables may point to it) but is locked,
            // so a deleted employee can no longer sign in. Saving a new employee with the same email unlocks it.
            var emp = await _repo.GetById(id);
            var rows = await _repo.Delete(id);
            if (rows > 0 && !string.IsNullOrWhiteSpace(emp?.EmailId))
            {
                var email = emp!.EmailId!.Trim().ToLowerInvariant();
                var user = await _userManager.FindByNameAsync(email) ?? await _userManager.FindByEmailAsync(email);
                if (user != null)
                {
                    await _userManager.SetLockoutEnabledAsync(user, true);
                    await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
                }
            }
            return rows;
        }

        public Task<BgEmployeeMaster?> GetByEmail(string email) => _repo.GetByEmail(email);

        private static BgEmployeeMaster MapToEntity(BgEmployeeViewModel model)
        {
            return new BgEmployeeMaster
            {
                Id = model.Id,
                EmployeeCode = model.EmployeeCode,
                TsmCode = model.TsmCode,
                AreaOfficeId = model.AreaOfficeId,
                FirstName = model.FirstName,
                LastName = model.LastName,
                Gender = model.Gender,
                Mobile = model.Mobile,
                State = model.State,
                City = model.City,
                Pincode = model.Pincode,
                DateOfBirth = model.DateOfBirth,
                DateOfJoin = model.DateOfJoin,
                EffectiveDate = model.EffectiveDate,
                ReportingTo = model.ReportingTo,
                IsActive = model.IsActive,
                Department = model.Department,
                DesignationId = model.DesignationId
                    ?? throw new InvalidOperationException("DesignationId is required."),
                PayrollCode = model.PayrollCode,
                DateOfAnniversary = model.DateOfAnniversary,
                PANNo = model.PANNo,
                Qualification = model.Qualification,
                LedgerCode = model.LedgerCode,
                MethodOfPayment = model.MethodOfPayment,
                BankName = model.BankName,
                IFSCCode = model.IFSCCode,
                MICRCode = model.MICRCode,
                AccountNo = model.AccountNo,
                LoginRequired = model.LoginRequired,
                DateOfExit = model.DateOfExit,
                BaseLocation = model.BaseLocation,
                ZoneCode = model.ZoneCode,
                ProfileId = model.ProfileId,
                EmailId = model.EmailId,
                Email = model.Email,
                Password = model.Password,
                MappedZones = model.MappedZones,
                MappedZoneIds = model.MappedZoneIds,
                MappedZoneMasterIds = model.MappedZoneMasterIds,
                MappedEmployeeIds = model.MappedEmployeeIds,
                MappedEmployees = model.MappedEmployees,
                ProfileImage = model.ProfileImage,
                DealerCode = model.DealerCode,
                LocationCode = model.LocationCode,
                CreatedBy = model.CreatedBy,
                CreatedDate = model.CreatedDate,
                UpdatedBy = model.UpdatedBy,
                UpdatedDate = model.UpdatedDate,

                // ---- NEW ----
                Address1 = model.Address1,
                Address2 = model.Address2,
                IsAccepted = model.IsAccepted,
            };
        }

        private async Task UnassignConflictingDealers(string? dealerCodesCsv, int excludeEmployeeId)
        {
            if (string.IsNullOrWhiteSpace(dealerCodesCsv)) return;

            var incomingCodes = dealerCodesCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim())
                .Where(c => !string.IsNullOrEmpty(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (!incomingCodes.Any()) return;

            var others = (await _repo.Get())
                .Where(e => e.IsActive
                         && e.Id != excludeEmployeeId
                         && !string.IsNullOrWhiteSpace(e.DealerCode))
                .ToList();

            foreach (var other in others)
            {
                var existingCodes = (other.DealerCode ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(c => c.Trim())
                    .Where(c => !string.IsNullOrEmpty(c))
                    .ToList();

                var hasConflict = existingCodes.Any(c => incomingCodes.Contains(c));
                if (!hasConflict) continue;

                var remaining = existingCodes
                    .Where(c => !incomingCodes.Contains(c))
                    .ToList();

                other.DealerCode = string.Join(",", remaining);
                other.UpdatedDate = DateTime.Now;
                other.UpdatedBy = "system";

                await _repo.Update(other);
            }
        }

        public Task<IEnumerable<BgEmployeeRoleMapping>> GetRoleMappings(int employeeId)
            => _repo.GetRoleMappings(employeeId);

        public Task<IEnumerable<AssignedDealerInfo>> GetAssignedDealerCodes(int excludeEmployeeId)
            => _repo.GetAssignedDealerCodes(excludeEmployeeId);

        public async Task<IEnumerable<BgEmployeeListItemViewModel>> GetEmployeeListView()
        {
            var employees = await _repo.GetEmployeeListView();
            foreach (var employee in employees)
            {
                var acting = await _repo.GetActingManager(employee.Id);
                if (acting is null)
                    continue;
                employee.ActingManagerEmployeeId = acting.DelegateEmployeeId;
                employee.ActingManagerName = acting.DelegateName;
                employee.ActingManagerEffectiveFrom = acting.EffectiveFrom;
                employee.ActingManagerEffectiveUntil = acting.EffectiveUntil;
            }
            return employees;
        }

        // =====================================================
        // EXCEL EXPORT
        // =====================================================

        public async Task<byte[]> DownloadBgEmployeeExcel()
        {
            var employees = (await _repo.GetEmployeeListView()).ToList();

            using var stream = new MemoryStream();

            using (var document = SpreadsheetDocument.Create(stream, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook))
            {
                var workbookPart = document.AddWorkbookPart();
                workbookPart.Workbook = new Workbook();

                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                var sheetData = new SheetData();
                worksheetPart.Worksheet = new Worksheet(sheetData);

                var sheets = workbookPart.Workbook.AppendChild(new Sheets());
                sheets.Append(new Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = 1,
                    Name = "BgEmployees"
                });

                var headerRow = new Row();
                string[] headers =
                {
                    "Employee Code", "Employee Name", "Dealer Code", "Dealer Name",
                    "Zone", "Job Roles", "Reporting To", "Created By",
                    "Created On", "Updated On", "Status"
                };
                foreach (var h in headers)
                    headerRow.Append(CreateTextCell(h));
                sheetData.Append(headerRow);

                foreach (var e in employees)
                {
                    var row = new Row();
                    row.Append(CreateTextCell(e.EmployeeCode));
                    row.Append(CreateTextCell(e.EmployeeName));
                    row.Append(CreateTextCell(e.DealerCode));
                    row.Append(CreateTextCell(e.DealerName));
                    row.Append(CreateTextCell(e.Zone));
                    row.Append(CreateTextCell(e.JobRoles));
                    row.Append(CreateTextCell(e.ReportingTo));
                    row.Append(CreateTextCell(e.CreatedBy));
                    row.Append(CreateTextCell(e.CreatedDate.ToString("yyyy-MM-dd")));
                    row.Append(CreateTextCell(e.UpdatedDate?.ToString("yyyy-MM-dd") ?? ""));
                    row.Append(CreateTextCell(e.IsActive ? "Active" : "Inactive"));
                    sheetData.Append(row);
                }

                workbookPart.Workbook.Save();
            }

            return stream.ToArray();
        }

        private static Cell CreateTextCell(string? value)
        {
            return new Cell
            {
                DataType = CellValues.String,
                CellValue = new CellValue(value ?? string.Empty)
            };
        }
    }
}