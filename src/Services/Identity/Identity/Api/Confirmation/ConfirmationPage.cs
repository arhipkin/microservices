using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Confirmation;

internal static class ConfirmationPage
{
    public const string ConfirmedMessage = "Email подтверждён";
    public const string SignInMessage = "Вернитесь в приложение и войдите в свою учётную запись.";
    public const string InvalidMessage = "Ссылка недействительна или истекла. Запросите новое письмо";
    public const string UnavailableMessage = "Сервис временно недоступен. Повторите попытку позже.";

    public static ContentResult Render(int statusCode, string message, string? guidance = null)
    {
        string heading = WebUtility.HtmlEncode(message);
        string nextStep = guidance is null ? string.Empty : $"<p>{WebUtility.HtmlEncode(guidance)}</p>";
        string html = $"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{heading}</title>
            </head>
            <body>
              <main>
                <h1>{heading}</h1>
                {nextStep}
              </main>
            </body>
            </html>
            """;

        return new ContentResult
        {
            Content = html,
            ContentType = "text/html; charset=utf-8",
            StatusCode = statusCode,
        };
    }
}
