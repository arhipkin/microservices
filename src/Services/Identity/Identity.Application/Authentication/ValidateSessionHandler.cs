using Identity.Application.Persistence;
using Identity.Domain.Accounts;
using Mediator;

namespace Identity.Application.Authentication;

public sealed class ValidateSessionHandler(IAuthenticationStore store, ISessionRevocationStore revocations,
    IDatabaseAvailability database, TimeProvider clock) : IQueryHandler<ValidateSessionQuery, SessionValidationResult>
{
    public async ValueTask<SessionValidationResult> Handle(ValidateSessionQuery query, CancellationToken ct)
    {
        if (await revocations.IsRevokedAsync(query.SessionId, ct))
        {
            return new(SessionValidationStatus.Revoked);
        }

        try
        {
            DateTime nowUtc = clock.GetUtcNow().UtcDateTime;
            SessionSnapshot? session = await store.ReadSessionAsync(query.SessionId, ct);
            if (session is null || !SessionValidity.IsCurrent(session.EndedAtUtc, session.ExpiresAtUtc, nowUtc,
                session.RevocationVersion, query.ExpectedRevocationVersion))
            {
                return new(SessionValidationStatus.Revoked);
            }

            AccountAccess? access = await store.ReadAccountAccessAsync(session.UserId, ct);
            return access?.AllowsSession(session.RevocationVersion) == true
                ? new(SessionValidationStatus.Active, new DateTimeOffset(session.ExpiresAtUtc, TimeSpan.Zero))
                : new(SessionValidationStatus.Revoked);
        }
        catch (Exception exception) when (database.IsUnavailable(exception))
        {
            return new(SessionValidationStatus.Unavailable);
        }
    }
}
