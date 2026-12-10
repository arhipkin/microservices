namespace Identity.Application.Confirmation;

/// <summary>Confirms an account email from a delivered confirmation link.</summary>
public sealed class ConfirmEmailAccount(IEmailConfirmationStore store)
{
    public Task<EmailConfirmationResult> ExecuteAsync(string? userId, string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(EmailConfirmationResult.InvalidOrExpired);
        }

        return store.ConfirmAsync(userId, token, ct);
    }
}
