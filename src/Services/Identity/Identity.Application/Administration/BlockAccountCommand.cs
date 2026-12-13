using Mediator;

namespace Identity.Application.Administration;

public sealed record BlockAccountCommand(string AccountId, string ActorId, Guid CorrelationId)
    : ICommand<AccountBlockingResult>;
