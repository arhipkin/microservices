using Identity.Application.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Identity.Infrastructure.Authentication;

internal sealed class AuthorizationCodeSessionHandler(IAuthenticationStore store)
    : IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenRequestContext>()
            .UseScopedHandler<AuthorizationCodeSessionHandler>()
            .SetOrder(int.MaxValue)
            .Build();

    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (!context.Request.IsAuthorizationCodeGrantType())
        {
            return;
        }

        if (context.AuthorizationCodePrincipal is not { } principal)
        {
            return;
        }

        string? sessionId = principal.GetClaim(IdentitySessionDefaults.SessionIdClaim);
        string? version = principal.GetClaim(IdentitySessionDefaults.RevocationVersionClaim);
        if (!Guid.TryParse(sessionId, out Guid parsedSession)
            || !Guid.TryParse(version, out Guid parsedVersion))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant,
                "The authorization code is no longer valid.");
            return;
        }

        SessionValidationResult result = await store.ValidateSessionAsync(
            parsedSession, parsedVersion, CancellationToken.None);
        switch (result)
        {
            case SessionValidationResult.Active:
                return;
            case SessionValidationResult.Revoked:
                context.Reject(OpenIddictConstants.Errors.InvalidGrant,
                    "The authorization code is no longer valid.");
                return;
            default:
                context.Reject(OpenIddictConstants.Errors.TemporarilyUnavailable,
                    "The authorization code cannot be redeemed right now.");
                return;
        }
    }
}
