namespace Identity.Application.Authentication;

public enum LogoutStatus
{
    Succeeded,
    Rejected,
    DependencyUnavailable,
}

public readonly record struct LogoutResult(LogoutStatus Status);
