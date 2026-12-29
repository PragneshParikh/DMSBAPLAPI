// DMS_BAPL\Controllers\CustomerLedgerLookupController.cs
// 28.12.2026 "Change customer ledger" on the B2C / B2B job card forms: the dealer's customer ledgers (Customer Ledger page).
//   GET api/customer-ledger-lookup?term=&dealerCode=&ledgerType=   at most 30, name / mobile / ledger code containing the text
// 29.12.2026 Ledger Type "Job" = the customer a job card is made for when it is not the sale customer (Party). The sale stays as it
// is; each job card keeps its own customer details (JobCardCustomer), so older job cards / service history keep theirs.
//   ledgerType = Party (default) | Job
//   GET api/customer-ledger-lookup/{id}                 one ledger, same fields (the Job ledger just added from the job card)
//   GET api/customer-ledger-lookup/last-job?chassisNo=  the Job ledger of this chassis's latest job card (204 when that job card
//                                                       was not for a Job ledger) - a new job card starts with that customer
// Dealer scope: SuperAdmin / Admin the dealerCode asked for (all dealers when none); everyone else only the token's dealer.
// Page rights: the job card page's buttons "Change customer ledger" (Party) and "Add Job customer" (Job) - pages 23 and 160.
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Api.Controllers
{
    [Route("api/customer-ledger-lookup")]
    [ApiController]
    public class CustomerLedgerLookupController : ControllerBase
    {
        public const string Party = "Party";
        public const string Job = "Job";
        private readonly BapldmsvadContext _db;
        public CustomerLedgerLookupController(BapldmsvadContext db) { _db = db; }

        /// <summary>(isAdmin, dealer code to filter on or null for all); null result = not allowed</summary>
        private (bool ok, string? dealer) Scope(string? asked)
        {
            if (string.IsNullOrEmpty(GetUserInfoFromToken.GetUserIdFromToken(HttpContext))) return (false, null);
            var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            var dc = (isAdmin ? asked : GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext))?.Trim();
            if (!isAdmin && string.IsNullOrWhiteSpace(dc)) return (false, null);
            return (true, string.IsNullOrWhiteSpace(dc) ? null : dc);
        }

        private static IQueryable<object> Shape(IQueryable<LedgerMaster> q) => q.Select(l => new
        {
            id = l.Id,
            ledgerCode = l.LedgerCode,
            ledgerName = l.LedgerName,
            ledgerType = l.LedgerType,
            mobileNumber = l.MobileNumber,
            alternateMobileNo = l.AlternateMobileNo,
            email = l.EMail,
            address1 = l.Address,
            address2 = l.Address2,
            city = l.CityNavigation != null ? l.CityNavigation.CityName : null,
            state = l.StateNavigation != null ? l.StateNavigation.StateName : null,
            pin = l.Pin,
            gstNo = l.Gstno,
            dealerCode = l.DealerCode
        });

        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] string? term, [FromQuery] string? dealerCode, [FromQuery] string? ledgerType, CancellationToken ct)
        {
            var (ok, dc) = Scope(dealerCode);
            if (!ok) return Forbid();
            var type = string.Equals(ledgerType, Job, StringComparison.OrdinalIgnoreCase) ? Job : Party;
            var t = (term ?? "").Trim();

            var q = _db.LedgerMasters.AsNoTracking().Where(l => l.LedgerType == type);
            if (dc != null) q = q.Where(l => l.DealerCode == dc);
            if (t.Length > 0)
                q = q.Where(l => (l.LedgerName != null && l.LedgerName.Contains(t)) || (l.MobileNumber != null && l.MobileNumber.Contains(t))
                              || (l.LedgerCode != null && l.LedgerCode.Contains(t)));

            return Ok(await Shape(q.OrderBy(l => l.LedgerName).Take(30)).ToListAsync(ct));
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Get(int id, CancellationToken ct)
        {
            var (ok, dc) = Scope(null);
            if (!ok) return Forbid();
            var q = _db.LedgerMasters.AsNoTracking().Where(l => l.Id == id && (l.LedgerType == Party || l.LedgerType == Job));
            if (dc != null) q = q.Where(l => l.DealerCode == dc);
            var row = await Shape(q).FirstOrDefaultAsync(ct);
            return row == null ? NotFound(new { success = false, message = "Customer ledger not found." }) : Ok(row);
        }

        [HttpGet("last-job")]
        public async Task<IActionResult> LastJob([FromQuery] string? chassisNo, [FromQuery] string? dealerCode, [FromQuery] int? exceptJobCardId, CancellationToken ct)
        {
            var (ok, dc) = Scope(dealerCode);
            if (!ok) return Forbid();
            var chassis = (chassisNo ?? "").Trim();
            if (chassis.Length == 0) return NoContent();

            // latest live job card of this chassis (this dealer) that names a customer ledger
            var jobs = _db.JobCardCustomers.AsNoTracking()
                .Where(c => c.CustomerLedgerId != null && c.JobCardHeader.Chassisno == chassis && c.JobCardHeader.IsDelete != true);
            if (dc != null) jobs = jobs.Where(c => c.JobCardHeader.DealerCode == dc);
            if (exceptJobCardId is > 0) jobs = jobs.Where(c => c.JobCardHeaderId != exceptJobCardId);
            var ledgerId = await jobs.OrderByDescending(c => c.JobCardHeaderId).Select(c => c.CustomerLedgerId).FirstOrDefaultAsync(ct);
            if (ledgerId == null) return NoContent();

            var row = await Shape(_db.LedgerMasters.AsNoTracking().Where(l => l.Id == ledgerId && l.LedgerType == Job)).FirstOrDefaultAsync(ct);
            return row == null ? NoContent() : Ok(row);
        }
    }
}
