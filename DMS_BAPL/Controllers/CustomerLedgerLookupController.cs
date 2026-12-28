// DMS_BAPL\Controllers\CustomerLedgerLookupController.cs
// 28.12.2026 "Change customer ledger" on the B2C / B2B job card forms: the dealer's customer ledgers (Customer Ledger page).
//   GET api/customer-ledger-lookup?term=&dealerCode=      at most 30, name / mobile / ledger code containing the text
// Dealer scope: SuperAdmin / Admin the dealerCode asked for (all dealers when none); everyone else only the token's dealer.
// Page right: the job card page's button "Change customer ledger" (MenuActionCatalog extras of pages 23 and 160).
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
        private readonly BapldmsvadContext _db;
        public CustomerLedgerLookupController(BapldmsvadContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] string? term, [FromQuery] string? dealerCode, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(GetUserInfoFromToken.GetUserIdFromToken(HttpContext))) return Unauthorized();
            var isAdmin = GetUserInfoFromToken.GetUserGroup(HttpContext);
            var dc = (isAdmin ? dealerCode : GetUserInfoFromToken.GetDealerCodeFromToken(HttpContext))?.Trim();
            if (!isAdmin && string.IsNullOrWhiteSpace(dc)) return Forbid();
            var t = (term ?? "").Trim();

            var q = _db.LedgerMasters.AsNoTracking()
                .Where(l => l.LedgerType == "Party");   // Customer Ledger page, Ledger Type = Party
            if (!string.IsNullOrWhiteSpace(dc)) q = q.Where(l => l.DealerCode == dc);
            if (t.Length > 0)
                q = q.Where(l => (l.LedgerName != null && l.LedgerName.Contains(t)) || (l.MobileNumber != null && l.MobileNumber.Contains(t))
                              || (l.LedgerCode != null && l.LedgerCode.Contains(t)));

            var rows = await q.OrderBy(l => l.LedgerName).Take(30)
                .Select(l => new
                {
                    id = l.Id,
                    ledgerCode = l.LedgerCode,
                    ledgerName = l.LedgerName,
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
                })
                .ToListAsync(ct);
            return Ok(rows);
        }
    }
}
