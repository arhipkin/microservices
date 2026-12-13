using Mediator;

namespace Identity.Application.Administration;

public sealed class CheckAdministratorHandler(IAdminAccountReader accounts)
    : IQueryHandler<CheckAdministratorQuery, bool>
{
    public async ValueTask<bool> Handle(CheckAdministratorQuery query, CancellationToken ct) =>
        await accounts.IsAdministratorAsync(query.AccountId, ct);
}
