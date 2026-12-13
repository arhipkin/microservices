using Mediator;

namespace Identity.Application.Registration;

public sealed record ResendConfirmationCommand(string Email, RequestCorrelation Correlation)
    : ICommand<ResendConfirmationResult>
{
    public override string ToString() => nameof(ResendConfirmationCommand);
}
