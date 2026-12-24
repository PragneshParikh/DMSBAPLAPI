using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Constants;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using MailKit.Search;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.DealerMasterRepository
{
    public class DealerMasterRepo : IDealerMasterRepo
    {
        private readonly BapldmsvadContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private IDbContextTransaction _transaction;


        public DealerMasterRepo(BapldmsvadContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        // Add new dealer
        // Add new dealer
        public async Task<DealerMaster> AddDealerAsync(DealerMasterViewModel dealer, string userId)
        {
            try
            {
                var regDate = ParseDealerRegDate(dealer.RegDate);

                var newDealer = new DealerMaster
                {
                    Compname = dealer.Compname,
                    Compcode = dealer.Compcode,
                    Adress1 = dealer.Adress1,
                    Adress2 = dealer.Adress2,
                    City = dealer.City,
                    State = dealer.State,
                    Pin = dealer.Pin,
                    Pan = dealer.Pan,
                    PhoneOff = dealer.PhoneOff ?? "",
                    Mobile = dealer.Mobile,
                    Email = dealer.Email,
                    Contactperson = dealer.Contactperson,
                    RegDate = regDate,
                    TradCert = dealer.TradCert ?? "",
                    CompgstinNo = dealer.CompgstinNo ?? "",
                    BrandName = dealer.BrandName,
                    CompImage = dealer.CompImage,
                    Dealercode = dealer.Dealercode,
                    Areaofficeid = dealer.Areaofficeid,
                    CinNo = dealer.CinNo,
                    VatNo = dealer.VatNo,
                    IsTcs = dealer.IsTcs,
                    TcsPercent = dealer.TcsPercent,
                    FameiiCode = dealer.FameiiCode,
                    CeditLimit = dealer.CeditLimit,
                    RegAddress = dealer.RegAddress,
                    B2b = dealer.B2b,
                    IsActive = dealer.IsActive,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                };

                await _context.DealerMasters.AddAsync(newDealer);
                // await _context.SaveChangesAsync();

                return newDealer;
            }
            catch
            {
                throw;
            }
        }


        public async Task AddDealerToLedgerAsync(DealerMasterViewModel dealer, string userId)
        {
            var state = await _context.States
                .FirstOrDefaultAsync(s => s.StateName.ToLower() == (dealer.State ?? "").ToLower());

            if (state == null)
                throw new InvalidOperationException($"State '{dealer.State}' was not found in master data.");

            var cityName = (dealer.City ?? "").Trim();
            if (cityName.Length == 0)
                throw new InvalidOperationException("City is required.");

            var city = await _context.Cities
                .FirstOrDefaultAsync(c => c.CityName.ToLower() == cityName.ToLower() && c.StateId == state.StateId);

            // City not in City Master yet: create it under the dealer's state
            // (same approach as the Cogxim import auto-masters).
            if (city == null)
            {
                city = new City
                {
                    CityName = cityName.ToUpper(),
                    StateId = state.StateId,
                    IsActive = true,
                    CreatedBy = userId,
                    CreatedDate = DateTime.Now
                };
                await _context.Cities.AddAsync(city);
                await _context.SaveChangesAsync();   // inside the caller's transaction; gives CityId
            }

            var ledger = new LedgerMaster
            {
                LedgerCode = dealer.Dealercode,
                LedgerName = dealer.Compname,
                DealerCode = dealer.Dealercode,
                LedgerType = "Dealer",
                Gstno = dealer.CompgstinNo,
                Pan = dealer.Pan,
                MobileNumber = dealer.Mobile,
                Address = string.Join(" ", new[] { dealer.Adress1, dealer.Adress2 }
                                .Where(x => !string.IsNullOrEmpty(x))),
                City = city.CityId,
                State = state.StateId,
                Pin = dealer.Pin,
                EMail = dealer.Email,
                LedgerVisibility = "All",
                CreatedBy = userId,
                CreatedDate = DateTime.Now
            };

            await _context.LedgerMasters.AddAsync(ledger);
            //  await _context.SaveChangesAsync();
        }

        // Get all dealers with optional search
        public async Task<List<DealerMaster>> GetAllDealersAsync(string? search)
        {
            try
            {
                IQueryable<DealerMaster> query = _context.DealerMasters;

                if (!string.IsNullOrWhiteSpace(search))
                {
                    query = query.Where(d =>
                        EF.Functions.Like(d.Compname, $"%{search}%") ||
                        EF.Functions.Like(d.Compcode, $"%{search}%") ||
                        EF.Functions.Like(d.Adress1, $"%{search}%") ||
                        EF.Functions.Like(d.Adress2, $"%{search}%") ||
                        EF.Functions.Like(d.City, $"%{search}%") ||
                        EF.Functions.Like(d.State, $"%{search}%") ||
                        EF.Functions.Like(d.Pin, $"%{search}%") ||
                        EF.Functions.Like(d.Pan, $"%{search}%") ||
                        EF.Functions.Like(d.PhoneOff, $"%{search}%") ||
                        EF.Functions.Like(d.Mobile, $"%{search}%") ||
                        EF.Functions.Like(d.Email, $"%{search}%") ||
                        EF.Functions.Like(d.Contactperson, $"%{search}%") ||
                        EF.Functions.Like(d.CompgstinNo, $"%{search}%") ||
                        EF.Functions.Like(d.Dealercode, $"%{search}%") ||
                        EF.Functions.Like(d.TradCert, $"%{search}%") ||

                        // Boolean search
                        (search == "yes" && d.B2b) ||
                        (search == "no" && !d.B2b) ||

                        // Date search
                        d.RegDate.ToString().Contains(search)
                    );
                }

                return await query.OrderByDescending(i => i.CreatedDate).ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        // Get dealer by ID
        public async Task<DealerMaster> GetDealerById(int id)
        {
            try
            {
                return await _context.DealerMasters
                    .Where(i => i.Id == id)
                    .FirstOrDefaultAsync();
            }
            catch
            {
                throw;
            }
        }

        // Get dealer by code
        public async Task<DealerMaster> GetDealerByCode(string dealerCode)
        {
            try
            {
                return await _context.DealerMasters
                    .Where(i => i.Dealercode == dealerCode)
                    .FirstOrDefaultAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<DealerMaster?> UpdateErpPartyCode(string dealerCode, string? erpPartyCode, string userId)
        {
            var dealer = await _context.DealerMasters
                .FirstOrDefaultAsync(item => item.Dealercode == dealerCode);
            if (dealer == null) return null;

            dealer.ErpPartyCode = string.IsNullOrWhiteSpace(erpPartyCode) ? null : erpPartyCode.Trim();
            dealer.UpdatedBy = userId;
            dealer.UpdatedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return dealer;
        }

        // Update dealer
        // Update dealer
        public async Task<DealerMaster?> UpdateDealerAsync(int id, DealerMasterViewModel dealerDto, string userId)
        {
            try
            {
                var existingDealer = await _context.DealerMasters.FindAsync(id);

                if (existingDealer == null)
                    return null;

                var regDate = ParseDealerRegDate(dealerDto.RegDate);

                existingDealer.Compname = dealerDto.Compname;
                existingDealer.Compcode = dealerDto.Compcode;
                existingDealer.Adress1 = dealerDto.Adress1;
                existingDealer.Adress2 = dealerDto.Adress2;
                existingDealer.City = dealerDto.City;
                existingDealer.State = dealerDto.State;
                existingDealer.Pin = dealerDto.Pin;
                existingDealer.Pan = dealerDto.Pan;
                existingDealer.PhoneOff = dealerDto.PhoneOff ?? "";
                existingDealer.Mobile = dealerDto.Mobile;
                existingDealer.Email = dealerDto.Email;
                existingDealer.Contactperson = dealerDto.Contactperson;
                existingDealer.RegDate = regDate;
                existingDealer.TradCert = dealerDto.TradCert ?? "";
                existingDealer.CompgstinNo = dealerDto.CompgstinNo ?? "";
                existingDealer.BrandName = dealerDto.BrandName;
                existingDealer.CompImage = dealerDto.CompImage;
                existingDealer.Dealercode = dealerDto.Dealercode;
                existingDealer.Areaofficeid = dealerDto.Areaofficeid;
                existingDealer.CinNo = dealerDto.CinNo;
                existingDealer.VatNo = dealerDto.VatNo;
                existingDealer.IsTcs = dealerDto.IsTcs;
                existingDealer.TcsPercent = dealerDto.TcsPercent;
                existingDealer.FameiiCode = dealerDto.FameiiCode;
                existingDealer.CeditLimit = dealerDto.CeditLimit;
                existingDealer.RegAddress = dealerDto.RegAddress;
                existingDealer.B2b = dealerDto.B2b;

                existingDealer.UpdatedBy = userId;
                existingDealer.UpdatedDate = DateTime.Now;

                await _context.SaveChangesAsync();

                return existingDealer;
            }
            catch
            {
                throw;
            }
        }

        // Get dealer dropdown list
        public async Task<List<DealerDropdownViewModel>> GetDealerDropdown(string? dealerCode)
        {
            var dealerCodes = await _context.LocationMasters
                .Select(x => x.Dealercode)
                .Distinct()
                .ToListAsync();

            // 26.11.2026 - dealerCode may hold several codes (BG employee mapped to many dealers)
            var wanted = (dealerCode ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(c => !string.Equals(c, "ALL", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var result = await _context.DealerMasters
                .Where(x =>
                    dealerCodes.Contains(x.Dealercode) &&
                    (wanted.Count == 0 || wanted.Contains(x.Dealercode)))
                .Select(x => new DealerDropdownViewModel
                {
                    Id = x.Id,
                    DealerCode = x.Dealercode,
                    DealerName = x.Compname,
                    ErpPartyCode = x.ErpPartyCode
                })
                .OrderBy(x => x.DealerName)
                .ToListAsync();

            return result;
        }

        public async Task BeginTransactionAsync()
        {
            _transaction = await _context.Database.BeginTransactionAsync();
        }

        public async Task CommitTransactionAsync()
        {
            if (_transaction != null)
                await _transaction.CommitAsync();
        }

        public async Task RollbackTransactionAsync()
        {
            if (_transaction != null)
                await _transaction.RollbackAsync();

            // Drop entities of the failed operation from the change tracker. Without this a
            // dealer that failed (e.g. on City) stays "Added" and is inserted by the NEXT
            // row's SaveChanges during Excel import - without its ledger and login.
            _context.ChangeTracker.Clear();
        }

        // True when a ledger already exists for this dealer code.
        public async Task<bool> DealerLedgerExistsAsync(string dealerCode)
        {
            return await _context.LedgerMasters.AnyAsync(l => l.LedgerCode == dealerCode);
        }

        public async Task SaveAsync()
        {
            await _context.SaveChangesAsync();
        }

        public async Task<DealerMaster> EditTradeCertificate(string dealerCode, string tradeCertificate)
        {
            try
            {
                var dealer = await _context.DealerMasters
                    .FirstOrDefaultAsync(d => d.Dealercode == dealerCode);

                if (dealer == null)
                    throw new KeyNotFoundException(StringConstants.DealerNotFound);

                dealer.TradCert = tradeCertificate;
                dealer.UpdatedDate = DateTime.Now;
                dealer.UpdatedBy = GetUserInfoFromToken.GetUserIdFromToken(_httpContextAccessor.HttpContext);

                await _context.SaveChangesAsync();

                return dealer;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<object> UpdateByDealerCode(string userId, DealerMasterViewModel dealerMasterViewModel)
        {
            var existingDealer = await _context.DealerMasters
                .FirstOrDefaultAsync(x => x.Dealercode == dealerMasterViewModel.Dealercode);

            if (existingDealer == null)
                return null;

            existingDealer.Compname = dealerMasterViewModel.Compname;
            existingDealer.Compcode = dealerMasterViewModel.Compcode;
            existingDealer.Adress1 = dealerMasterViewModel.Adress1;
            existingDealer.Adress2 = dealerMasterViewModel.Adress2;
            existingDealer.City = dealerMasterViewModel.City;
            existingDealer.State = dealerMasterViewModel.State;
            existingDealer.Pin = dealerMasterViewModel.Pin;
            existingDealer.Pan = dealerMasterViewModel.Pan;
            existingDealer.PhoneOff = dealerMasterViewModel.PhoneOff ?? string.Empty;
            existingDealer.Mobile = dealerMasterViewModel.Mobile;
            existingDealer.Email = dealerMasterViewModel.Email;
            existingDealer.Contactperson = dealerMasterViewModel.Contactperson;
            existingDealer.RegDate = ParseDealerRegDate(dealerMasterViewModel.RegDate);
            existingDealer.TradCert = dealerMasterViewModel.TradCert ?? string.Empty;
            existingDealer.CompgstinNo = dealerMasterViewModel.CompgstinNo ?? string.Empty;
            existingDealer.BrandName = dealerMasterViewModel.BrandName;
            existingDealer.CompImage = dealerMasterViewModel.CompImage;
            existingDealer.Areaofficeid = dealerMasterViewModel.Areaofficeid;
            existingDealer.CinNo = dealerMasterViewModel.CinNo;
            existingDealer.VatNo = dealerMasterViewModel.VatNo;
            existingDealer.IsTcs = dealerMasterViewModel.IsTcs;
            existingDealer.TcsPercent = dealerMasterViewModel.TcsPercent;
            existingDealer.FameiiCode = dealerMasterViewModel.FameiiCode;
            existingDealer.CeditLimit = dealerMasterViewModel.CeditLimit;
            existingDealer.RegAddress = dealerMasterViewModel.RegAddress;
            existingDealer.B2b = dealerMasterViewModel.B2b;
            existingDealer.IsActive = dealerMasterViewModel.IsActive;
            existingDealer.UpdatedBy = userId;
            existingDealer.UpdatedDate = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return existingDealer;
        }
        async Task<PagedResponse<DealerMaster>> IDealerMasterRepo.GetDealerByPaged(string? searchTerm, int pageIndex, int pageSize, string? dealerCode, string? status, string? city, string? state)
        {
            var query = _context.DealerMasters.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();
                query = query.Where(c => c.Dealercode.Contains(term) ||
                                         c.Compname.Contains(term) ||
                                         c.City.Contains(term) ||
                                         c.State.Contains(term) ||
                                         c.Mobile.Contains(term) ||
                                         c.Email.Contains(term) ||
                                         c.Contactperson.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(dealerCode))
            {
                query = query.Where(c => c.Dealercode == dealerCode);
            }

            // 26.11.2026 Dealer Master filters (status: active / inactive, blank = all)
            var st = (status ?? "").Trim().ToLower();
            if (st == "active") query = query.Where(c => c.IsActive);
            else if (st == "inactive") query = query.Where(c => !c.IsActive);

            if (!string.IsNullOrWhiteSpace(city))
            {
                var ct = city.Trim();
                query = query.Where(c => c.City.Trim() == ct);
            }

            if (!string.IsNullOrWhiteSpace(state))
            {
                var sv = state.Trim();
                query = query.Where(c => c.State.Trim() == sv);
            }

            int totalRecords = await query.CountAsync();

            var items = await query
                .AsNoTracking()
                .OrderByDescending(c => c.CreatedDate)
                .ThenByDescending(c => c.Id)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            int startSrNo = (pageIndex * pageSize) + 1;

            var viewModelItems = items.Select((item, index) => new DealerMaster
            {
                Id = startSrNo + index,
                Compname = item.Compname,
                Compcode = item.Compcode,
                Adress1 = item.Adress1,
                Adress2 = item.Adress2,
                City = item.City,
                State = item.State,
                Pin = item.Pin,
                Pan = item.Pan,
                PhoneOff = item.PhoneOff,
                Mobile = item.Mobile,
                Email = item.Email,
                Contactperson = item.Contactperson,
                RegDate = item.RegDate,
                TradCert = item.TradCert,
                CompgstinNo = item.CompgstinNo,
                BrandName = item.BrandName,
                Dealercode = item.Dealercode,
                ErpPartyCode = item.ErpPartyCode,
                Areaofficeid = item.Areaofficeid,
                CinNo = item.CinNo,
                VatNo = item.VatNo,
                IsTcs = item.IsTcs,
                TcsPercent = item.TcsPercent,
                FameiiCode = item.FameiiCode,
                CeditLimit = item.CeditLimit,
                RegAddress = item.RegAddress,
                B2b = item.B2b,
                IsActive = item.IsActive,
                CreatedBy = item.CreatedBy,
                CreatedDate = item.CreatedDate,
                UpdatedBy = item.UpdatedBy,
                UpdatedDate = item.UpdatedDate
            }).ToList();

            return new PagedResponse<DealerMaster>
            {
                Data = viewModelItems,
                TotalRecords = totalRecords
            };
        }

        /// <summary>26.11.2026 - one row per dealer (code, name, city, state, active) for the Dealer Master filter dropdowns.</summary>
        public async Task<List<DealerFilterOptionViewModel>> GetDealerFilterOptions(string? dealerCode)
        {
            return await _context.DealerMasters
                .AsNoTracking()
                .Where(x => string.IsNullOrEmpty(dealerCode) || x.Dealercode == dealerCode)
                .Select(x => new DealerFilterOptionViewModel
                {
                    DealerCode = x.Dealercode,
                    DealerName = x.Compname,
                    City = x.City,
                    State = x.State,
                    IsActive = x.IsActive
                })
                .OrderBy(x => x.DealerName)
                .ToListAsync();
        }

        public async Task<DealerMaster> GetDealerByEmail(string email)
        {
            try
            {
                return await _context.DealerMasters
                    .FirstOrDefaultAsync(d => d.Email.ToLower() == email.ToLower());
            }
            catch
            {
                throw;
            }
        }

        // Handles: exact "dd/MM/yyyy hh:mm:ss tt" strings, raw Excel serial dates
        // (e.g. "45905.634" when a date-formatted cell is read as text), and any
        // other format .NET can parse.
        private static DateTime ParseDealerRegDate(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                throw new FormatException("Reg Date is required.");

            if (DateTime.TryParseExact(raw, "dd/MM/yyyy hh:mm:ss tt",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
                return exact;

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
                return DateTime.FromOADate(serial);

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed;

            throw new FormatException($"Reg Date '{raw}' is not a recognizable date/time.");
        }
    }
}