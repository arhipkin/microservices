using Identity.Api.Problems;
using Identity.Application.Administration;
using Mediator;
using Microsoft.AspNetCore.Mvc;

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
}
