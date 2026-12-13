using Mediator;

namespace Identity.Application.Registration;

public sealed record RegisterAccountCommand(string Email, string Password, RequestCorrelation Correlation)
    : ICommand<RegistrationResult>
{
    public override string ToString() => nameof(RegisterAccountCommand);
}
