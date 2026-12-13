namespace Identity.Infrastructure.Configuration;

internal sealed class ConfirmationOptions
{
    public const string SectionName = "Confirmation";

    public string? GatewayOrigin { get; init; }
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromHours(24);
    public TimeSpan ResendPause { get; init; } = TimeSpan.FromMinutes(1);

    public static bool IsGatewayOrigin(string? value, bool allowHttp)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? origin)
            && (origin.Scheme == Uri.UriSchemeHttps || (allowHttp && origin.Scheme == Uri.UriSchemeHttp))
            && origin.PathAndQuery == "/"
            && origin.Fragment.Length == 0
            && origin.UserInfo.Length == 0;
    }
}
