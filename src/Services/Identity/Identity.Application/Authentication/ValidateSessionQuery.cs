using Mediator;

namespace Identity.Application.Authentication;

public sealed record ValidateSessionQuery(Guid SessionId, Guid ExpectedRevocationVersion) : IQuery<SessionValidationResult>;
