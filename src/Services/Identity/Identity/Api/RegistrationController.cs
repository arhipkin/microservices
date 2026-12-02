using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Identity.Application;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api;

/// <summary>Public self-registration API.</summary>
[ApiController]
[Route("identity/register")]
public sealed class RegistrationController(RegisterAccount register) : ControllerBase
{
    /// <summary>Creates an unconfirmed account and queues its confirmation request.</summary>
    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        RegistrationResult result = await register.ExecuteAsync(
            request.Email, request.Password, RequestCorrelationMiddleware.GetCorrelation(HttpContext), ct);

        return result switch
        {
            RegistrationResult.Created => StatusCode(StatusCodes.Status201Created,
                new RegisterResponse("Проверьте почту. Если письма нет, запросите его повторно.")),
            RegistrationResult.InvalidInput => RegistrationProblems.Result(400, "invalid_input", "Некорректный email или пароль."),
            RegistrationResult.Disabled => RegistrationProblems.Result(403, "registration_disabled", "Самостоятельная регистрация отключена."),
            RegistrationResult.EmailAlreadyRegistered => RegistrationProblems.Result(409, "email_already_registered", "Указанный email уже занят"),
            RegistrationResult.DependencyUnavailable => RegistrationProblems.Result(503, "dependency_unavailable", "Сервис временно недоступен."),
            _ => throw new UnreachableException(),
        };
    }
}

/// <summary>Credentials supplied for a new account.</summary>
public sealed record RegisterRequest(
    [Required, StringLength(254), EmailAddress] string Email,
    [Required, StringLength(1024)] string Password);

internal sealed record RegisterResponse(string Message);

internal static class RegistrationProblems
{
    public static ObjectResult Result(int status, string code, string detail)
    {
        return new ObjectResult(Create(status, code, detail))
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }

    public static Task WriteFrameworkErrorAsync(HttpContext context)
    {
        int status = context.Response.StatusCode;
        ProblemDetails problem = status is >= 400 and < 500
            ? Create(status, "invalid_input", "Некорректный запрос.")
            : Create(status, "internal_error", "Не удалось обработать запрос.");
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }

    private static ProblemDetails Create(int status, string code, string detail)
    {
        return new ProblemDetails { Status = status, Detail = detail, Extensions = { ["code"] = code } };
    }
}
