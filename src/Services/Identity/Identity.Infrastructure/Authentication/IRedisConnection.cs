namespace Identity.Infrastructure.Authentication;

/// <summary>Runs session marker commands; an implementation may establish connectivity lazily.</summary>
internal interface IRedisConnection
{
    Task<bool> StringSetAsync(string key, string value, TimeSpan expiry, CancellationToken ct);

    Task<bool> KeyExistsAsync(string key, CancellationToken ct);
}
