namespace Identity.Infrastructure.Persistence;

internal sealed class IdentitySession
{
    public Guid Id { get; init; }
    public required string UserId { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime ExpiresAtUtc { get; init; }
    public Guid RevocationVersion { get; init; }
    public DateTime? EndedAtUtc { get; set; }
}
