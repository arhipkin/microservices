using Mediator;

namespace Identity.Application.Confirmation;

/// <summary>Confirms an account email from a delivered confirmation link.</summary>
public sealed class ConfirmEmailHandler(IEmailConfirmationStore store)
    : ICommandHandler<ConfirmEmailCommand, EmailConfirmationResult>
{
    public async ValueTask<EmailConfirmationResult> Handle(ConfirmEmailCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.UserId) || string.IsNullOrWhiteSpace(command.Token))
        {
            return EmailConfirmationResult.InvalidOrExpired;
        }

        return await store.ConfirmAsync(command.UserId, command.Token, ct);
    }
}
