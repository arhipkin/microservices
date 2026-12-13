using Identity.Application.Authentication;

namespace Identity.Infrastructure.Authentication;

/// <summary>Keeps session revocation in the database when no Redis marker cache is configured.</summary>
internal sealed class NoOpSessionRevocationStore : ISessionRevocationStore
{
    public Task MarkRevokedAsync(Guid sessionId, CancellationToken ct) => Task.CompletedTask;

    public Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken ct) => Task.FromResult(false);
}
