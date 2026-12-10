using System.Diagnostics;
using System.Security.Claims;
using Identity.Api.Middleware;
using Identity.Application.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Authentication;

/// <summary>Serves the server-side Identity login form within an OIDC authorization request.</summary>
[Route("identity/login")]
public sealed class LoginController(
    IAuthenticationStore store,
    IAntiforgery antiforgery) : ControllerBase
{
    [HttpGet]
    public IActionResult SignIn([FromQuery] string? returnUrl)
    {
        string target = NormalizeReturnUrl(returnUrl) ?? string.Empty;
        return Render(StatusCodes.Status200OK, target);
    }

    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> SignInAsync([FromForm] LoginRequest request, CancellationToken ct)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Render(StatusCodes.Status400BadRequest, request.ReturnUrl ?? string.Empty,
                request.Email, LoginPage.RejectedMessage);
        }

        string? returnUrl = NormalizeReturnUrl(request.ReturnUrl);
        if (returnUrl is null
            || string.IsNullOrWhiteSpace(request.Email)
            || string.IsNullOrWhiteSpace(request.Password))
        {
            return Render(StatusCodes.Status200OK, request.ReturnUrl ?? string.Empty,
                request.Email, LoginPage.RejectedMessage);
        }

        PasswordSignInResult result = await store.SignInAsync(
            request.Email, request.Password, RequestCorrelationMiddleware.GetCorrelation(HttpContext), ct);

        switch (result.Status)
        {
            case PasswordSignInStatus.Succeeded:
                await SignInCookieAsync(result, ct);
                return LocalRedirect(returnUrl);
            case PasswordSignInStatus.Rejected:
                return Render(StatusCodes.Status200OK, returnUrl, request.Email, LoginPage.RejectedMessage);
            case PasswordSignInStatus.DependencyUnavailable:
                return Render(StatusCodes.Status503ServiceUnavailable, returnUrl,
                    request.Email, LoginPage.UnavailableMessage);
            default:
                throw new UnreachableException();
        }
    }

    private async Task SignInCookieAsync(PasswordSignInResult result, CancellationToken ct)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, result.UserId!),
            new Claim(IdentitySessionDefaults.SessionIdClaim, result.SessionId.ToString("D")),
            new Claim(IdentitySessionDefaults.RevocationVersionClaim, result.RevocationVersion.ToString("D")),
        };
        var identity = new ClaimsIdentity(claims, IdentitySessionDefaults.Scheme);
        var properties = new AuthenticationProperties
        {
            ExpiresUtc = new DateTimeOffset(result.ExpiresAtUtc, TimeSpan.Zero),
            IsPersistent = false,
            AllowRefresh = false,
        };
        await HttpContext.SignInAsync(IdentitySessionDefaults.Scheme, new ClaimsPrincipal(identity), properties);
        ct.ThrowIfCancellationRequested();
    }

    private ContentResult Render(int statusCode, string returnUrl, string? email = null, string? message = null)
    {
        string token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken
            ?? throw new InvalidOperationException("Antiforgery did not produce a request token.");
        return LoginPage.Render(statusCode, token, returnUrl, email, message);
    }

    private string? NormalizeReturnUrl(string? returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl)
            && Url.IsLocalUrl(returnUrl)
            && returnUrl.StartsWith("/connect/authorize", StringComparison.Ordinal)
            ? returnUrl
            : null;
    }
}
