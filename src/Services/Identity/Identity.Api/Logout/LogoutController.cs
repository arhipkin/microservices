using System.Diagnostics;
using System.Security.Claims;
using Identity.Api.Middleware;
using Identity.Application.Authentication;
using Mediator;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Logout;

/// <summary>Shows the Identity logout form and ends exactly the session it was issued for.</summary>
[Route("identity/logout")]
public sealed class LogoutController(
    ISender sender,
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
        if (!await ValidateAntiforgeryAsync())
        {
            return RenderForm(StatusCodes.Status400BadRequest, string.Empty, LogoutPage.RejectedMessage);
        }

        Guid? originalSession = sessionToken.Read(request.Session);
        if (originalSession is null)
        {
            return RenderForm(StatusCodes.Status400BadRequest, string.Empty, LogoutPage.RejectedMessage);
        }

        LogoutResult result = await sender.Send(new LogoutCommand(
            originalSession.Value, RequestCorrelationMiddleware.GetCorrelation(HttpContext)), ct);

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
        return LogoutPage.RenderForm(statusCode, IssueRequestToken(), token, message);
    }

    private async Task<bool> ValidateAntiforgeryAsync()
    {
        return await RunAsAnonymousAsync(async () =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(HttpContext);
                return true;
            }
            catch (AntiforgeryValidationException)
            {
                return false;
            }
        });
    }

    // The logout form must remain usable to retry a lost response after the original
    // session, and therefore the ambient principal, is already gone. Its CSRF token is
    // therefore bound to the antiforgery cookie rather than to the authenticated account.
    private string IssueRequestToken()
    {
        return RunAsAnonymous(() =>
            antiforgery.GetAndStoreTokens(HttpContext).RequestToken
            ?? throw new InvalidOperationException("Antiforgery did not produce a request token."));
    }

    private async Task<T> RunAsAnonymousAsync<T>(Func<Task<T>> action)
    {
        ClaimsPrincipal original = HttpContext.User;
        HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        try
        {
            return await action();
        }
        finally
        {
            HttpContext.User = original;
        }
    }

    private T RunAsAnonymous<T>(Func<T> action)
    {
        ClaimsPrincipal original = HttpContext.User;
        HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        try
        {
            return action();
        }
        finally
        {
            HttpContext.User = original;
        }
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
