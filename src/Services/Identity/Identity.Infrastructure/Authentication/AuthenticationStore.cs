using Identity.Application.Authentication;
using Identity.Application.Registration;
using Identity.Domain.Accounts;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Authentication;

internal sealed class AuthenticationStore(IdentityDatabase database, UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn, IOptions<OidcOptions> oidc) : IAuthenticationStore
{
    public async Task<string?> FindUserIdAsync(string email, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return (await users.FindByEmailAsync(email))?.Id;
    }

    public Task<AccountAccess?> ReadAccountAccessAsync(string userId, CancellationToken ct) =>
        database.AccountStates.AsNoTracking().Where(state => state.UserId == userId)
            .Select(state => (AccountAccess?)new AccountAccess(state.IsBlocked, state.RevocationVersion))
            .SingleOrDefaultAsync(ct);

    public async Task<bool> CheckPasswordAsync(string userId, string password, CancellationToken ct)
    {
        IdentityUser? account = await database.Users.FindAsync([userId], ct);
        return account is not null &&
            (await signIn.CheckPasswordSignInAsync(account, password, lockoutOnFailure: true)).Succeeded;
    }

    public async Task RecordRejectedSignInAsync(string? userId, RequestCorrelation correlation,
        DateTime nowUtc, CancellationToken ct)
    {
        AddAudit("login", "failed", userId, correlation, nowUtc);
        await database.SaveChangesAsync(ct);
    }

    public async Task<PasswordSignInResult> CreateSessionAsync(string userId, AccountAccess? access,
        RequestCorrelation correlation, DateTime nowUtc, CancellationToken ct)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        // The verified credentials belong to the original snapshot. A block/unblock between
        // password verification and this write must not turn them into a current session.
        if (!await database.LockAccountAsync(userId, ct) || await ReadAccountAccessAsync(userId, ct) != access)
        {
            await RecordRejectedSignInAsync(userId, correlation, nowUtc, ct);
            await transaction.CommitAsync(ct);
            return new(PasswordSignInStatus.Rejected);
        }

        Guid version = access?.RevocationVersion ?? Guid.NewGuid();
        if (access is null)
        {
            database.AccountStates.Add(new AccountState { UserId = userId, RevocationVersion = version });
        }

        var session = new IdentitySession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc + oidc.Value.SessionLifetime,
            RevocationVersion = version,
        };
        database.IdentitySessions.Add(session);
        AddAudit("login", "succeeded", userId, correlation, nowUtc);
        await database.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new(PasswordSignInStatus.Succeeded, session.Id, userId, session.RevocationVersion, session.ExpiresAtUtc);
    }

    public Task<SessionSnapshot?> ReadSessionAsync(Guid sessionId, CancellationToken ct) =>
        database.IdentitySessions.AsNoTracking().Where(session => session.Id == sessionId)
            .Select(session => new SessionSnapshot(session.UserId, session.ExpiresAtUtc, session.EndedAtUtc,
                session.RevocationVersion))
            .SingleOrDefaultAsync(ct);

    public async Task<bool> EndSessionAsync(Guid sessionId, RequestCorrelation correlation, DateTime nowUtc,
        CancellationToken ct)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        string? userId = await database.IdentitySessions.AsNoTracking().Where(session => session.Id == sessionId)
            .Select(session => session.UserId).SingleOrDefaultAsync(ct);
        if (userId is null)
        {
            AddAudit("logout", "failed", null, correlation, nowUtc);
            await database.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return false;
        }

        // Only the request that actually ends the session records the successful operation.
        int ended = await database.IdentitySessions.Where(session => session.Id == sessionId && session.EndedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.EndedAtUtc, nowUtc), ct);
        if (ended == 1)
        {
            AddAudit("logout", "succeeded", userId, correlation, nowUtc);
            await database.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return true;
    }

    private void AddAudit(string action, string outcome, string? userId, RequestCorrelation correlation, DateTime nowUtc)
    {
        database.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = nowUtc,
            Action = action,
            Outcome = outcome,
            CorrelationId = correlation.Id,
            ActorId = userId,
            TargetId = userId,
        });
    }
}
