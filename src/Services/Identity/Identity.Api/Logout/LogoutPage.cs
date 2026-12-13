using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Logout;

internal static class LogoutPage
{
    public const string SignedOutMessage = "Вы вышли";
    public const string DefaultMessage = "Завершить текущую сессию?";
    public const string RejectedMessage = "Не удалось выйти. Повторите попытку.";
    public const string UnavailableMessage = "Сервис временно недоступен. Повторите попытку позже.";

    public static ContentResult RenderForm(int statusCode, string requestToken, string sessionToken,
        string message = DefaultMessage)
    {
        string heading = WebUtility.HtmlEncode(message);
        string requestTokenValue = WebUtility.HtmlEncode(requestToken);
        string sessionValue = WebUtility.HtmlEncode(sessionToken);
        string html = $"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Выход</title>
            </head>
            <body>
              <main>
                <h1>Выход</h1>
                <p>{heading}</p>
                <form method="post" action="/identity/logout">
                  <input type="hidden" name="__RequestVerificationToken" value="{requestTokenValue}">
                  <input type="hidden" name="Session" value="{sessionValue}">
                  <button type="submit">Выйти</button>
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

    public static ContentResult RenderMessage(int statusCode, string message)
    {
        string heading = WebUtility.HtmlEncode(message);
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
