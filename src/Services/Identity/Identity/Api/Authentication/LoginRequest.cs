namespace Identity.Api.Authentication;

/// <summary>Credentials and authorization request submitted from the Identity login form.</summary>
public sealed class LoginRequest
{
    public string? Email { get; init; }
    public string? Password { get; init; }
    public string? ReturnUrl { get; init; }
}
