using System.Diagnostics;
using Identity.Application.Confirmation;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Confirmation;

/// <summary>Confirms an account email from the link delivered in the confirmation message.</summary>
[Route("identity/confirm-email")]
public sealed class ConfirmEmailController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ConfirmAsync(
        [FromQuery] string? userId, [FromQuery] string? token, CancellationToken ct)
    {
        EmailConfirmationResult result = await sender.Send(new ConfirmEmailCommand(userId, token), ct);
        return result switch
        {
            EmailConfirmationResult.Confirmed =>
                ConfirmationPage.Render(StatusCodes.Status200OK, ConfirmationPage.ConfirmedMessage, ConfirmationPage.SignInMessage),
            EmailConfirmationResult.InvalidOrExpired =>
                ConfirmationPage.Render(StatusCodes.Status400BadRequest, ConfirmationPage.InvalidMessage),
            EmailConfirmationResult.DependencyUnavailable =>
                ConfirmationPage.Render(StatusCodes.Status503ServiceUnavailable, ConfirmationPage.UnavailableMessage),
            _ => throw new UnreachableException(),
        };
    }
}
