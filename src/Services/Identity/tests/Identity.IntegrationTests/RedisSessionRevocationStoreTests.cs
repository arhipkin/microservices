using Identity.Infrastructure.Authentication;
using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class RedisSessionRevocationStoreTests
{
    [Fact]
    public async Task IsRevoked_WhenRedisFails_LogsAndFallsBackAsMiss()
    {
        var logger = new RecordingLogger<RedisSessionRevocationStore>();
        var store = CreateStore(new FailingRedisConnection(), logger);

        bool revoked = await store.IsRevokedAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.False(revoked);
        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public async Task MarkRevoked_WhenRedisFails_LogsAndDoesNotThrow()
    {
        var logger = new RecordingLogger<RedisSessionRevocationStore>();
        var store = CreateStore(new FailingRedisConnection(), logger);

        await store.MarkRevokedAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    private static RedisSessionRevocationStore CreateStore(
        IRedisConnection connection, ILogger<RedisSessionRevocationStore> logger)
    {
        return new RedisSessionRevocationStore(connection,
            Options.Create(new SessionRevocationOptions { MarkerLifetime = TimeSpan.FromHours(1) }), logger);
    }

    private sealed class FailingRedisConnection : IRedisConnection
    {
        public Task<bool> StringSetAsync(string key, string value, TimeSpan expiry, CancellationToken ct)
            => Task.FromException<bool>(new InvalidOperationException("Redis is unavailable."));

        public Task<bool> KeyExistsAsync(string key, CancellationToken ct)
            => Task.FromException<bool>(new InvalidOperationException("Redis is unavailable."));
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
