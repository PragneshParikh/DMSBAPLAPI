using DMS_BAPL_Utils.ViewModels;

namespace DMS_BAPL_Data.Services.ServiceReminder;

public interface IServiceReminderService
{
    Task<ServiceReminderPage> GetOldRemindersAsync(ServiceReminderQuery query, string? dealerCode, CancellationToken cancellationToken);
    Task<ServiceReminderPage> GetNewRemindersAsync(ServiceReminderQuery query, string? dealerCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> SearchOldChassisAsync(string term, string? dealerCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceReminderDealer>> GetDealersAsync(CancellationToken cancellationToken);
    Task<ServiceReminderImportResult> ImportLegacyAsync(Stream workbook, CancellationToken cancellationToken);
}
