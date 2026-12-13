using Mediator;

namespace Identity.Application.Administration;

public sealed class UnblockAccountHandler(IAccountBlockingStore store)
    : ICommandHandler<UnblockAccountCommand, AccountBlockingResult>
{
    public ValueTask<AccountBlockingResult> Handle(UnblockAccountCommand command, CancellationToken ct) =>
        new(store.SetBlockedAsync(command.AccountId, command.ActorId, command.CorrelationId, blocked: false, ct));
}
