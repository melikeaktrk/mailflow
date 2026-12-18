using MailKit.Security;

namespace MailFlow.API.Services;

public static class SmtpConnectionOptions
{
    public static SecureSocketOptions Resolve(int port, bool enableSsl)
    {
        if (!enableSsl) return SecureSocketOptions.None;
        return port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
    }
}
