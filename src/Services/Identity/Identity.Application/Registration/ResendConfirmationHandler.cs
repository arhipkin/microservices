using System.Net.Mail;
using Mediator;

namespace Identity.Application.Registration;

/// <summary>Requests a new confirmation message without revealing the account state.</summary>
public sealed class ResendConfirmationHandler(IResendConfirmationStore store)
    : ICommandHandler<ResendConfirmationCommand, ResendConfirmationResult>
{
    public async ValueTask<ResendConfirmationResult> Handle(ResendConfirmationCommand command, CancellationToken ct)
    {
        if (!MailAddress.TryCreate(command.Email, out MailAddress? address) || address.Address != command.Email)
        {
            return ResendConfirmationResult.InvalidInput;
        }

        return await store.ResendAsync(command.Email, command.Correlation, ct);
    }
}
