using Mediator;

namespace Identity.Application.Administration;

public sealed record SearchAccountQuery(string Email) : IQuery<AccountSearchResult?>;
