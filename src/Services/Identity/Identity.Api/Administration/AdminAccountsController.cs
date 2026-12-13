using Identity.Api.Middleware;
using Identity.Api.Problems;
using Identity.Application.Administration;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;

namespace Identity.Api.Administration;

/// <summary>Internal account administration operations.</summary>
[ApiController]
[Route("internal/admin/accounts")]
[TypeFilter(typeof(AdminAccessFilter))]
public sealed class AdminAccountsController(ISender sender) : ControllerBase
{
    [HttpPost("search")]
    [EndpointSummary("Find an account by email")]
    [EndpointDescription("Returns the account identifier and email confirmation status without modifying the account.")]
    [ProducesResponseType<SearchAccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<SearchAccountResponse>> SearchAsync(SearchAccountRequest request, CancellationToken ct)
    {
        AccountSearchResult? account = await sender.Send(new SearchAccountQuery(request.Email), ct);
        return account is null
            ? ApiProblem.Result(404, "account_not_found", "Учётная запись не найдена.")
            : Ok(new SearchAccountResponse(account.AccountId, account.EmailConfirmed));
    }

    [HttpPost("{accountId}/block")]
    [EndpointSummary("Block an account")]
    [EndpointDescription("Prevents sign-in and revokes all sessions for the account.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public Task<IActionResult> BlockAsync(string accountId, CancellationToken ct) => SetBlockingAsync(accountId, true, ct);

    [HttpPost("{accountId}/unblock")]
    [EndpointSummary("Unblock an account")]
    [EndpointDescription("Allows a new sign-in without restoring previously revoked sessions.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public Task<IActionResult> UnblockAsync(string accountId, CancellationToken ct) => SetBlockingAsync(accountId, false, ct);

    private async Task<IActionResult> SetBlockingAsync(string accountId, bool blocked, CancellationToken ct)
    {
        string actorId = User.GetClaim(OpenIddictConstants.Claims.Subject)!; // Verified by AdminAccessFilter.
        Guid correlationId = RequestCorrelationMiddleware.GetCorrelation(HttpContext).Id;
        var result = blocked
            ? await sender.Send(new BlockAccountCommand(accountId, actorId, correlationId), ct)
            : await sender.Send(new UnblockAccountCommand(accountId, actorId, correlationId), ct);
        return result == AccountBlockingResult.AccountNotFound
            ? ApiProblem.Result(404, "account_not_found", "Учётная запись не найдена.")
            : NoContent();
    }
}
