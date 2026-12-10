namespace Identity.Infrastructure.Persistence;

internal sealed class LoginAudit
{
    public Guid Id { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public required string Action { get; init; }
    public required string Outcome { get; init; }
    public Guid CorrelationId { get; init; }
    public string? ActorId { get; init; }
    public string? TargetId { get; init; }
}
