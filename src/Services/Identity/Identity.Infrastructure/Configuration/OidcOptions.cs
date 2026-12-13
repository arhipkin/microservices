namespace Identity.Infrastructure.Configuration;

internal sealed class OidcOptions
{
    public const string SectionName = "Oidc";

    public string? Issuer { get; init; }
    public TimeSpan AuthorizationCodeLifetime { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan AdminAccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan SessionLifetime { get; init; } = TimeSpan.FromHours(8);
    public IList<OidcClientOptions> Clients { get; init; } = [];
    public OidcAdminClientOptions? AdminClient { get; init; }

    public bool IsAdminClient(string? clientId) => AdminClient is { } admin &&
        string.Equals(admin.ClientId, clientId, StringComparison.Ordinal);

    public static bool IsPublicOrigin(string? value, bool allowHttp)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? origin)
            && (origin.Scheme == Uri.UriSchemeHttps || (allowHttp && origin.Scheme == Uri.UriSchemeHttp))
            && origin.PathAndQuery == "/"
            && origin.Fragment.Length == 0
            && origin.UserInfo.Length == 0;
    }
}

internal class OidcClientOptions
{
    public string? ClientId { get; init; }
    public IList<string> RedirectUris { get; init; } = [];

    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(ClientId)
            && RedirectUris.Count > 0
            && RedirectUris.All(uri => Uri.TryCreate(uri, UriKind.Absolute, out Uri? address)
                && address.UserInfo.Length == 0
                && address.Fragment.Length == 0);
    }
}
