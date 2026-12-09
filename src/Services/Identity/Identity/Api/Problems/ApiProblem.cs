using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Problems;

internal static class ApiProblem
{
    public static ObjectResult Result(int status, string code, string detail)
    {
        return new ObjectResult(Create(status, code, detail))
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }

    public static Task WriteAsync(HttpContext context, string code, string detail, CancellationToken ct)
    {
        return context.Response.WriteAsJsonAsync(Create(context.Response.StatusCode, code, detail), options: null,
            contentType: "application/problem+json", cancellationToken: ct);
    }

    public static ProblemDetails Create(int status, string code, string detail)
    {
        return new ProblemDetails { Status = status, Detail = detail, Extensions = { ["code"] = code } };
    }
}
