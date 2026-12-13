namespace Identity.Infrastructure.Configuration;

internal sealed class OidcAdminClientOptions : OidcClientOptions
{
    public string? ClientSecret { get; init; }

    public bool IsValidConfidentialClient() => IsValid() && !string.IsNullOrWhiteSpace(ClientSecret)
        && RedirectUris.All(uri => new Uri(uri).Scheme == Uri.UriSchemeHttps);
}
