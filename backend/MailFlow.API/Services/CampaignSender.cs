using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Ganss.Xss;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace MailFlow.API.Services;

public sealed class CampaignSender(
    MailFlowDbContext db,
    IDataProtectionProvider protection,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<CampaignSender> logger)
{
    private readonly IDataProtector _protector = protection.CreateProtector("MailFlow.EmailAccount.SmtpPassword.v1");
    private static readonly HtmlSanitizer Sanitizer = new();

    [Hangfire.AutomaticRetry(Attempts = 0)]
    [Hangfire.DisableConcurrentExecution(timeoutInSeconds: 3600)]
    public async Task SendAsync(int campaignId, CancellationToken cancellationToken = default)
    {
        var campaign = await db.Campaigns.SingleOrDefaultAsync(x => x.Id == campaignId, cancellationToken);
        if (campaign is null || campaign.Status is CampaignStatus.Cancelled or CampaignStatus.Completed) return;
        var account = await db.EmailAccounts.SingleOrDefaultAsync(x => x.UserId == campaign.UserId && x.IsActive, cancellationToken);
        if (account is null)
        {
            campaign.Status = CampaignStatus.Failed;
            campaign.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            logger.LogWarning("Campaign {CampaignId} could not run because no active email account is configured.", campaignId);
            return;
        }

        campaign.Status = CampaignStatus.Processing;
        campaign.StartedAt ??= DateTime.UtcNow;
        var query = db.Contacts.Where(x => x.UserId == campaign.UserId && x.IsActive && x.IsSubscribed);
        if (campaign.ContactGroupId is int groupId)
            query = query.Where(x => x.GroupMemberships.Any(m => m.ContactGroupId == groupId));
        var contacts = await query.OrderBy(x => x.Id).ToListAsync(cancellationToken);
        foreach (var contact in contacts)
        {
            if (!await db.CampaignRecipients.AnyAsync(x => x.CampaignId == campaign.Id && x.ContactId == contact.Id, cancellationToken))
                db.CampaignRecipients.Add(new CampaignRecipient
                {
                    CampaignId = campaign.Id, ContactId = contact.Id, Email = contact.Email, Status = RecipientStatus.Pending
                });
        }
        await db.SaveChangesAsync(cancellationToken);

        var recipients = await db.CampaignRecipients.Where(x => x.CampaignId == campaign.Id && x.Status == RecipientStatus.Pending)
            .OrderBy(x => x.Id).ToListAsync(cancellationToken);
        foreach (var recipient in recipients)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var contact = await db.Contacts.SingleOrDefaultAsync(x => x.Id == recipient.ContactId && x.UserId == campaign.UserId, cancellationToken);
            if (contact is null || !contact.IsActive || !contact.IsSubscribed)
            {
                recipient.Status = RecipientStatus.Skipped;
                await SaveLog(campaign, recipient, "Skipped", "Contact is inactive or unsubscribed.", cancellationToken);
                continue;
            }

            var succeeded = false;
            for (var attempt = 0; attempt < 2 && !succeeded; attempt++)
            {
                try
                {
                    using var client = new SmtpClient();
                    client.CheckCertificateRevocation = !(environment.IsDevelopment() &&
                        configuration.GetValue("Smtp:SkipCertificateRevocationCheck", false));
                    await client.ConnectAsync(account.SmtpHost, account.SmtpPort,
                        SmtpConnectionOptions.Resolve(account.SmtpPort, account.EnableSsl), cancellationToken);
                    await client.AuthenticateAsync(account.SmtpUsername, _protector.Unprotect(account.SmtpPasswordEncrypted), cancellationToken);
                    var message = new MimeMessage();
                    message.From.Add(new MailboxAddress(account.SenderName, account.SenderEmail));
                    message.To.Add(MailboxAddress.Parse(recipient.Email));
                    message.Subject = Render(campaign.Subject, contact.FirstName, contact.LastName, contact.Email, escapeHtml: false);
                    var html = Render(Sanitizer.Sanitize(campaign.HtmlContent), contact.FirstName, contact.LastName, contact.Email);
                    var unsubscribeToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    var unsubscribeUrl = $"{configuration["Frontend:BaseUrl"]?.TrimEnd('/') ?? "http://localhost:5173"}/unsubscribe?token={Uri.EscapeDataString(unsubscribeToken)}";
                    message.Body = new BodyBuilder
                    {
                        HtmlBody = $"{html}<p style=\"font-size:12px;color:#667085\">E-posta almak istemiyorsanız <a href=\"{HtmlEncoder.Default.Encode(unsubscribeUrl)}\">abonelikten ayrılın</a>.</p>"
                    }.ToMessageBody();
                    await MailKit.IMailTransportExtensions.SendAsync(client, message, cancellationToken);
                    await client.DisconnectAsync(true, cancellationToken);
                    db.Unsubscribes.Add(new Unsubscribe
                    {
                        Email = contact.Email, UserId = campaign.UserId, TokenHash = Hash(unsubscribeToken)
                    });
                    recipient.Status = RecipientStatus.Sent;
                    recipient.SentAt = DateTime.UtcNow;
                    recipient.ErrorMessage = null;
                    succeeded = true;
                }
                catch (Exception exception) when (exception is MailKit.Security.AuthenticationException or
                                                   MailKit.Security.SslHandshakeException or
                                                   MailKit.Net.Smtp.SmtpCommandException or
                                                   MailKit.Net.Smtp.SmtpProtocolException or
                                                   SocketException or IOException or System.Security.Authentication.AuthenticationException or
                                                   CryptographicException)
                {
                    recipient.RetryCount++;
                    recipient.ErrorMessage = DescribeFailure(exception);
                    if (attempt == 1)
                        logger.LogWarning("SMTP delivery failed for campaign {CampaignId}, recipient {RecipientId}: {ErrorType}; inner exception: {InnerExceptionType}",
                            campaignId, recipient.Id, exception.GetType().Name, exception.InnerException?.GetType().Name);
                    if (attempt == 0) await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                }
                if (succeeded)
                    await SaveLog(campaign, recipient, "Sent", null, cancellationToken);
            }
            if (!succeeded)
                await SaveLog(campaign, recipient, "Failed", recipient.ErrorMessage, cancellationToken);
            var delayMilliseconds = Math.Clamp(configuration.GetValue("Campaign:DelayMilliseconds", 250), 0, 5000);
            if (delayMilliseconds > 0) await Task.Delay(delayMilliseconds, cancellationToken);
        }

        var sentCount = await db.CampaignRecipients.CountAsync(x => x.CampaignId == campaign.Id && x.Status == RecipientStatus.Sent, cancellationToken);
        var eligibleCount = await db.CampaignRecipients.CountAsync(x => x.CampaignId == campaign.Id, cancellationToken);
        campaign.Status = eligibleCount > 0 && sentCount == 0 ? CampaignStatus.Failed : CampaignStatus.Completed;
        campaign.CompletedAt = DateTime.UtcNow;
        campaign.BackgroundJobId = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SaveLog(Campaign campaign, CampaignRecipient recipient, string status, string? error, CancellationToken cancellationToken)
    {
        recipient.Status = status switch
        {
            "Sent" => RecipientStatus.Sent,
            "Skipped" => RecipientStatus.Skipped,
            _ => RecipientStatus.Failed
        };
        db.EmailLogs.Add(new EmailLog
        {
            CampaignId = campaign.Id, ContactId = recipient.ContactId,
            RecipientEmail = recipient.Email, Status = status, ErrorMessage = error
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Render(string value, string firstName, string lastName, string email, bool escapeHtml = true) =>
        Regex.Replace(value, @"\{\{\s*(FirstName|LastName|Email)\s*\}\}", match =>
        {
            var replacement = match.Groups[1].Value switch
            {
                "FirstName" => firstName,
                "LastName" => lastName,
                _ => email
            };
            return escapeHtml ? HtmlEncoder.Default.Encode(replacement) : replacement;
        });

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string DescribeFailure(Exception exception) => exception switch
    {
        MailKit.Security.AuthenticationException => "SMTP kimlik doğrulaması başarısız. SMTP kullanıcı adıyla aynı Google hesabına ait yeni bir uygulama şifresi kullanın.",
        MailKit.Security.SslHandshakeException => "SMTP TLS el sıkışması başarısız. Sertifika iptal kontrol adreslerine erişimi ve bilgisayarın saatini kontrol edin.",
        MailKit.Net.Smtp.SmtpCommandException command => $"SMTP sunucusu isteği reddetti (durum: {command.StatusCode}).",
        MailKit.Net.Smtp.SmtpProtocolException => "SMTP TLS/protokol bağlantısı kurulamadı. 587 portunda STARTTLS kullanın ve sertifika iptal kontrol erişimini doğrulayın.",
        SocketException socket => $"SMTP sunucusuna ağ bağlantısı kurulamadı ({socket.SocketErrorCode}).",
        System.Security.Authentication.AuthenticationException => "SMTP TLS sertifikası doğrulanamadı.",
        IOException => "SMTP bağlantısı beklenmedik şekilde kesildi.",
        _ => "SMTP gönderimi başarısız oldu."
    };
}
