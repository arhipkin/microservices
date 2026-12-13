using System.Net.Http.Headers;
using Identity.Application.Administration;
using Identity.Infrastructure.Configuration;
using Microsoft.AspNetCore;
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
        else if (context.Request.HasScope(AdminAccess.Scope) && !oidc.Value.IsAdminClient(context.Request.ClientId))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidScope, "The client cannot request this scope.");
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (!context.Request.IsAuthorizationCodeGrantType() || context.Request.ClientId is not { Length: > 0 } clientId)
        {
            return;
        }

        if (!IsTrusted(clientId, context.Request.RedirectUri))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidGrant, "The client or redirect URI is not registered.");
        }
        else if (oidc.Value.IsAdminClient(clientId))
        {
            HttpRequest? request = context.Transaction.GetHttpRequest();
            if (request?.IsHttps != true)
            {
                context.Reject(OpenIddictConstants.Errors.InvalidRequest, "This client requires HTTPS.");
            }
            else if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) ||
                !header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(header.Parameter) ||
                !request.HasFormContentType || HasBodyCredentials(await request.ReadFormAsync(context.CancellationToken)))
            {
                context.Reject(OpenIddictConstants.Errors.InvalidClient, "This client must use client_secret_basic.");
            }
        }
    }

    private static bool HasBodyCredentials(IFormCollection form) =>
        form.ContainsKey(OpenIddictConstants.Parameters.ClientId) ||
        form.ContainsKey(OpenIddictConstants.Parameters.ClientSecret) ||
        form.ContainsKey(OpenIddictConstants.Parameters.ClientAssertion) ||
        form.ContainsKey(OpenIddictConstants.Parameters.ClientAssertionType);

    private bool IsTrusted(string clientId, string? redirectUri) => oidc.Value.IsAdminClient(clientId)
        ? oidc.Value.AdminClient!.RedirectUris.Contains(redirectUri, StringComparer.Ordinal)
        : oidc.Value.Clients.Any(client => string.Equals(client.ClientId, clientId, StringComparison.Ordinal) &&
            client.RedirectUris.Contains(redirectUri, StringComparer.Ordinal));
}
