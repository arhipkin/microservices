using System.Diagnostics;
using Identity.Api.Middleware;
using Identity.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Logout;

/// <summary>Shows the Identity logout form and ends exactly the session it was issued for.</summary>
[Route("identity/logout")]
public sealed class LogoutController(
    IAuthenticationStore store,
    IAntiforgery antiforgery,
    LogoutSessionToken sessionToken) : ControllerBase
{
    [HttpGet]
    public IActionResult Show()
    {
        string? sessionId = User.FindFirst(IdentitySessionDefaults.SessionIdClaim)?.Value;
        string token = Guid.TryParse(sessionId, out Guid parsed) ? sessionToken.Protect(parsed) : string.Empty;
        return RenderForm(StatusCodes.Status200OK, token);
    }

    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> LogoutAsync([FromForm] LogoutRequest request, CancellationToken ct)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return RenderForm(StatusCodes.Status400BadRequest, string.Empty, LogoutPage.RejectedMessage);
        }

        Guid? originalSession = sessionToken.Read(request.Session);
        if (originalSession is null)
        {
            return RenderForm(StatusCodes.Status400BadRequest, string.Empty, LogoutPage.RejectedMessage);
        }

        LogoutResult result = await store.LogoutAsync(
            originalSession.Value, RequestCorrelationMiddleware.GetCorrelation(HttpContext), ct);

        switch (result.Status)
        {
            case LogoutStatus.Succeeded:
                await ClearCookieIfCurrentAsync(originalSession.Value);
                return LogoutPage.RenderMessage(StatusCodes.Status200OK, LogoutPage.SignedOutMessage);
            case LogoutStatus.Rejected:
                return LogoutPage.RenderMessage(StatusCodes.Status400BadRequest, LogoutPage.RejectedMessage);
            case LogoutStatus.DependencyUnavailable:
                return LogoutPage.RenderMessage(StatusCodes.Status503ServiceUnavailable, LogoutPage.UnavailableMessage);
            default:
                throw new UnreachableException();
        }
    }

    private ContentResult RenderForm(int statusCode, string token, string message = LogoutPage.DefaultMessage)
    {
        string requestToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken
            ?? throw new InvalidOperationException("Antiforgery did not produce a request token.");
        return LogoutPage.RenderForm(statusCode, requestToken, token, message);
    }

    private async Task ClearCookieIfCurrentAsync(Guid originalSession)
    {
        string? currentSession = User.FindFirst(IdentitySessionDefaults.SessionIdClaim)?.Value;
        if (Guid.TryParse(currentSession, out Guid parsed) && parsed == originalSession)
        {
            await HttpContext.SignOutAsync(IdentitySessionDefaults.Scheme);
        }
    }
}
