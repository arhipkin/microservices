using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Identity.Infrastructure.Authentication;

/// <summary>
/// Owns the Redis multiplexer and connects on first use. An unreachable instance fails the
/// operation instead of the host, so the caller can fall back to the identity database.
/// </summary>
internal sealed class RedisConnection(IOptions<SessionRevocationOptions> options) : IRedisConnection, IDisposable
{
    private readonly ConfigurationOptions _configuration = BuildConnection(options.Value.RedisConnectionString!);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnectionMultiplexer? _connection;

    public async Task<bool> StringSetAsync(string key, string value, TimeSpan expiry, CancellationToken ct)
    {
        IConnectionMultiplexer connection = await GetConnectionAsync(ct);
        return await connection.GetDatabase().StringSetAsync(key, value, expiry);
    }

    public async Task<bool> KeyExistsAsync(string key, CancellationToken ct)
    {
        IConnectionMultiplexer connection = await GetConnectionAsync(ct);
        return await connection.GetDatabase().KeyExistsAsync(key);
    }

    private async Task<IConnectionMultiplexer> GetConnectionAsync(CancellationToken ct)
    {
        IConnectionMultiplexer? connection = _connection;
        if (connection is not null)
        {
            return connection;
        }

        await _gate.WaitAsync(ct);
        try
        {
            // A failed attempt leaves the field unset so the next operation retries the connection.
            return _connection ??= await ConnectionMultiplexer.ConnectAsync(_configuration);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
        _connection?.Dispose();
    }

    private static ConfigurationOptions BuildConnection(string connectionString)
    {
        ConfigurationOptions connection = ConfigurationOptions.Parse(connectionString);
        connection.AbortOnConnectFail = false;
        connection.ConnectTimeout = 2000;
        connection.AsyncTimeout = 1000;
        connection.SyncTimeout = 1000;
        return connection;
    }
}
