using MailKit.Security;
using MailKit.Net.Smtp;

namespace MailFlow.API.Services;

public static class SmtpConnectionOptions
{
    public static SecureSocketOptions Resolve(int port, bool enableSsl)
    {
        if (!enableSsl) return SecureSocketOptions.None;
        return port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
    }

    public static bool IsGmail(string host) =>
        string.Equals(host, "smtp.gmail.com", StringComparison.OrdinalIgnoreCase);

    // Google uygulama şifresi 16 harftir; Google'ın gösterdiği boşluklar, görünmez karakterler
    // veya kopyalarken gelen satır sonları kimlik doğrulamayı bozabilir.
    public static string NormalizePassword(string host, string password) =>
        IsGmail(host)
            ? new string(password.Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray())
            : password.Trim();

    public static Task AuthenticateAsync(SmtpClient client, string host, string username, string password, CancellationToken cancellationToken)
    {
        password = NormalizePassword(host, password);
        username = username.Trim();

        if (IsGmail(host) && client.AuthenticationMechanisms.Contains("LOGIN"))
            return client.AuthenticateAsync(new SaslMechanismLogin(username, password), cancellationToken);

        return client.AuthenticateAsync(username, password, cancellationToken);
    }
}