namespace Identity.Application.Authentication;

public enum PasswordSignInStatus
{
    Succeeded,
    Rejected,
    DependencyUnavailable,
}

public sealed record PasswordSignInResult(
    PasswordSignInStatus Status,
    Guid SessionId = default,
    string? UserId = null,
    Guid RevocationVersion = default,
    DateTime ExpiresAtUtc = default);
