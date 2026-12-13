namespace Identity.Application.Administration;

public interface IAdministratorAssignmentStore
{
    Task<AssignAdministratorResult> AssignAsync(string accountId, Guid correlationId, CancellationToken ct);
}
