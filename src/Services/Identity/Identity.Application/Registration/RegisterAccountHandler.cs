using System.Net.Mail;
using Identity.Domain.Accounts;
using Mediator;

namespace Identity.Application.Registration;

/// <summary>Applies self-registration policy before creating an account and its confirmation request.</summary>
public sealed class RegisterAccountHandler(RegistrationPolicy policy, IRegistrationStore store)
    : ICommandHandler<RegisterAccountCommand, RegistrationResult>
{
    public async ValueTask<RegistrationResult> Handle(RegisterAccountCommand command, CancellationToken ct)
    {
        if (!policy.Enabled)
        {
            return RegistrationResult.Disabled;
        }

        if (!MailAddress.TryCreate(command.Email, out MailAddress? address) || address.Address != command.Email)
        {
            return RegistrationResult.InvalidInput;
        }

        return await store.CreateWithConfirmationAsync(command.Email, command.Password, command.Correlation, ct);
    }
}
