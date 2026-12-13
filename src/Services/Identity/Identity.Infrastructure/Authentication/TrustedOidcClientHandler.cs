using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Identity.Infrastructure.Authentication;

internal sealed class TrustedOidcClientHandler(IOptions<OidcOptions> oidc) :
    IOpenIddictServerHandler<ValidateAuthorizationRequestContext>, IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    public static OpenIddictServerHandlerDescriptor AuthorizationDescriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateAuthorizationRequestContext>()
            .UseScopedHandler<TrustedOidcClientHandler>()
            // Reject stale registrations before OpenIddict can attach a redirect URI to the response.
            .SetOrder(int.MinValue + 100)
            .Build();

    public static OpenIddictServerHandlerDescriptor TokenDescriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenRequestContext>()
            .UseScopedHandler<TrustedOidcClientHandler>()
            .SetOrder(int.MinValue + 100)
            .Build();

    public ValueTask HandleAsync(ValidateAuthorizationRequestContext context)
    {
        if (context.Request.ClientId is { Length: > 0 } clientId &&
            !IsTrusted(clientId, context.Request.RedirectUri))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidRequest, "The client or redirect URI is not registered.");
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (context.Request.IsAuthorizationCodeGrantType() && context.Request.ClientId is { Length: > 0 } clientId &&
            !IsTrusted(clientId, context.Request.RedirectUri))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant, "The client or redirect URI is not registered.");
        }

        return ValueTask.CompletedTask;
    }

    private bool IsTrusted(string clientId, string? redirectUri) => oidc.Value.Clients.Any(client =>
        string.Equals(client.ClientId, clientId, StringComparison.Ordinal) &&
        client.RedirectUris.Contains(redirectUri, StringComparer.Ordinal));
}
