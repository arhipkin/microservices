namespace Gateway.Proxy;

internal sealed class IdentityUpstreamOptions
{
    public const string SectionName = "Identity";

    public string? Address { get; init; }

    public bool HasValidAddress(bool requireHttps) =>
        Uri.TryCreate(Address, UriKind.Absolute, out Uri? address)
        && (address.Scheme == Uri.UriSchemeHttps || (!requireHttps && address.Scheme == Uri.UriSchemeHttp))
        && address.PathAndQuery == "/"
        && address.Fragment.Length == 0
        && address.UserInfo.Length == 0;
}
