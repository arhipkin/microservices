namespace Identity.Domain.Accounts;

public static class SessionValidity
{
    public static bool IsCurrent(DateTime? endedAtUtc, DateTime expiresAtUtc, DateTime nowUtc,
        Guid sessionVersion, Guid expectedVersion) =>
        endedAtUtc is null && expiresAtUtc > nowUtc && sessionVersion == expectedVersion;
}
