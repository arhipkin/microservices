using Mediator;

namespace Identity.Application.Administration;

public sealed class BlockAccountHandler(IAccountBlockingStore store)
    : ICommandHandler<BlockAccountCommand, AccountBlockingResult>
{
    public ValueTask<AccountBlockingResult> Handle(BlockAccountCommand command, CancellationToken ct) =>
        new(store.SetBlockedAsync(command.AccountId, command.ActorId, command.CorrelationId, blocked: true, ct));
}
