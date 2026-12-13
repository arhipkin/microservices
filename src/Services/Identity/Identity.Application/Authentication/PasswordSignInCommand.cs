using Identity.Application.Registration;
using Mediator;

namespace Identity.Application.Authentication;

public sealed record PasswordSignInCommand(string Email, string Password, RequestCorrelation Correlation)
    : ICommand<PasswordSignInResult>
{
    public override string ToString() => nameof(PasswordSignInCommand);
}
