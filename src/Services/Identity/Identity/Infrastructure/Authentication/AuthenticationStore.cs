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
    SignInManager<IdentityUser> signIn,
    ISessionRevocationStore revocations,
    IOptions<OidcOptions> oidc,
    TimeProvider clock,
    ILogger<AuthenticationStore> logger) : IAuthenticationStore
{
    private const string LoginAction = "login";
    private const string LogoutAction = "logout";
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
                AddAudit(LoginAction, Failed, actorId: null, targetId: null, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                return new PasswordSignInResult(PasswordSignInStatus.Rejected);
            }

            AccountState? state = await database.AccountStates.FindAsync([account.Id], ct);
            if (state?.IsBlocked == true ||
                !(await signIn.CheckPasswordSignInAsync(account, password, lockoutOnFailure: true)).Succeeded)
            {
                AddAudit(LoginAction, Failed, actorId: account.Id, targetId: account.Id, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                return new PasswordSignInResult(PasswordSignInStatus.Rejected);
            }

            if (state is null)
            {
                state = new AccountState { UserId = account.Id, RevocationVersion = Guid.NewGuid() };
                database.AccountStates.Add(state);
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
            AddAudit(LoginAction, Succeeded, actorId: account.Id, targetId: account.Id, correlation, nowUtc);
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
        // A confirmed marker rejects the session without touching the database. A miss or a
        // Redis failure falls through to the database, which is the source of truth.
        if (await revocations.IsRevokedAsync(sessionId, ct))
        {
            return new(SessionValidationStatus.Revoked);
        }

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
                return new(SessionValidationStatus.Revoked);
            }

            AccountState? state = await database.AccountStates
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.UserId == session.UserId, ct);
            if (state is null || state.IsBlocked || state.RevocationVersion != session.RevocationVersion)
            {
                return new(SessionValidationStatus.Revoked);
            }

            return new(SessionValidationStatus.Active, new DateTimeOffset(session.ExpiresAtUtc, TimeSpan.Zero));
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during session validation.");
            return new(SessionValidationStatus.Unavailable);
        }
    }

    public async Task<LogoutResult> LogoutAsync(
        Guid sessionId, RequestCorrelation correlation, CancellationToken ct)
    {
        try
        {
            DateTime nowUtc = clock.GetUtcNow().UtcDateTime;
            await using var transaction = await database.Database.BeginTransactionAsync(ct);

            IdentitySession? session = await database.IdentitySessions
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == sessionId, ct);
            if (session is null)
            {
                AddAudit(LogoutAction, Failed, actorId: null, targetId: null, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new LogoutResult(LogoutStatus.Rejected);
            }

            // A conditional update makes ending the session atomic: concurrent repeat
            // requests can read the session as active, but only the request that actually
            // transitions EndedAtUtc from null records the success audit.
            int ended = await database.IdentitySessions
                .Where(item => item.Id == sessionId && item.EndedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.EndedAtUtc, nowUtc), ct);
            if (ended == 1)
            {
                AddAudit(LogoutAction, Succeeded, session.UserId, session.UserId, correlation, nowUtc);
                await database.SaveChangesAsync(ct);
            }

            // The marker is best effort and only written after the database confirms the end of
            // the session. A Redis failure is logged but never turns a confirmed logout into an error.
            await transaction.CommitAsync(ct);
            await revocations.MarkRevokedAsync(sessionId, ct);
            return new LogoutResult(LogoutStatus.Succeeded);
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during logout.");
            return new LogoutResult(LogoutStatus.DependencyUnavailable);
        }
    }

    private void AddAudit(string action, string outcome, string? actorId, string? targetId,
        RequestCorrelation correlation, DateTime occurredAtUtc)
    {
        database.LoginAudits.Add(new LoginAudit
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = occurredAtUtc,
            Action = action,
            Outcome = outcome,
            CorrelationId = correlation.Id,
            ActorId = actorId,
            TargetId = targetId,
        });
    }
}
