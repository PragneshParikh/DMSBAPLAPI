using DMS_BAPL_Data.DBModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Helpers
{
    /// <summary>Latest battery / motor / charger / controller / converter of a chassis (one value per type).</summary>
    public sealed class LiveComponents
    {
        public string? BatteryNo { get; set; }
        public int? BatterySlot { get; set; }
        public string? BatteryMake { get; set; }
        public string? BatteryCapacity { get; set; }
        public string? BatteryChemical { get; set; }
        public string? MotorNo { get; set; }
        public int? MotorSlot { get; set; }
        public string? ChargerNo { get; set; }
        public int? ChargerSlot { get; set; }
        public string? ControllerNo { get; set; }
        public int? ControllerSlot { get; set; }
        public string? ConverterNo { get; set; }
        public int? ConverterSlot { get; set; }
    }

    /// <summary>Current insurance of a chassis: VDN / Vehicle Info (VehicleSaleBillDetails) or ChassisInsurance.</summary>
    public sealed class LiveInsurance
    {
        public string? InsNo { get; set; }
        public DateTime? InsStartDate { get; set; }
        public DateTime? InsExpDate { get; set; }
        public int? InsuranceLedgerId { get; set; }
        public string? InsuranceCompany { get; set; }
        public DateTime? UpdatedOn { get; set; }
    }

    /// <summary>
    /// 01.01.2027 ONE place for the live vehicle master, used by the job card (B2B + B2C), estimate, Vehicle Info
    /// Update and Repo Billing so all of them show the same values.
    /// Components: a chassis has up to 4 battery and 2 motor / charger / controller / converter slots
    /// (ChassisBatteryDetails, several rows per chassis). The value shown for a type is the slot that was CHANGED LAST
    /// (dbo.ChassisComponentLog, written by Vehicle Info Update and the job card); no change logged yet = slot 1
    /// (lowest slot with a value). Each slot's value = its newest row.
    /// Insurance: the sale bill detail (VDN form / Vehicle Info Update) or, for a vehicle without a DMS sale bill,
    /// dbo.ChassisInsurance - the newer of the two wins.
    /// Both new tables come from docs/13_vehicle_master_estimate.sql; if it was not run yet the helper falls back to
    /// slot 1 / the sale bill only (never an error).
    /// </summary>
    public static class VehicleMasterHelper
    {
        public const string Battery = "Battery", Motor = "Motor", Charger = "Charger", Controller = "Controller", Converter = "Converter";

        private sealed class LogRow
        {
            public string ChassisNo { get; set; } = "";
            public string ComponentType { get; set; } = "";
            public int OrderNo { get; set; }
        }

        private sealed class InsRow
        {
            public string ChassisNo { get; set; } = "";
            public string? InsNo { get; set; }
            public DateTime? InsStartDate { get; set; }
            public DateTime? InsExpDate { get; set; }
            public int? InsuranceLedgerId { get; set; }
            public DateTime UpdatedDate { get; set; }
        }

        public static string Key(string? chassisNo) => (chassisNo ?? "").Trim().ToUpper();
        public static string Norm(string? v) => (v ?? "").Replace(" ", "").Replace("-", "").Trim().ToUpper();

        /// <summary>Slot -> newest row of that slot having a value for the component.</summary>
        public static Dictionary<int, ChassisBatteryDetail> Slots(IEnumerable<ChassisBatteryDetail> rows,
            Func<ChassisBatteryDetail, string?> val, Func<ChassisBatteryDetail, int?> slot)
        {
            return rows.Where(r => !string.IsNullOrWhiteSpace(val(r)))
                .GroupBy(r => slot(r) ?? 1)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.UpdatedDate ?? r.CreatedDate).ThenByDescending(r => r.Id).First());
        }

        public static string? SlotValue(IEnumerable<ChassisBatteryDetail> rows, Func<ChassisBatteryDetail, string?> val,
            Func<ChassisBatteryDetail, int?> slot, int orderNo)
        {
            var s = Slots(rows, val, slot);
            return s.TryGetValue(orderNo, out var r) ? val(r)?.Trim() : null;
        }

        /// <summary>Slot changed last for each chassis + type (only types with a log entry).</summary>
        private static async Task<Dictionary<(string, string), int>> LastChangedSlotsAsync(BapldmsvadContext ctx, List<string> keys)
        {
            var result = new Dictionary<(string, string), int>();
            if (keys.Count == 0) return result;
            try
            {
                var json = JsonSerializer.Serialize(keys);
                var rows = await ctx.Database.SqlQuery<LogRow>($@"
                    SELECT ChassisNo, ComponentType, OrderNo FROM (
                        SELECT UPPER(LTRIM(RTRIM(l.ChassisNo))) AS ChassisNo, l.ComponentType, l.OrderNo,
                               ROW_NUMBER() OVER (PARTITION BY l.ChassisNo, l.ComponentType ORDER BY l.ChangedOn DESC, l.Id DESC) AS rn
                        FROM dbo.ChassisComponentLog l
                        WHERE l.ChassisNo IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({json}))
                    ) x WHERE x.rn = 1").ToListAsync();
                foreach (var r in rows) result[(Key(r.ChassisNo), r.ComponentType)] = r.OrderNo;
            }
            catch (Exception ex) { Console.WriteLine($"ChassisComponentLog skipped (run docs/13 SQL): {ex.Message}"); }
            return result;
        }

        public static async Task<Dictionary<string, LiveComponents>> GetLiveComponentsAsync(BapldmsvadContext ctx, IEnumerable<string?> chassisNos)
        {
            var keys = chassisNos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var result = new Dictionary<string, LiveComponents>();
            if (keys.Count == 0) return result;

            var all = await ctx.ChassisBatteryDetails.AsNoTracking().Where(x => keys.Contains(x.ChassisNo)).ToListAsync();
            var last = await LastChangedSlotsAsync(ctx, keys);

            foreach (var g in all.GroupBy(x => Key(x.ChassisNo)))
            {
                var rows = g.ToList();
                (string? No, int? Slot, ChassisBatteryDetail? Row) Pick(string type, Func<ChassisBatteryDetail, string?> val, Func<ChassisBatteryDetail, int?> slot)
                {
                    var s = Slots(rows, val, slot);
                    if (s.Count == 0) return (null, null, null);
                    var chosen = last.TryGetValue((g.Key, type), out var ls) && s.ContainsKey(ls) ? ls : s.Keys.Min();
                    var r = s[chosen];
                    return (val(r)!.Trim(), chosen, r);
                }

                var b = Pick(Battery, x => x.BatteryNo, x => x.BatteryOrderNo);
                var m = Pick(Motor, x => x.MotorNo, x => x.MotorOrderNo);
                var c = Pick(Charger, x => x.ChargerNo, x => x.ChargerOrderNo);
                var co = Pick(Controller, x => x.ControllerNo, x => x.ControllerOrderNo);
                var cv = Pick(Converter, x => x.ConverterNo, x => x.ConverterOrderNo);
                result[g.Key] = new LiveComponents
                {
                    BatteryNo = b.No, BatterySlot = b.Slot,
                    BatteryMake = b.Row?.BatteryMake, BatteryCapacity = b.Row?.BatteryCapacity, BatteryChemical = b.Row?.BatteryChemical,
                    MotorNo = m.No, MotorSlot = m.Slot,
                    ChargerNo = c.No, ChargerSlot = c.Slot,
                    ControllerNo = co.No, ControllerSlot = co.Slot,
                    ConverterNo = cv.No, ConverterSlot = cv.Slot
                };
            }
            return result;
        }

        /// <summary>Writes one change to dbo.ChassisComponentLog (immediately; part of the caller's transaction if any).</summary>
        public static async Task LogChangeAsync(BapldmsvadContext ctx, string chassisNo, string type, int orderNo,
            string? oldNo, string? newNo, string? user, string source)
        {
            try
            {
                var ch = chassisNo.Trim();
                string? o = string.IsNullOrWhiteSpace(oldNo) ? null : oldNo.Trim();
                string? n = string.IsNullOrWhiteSpace(newNo) ? null : newNo.Trim();
                var who = string.IsNullOrWhiteSpace(user) ? source : user;
                await ctx.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT INTO dbo.ChassisComponentLog (ChassisNo, ComponentType, OrderNo, OldNo, ComponentNo, Source, ChangedBy, ChangedOn)
                    VALUES ({ch}, {type}, {orderNo}, {o}, {n}, {source}, {who}, GETDATE())");
            }
            catch (Exception ex) { Console.WriteLine($"ChassisComponentLog write skipped (run docs/13 SQL): {ex.Message}"); }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Insurance
        // ------------------------------------------------------------------------------------------------------------
        public static async Task<Dictionary<string, LiveInsurance>> GetInsuranceAsync(BapldmsvadContext ctx, IEnumerable<string?> chassisNos)
        {
            var keys = chassisNos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var result = new Dictionary<string, LiveInsurance>();
            if (keys.Count == 0) return result;

            var sale = await (from d in ctx.VehicleSaleBillDetails.AsNoTracking()
                              join h in ctx.VehicleSaleBillHeaders.AsNoTracking() on d.VehicleSaleBillId equals h.Id
                              where keys.Contains(d.ChassisNo) && !h.IsDeleted
                                    && ((d.InsNo != null && d.InsNo != "") || d.InsExpDate != null || d.InsuranceLedgerId != null)
                              select new { d.Id, d.ChassisNo, d.InsNo, d.InsStartDate, d.InsExpDate, d.InsuranceLedgerId, When = d.UpdatedDate ?? d.CreatedDate })
                             .ToListAsync();
            foreach (var g in sale.GroupBy(x => Key(x.ChassisNo)))
            {
                var r = g.OrderByDescending(x => x.When).ThenByDescending(x => x.Id).First();
                result[g.Key] = new LiveInsurance { InsNo = r.InsNo, InsStartDate = r.InsStartDate, InsExpDate = r.InsExpDate, InsuranceLedgerId = r.InsuranceLedgerId, UpdatedOn = r.When };
            }

            try
            {
                var json = JsonSerializer.Serialize(keys);
                var own = await ctx.Database.SqlQuery<InsRow>($@"
                    SELECT UPPER(LTRIM(RTRIM(ChassisNo))) AS ChassisNo, InsNo, InsStartDate, InsExpDate, InsuranceLedgerId, UpdatedDate
                    FROM dbo.ChassisInsurance
                    WHERE ChassisNo IN (SELECT CAST(value AS varchar(50)) FROM OPENJSON({json}))").ToListAsync();
                foreach (var r in own)
                {
                    var k = Key(r.ChassisNo);
                    if (result.TryGetValue(k, out var cur) && (cur.UpdatedOn ?? DateTime.MinValue) >= r.UpdatedDate) continue;
                    result[k] = new LiveInsurance { InsNo = r.InsNo, InsStartDate = r.InsStartDate, InsExpDate = r.InsExpDate, InsuranceLedgerId = r.InsuranceLedgerId, UpdatedOn = r.UpdatedDate };
                }
            }
            catch (Exception ex) { Console.WriteLine($"ChassisInsurance skipped (run docs/13 SQL): {ex.Message}"); }

            var ledgerIds = result.Values.Where(v => v.InsuranceLedgerId.HasValue).Select(v => v.InsuranceLedgerId!.Value).Distinct().ToList();
            if (ledgerIds.Count > 0)
            {
                var names = await ctx.LedgerMasters.AsNoTracking().Where(l => ledgerIds.Contains(l.Id))
                    .Select(l => new { l.Id, l.LedgerName }).ToListAsync();
                foreach (var v in result.Values)
                    v.InsuranceCompany = names.FirstOrDefault(n => n.Id == v.InsuranceLedgerId)?.LedgerName;
            }
            return result;
        }

        /// <summary>
        /// Saves insurance: into the newest sale bill detail of the chassis when there is one (tracked - the caller
        /// calls SaveChanges), otherwise into dbo.ChassisInsurance (immediately).
        /// </summary>
        public static async Task SaveInsuranceAsync(BapldmsvadContext ctx, string chassisNo, string? insNo, DateTime? start,
            DateTime? exp, int? ledgerId, string? user)
        {
            var ch = chassisNo.Trim();
            var detail = await (from d in ctx.VehicleSaleBillDetails
                                join h in ctx.VehicleSaleBillHeaders on d.VehicleSaleBillId equals h.Id
                                where d.ChassisNo == ch && !h.IsDeleted
                                orderby (d.UpdatedDate ?? d.CreatedDate) descending, d.Id descending
                                select d).FirstOrDefaultAsync();
            if (detail != null)
            {
                bool changed = false;
                if (detail.InsNo != insNo) { detail.InsNo = insNo; changed = true; }
                if (detail.InsStartDate != start) { detail.InsStartDate = start; changed = true; }
                if (detail.InsExpDate != exp) { detail.InsExpDate = exp; changed = true; }
                if (detail.InsuranceLedgerId != ledgerId) { detail.InsuranceLedgerId = ledgerId; changed = true; }
                if (changed) { detail.UpdatedDate = DateTime.Now; detail.UpdatedBy = user ?? "Admin"; }
                return;
            }
            if (string.IsNullOrWhiteSpace(insNo) && start == null && exp == null && ledgerId == null) return;
            try
            {
                var who = user ?? "Admin";
                await ctx.Database.ExecuteSqlInterpolatedAsync($@"
                    MERGE dbo.ChassisInsurance AS t
                    USING (SELECT {ch} AS ChassisNo) AS s ON t.ChassisNo = s.ChassisNo
                    WHEN MATCHED THEN UPDATE SET InsNo = {insNo}, InsStartDate = {start}, InsExpDate = {exp},
                         InsuranceLedgerId = {ledgerId}, UpdatedBy = {who}, UpdatedDate = GETDATE()
                    WHEN NOT MATCHED THEN INSERT (ChassisNo, InsNo, InsStartDate, InsExpDate, InsuranceLedgerId, UpdatedBy, UpdatedDate)
                         VALUES ({ch}, {insNo}, {start}, {exp}, {ledgerId}, {who}, GETDATE());");
            }
            catch (Exception ex) { Console.WriteLine($"ChassisInsurance save skipped (run docs/13 SQL): {ex.Message}"); }
        }
    }
}
