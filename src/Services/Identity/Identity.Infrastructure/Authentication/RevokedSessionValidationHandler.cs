using Identity.Application.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;
using static OpenIddict.Server.OpenIddictServerHandlers;

namespace Identity.Infrastructure.Authentication;

/// <summary>
/// Rejects valid access tokens whose session already has a confirmed revocation marker before
/// OpenIddict reads the database token entry, so a known revocation answers <c>401</c> even when
/// the database is unavailable. A missing marker still falls through to the session store.
/// </summary>
internal sealed class RevokedSessionValidationHandler(ISessionRevocationStore revocations)
    : IOpenIddictServerHandler<ValidateTokenContext>
{
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenContext>()
            .UseScopedHandler<RevokedSessionValidationHandler>()
            .SetOrder(Protection.RestoreTokenEntryProperties.Descriptor.Order - 1)
            .Build();

    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (!context.ValidTokenTypes.Contains(AccessTokenType)
            || !Guid.TryParse(context.Principal?.GetClaim(IdentitySessionDefaults.SessionIdClaim), out Guid sessionId))
        {
            return;
        }

        if (await revocations.IsRevokedAsync(sessionId, context.CancellationToken))
        {
            context.Reject(OpenIddictConstants.Errors.InvalidToken, "The session has ended.");
        }
    }
}
