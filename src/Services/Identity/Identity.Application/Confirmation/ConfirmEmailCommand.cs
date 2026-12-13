using Mediator;

namespace Identity.Application.Confirmation;

public sealed record ConfirmEmailCommand(string? UserId, string? Token) : ICommand<EmailConfirmationResult>
{
    public override string ToString() => nameof(ConfirmEmailCommand);
}
