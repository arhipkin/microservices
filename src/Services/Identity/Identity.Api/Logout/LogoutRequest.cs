namespace Identity.Api.Logout;

/// <summary>Session selected from the Identity logout form.</summary>
public sealed class LogoutRequest
{
    public string? Session { get; init; }
}
