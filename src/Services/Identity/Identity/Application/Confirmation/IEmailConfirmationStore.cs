namespace Identity.Application.Confirmation;

public interface IEmailConfirmationStore
{
    Task<EmailConfirmationResult> ConfirmAsync(string userId, string token, CancellationToken ct);
}
