using Mediator;

namespace Identity.Application.Administration;

public sealed class SearchAccountHandler(IAdminAccountReader accounts)
    : IQueryHandler<SearchAccountQuery, AccountSearchResult?>
{
    public async ValueTask<AccountSearchResult?> Handle(SearchAccountQuery query, CancellationToken ct) =>
        await accounts.FindByEmailAsync(query.Email, ct);
}
