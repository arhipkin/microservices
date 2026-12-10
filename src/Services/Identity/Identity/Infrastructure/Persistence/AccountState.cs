namespace Identity.Infrastructure.Persistence;

internal sealed class AccountState
{
    public required string UserId { get; init; }
    public Guid RevocationVersion { get; set; }
    public bool IsBlocked { get; set; }
}
