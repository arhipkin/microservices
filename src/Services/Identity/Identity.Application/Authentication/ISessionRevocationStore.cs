namespace Identity.Application.Authentication;

/// <summary>
/// Best-effort cache of sessions confirmed as ended. The Identity database remains the source of
/// truth, so a missing or failed marker never confirms that a session is active.
/// </summary>
public interface ISessionRevocationStore
{
    /// <summary>Records the confirmed end of a session. Failures are diagnostic and never cancel logout.</summary>
    Task MarkRevokedAsync(Guid sessionId, CancellationToken ct);

    /// <summary>Returns <see langword="true"/> only when a confirmed revocation marker is present.</summary>
    Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken ct);
}
