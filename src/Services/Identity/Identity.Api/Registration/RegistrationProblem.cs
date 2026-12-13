using Identity.Api.Problems;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Registration;

internal static class RegistrationProblem
{
    public static ObjectResult InvalidInput()
    {
        return ApiProblem.Result(400, "invalid_input", "Некорректный email или пароль.");
    }

    public static ObjectResult Disabled()
    {
        return ApiProblem.Result(403, "registration_disabled", "Самостоятельная регистрация отключена.");
    }

    public static ObjectResult EmailAlreadyRegistered()
    {
        return ApiProblem.Result(409, "email_already_registered", "Указанный email уже занят");
    }

    public static ObjectResult DependencyUnavailable()
    {
        return ApiProblem.Result(503, "dependency_unavailable", "Сервис временно недоступен.");
    }
}
