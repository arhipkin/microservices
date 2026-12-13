namespace Identity.Application.Administration;

public interface IAccountBlockingStore
{
    Task<AccountBlockingResult> SetBlockedAsync(string accountId, string actorId, Guid correlationId, bool blocked,
        CancellationToken ct);
}
