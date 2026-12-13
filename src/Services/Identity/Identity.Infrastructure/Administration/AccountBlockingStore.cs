using Identity.Application.Administration;
using Identity.Domain.Accounts;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Administration;

internal sealed class AccountBlockingStore(IdentityDatabase database, TimeProvider clock) : IAccountBlockingStore
{
    public async Task<AccountBlockingResult> SetBlockedAsync(string accountId, string actorId, Guid correlationId,
        bool blocked, CancellationToken ct)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        if (!await database.LockAccountAsync(accountId, ct))
        {
            return AccountBlockingResult.AccountNotFound;
        }

        var state = await database.AccountStates.FindAsync([accountId], ct);
        AccountAccess current = state is null ? default : new AccountAccess(state.IsBlocked, state.RevocationVersion);
        if (current.IsBlocked == blocked)
        {
            return AccountBlockingResult.Completed;
        }

        AccountAccess next = current.WithBlocking(blocked);
        if (state is null)
        {
            state = new AccountState { UserId = accountId };
            database.AccountStates.Add(state);
        }

        state.IsBlocked = next.IsBlocked;
        state.RevocationVersion = next.RevocationVersion;
        database.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = clock.GetUtcNow().UtcDateTime,
            Action = blocked ? "block_account" : "unblock_account",
            Outcome = "succeeded",
            CorrelationId = correlationId,
            ActorId = actorId,
            TargetId = accountId,
        });
        await database.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccountBlockingResult.Completed;
    }
}
