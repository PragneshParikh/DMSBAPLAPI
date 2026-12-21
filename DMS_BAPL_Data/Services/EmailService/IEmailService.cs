using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Threading;

namespace DMS_BAPL_Data.Services.EmailService
{
    public interface IEmailService
    {
        Task SendEmailAsync(string toEmail, string subject, string htmlMessage);
        Task<EmailThreadReference> SendThreadedEmailAsync(
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            EmailThreadReference? thread,
            string? replyToAddress,
            CancellationToken cancellationToken);
        Task SendEmailAsync(
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            CancellationToken cancellationToken);
        Task SendEmailWithPdfAttachmentAsync(
            string toEmail,
            string subject,
            string htmlMessage,
            byte[] attachmentBytes,
            string attachmentName,
            CancellationToken cancellationToken);
    }

    public sealed record EmailThreadReference(
        string Provider,
        string? RootId,
        string? LatestId,
        string? ConversationId);
}
