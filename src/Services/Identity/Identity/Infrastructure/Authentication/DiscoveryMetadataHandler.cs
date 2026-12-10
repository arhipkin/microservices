using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Identity.Infrastructure.Authentication;

internal sealed class DiscoveryMetadataHandler(IOptions<OidcOptions> oidc)
    : IOpenIddictServerHandler<HandleConfigurationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<HandleConfigurationRequestContext>()
            .UseScopedHandler<DiscoveryMetadataHandler>()
            .SetOrder(int.MaxValue)
            .Build();

    public ValueTask HandleAsync(HandleConfigurationRequestContext context)
    {
        var issuer = new Uri(oidc.Value.Issuer!);
        context.Issuer = issuer;
        context.AuthorizationEndpoint = new Uri(issuer, "connect/authorize");
        context.TokenEndpoint = new Uri(issuer, "connect/token");
        context.UserInfoEndpoint = new Uri(issuer, "connect/userinfo");
        context.JsonWebKeySetEndpoint = new Uri(issuer, ".well-known/jwks");
        return ValueTask.CompletedTask;
    }
}
