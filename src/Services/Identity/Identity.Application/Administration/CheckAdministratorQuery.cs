using Mediator;

namespace Identity.Application.Administration;

public sealed record CheckAdministratorQuery(string AccountId) : IQuery<bool>;
