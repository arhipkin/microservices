using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Authentication;

internal static class LoginPage
{
    public const string DefaultMessage = "Войдите в свою учётную запись.";
    public const string RejectedMessage = "Не удалось войти. Проверьте email и пароль.";
    public const string UnavailableMessage = "Сервис временно недоступен. Повторите попытку позже.";

    public static ContentResult Render(int statusCode, string requestToken, string returnUrl,
        string? email = null, string? message = null)
    {
        string heading = WebUtility.HtmlEncode(message ?? DefaultMessage);
        string requestTokenValue = WebUtility.HtmlEncode(requestToken);
        string returnUrlValue = WebUtility.HtmlEncode(returnUrl);
        string emailValue = WebUtility.HtmlEncode(email ?? string.Empty);
        string html = $"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Вход</title>
            </head>
            <body>
              <main>
                <h1>Вход</h1>
                <p>{heading}</p>
                <form method="post" action="/identity/login">
                  <input type="hidden" name="__RequestVerificationToken" value="{requestTokenValue}">
                  <input type="hidden" name="ReturnUrl" value="{returnUrlValue}">
                  <label for="email">Email</label>
                  <input id="email" name="Email" type="email" autocomplete="username" value="{emailValue}" required>
                  <label for="password">Пароль</label>
                  <input id="password" name="Password" type="password" autocomplete="current-password" required>
                  <button type="submit">Войти</button>
                </form>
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
