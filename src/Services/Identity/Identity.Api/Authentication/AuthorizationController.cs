using System.Security.Claims;
using Identity.Application.Administration;
using Identity.Application.Authentication;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Identity.Api.Authentication;

/// <summary>Completes an OIDC authorization request for an authenticated browser session.</summary>
[Route("connect/authorize")]
public sealed class AuthorizationController(LoginFlow loginFlow) : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public async Task<IActionResult> Authorize(CancellationToken ct)
    {
        OpenIddictRequest? request = HttpContext.GetOpenIddictServerRequest();
        if (request is null || !request.IsAuthorizationCodeFlow())
        {
            return BadRequest();
        }

        AuthenticateResult cookie = await HttpContext.AuthenticateAsync(IdentitySessionDefaults.Scheme);
        if (!cookie.Succeeded || cookie.Principal is null)
        {
            return await RedirectToLoginAsync(ct);
        }

        string? userId = cookie.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        string? sessionId = cookie.Principal.FindFirst(IdentitySessionDefaults.SessionIdClaim)?.Value;
        string? version = cookie.Principal.FindFirst(IdentitySessionDefaults.RevocationVersionClaim)?.Value;
        if (userId is null || sessionId is null || version is null)
        {
            return await RedirectToLoginAsync(ct);
        }

        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            ClaimsIdentity.DefaultNameClaimType, ClaimsIdentity.DefaultRoleClaimType);
        identity.AddClaim(new Claim(Claims.Subject, userId));
        var sessionClaim = new Claim(IdentitySessionDefaults.SessionIdClaim, sessionId);
        sessionClaim.SetDestinations(Destinations.AccessToken);
        identity.AddClaim(sessionClaim);
        var versionClaim = new Claim(IdentitySessionDefaults.RevocationVersionClaim, version);
        versionClaim.SetDestinations(Destinations.AccessToken);
        identity.AddClaim(versionClaim);

        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(request.GetScopes());
        if (principal.HasScope(AdminAccess.Scope))
        {
            principal.SetResources(AdminAccess.Audience);
        }

        ct.ThrowIfCancellationRequested();
        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private async Task<IActionResult> RedirectToLoginAsync(CancellationToken ct)
    {
        QueryString query = HttpMethods.IsPost(Request.Method)
            ? QueryString.Create(await Request.ReadFormAsync(ct))
            : QueryString.Create(Request.Query);
        string flow = loginFlow.Protect(query.ToString());
        return LocalRedirect(QueryHelpers.AddQueryString("/identity/login", "flow", flow));
    }
}
