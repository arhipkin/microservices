using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Identity.Api.Logout;

public sealed class LogoutSessionToken
{
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromMinutes(15);

    private readonly ITimeLimitedDataProtector _protector;

    public LogoutSessionToken(IDataProtectionProvider protection)
    {
        _protector = protection.CreateProtector("Identity.Logout.Session.v1").ToTimeLimitedDataProtector();
    }

    public string Protect(Guid sessionId) => _protector.Protect(sessionId.ToString("D"), RepeatWindow);

    public Guid? Read(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        try
        {
            return Guid.TryParse(_protector.Unprotect(token), out Guid sessionId) && sessionId != Guid.Empty
                ? sessionId
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
