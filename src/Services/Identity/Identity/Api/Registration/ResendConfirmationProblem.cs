using Identity.Api.Problems;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Registration;

internal static class ResendConfirmationProblem
{
    public static ObjectResult InvalidInput()
    {
        return ApiProblem.Result(400, "invalid_input", "Некорректный email.");
    }

    public static ObjectResult DependencyUnavailable()
    {
        return ApiProblem.Result(503, "dependency_unavailable", "Сервис временно недоступен.");
    }
}
