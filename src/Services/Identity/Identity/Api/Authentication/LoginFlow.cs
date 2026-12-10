using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;

namespace Identity.Api.Authentication;

public sealed class LoginFlow(IDataProtectionProvider protection) : IAntiforgeryAdditionalDataProvider
{
    private static readonly object ContextKey = new();
    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("Identity.Oidc.LoginFlow.v1")
        .ToTimeLimitedDataProtector();

    public string Protect(string authorizationQuery) => _protector.Protect(authorizationQuery, TimeSpan.FromMinutes(15));

    public string? Read(HttpContext context, string? flow)
    {
        if (string.IsNullOrEmpty(flow))
        {
            return null;
        }

        try
        {
            string query = _protector.Unprotect(flow);
            context.Items[ContextKey] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(flow)));
            return "/connect/authorize" + query;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public string GetAdditionalData(HttpContext context) => context.Items[ContextKey] as string ?? string.Empty;

    public bool ValidateAdditionalData(HttpContext context, string additionalData) =>
        string.Equals(GetAdditionalData(context), additionalData, StringComparison.Ordinal);
}
