using Identity.Application.Registration;

namespace Identity.Application.Authentication;

/// <summary>Verifies credentials, records login and logout audits, and validates browser sessions.</summary>
public interface IAuthenticationStore
{
    Task<PasswordSignInResult> SignInAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct);

    Task<SessionValidationResult> ValidateSessionAsync(
        Guid sessionId, Guid expectedRevocationVersion, CancellationToken ct);

    Task<LogoutResult> LogoutAsync(
        Guid sessionId, RequestCorrelation correlation, CancellationToken ct);
}
