using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.RepoBillingRepo
{
    public interface IRepoBillingRepo
    {
        Task<JsonResult> GetRepoBillingByChassis(
            string chassis,
            string regNo,
            IReadOnlyCollection<string>? dealerCodes);
    }
}
