using Identity.Application.Authentication;
using Identity.Application.Registration;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Authentication;

internal sealed class AuthenticationStore(
    IdentityDatabase database,
    UserManager<IdentityUser> users,
    IOptions<OidcOptions> oidc,
    TimeProvider clock,
    ILogger<AuthenticationStore> logger) : IAuthenticationStore
{
    private const string Action = "login";
    private const string Succeeded = "succeeded";
    private const string Failed = "failed";

    public async Task<PasswordSignInResult> SignInAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct)
    {
        try
        {
            DateTime nowUtc = clock.GetUtcNow().UtcDateTime;
            IdentityUser? account = await users.FindByEmailAsync(email);
            if (account is null)
            {
                AddAudit(Failed, actorId: null, targetId: null, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                return new PasswordSignInResult(PasswordSignInStatus.Rejected);
            }

            bool passwordValid = await users.CheckPasswordAsync(account, password);
            if (!passwordValid || !account.EmailConfirmed)
            {
                AddAudit(Failed, actorId: account.Id, targetId: account.Id, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                return new PasswordSignInResult(PasswordSignInStatus.Rejected);
            }

            AccountState? state = await database.AccountStates.FindAsync([account.Id], ct);
            if (state is null)
            {
                state = new AccountState { UserId = account.Id, RevocationVersion = Guid.NewGuid() };
                database.AccountStates.Add(state);
            }

            if (state.IsBlocked)
            {
                AddAudit(Failed, actorId: account.Id, targetId: account.Id, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                return new PasswordSignInResult(PasswordSignInStatus.Rejected);
            }

            var session = new IdentitySession
            {
                Id = Guid.NewGuid(),
                UserId = account.Id,
                CreatedAtUtc = nowUtc,
                ExpiresAtUtc = nowUtc + oidc.Value.SessionLifetime,
                RevocationVersion = state.RevocationVersion,
            };
            database.IdentitySessions.Add(session);
            AddAudit(Succeeded, actorId: account.Id, targetId: account.Id, correlation, nowUtc);
            await database.SaveChangesAsync(ct);

            return new PasswordSignInResult(PasswordSignInStatus.Succeeded, session.Id, account.Id,
                session.RevocationVersion, session.ExpiresAtUtc);
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during sign-in.");
            return new PasswordSignInResult(PasswordSignInStatus.DependencyUnavailable);
        }
    }

    public async Task<SessionValidationResult> ValidateSessionAsync(
        Guid sessionId, Guid expectedRevocationVersion, CancellationToken ct)
    {
        try
        {
            DateTime nowUtc = clock.GetUtcNow().UtcDateTime;
            IdentitySession? session = await database.IdentitySessions
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == sessionId, ct);
            if (session is null
                || session.EndedAtUtc is not null
                || session.ExpiresAtUtc <= nowUtc
                || session.RevocationVersion != expectedRevocationVersion)
            {
                return SessionValidationResult.Revoked;
            }

            AccountState? state = await database.AccountStates
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.UserId == session.UserId, ct);
            if (state is null || state.IsBlocked || state.RevocationVersion != session.RevocationVersion)
            {
                return SessionValidationResult.Revoked;
            }

            return SessionValidationResult.Active;
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during session validation.");
            return SessionValidationResult.Unavailable;
        }
    }

    private void AddAudit(string outcome, string? actorId, string? targetId,
        RequestCorrelation correlation, DateTime occurredAtUtc)
    {
        database.LoginAudits.Add(new LoginAudit
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = occurredAtUtc,
            Action = Action,
            Outcome = outcome,
            CorrelationId = correlation.Id,
            ActorId = actorId,
            TargetId = targetId,
        });
    }
}
