using System.Diagnostics;
using Identity.Api.Middleware;
using Identity.Application.Registration;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Registration;

/// <summary>Public endpoint for requesting a new confirmation message.</summary>
[ApiController]
[Route("identity/resend-confirmation")]
public sealed class ResendConfirmationController(ISender sender) : ControllerBase
{
    internal const string NeutralMessage = "Если адрес ожидает подтверждения, проверьте почту";

    /// <summary>Requests a new confirmation message without revealing the account state.</summary>
    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType<ResendConfirmationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ResendAsync(ResendConfirmationRequest request, CancellationToken ct)
    {
        ResendConfirmationResult result = await sender.Send(new ResendConfirmationCommand(
            request.Email, RequestCorrelationMiddleware.GetCorrelation(HttpContext)), ct);

        return result switch
        {
            ResendConfirmationResult.Neutral => Ok(new ResendConfirmationResponse(NeutralMessage)),
            ResendConfirmationResult.InvalidInput => ResendConfirmationProblem.InvalidInput(),
            ResendConfirmationResult.DependencyUnavailable => ResendConfirmationProblem.DependencyUnavailable(),
            _ => throw new UnreachableException(),
        };
    }
}
