using System.Security.Claims;
using Identity.Application.Authentication;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Identity.Infrastructure.Authentication;

internal sealed class SessionCookieEvents(ISender sender) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        ClaimsPrincipal? principal = context.Principal;
        string? sessionId = principal?.FindFirst(IdentitySessionDefaults.SessionIdClaim)?.Value;
        string? version = principal?.FindFirst(IdentitySessionDefaults.RevocationVersionClaim)?.Value;
        if (!Guid.TryParse(sessionId, out Guid parsedSession)
            || !Guid.TryParse(version, out Guid parsedVersion))
        {
            await RejectAsync(context);
            return;
        }

        SessionValidationResult result = await sender.Send(new ValidateSessionQuery(parsedSession, parsedVersion),
            context.HttpContext.RequestAborted);
        if (result.Status is not SessionValidationStatus.Active)
        {
            await RejectAsync(context);
        }
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentitySessionDefaults.Scheme);
    }
}
