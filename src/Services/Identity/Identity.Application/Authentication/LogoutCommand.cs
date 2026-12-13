using Identity.Application.Registration;
using Mediator;

namespace Identity.Application.Authentication;

public sealed record LogoutCommand(Guid SessionId, RequestCorrelation Correlation) : ICommand<LogoutResult>;
