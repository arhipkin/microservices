using Mediator;

namespace Identity.Application.Administration;

public sealed record AssignAdministratorCommand(string AccountId, Guid CorrelationId)
    : ICommand<AssignAdministratorResult>;
