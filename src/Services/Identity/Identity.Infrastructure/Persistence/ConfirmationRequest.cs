namespace Identity.Infrastructure.Persistence;

internal sealed class ConfirmationRequest
{
    public Guid MessageId { get; init; }
    public required string RecipientEmail { get; init; }
    public required string ConfirmationUrl { get; init; }
    public DateTime ExpiresAtUtc { get; init; }
    public Guid CorrelationId { get; init; }
    public string? TraceParent { get; init; }
    public string? TraceState { get; init; }
    public DateTime NextAttemptAtUtc { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
}
