using Identity.Application.Authentication;
using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Authentication;

/// <summary>Caches confirmed session revocation markers in Redis; the database remains authoritative.</summary>
internal sealed class RedisSessionRevocationStore(
    IRedisConnection connection,
    IOptions<SessionRevocationOptions> options,
    ILogger<RedisSessionRevocationStore> logger) : ISessionRevocationStore
{
    private const string KeyPrefix = "identity:session:ended:";
    private const string MarkerValue = "1";

    public async Task MarkRevokedAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            await connection.StringSetAsync(Key(sessionId), MarkerValue, options.Value.MarkerLifetime, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception,
                "Redis could not store a session revocation marker; the database stays authoritative.");
        }
    }

    public async Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            return await connection.KeyExistsAsync(Key(sessionId), ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception,
                "Redis could not be queried for a session revocation marker; falling back to the database.");
            return false;
        }
    }

    private static string Key(Guid sessionId) => $"{KeyPrefix}{sessionId:D}";
}
