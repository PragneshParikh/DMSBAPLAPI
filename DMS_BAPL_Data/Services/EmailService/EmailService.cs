using Azure.Core;
using Azure.Identity;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Http;
using MimeKit;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ContentType = MimeKit.ContentType;
using SmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace DMS_BAPL_Data.Services.EmailService
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly IHttpClientFactory _httpClientFactory;

        public EmailService(IConfiguration config, IHttpClientFactory httpClientFactory)
        {
            _config = config;
            _httpClientFactory = httpClientFactory;
        }

        private sealed class ActiveEmailConfig
        {
            public string Provider { get; set; } = "Smtp";
            public string? TenantId { get; set; }
            public string? ClientId { get; set; }
            public string? ClientSecret { get; set; }
            public string? SenderAddress { get; set; }
            public string? SmtpHost { get; set; }
            public int SmtpPort { get; set; } = 587;
            public string? SmtpUser { get; set; }
            public string? SmtpPass { get; set; }
        }

        private async Task<ActiveEmailConfig> GetActiveConfigAsync(CancellationToken cancellationToken)
        {
            var connStr = _config.GetConnectionString("DefaultConnection");
            if (!string.IsNullOrWhiteSpace(connStr))
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync(cancellationToken);

                const string sql = """
                    SELECT TOP 1 Provider, TenantId, ClientId, ClientSecret, SenderAddress,
                                 SmtpHost, SmtpPort, SmtpUser, SmtpPass
                    FROM EmailConfiguration
                    WHERE IsActive = 1
                    ORDER BY Id DESC
                    """;

                await using var cmd = new SqlCommand(sql, conn);
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                {
                    return new ActiveEmailConfig
                    {
                        Provider = reader["Provider"]?.ToString() ?? "Graph",
                        TenantId = reader["TenantId"] as string,
                        ClientId = reader["ClientId"] as string,
                        ClientSecret = reader["ClientSecret"] as string,
                        SenderAddress = reader["SenderAddress"] as string,
                        SmtpHost = reader["SmtpHost"] as string,
                        SmtpPort = reader["SmtpPort"] == DBNull.Value ? 587 : Convert.ToInt32(reader["SmtpPort"]),
                        SmtpUser = reader["SmtpUser"] as string,
                        SmtpPass = reader["SmtpPass"] as string
                    };
                }
            }

            // Fallback to appsettings.json if no active DB row exists
            return new ActiveEmailConfig
            {
                Provider = !string.IsNullOrWhiteSpace(_config["Email:Graph:TenantId"]) ? "Graph" : "Smtp",
                TenantId = _config["Email:Graph:TenantId"],
                ClientId = _config["Email:Graph:ClientId"],
                ClientSecret = _config["Email:Graph:ClientSecret"],
                SenderAddress = _config["Email:Graph:SenderAddress"] ?? _config["Email:From"],
                SmtpHost = _config["Email:SmtpHost"],
                SmtpPort = int.Parse(_config["Email:SmtpPort"] ?? "587"),
                SmtpUser = _config["Email:SmtpUser"],
                SmtpPass = _config["Email:SmtpPass"]
            };
        }

        public Task SendEmailAsync(string toEmail, string subject, string htmlMessage) =>
            SendEmailAsync([toEmail], Array.Empty<string>(), subject, htmlMessage, CancellationToken.None);

        public async Task<EmailThreadReference> SendThreadedEmailAsync(
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            EmailThreadReference? thread,
            string? replyToAddress,
            CancellationToken cancellationToken)
        {
            var toRecipients = NormalizeRecipients(toEmails);
            if (toRecipients.Length == 0)
                throw new ArgumentException("At least one valid To address is required.", nameof(toEmails));
            replyToAddress = NormalizeReplyToAddress(replyToAddress);
            var toSet = toRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ccRecipients = NormalizeRecipients(ccEmails)
                .Where(address => !toSet.Contains(address))
                .ToArray();
            var cfg = await GetActiveConfigAsync(cancellationToken);

            if (string.Equals(cfg.Provider, "Graph", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(cfg.TenantId))
            {
                return await SendThreadedViaGraphAsync(
                    cfg, toRecipients, ccRecipients, subject, htmlMessage, thread, replyToAddress, cancellationToken);
            }

            if (thread is not null && !thread.Provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The configured email provider changed during this ticket's email thread.");

            var email = CreateMessage(
                cfg.SenderAddress ?? _config["Email:From"]!,
                toRecipients,
                ccRecipients,
                thread is null || subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase)
                    ? subject
                    : $"Re: {subject}");
            email.MessageId = MimeKit.Utils.MimeUtils.GenerateMessageId();
            if (thread is not null && !string.IsNullOrWhiteSpace(thread.LatestId))
            {
                email.InReplyTo = thread.LatestId;
                if (!string.IsNullOrWhiteSpace(thread.RootId))
                    email.References.Add(thread.RootId);
                if (!thread.LatestId.Equals(thread.RootId, StringComparison.OrdinalIgnoreCase))
                    email.References.Add(thread.LatestId);
            }
            if (replyToAddress is not null)
                email.ReplyTo.Add(MailboxAddress.Parse(replyToAddress));
            email.Body = new TextPart(MimeKit.Text.TextFormat.Html) { Text = htmlMessage };
            await SendSmtpAsync(cfg, email, cancellationToken);

            return new EmailThreadReference(
                "Smtp",
                thread?.RootId ?? email.MessageId,
                email.MessageId,
                null);
        }

        public async Task SendEmailAsync(
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            CancellationToken cancellationToken)
        {
            var toRecipients = NormalizeRecipients(toEmails);
            if (toRecipients.Length == 0)
                throw new ArgumentException("At least one valid To address is required.", nameof(toEmails));
            var toSet = toRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ccRecipients = NormalizeRecipients(ccEmails)
                .Where(address => !toSet.Contains(address))
                .ToArray();
            var cfg = await GetActiveConfigAsync(cancellationToken);

            if (string.Equals(cfg.Provider, "Graph", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(cfg.TenantId))
            {
                await SendViaGraphAsync(
                    cfg, toRecipients, ccRecipients, subject, htmlMessage, null, null, cancellationToken);
                return;
            }

            var email = CreateMessage(
                cfg.SenderAddress ?? _config["Email:From"]!,
                toRecipients,
                ccRecipients,
                subject);
            email.Body = new TextPart(MimeKit.Text.TextFormat.Html) { Text = htmlMessage };
            await SendSmtpAsync(cfg, email, cancellationToken);
        }

        public async Task SendEmailWithPdfAttachmentAsync(
            string toEmail,
            string subject,
            string htmlMessage,
            byte[] attachmentBytes,
            string attachmentName,
            CancellationToken cancellationToken)
        {
            var cfg = await GetActiveConfigAsync(cancellationToken);

            if (string.Equals(cfg.Provider, "Graph", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(cfg.TenantId))
            {
                await SendViaGraphAsync(
                    cfg, [toEmail], Array.Empty<string>(), subject, htmlMessage,
                    attachmentBytes, attachmentName, cancellationToken);
                return;
            }

            var email = CreateMessage(
                cfg.SenderAddress ?? _config["Email:From"]!,
                [toEmail],
                Array.Empty<string>(),
                subject);
            var builder = new BodyBuilder { HtmlBody = htmlMessage };
            builder.Attachments.Add(attachmentName, attachmentBytes, new ContentType("application", "pdf"));
            email.Body = builder.ToMessageBody();

            await SendSmtpAsync(cfg, email, cancellationToken);
        }

        private async Task SendViaGraphAsync(
            ActiveEmailConfig cfg,
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            byte[]? attachmentBytes,
            string? attachmentName,
            CancellationToken cancellationToken)
        {
            var credential = new ClientSecretCredential(cfg.TenantId, cfg.ClientId, cfg.ClientSecret);
            var token = await credential.GetTokenAsync(
                new TokenRequestContext(new[] { "https://graph.microsoft.com/.default" }),
                cancellationToken);

            var attachments = (attachmentBytes != null && !string.IsNullOrWhiteSpace(attachmentName))
                ? new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["@odata.type"] = "#microsoft.graph.fileAttachment",
                        ["name"] = attachmentName,
                        ["contentType"] = "application/pdf",
                        ["contentBytes"] = Convert.ToBase64String(attachmentBytes)
                    }
                }
                : Array.Empty<object>();

            var graphMessage = new
            {
                message = new
                {
                    subject,
                    body = new { contentType = "HTML", content = htmlMessage },
                    toRecipients = toEmails.Select(address => new
                    {
                        emailAddress = new { address }
                    }),
                    ccRecipients = ccEmails.Select(address => new
                    {
                        emailAddress = new { address }
                    }),
                    attachments
                },
                saveToSentItems = true
            };

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(cfg.SenderAddress!)}/sendMail");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            request.Content = JsonContent.Create(graphMessage);

            using var response = await _httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException(
                    $"Microsoft Graph sendMail failed with status {(int)response.StatusCode}: {responseBody}",
                    null,
                    response.StatusCode);
            }
        }

        private async Task<EmailThreadReference> SendThreadedViaGraphAsync(
            ActiveEmailConfig cfg,
            IReadOnlyCollection<string> toEmails,
            IReadOnlyCollection<string> ccEmails,
            string subject,
            string htmlMessage,
            EmailThreadReference? thread,
            string? replyToAddress,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(cfg.SenderAddress))
                throw new InvalidOperationException("The Microsoft Graph email sender address is not configured.");
            if (thread is not null &&
                (!thread.Provider.Equals("Graph", StringComparison.OrdinalIgnoreCase) ||
                 string.IsNullOrWhiteSpace(thread.LatestId)))
                throw new InvalidOperationException("The configured email provider changed during this ticket's email thread.");

            var credential = new ClientSecretCredential(cfg.TenantId, cfg.ClientId, cfg.ClientSecret);
            var token = await credential.GetTokenAsync(
                new TokenRequestContext(new[] { "https://graph.microsoft.com/.default" }),
                cancellationToken);
            var sender = Uri.EscapeDataString(cfg.SenderAddress);
            var client = _httpClientFactory.CreateClient();
            string draftId;
            var conversationId = thread?.ConversationId;
            var rootId = thread?.RootId;

            if (thread is null)
            {
                var message = new Dictionary<string, object>
                {
                    ["subject"] = subject,
                    ["body"] = new { contentType = "HTML", content = htmlMessage },
                    ["toRecipients"] = toEmails.Select(address => new { emailAddress = new { address } }),
                    ["ccRecipients"] = ccEmails.Select(address => new { emailAddress = new { address } })
                };
                if (replyToAddress is not null)
                    message["replyTo"] = new[] { new { emailAddress = new { address = replyToAddress } } };
                using var createRequest = CreateGraphRequest(
                    HttpMethod.Post,
                    $"https://graph.microsoft.com/v1.0/users/{sender}/messages",
                    token.Token);
                createRequest.Content = JsonContent.Create(message);
                using var createResponse = await client.SendAsync(createRequest, cancellationToken);
                using var created = await ReadGraphResponseAsync(createResponse, cancellationToken);
                draftId = created.RootElement.GetProperty("id").GetString()
                    ?? throw new InvalidOperationException("Microsoft Graph did not return the draft message ID.");
                conversationId = created.RootElement.TryGetProperty("conversationId", out var conversation)
                    ? conversation.GetString()
                    : null;
                rootId = draftId;
            }
            else
            {
                using var replyRequest = CreateGraphRequest(
                    HttpMethod.Post,
                    $"https://graph.microsoft.com/v1.0/users/{sender}/messages/{Uri.EscapeDataString(thread.LatestId!)}/createReply",
                    token.Token);
                using var replyResponse = await client.SendAsync(replyRequest, cancellationToken);
                using var reply = await ReadGraphResponseAsync(replyResponse, cancellationToken);
                draftId = reply.RootElement.GetProperty("id").GetString()
                    ?? throw new InvalidOperationException("Microsoft Graph did not return the reply draft ID.");
                if (string.IsNullOrWhiteSpace(conversationId) &&
                    reply.RootElement.TryGetProperty("conversationId", out var conversation))
                    conversationId = conversation.GetString();

                var replyMessage = new Dictionary<string, object>
                {
                    ["body"] = new { contentType = "HTML", content = htmlMessage },
                    ["toRecipients"] = toEmails.Select(address => new { emailAddress = new { address } }),
                    ["ccRecipients"] = ccEmails.Select(address => new { emailAddress = new { address } })
                };
                if (replyToAddress is not null)
                    replyMessage["replyTo"] = new[] { new { emailAddress = new { address = replyToAddress } } };
                using var updateRequest = CreateGraphRequest(
                    HttpMethod.Patch,
                    $"https://graph.microsoft.com/v1.0/users/{sender}/messages/{Uri.EscapeDataString(draftId)}",
                    token.Token);
                updateRequest.Content = JsonContent.Create(replyMessage);
                using var updateResponse = await client.SendAsync(updateRequest, cancellationToken);
                await EnsureGraphSuccessAsync(updateResponse, cancellationToken);
            }

            using var sendRequest = CreateGraphRequest(
                HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{sender}/messages/{Uri.EscapeDataString(draftId)}/send",
                token.Token);
            using var sendResponse = await client.SendAsync(sendRequest, cancellationToken);
            await EnsureGraphSuccessAsync(sendResponse, cancellationToken);

            return new EmailThreadReference("Graph", rootId, draftId, conversationId);
        }

        private static string? NormalizeReplyToAddress(string? address)
        {
            if (string.IsNullOrWhiteSpace(address))
                return null;

            var trimmed = address.Trim();
            if (!System.Net.Mail.MailAddress.TryCreate(trimmed, out var parsed) ||
                !parsed.Address.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "SupportTickets:NoReplyAddress must contain one valid email address.");

            return parsed.Address;
        }

        private static HttpRequestMessage CreateGraphRequest(HttpMethod method, string uri, string token)
        {
            var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");
            return request;
        }

        private static async Task<JsonDocument> ReadGraphResponseAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
        {
            await EnsureGraphSuccessAsync(response, cancellationToken);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        }

        private static async Task EnsureGraphSuccessAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
        {
            if (response.IsSuccessStatusCode)
                return;

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Microsoft Graph email request failed with status {(int)response.StatusCode}: {responseBody}",
                null,
                response.StatusCode);
        }

        private static MimeMessage CreateMessage(
            string fromEmail,
            IEnumerable<string> toEmails,
            IEnumerable<string> ccEmails,
            string subject)
        {
            var email = new MimeMessage();
            email.From.Add(MailboxAddress.Parse(fromEmail));
            foreach (var address in toEmails)
                email.To.Add(MailboxAddress.Parse(address));
            foreach (var address in ccEmails)
                email.Cc.Add(MailboxAddress.Parse(address));
            email.Subject = subject;
            return email;
        }

        private static string[] NormalizeRecipients(IEnumerable<string> recipients) =>
            recipients
                .Where(address => !string.IsNullOrWhiteSpace(address))
                .Select(address => address.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        private static async Task SendSmtpAsync(ActiveEmailConfig cfg, MimeMessage email, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(cfg.SmtpHost) ||
                string.IsNullOrWhiteSpace(cfg.SmtpUser) ||
                string.IsNullOrWhiteSpace(cfg.SmtpPass))
                throw new InvalidOperationException("The SMTP host, username, and password must be configured.");

            using var smtp = new SmtpClient();
            smtp.CheckCertificateRevocation = false;
            await smtp.ConnectAsync(cfg.SmtpHost, cfg.SmtpPort, SecureSocketOptions.StartTls, cancellationToken);
            await smtp.AuthenticateAsync(cfg.SmtpUser, cfg.SmtpPass, cancellationToken);
            await smtp.SendAsync(email, cancellationToken);
            await smtp.DisconnectAsync(true, cancellationToken);
        }
    }
}