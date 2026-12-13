namespace Identity.Application.Authentication;

public sealed record SessionSnapshot(string UserId, DateTime ExpiresAtUtc, DateTime? EndedAtUtc, Guid RevocationVersion);
