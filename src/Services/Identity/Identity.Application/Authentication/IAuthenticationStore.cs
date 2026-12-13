using Identity.Application.Registration;
using Identity.Domain.Accounts;

namespace Identity.Application.Authentication;

/// <summary>Persistence and credential operations used by the authentication use cases.</summary>
public interface IAuthenticationStore
{
    Task<string?> FindUserIdAsync(string email, CancellationToken ct);
    Task<AccountAccess?> ReadAccountAccessAsync(string userId, CancellationToken ct);
    Task<bool> CheckPasswordAsync(string userId, string password, CancellationToken ct);
    Task RecordRejectedSignInAsync(string? userId, RequestCorrelation correlation, DateTime nowUtc, CancellationToken ct);
    Task<PasswordSignInResult> CreateSessionAsync(string userId, AccountAccess? access,
        RequestCorrelation correlation, DateTime nowUtc, CancellationToken ct);

    Task<SessionSnapshot?> ReadSessionAsync(Guid sessionId, CancellationToken ct);

    /// <summary>Ends the session with its audit atomically. Returns false if the session is missing.</summary>
    Task<bool> EndSessionAsync(Guid sessionId, RequestCorrelation correlation, DateTime nowUtc, CancellationToken ct);
}
