using Mediator;

namespace Identity.Application.Administration;

public sealed class AssignAdministratorHandler(IAdministratorAssignmentStore store)
    : ICommandHandler<AssignAdministratorCommand, AssignAdministratorResult>
{
    public async ValueTask<AssignAdministratorResult> Handle(AssignAdministratorCommand command, CancellationToken ct) =>
        await store.AssignAsync(command.AccountId, command.CorrelationId, ct);
}
