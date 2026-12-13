using System.Diagnostics;
using Identity.Api.Middleware;
using Identity.Application.Registration;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Registration;

/// <summary>Public self-registration API.</summary>
[ApiController]
[Route("identity/register")]
public sealed class RegistrationController(ISender sender) : ControllerBase
{
    /// <summary>Creates an unconfirmed account and queues its confirmation request.</summary>
    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        RegistrationResult result = await sender.Send(new RegisterAccountCommand(
            request.Email, request.Password, RequestCorrelationMiddleware.GetCorrelation(HttpContext)), ct);

        return result switch
        {
            RegistrationResult.Created => StatusCode(StatusCodes.Status201Created,
                new RegisterResponse("Проверьте почту. Если письма нет, запросите его повторно.")),
            RegistrationResult.InvalidInput => RegistrationProblem.InvalidInput(),
            RegistrationResult.Disabled => RegistrationProblem.Disabled(),
            RegistrationResult.EmailAlreadyRegistered => RegistrationProblem.EmailAlreadyRegistered(),
            RegistrationResult.DependencyUnavailable => RegistrationProblem.DependencyUnavailable(),
            _ => throw new UnreachableException(),
        };
    }
}
