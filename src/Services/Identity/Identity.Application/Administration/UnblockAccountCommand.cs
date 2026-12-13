using Mediator;

namespace Identity.Application.Administration;

public sealed record UnblockAccountCommand(string AccountId, string ActorId, Guid CorrelationId)
    : ICommand<AccountBlockingResult>;
