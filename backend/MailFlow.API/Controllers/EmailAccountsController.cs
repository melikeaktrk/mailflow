using System.Security.Claims;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace MailFlow.API.Controllers;

public sealed record EmailAccountRequest(string SenderName, string SenderEmail, string SmtpHost, int SmtpPort, string SmtpUsername, string? SmtpPassword, bool EnableSsl, bool IsActive);
public sealed record TestEmailRequest(string RecipientEmail);

[ApiController, Authorize, Route("api/email-accounts")]
public sealed class EmailAccountsController(MailFlowDbContext db, IDataProtectionProvider protection) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private readonly IDataProtector _protector = protection.CreateProtector("MailFlow.EmailAccount.SmtpPassword.v1");

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var account = await db.EmailAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == UserId, cancellationToken);
        return account is null ? Ok(null) : Ok(new
        {
            account.Id, account.SenderName, account.SenderEmail, account.SmtpHost,
            account.SmtpPort, account.SmtpUsername, account.EnableSsl, account.IsActive,
            HasPassword = !string.IsNullOrEmpty(account.SmtpPasswordEncrypted)
        });
    }

    [HttpPut]
    public async Task<IActionResult> Save(EmailAccountRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SenderName) || !ValidEmail(request.SenderEmail) ||
            string.IsNullOrWhiteSpace(request.SmtpHost) || request.SmtpPort is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(request.SmtpUsername))
            return BadRequest(new { message = "Gönderen e-postası ve geçerli SMTP sunucusu, portu ve kullanıcı adı gereklidir." });
        var account = await db.EmailAccounts.SingleOrDefaultAsync(x => x.UserId == UserId, cancellationToken);
        if (account is null)
        {
            if (string.IsNullOrWhiteSpace(request.SmtpPassword))
                return BadRequest(new { message = "Yeni SMTP ayarı için parola gereklidir." });
            account = new EmailAccount
            {
                SenderName = request.SenderName.Trim(), SenderEmail = request.SenderEmail.Trim(),
                SmtpHost = request.SmtpHost.Trim(), SmtpPort = request.SmtpPort,
                SmtpUsername = request.SmtpUsername.Trim(), SmtpPasswordEncrypted = _protector.Protect(request.SmtpPassword),
                EnableSsl = request.EnableSsl, IsActive = request.IsActive, UserId = UserId
            };
            db.EmailAccounts.Add(account);
        }
        else
        {
            account.SenderName = request.SenderName.Trim();
            account.SenderEmail = request.SenderEmail.Trim();
            account.SmtpHost = request.SmtpHost.Trim();
            account.SmtpPort = request.SmtpPort;
            account.SmtpUsername = request.SmtpUsername.Trim();
            account.EnableSsl = request.EnableSsl;
            account.IsActive = request.IsActive;
            if (!string.IsNullOrWhiteSpace(request.SmtpPassword))
                account.SmtpPasswordEncrypted = _protector.Protect(request.SmtpPassword);
        }
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test(TestEmailRequest request, CancellationToken cancellationToken)
    {
        if (!ValidEmail(request.RecipientEmail)) return BadRequest(new { message = "Geçerli bir test e-posta adresi girin." });
        var account = await db.EmailAccounts.SingleOrDefaultAsync(x => x.UserId == UserId && x.IsActive, cancellationToken);
        if (account is null) return Conflict(new { message = "Önce etkin bir SMTP hesabı yapılandırın." });
        try
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(account.SmtpHost, account.SmtpPort, account.EnableSsl ? SecureSocketOptions.Auto : SecureSocketOptions.None, cancellationToken);
            await client.AuthenticateAsync(account.SmtpUsername, _protector.Unprotect(account.SmtpPasswordEncrypted), cancellationToken);
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(account.SenderName, account.SenderEmail));
            message.To.Add(MailboxAddress.Parse(request.RecipientEmail));
            message.Subject = "MailFlow SMTP bağlantı testi";
            message.Body = new TextPart("plain") { Text = "MailFlow SMTP ayarlarınız çalışıyor." };
            await MailKit.IMailTransportExtensions.SendAsync(client, message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return Ok(new { message = "Test e-postası gönderildi." });
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return BadRequest(new { message = "SMTP kimlik doğrulaması başarısız oldu. Sunucu ve giriş bilgilerini kontrol edin." });
        }
        catch (MailKit.Net.Smtp.SmtpCommandException)
        {
            return BadRequest(new { message = "SMTP sunucusu isteği reddetti. Sunucu, port ve TLS ayarlarını kontrol edin." });
        }
        catch (MailKit.Net.Smtp.SmtpProtocolException)
        {
            return BadRequest(new { message = "SMTP sunucusuyla güvenli bağlantı kurulamadı." });
        }
        catch (System.Security.Authentication.AuthenticationException)
        {
            return BadRequest(new { message = "SMTP TLS sertifikası doğrulanamadı." });
        }
        catch (IOException)
        {
            return BadRequest(new { message = "SMTP bağlantısı beklenmedik şekilde kesildi." });
        }
        catch (System.Net.Sockets.SocketException)
        {
            return BadRequest(new { message = "SMTP sunucusuna ulaşılamadı. Sunucu ve portu kontrol edin." });
        }
    }

    private static bool ValidEmail(string value) =>
        System.Net.Mail.MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value.Trim(), StringComparison.OrdinalIgnoreCase);
}
