namespace Identity.Infrastructure.Configuration;

internal sealed class SessionRevocationOptions
{
    public const string SectionName = "SessionRevocation";

    public string? RedisConnectionString { get; init; }
    public TimeSpan MarkerLifetime { get; init; } = TimeSpan.FromHours(8);

    public bool UsesRedis => !string.IsNullOrWhiteSpace(RedisConnectionString);
}
