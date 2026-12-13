using Identity.Application.Administration;
using Identity.Application.Authentication;
using Identity.Infrastructure.Configuration;
using Mediator;
using Microsoft.AspNetCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;
using static OpenIddict.Server.OpenIddictServerHandlers;

namespace Identity.Infrastructure.Authentication;

internal sealed class AuthorizationCodeSessionHandler(ISender sender, IOptions<OidcOptions> oidc)
    : IOpenIddictServerHandler<ValidateTokenRequestContext>, IOpenIddictServerHandler<ProcessSignInContext>
{
    private const string SessionExpiryKey = "Identity.Oidc.SessionExpiration";

    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenRequestContext>()
            .UseScopedHandler<AuthorizationCodeSessionHandler>()
            .SetOrder(int.MaxValue)
            .Build();

    public static OpenIddictServerHandlerDescriptor AccessTokenDescriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ProcessSignInContext>()
            .UseScopedHandler<AuthorizationCodeSessionHandler>()
            .SetOrder(PrepareAccessTokenPrincipal.Descriptor.Order + 1)
            .Build();

    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (!context.Request.IsAuthorizationCodeGrantType())
        {
            return;
        }

        var principal = context.AuthorizationCodePrincipal;
        if (principal?.HasScope(AdminAccess.Scope) == true && !oidc.Value.IsAdminClient(context.Request.ClientId))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant, "The client is no longer allowed to request this scope.");
            return;
        }

        string? sessionId = principal?.GetClaim(IdentitySessionDefaults.SessionIdClaim);
        string? version = principal?.GetClaim(IdentitySessionDefaults.RevocationVersionClaim);
        if (!Guid.TryParse(sessionId, out Guid parsedSession)
            || !Guid.TryParse(version, out Guid parsedVersion))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant,
                "The authorization code is no longer valid.");
            return;
        }

        SessionValidationResult result = await sender.Send(new ValidateSessionQuery(parsedSession, parsedVersion),
            context.Transaction.GetHttpRequest()?.HttpContext.RequestAborted ?? default);
        switch (result.Status)
        {
            case SessionValidationStatus.Active:
                context.Transaction.Properties[SessionExpiryKey] = result.ExpiresAtUtc;
                return;
            case SessionValidationStatus.Revoked:
                context.Reject(OpenIddictConstants.Errors.InvalidGrant,
                    "The authorization code is no longer valid.");
                return;
            default:
                context.Reject(OpenIddictConstants.Errors.TemporarilyUnavailable,
                    "The authorization code cannot be redeemed right now.");
                return;
        }
    }

    public ValueTask HandleAsync(ProcessSignInContext context)
    {
        if (context.AccessTokenPrincipal is { } token &&
            context.Transaction.Properties.TryGetValue(SessionExpiryKey, out object? value) &&
            value is DateTimeOffset expires)
        {
            DateTimeOffset? expiration = token.HasScope(AdminAccess.Scope)
                ? token.GetCreationDate() + oidc.Value.AdminAccessTokenLifetime
                : token.GetExpirationDate();
            token.SetExpirationDate(expiration is { } limit && limit < expires ? limit : expires);
        }

        return ValueTask.CompletedTask;
    }
}
