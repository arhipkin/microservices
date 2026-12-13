using System.Net.Http.Headers;
using Identity.Api.Problems;
using Identity.Application.Administration;
using Identity.Application.Authentication;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Filters;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace Identity.Api.Administration;

internal sealed class AdminAccessFilter(ISender sender) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        HttpContext http = context.HttpContext;
        CancellationToken ct = http.RequestAborted;
        if (!AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(header.Parameter))
        {
            RejectToken(context, "Bearer");
            return;
        }

        AuthenticateResult authentication = await http.AuthenticateAsync(
            OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        var principal = authentication.Principal;
        if (!authentication.Succeeded || principal is null || !principal.HasAudience(AdminAccess.Audience) ||
            principal.GetClaim(OpenIddictConstants.Claims.Subject) is not { Length: > 0 } accountId ||
            !Guid.TryParse(principal.GetClaim(IdentitySessionDefaults.SessionIdClaim), out Guid sessionId) ||
            !Guid.TryParse(principal.GetClaim(IdentitySessionDefaults.RevocationVersionClaim), out Guid version))
        {
            RejectToken(context, "Bearer error=\"invalid_token\"");
            return;
        }

        var session = await sender.Send(new ValidateSessionQuery(sessionId, version), ct);
        if (session.Status == SessionValidationStatus.Revoked)
        {
            RejectToken(context, "Bearer error=\"invalid_token\"");
        }
        else if (session.Status != SessionValidationStatus.Active)
        {
            context.Result = ApiProblem.Result(503, "dependency_unavailable", "Обязательная зависимость временно недоступна.");
        }
        else if (!principal.HasScope(AdminAccess.Scope) || !await sender.Send(new CheckAdministratorQuery(accountId), ct))
        {
            context.Result = ApiProblem.Result(403, "insufficient_permissions", "Недостаточно полномочий.");
        }
        else
        {
            http.User = principal;
        }
    }

    private static void RejectToken(AuthorizationFilterContext context, string challenge)
    {
        context.HttpContext.Response.Headers.WWWAuthenticate = challenge;
        context.Result = ApiProblem.Result(401, "invalid_token", "Нужен действительный токен Admin API.");
    }
}
