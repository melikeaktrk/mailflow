using System.Security.Cryptography;
using System.Security.Claims;
using MailFlow.DataAccess;
using MailFlow.Entities;
using MailFlow.API.Services;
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
public sealed class EmailAccountsController(
    MailFlowDbContext db,
    IDataProtectionProvider protection,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<EmailAccountsController> logger) : ControllerBase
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
        var stage = "TLS/TCP bağlantısı";
        try
        {
            using var client = new SmtpClient();
            client.CheckCertificateRevocation = !(environment.IsDevelopment() &&
                configuration.GetValue("Smtp:SkipCertificateRevocationCheck", false));
            await client.ConnectAsync(account.SmtpHost, account.SmtpPort,
                SmtpConnectionOptions.Resolve(account.SmtpPort, account.EnableSsl), cancellationToken);
            logger.LogInformation("SMTP server {Host}:{Port} offers authentication mechanisms: {Mechanisms}.",
                account.SmtpHost, account.SmtpPort,
                string.Join(", ", client.AuthenticationMechanisms.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)));
            stage = "kimlik doğrulama";
            await SmtpConnectionOptions.AuthenticateAsync(client, account.SmtpHost, account.SmtpUsername,
                _protector.Unprotect(account.SmtpPasswordEncrypted), cancellationToken);
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(account.SenderName, account.SenderEmail));
            message.To.Add(MailboxAddress.Parse(request.RecipientEmail));
            message.Subject = "MailFlow SMTP bağlantı testi";
            message.Body = new TextPart("plain") { Text = "MailFlow SMTP ayarlarınız çalışıyor." };
            stage = "e-posta gönderimi";
            await MailKit.IMailTransportExtensions.SendAsync(client, message, cancellationToken);
            stage = "bağlantıyı kapatma";
            await client.DisconnectAsync(true, cancellationToken);
            return Ok(new { message = "Test e-postası gönderildi." });
        }
        catch (MailKit.Security.AuthenticationException exception)
        {
            logger.LogWarning(exception, "SMTP test authentication was rejected by {Host}:{Port} for {Username}. Server response: {Response}",
                account.SmtpHost, account.SmtpPort, account.SmtpUsername, exception.Message);
            return BadRequest(new { message = $"SMTP kimlik doğrulaması reddedildi. Sunucu yanıtı: {exception.Message}. Kullanıcı adı ({account.SmtpUsername}) ile uygulama şifresini aldığınız Google hesabının aynı olduğunu, o hesapta 2 Adımlı Doğrulama'nın açık olduğunu ve şifreyi SMTP ayarlarında yeniden kaydettiğinizi kontrol edin." });
        }
        catch (MailKit.Net.Smtp.SmtpCommandException exception)
        {
            logger.LogWarning(exception, "SMTP test command rejected during {Stage} by {Host}:{Port}; status {StatusCode}.",
                stage, account.SmtpHost, account.SmtpPort, exception.StatusCode);
            return BadRequest(new { message = $"SMTP sunucusu {stage} aşamasında isteği reddetti (durum: {exception.StatusCode}). Backend terminalindeki SMTP test kaydını kontrol edin." });
        }
        catch (MailKit.Security.SslHandshakeException exception)
        {
            logger.LogWarning("SMTP test TLS handshake failed: {ExceptionType}: {ExceptionMessage}; inner exception: {InnerExceptionType}: {InnerExceptionMessage}",
                exception.GetType().Name, exception.Message,
                exception.InnerException?.GetType().Name, exception.InnerException?.Message);
            return BadRequest(new
            {
                message = "SMTP TLS el sıkışması başarısız oldu. 587 portunda STARTTLS kullanıldığından ve bilgisayarın sertifika iptal kontrol adreslerine erişebildiğinden emin olun."
            });
        }
        catch (MailKit.Net.Smtp.SmtpProtocolException exception)
        {
            logger.LogWarning(exception, "SMTP test protocol failure during {Stage} for {Host}:{Port}.",
                stage, account.SmtpHost, account.SmtpPort);
            return BadRequest(new
            {
                message = $"{account.SmtpHost}:{account.SmtpPort} SMTP bağlantısında {stage} aşamasında protokol hatası oluştu. Ayrıntı için backend terminalindeki SMTP test kaydını kontrol edin."
            });
        }
        catch (System.Security.Authentication.AuthenticationException)
        {
            return BadRequest(new { message = "SMTP TLS sertifikası doğrulanamadı." });
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "SMTP test I/O failure during {Stage} for {Host}:{Port}.",
                stage, account.SmtpHost, account.SmtpPort);
            return BadRequest(new
            {
                message = $"SMTP bağlantısı {stage} aşamasında kesildi. Bu aşama için ayrıntıyı backend terminalinde kontrol edin; ağın {account.SmtpHost}:{account.SmtpPort} TCP çıkışına izin verdiğini doğrulayın."
            });
        }
        catch (System.Net.Sockets.SocketException exception)
        {
            logger.LogWarning(exception, "SMTP test socket failure during {Stage} for {Host}:{Port}.",
                stage, account.SmtpHost, account.SmtpPort);
            return BadRequest(new
            {
                message = $"SMTP sunucusuna {stage} aşamasında ulaşılamadı ({exception.SocketErrorCode}). {account.SmtpHost}:{account.SmtpPort} bağlantısını ve güvenlik duvarı kurallarını kontrol edin."
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or CryptographicException)
        {
            logger.LogError("SMTP test configuration failed: {ExceptionType}", exception.GetType().Name);
            return BadRequest(new { message = "SMTP parolası çözülemedi. Parolayı SMTP ayarlarından yeniden kaydedin." });
        }
    }

    private static bool ValidEmail(string value) =>
        System.Net.Mail.MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value.Trim(), StringComparison.OrdinalIgnoreCase);
}