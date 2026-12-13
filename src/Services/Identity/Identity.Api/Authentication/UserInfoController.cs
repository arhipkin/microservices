using System.Security.Claims;
using Identity.Application.Administration;
using Identity.Application.Authentication;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace Identity.Api.Authentication;

/// <summary>Returns the subject of a valid access token bound to an active Identity session.</summary>
[ApiExplorerSettings(IgnoreApi = false)]
[Route("connect/userinfo")]
public sealed class UserInfoController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<UserInfoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> GetAsync(CancellationToken ct) => ReadAsync(ct);

    [HttpPost]
    [ProducesResponseType<UserInfoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> PostAsync(CancellationToken ct) => ReadAsync(ct);

    private async Task<IActionResult> ReadAsync(CancellationToken ct)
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
        if (principal.HasAudience(AdminAccess.Audience) || subject is null
            || !Guid.TryParse(sessionId, out Guid parsedSession)
            || !Guid.TryParse(version, out Guid parsedVersion))
        {
            return Unauthorized();
        }

        switch ((await sender.Send(new ValidateSessionQuery(parsedSession, parsedVersion), ct)).Status)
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
