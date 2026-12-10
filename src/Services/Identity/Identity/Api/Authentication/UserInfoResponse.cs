namespace Identity.Api.Authentication;

/// <summary>OpenID Connect UserInfo response containing only the stable subject identifier.</summary>
public sealed record UserInfoResponse(string Sub);
