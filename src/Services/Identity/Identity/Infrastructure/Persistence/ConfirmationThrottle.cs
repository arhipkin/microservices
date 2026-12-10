namespace Identity.Infrastructure.Persistence;

internal sealed class ConfirmationThrottle
{
    public required string UserId { get; init; }
    public DateTime LastRequestedAtUtc { get; set; }
    public Guid Version { get; set; }
}
