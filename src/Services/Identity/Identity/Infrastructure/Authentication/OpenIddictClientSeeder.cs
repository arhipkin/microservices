using Identity.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Identity.Infrastructure.Authentication;

internal sealed class OpenIddictClientSeeder(
    IServiceScopeFactory scopes,
    IOptions<OidcOptions> oidc,
    ILogger<OpenIddictClientSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (oidc.Value.Clients.Count == 0)
        {
            return;
        }

        try
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            foreach (OidcClientOptions client in oidc.Value.Clients)
            {
                OpenIddictApplicationDescriptor descriptor = CreateDescriptor(client);
                object? existing = await manager.FindByClientIdAsync(client.ClientId!, cancellationToken);
                if (existing is null)
                {
                    await manager.CreateAsync(descriptor, cancellationToken);
                }
                else
                {
                    await manager.UpdateAsync(existing, descriptor, cancellationToken);
                }
            }
        }
        catch (Exception exception)
        {
            // Client registration depends on the database; keep liveness independent from that failure.
            logger.LogWarning("OpenIddict client registration could not be completed ({ErrorType}).",
                exception.GetType().FullName);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static OpenIddictApplicationDescriptor CreateDescriptor(OidcClientOptions client)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = client.ClientId!,
            ClientType = OpenIddictConstants.ClientTypes.Public,
            ConsentType = null,
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                OpenIddictConstants.Permissions.ResponseTypes.Code,
            },
            Requirements =
            {
                OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange,
            },
        };
        foreach (string uri in client.RedirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        return descriptor;
    }
}
