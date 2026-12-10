namespace Identity.Application.Authentication;

public readonly record struct SessionValidationResult(
    SessionValidationStatus Status, DateTimeOffset? ExpiresAtUtc = null);
