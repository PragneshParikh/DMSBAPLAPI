using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Helpers
{
    /// <summary>
    /// 02.01.2027 labour of the vehicle's MODEL (Labour Rate Master: model-wise Oemmodelname, part-wise ModelName).
    /// A labour row fits when every word of its model name is in one of the vehicle's model names (OEM model name,
    /// item name, job card model): "RUV Max" fits "RUV 350 MAX Astro Blue Black", "RUV EX" does not. A row without a
    /// model name fits every model; vehicle model unknown = every row fits.
    /// Used by the Repair Bill (labour list, labour of a part, labour of material transfer parts) and the estimate.
    /// </summary>
    public static class ModelMatch
    {
        public static HashSet<string> Words(string? v) =>
            new((v ?? "").ToUpperInvariant().Split(new[] { ' ', '-', '_', '/', '(', ')', ',', '.' }, StringSplitOptions.RemoveEmptyEntries));

        public static Func<string?, bool> Filter(IEnumerable<string?> vehicleNames)
        {
            var sets = vehicleNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(Words).Where(w => w.Count > 0).ToList();
            if (sets.Count == 0) return _ => true;
            return labourModel =>
            {
                var w = Words(labourModel);
                return w.Count == 0 || sets.Any(s => w.All(s.Contains));
            };
        }

        /// <summary>"OOWAH SM CLOUD WHITE (Cloud White)" -> "OOWAH SM CLOUD WHITE"</summary>
        public static string StripColour(string? v)
        {
            var s = (v ?? "").Trim();
            var i = s.IndexOf('(');
            return i > 0 ? s.Substring(0, i).Trim() : s;
        }

        /// <summary>Model names of a vehicle: the given name, its Item Master OEM model, and (chassis) the OEM model of
        /// the chassis' item code.</summary>
        public static async Task<List<string>> VehicleNamesAsync(BapldmsvadContext ctx, string? modelName, string? chassisNo)
        {
            var names = new List<string>();
            var m = StripColour(modelName);
            if (!string.IsNullOrWhiteSpace(m) && !m.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                names.Add(m);
                var oem = await ctx.ItemMasters.AsNoTracking().Where(i => i.Itemname == m && i.Oemmodelname != null)
                    .Select(i => i.Oemmodelname).FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(oem)) names.Add(oem!);
            }
            if (!string.IsNullOrWhiteSpace(chassisNo))
            {
                var ch = chassisNo.Trim();
                var oem = await (from c in ctx.ChassisDetails.AsNoTracking()
                                 join i in ctx.ItemMasters.AsNoTracking() on c.ItemCode equals i.Itemcode
                                 where c.ChassisNo == ch
                                 select new { i.Oemmodelname, i.Itemname }).FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(oem?.Oemmodelname)) names.Add(oem!.Oemmodelname!);
                if (!string.IsNullOrWhiteSpace(oem?.Itemname)) names.Add(oem!.Itemname!);
            }
            return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Part-wise labour rows of the vehicle's model and the customer's city tier (tier 0 / empty = every
        /// tier; when no row of the tier exists for a labour code, any tier is used), one row per part + labour code.</summary>
        public static List<PartWiseLabourMaster> PickPartLabour(IEnumerable<PartWiseLabourMaster> rows, Func<string?, bool> fitsModel,
            int? cityTier, string? dealerCode = null)
        {
            return rows.Where(r => !string.IsNullOrWhiteSpace(r.LabourCode) && fitsModel(r.ModelName))
                .GroupBy(r => ((r.PartCode ?? "").Trim().ToUpper(), r.LabourCode!.Trim().ToUpper()))
                .Select(g => g
                    .OrderBy(r => cityTier.HasValue && r.CityTier == cityTier ? 0 : (r.CityTier == null || r.CityTier == 0 ? 1 : 2))
                    .ThenByDescending(r => dealerCode != null && r.DealerCode == dealerCode)
                    .ThenByDescending(r => r.EffectiveDate ?? r.CreatedDate)
                    .First())
                .ToList();
        }
    }
}
