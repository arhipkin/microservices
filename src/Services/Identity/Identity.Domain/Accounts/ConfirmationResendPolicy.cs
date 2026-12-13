namespace Identity.Domain.Accounts;

public static class ConfirmationResendPolicy
{
    public static bool AllowsResend(DateTime? lastRequestedAtUtc, DateTime nowUtc, TimeSpan pause) =>
        lastRequestedAtUtc is not { } lastRequested || nowUtc - lastRequested >= pause;
}
