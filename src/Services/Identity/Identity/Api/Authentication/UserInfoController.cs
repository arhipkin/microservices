using System.Security.Claims;
using Identity.Application.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace Identity.Api.Authentication;

/// <summary>Returns the subject of a valid access token bound to an active Identity session.</summary>
[Route("connect/userinfo")]
public sealed class UserInfoController(IAuthenticationStore store) : ControllerBase
{
    [HttpGet]
    [HttpPost]
    [ProducesResponseType<UserInfoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetAsync(CancellationToken ct)
    {
        AuthenticateResult authentication = await HttpContext.AuthenticateAsync(
            OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        if (!authentication.Succeeded || authentication.Principal is null)
        {
            return Unauthorized();
        }

        ClaimsPrincipal principal = authentication.Principal;
        string? subject = principal.FindFirst(OpenIddictConstants.Claims.Subject)?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        string? sessionId = principal.FindFirst(IdentitySessionDefaults.SessionIdClaim)?.Value;
        string? version = principal.FindFirst(IdentitySessionDefaults.RevocationVersionClaim)?.Value;
        if (subject is null
            || !Guid.TryParse(sessionId, out Guid parsedSession)
            || !Guid.TryParse(version, out Guid parsedVersion))
        {
            return Unauthorized();
        }

        switch ((await store.ValidateSessionAsync(parsedSession, parsedVersion, ct)).Status)
        {
            case SessionValidationStatus.Active:
                return Ok(new UserInfoResponse(subject));
            case SessionValidationStatus.Revoked:
                return Unauthorized();
            default:
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
