using DMS_BAPL_Data.DBModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Helpers
{
    public static class DeletedInvoiceAuditHelper
    {
        // 1. PartsInward (Part Invoice / Part EBW / Part D2D)
        public static async Task LogDeletedAsync(
            BapldmsvadContext context,
            string moduleType,
            IEnumerable<PartsInward> rows,
            string? deletedBy,
            string deletedFrom)
        {
            var list = rows?.ToList() ?? new List<PartsInward>();
            if (list.Count == 0) return;

            var source = string.IsNullOrWhiteSpace(deletedFrom) ? "Notification" : deletedFrom.Trim();
            var user = string.IsNullOrWhiteSpace(deletedBy) ? "System" : deletedBy.Trim();

            var grouped = list.GroupBy(x => new
            {
                InvoiceNo = (x.InvoiceNo ?? string.Empty).Trim(),
                DealerCode = (x.DealerCode ?? string.Empty).Trim(),
                LocCode = (x.LocCode ?? string.Empty).Trim()
            });

            foreach (var g in grouped)
            {
                var first = g.First();
                decimal totalAmount = g.Sum(r => (decimal)r.ItemQty * r.ItemRate);

                context.DeletedInvoicesLog.Add(new DeletedInvoicesLog
                {
                    ModuleType = moduleType,
                    DeletedFrom = source,
                    InvoiceNo = g.Key.InvoiceNo,
                    InvoiceDate = first.InvoiceDate,
                    DealerCode = string.IsNullOrWhiteSpace(g.Key.DealerCode) ? null : g.Key.DealerCode,
                    LocCode = string.IsNullOrWhiteSpace(g.Key.LocCode) ? null : g.Key.LocCode,
                    ItemCount = g.Count(),
                    TotalAmount = totalAmount,
                    RawDetailsJson = JsonSerializer.Serialize(g.Select(r => new
                    {
                        r.Id,
                        r.PartNo,
                        r.ItemQty,
                        r.ItemRate,
                        r.ItemMrp,
                        r.PrefixNo,
                        r.DocumentNo,
                        r.SourceType
                    })),
                    DeletedBy = user,
                    DeletedDate = DateTime.Now
                });
            }

            await context.SaveChangesAsync();
        }

        // 2. VehicleInward (Sell Invoice / D2D / EBW)
        public static async Task LogVehicleDeletedAsync(
            BapldmsvadContext context,
            string moduleType,
            IEnumerable<VehicleInward> rows,
            string? deletedBy,
            string deletedFrom)
        {
            var list = rows?.ToList() ?? new List<VehicleInward>();
            if (list.Count == 0) return;

            var source = string.IsNullOrWhiteSpace(deletedFrom) ? "Notification" : deletedFrom.Trim();
            var user = string.IsNullOrWhiteSpace(deletedBy) ? "System" : deletedBy.Trim();

            var grouped = list.GroupBy(x => new
            {
                InvoiceNo = (x.InvoiceNo ?? string.Empty).Trim(),
                DealerCode = (x.DealerCode ?? string.Empty).Trim(),
                LocCode = (x.LocCode ?? string.Empty).Trim()
            });

            foreach (var g in grouped)
            {
                var first = g.First();
                decimal totalAmount = g.Sum(r => r.Dlrprice ?? r.Custprice ?? 0m);

                context.DeletedInvoicesLog.Add(new DeletedInvoicesLog
                {
                    ModuleType = moduleType,
                    DeletedFrom = source,
                    InvoiceNo = g.Key.InvoiceNo,
                    InvoiceDate = first.InvoiceDate.HasValue
                        ? first.InvoiceDate.Value.ToDateTime(TimeOnly.MinValue)
                        : null,
                    DealerCode = string.IsNullOrWhiteSpace(g.Key.DealerCode) ? null : g.Key.DealerCode,
                    LocCode = string.IsNullOrWhiteSpace(g.Key.LocCode) ? null : g.Key.LocCode,
                    ItemCount = g.Count(),
                    TotalAmount = totalAmount,
                    RawDetailsJson = JsonSerializer.Serialize(g.Select(r => new
                    {
                        r.Id,
                        r.ChasisNo,
                        r.ItemCode,
                        r.MotorNo,
                        r.Dlrprice,
                        r.Custprice,
                        r.Ponumber
                    })),
                    DeletedBy = user,
                    DeletedDate = DateTime.Now
                });
            }

            await context.SaveChangesAsync();
        }


        // 3. PartsInventory (Part D2D Notification Soft-Delete)
        public static async Task LogPartsD2DDeletedAsync(
            BapldmsvadContext context,
            string moduleType,
            IEnumerable<PartsInventory> rows,
            string? deletedBy,
            string deletedFrom)
        {
            var list = rows?.ToList() ?? new List<PartsInventory>();
            if (list.Count == 0) return;

            var source = string.IsNullOrWhiteSpace(deletedFrom) ? "Notification" : deletedFrom.Trim();
            var user = string.IsNullOrWhiteSpace(deletedBy) ? "System" : deletedBy.Trim();

            var grouped = list.GroupBy(x => new
            {
                InvoiceNo = (x.BatchNo ?? x.VoucherNo ?? string.Empty).Trim(),
                DealerCode = (x.VendorCode ?? string.Empty).Trim(),
                LocCode = (x.DealerLocation ?? string.Empty).Trim()
            });

            foreach (var g in grouped)
            {
                var first = g.First();
                decimal totalAmount = g.Sum(r => r.TotalRate != 0m ? r.TotalRate : (decimal)r.BatchTransQty * r.PurchaseRate);

                context.DeletedInvoicesLog.Add(new DeletedInvoicesLog
                {
                    ModuleType = moduleType, // "Part D2D"
                    DeletedFrom = source,   // "Notification"
                    InvoiceNo = g.Key.InvoiceNo,
                    InvoiceDate = first.TransDate.ToDateTime(TimeOnly.MinValue),
                    DealerCode = string.IsNullOrWhiteSpace(g.Key.DealerCode) ? null : g.Key.DealerCode,
                    LocCode = string.IsNullOrWhiteSpace(g.Key.LocCode) ? null : g.Key.LocCode,
                    ItemCount = g.Count(),
                    TotalAmount = totalAmount,
                    RawDetailsJson = JsonSerializer.Serialize(g.Select(r => new
                    {
                        r.Id,
                        r.BatchNo,
                        r.VoucherNo,
                        r.ItemCode,
                        r.BatchOpeningQty,
                        r.BatchTransQty,
                        r.BatchClosingQty,
                        r.PurchaseRate,
                        r.TotalRate,
                        r.Potype
                    })),
                    DeletedBy = user,
                    DeletedDate = DateTime.Now
                });
            }

            await context.SaveChangesAsync();
        }
    }
}