# Identity

Identity создаёт неподтверждённую учётную запись и сохраняет запрос на отправку письма в одной транзакции. `POST /identity/register` возвращает `201` сразу после фиксации. В `Development` фоновый обработчик переносит подтверждение из Outbox в тестовый ящик; сбой записи в ящик приводит к повтору того же запроса. Контракт ошибок описан в [спецификации](../../../docs/specifications/self-registration.md#публичные-маршруты-identity).

## Запуск на SQLite

Установите EF CLI для .NET 10 (`dotnet tool install --global dotnet-ef --version 10.0.14`). Перед первым запуском примените миграции. Из корня репозитория:

```bash
cd src/Services/Identity/Identity
dotnet ef database update --context SqliteIdentityDatabase
dotnet run
```

Identity слушает `http://localhost:5081`. Во втором терминале из корня репозитория запустите Gateway:

```bash
dotnet run --project src/Services/Gateway/Gateway -- --environment Development
```

```bash
curl -i http://localhost:5080/identity/register \
  -H 'Content-Type: application/json' \
  --data '{"email":"reader@example.org","password":"LocalTest1!"}'
```

В `Development` документ OpenAPI доступен по `/openapi/v1.json`; запросы для ручной проверки собраны в [Identity.http](Identity/Identity.http).

Через несколько секунд откройте файл `<messageId>.json` в `<LocalApplicationData>/microservices/identity-mailbox` (`~/.local/share/microservices/identity-mailbox` по умолчанию в Linux). Путь можно переопределить через `DevelopmentMailbox__Directory`. В файле находятся `messageId`, `recipientEmail`, `confirmationUrl` и `expiresAtUtc`. Ссылка строится из `Confirmation__GatewayOrigin` (по умолчанию `http://localhost:5080`), действует 24 часа (`Confirmation__Lifetime`) и содержит штатный токен ASP.NET Core Identity. Переход по ссылке (`GET /identity/confirm-email`) подтверждает email в любом браузере без исходной cookie и без повторного ввода пароля и возвращает HTML `200` с сообщением «Email подтверждён», в том числе при повторном открытии. Истёкшая или недействительная ссылка возвращает HTML `400` с сообщением «Ссылка недействительна или истекла. Запросите новое письмо» и не меняет запись. Подтверждение не создаёт браузерную сессию и не выдаёт токены.

Чтобы выключить операцию, задайте `Registration__Enabled=false` и перезапустите Identity. Вне `Development` регистрация по умолчанию выключена, тестовый ящик отсутствует. Внутренние проверки: `/health/live` и `/health/ready` на адресе Identity. Конфигурация валидируется на старте: `Confirmation__GatewayOrigin` должен быть абсолютным origin, `Confirmation__Lifetime` — положительным.

`POST /identity/resend-confirmation` принимает `email` без аутентификации и всегда возвращает нейтральный `200` с сообщением «Если адрес ожидает подтверждения, проверьте почту» для неизвестного, подтверждённого и ожидающего подтверждения адреса. Новый запрос в Outbox создаётся только для неподтверждённого адреса после паузы `Confirmation__ResendPause` (по умолчанию 1 минута). Пауза и новый запрос фиксируются одной транзакцией; внутри паузы ответ тот же, но письмо не создаётся. Новое письмо получает новый `messageId`, а прежняя действующая ссылка не аннулируется и не продлевается. Ошибки JSON API возвращают `ProblemDetails` с `code`: `invalid_input` для некорректного email и `dependency_unavailable` при недоступной БД.

## OIDC-вход и UserInfo

Identity публикует OpenID Connect Discovery, Authorization Code + PKCE `S256`, token endpoint и UserInfo. Публичный issuer и адреса берутся из `Oidc__Issuer` и должны совпадать с внешним origin Gateway; локально это `http://localhost:5080`. Discovery доступен по `/.well-known/openid-configuration`, JWKS — по `/.well-known/jwks`.

Доверенные клиенты задаются конфигурацией: `Oidc__Clients__<index>__ClientId` и `Oidc__Clients__<index>__RedirectUris__<index>` с точными адресами возврата. В `Development` уже настроен клиент `swagger-ui` с redirect URI `http://localhost:5080/swagger/oauth2-redirect.html`. Неизвестный клиент или незарегистрированный `redirect_uri` отклоняется без перенаправления на переданный адрес.

Сценарий входа: клиент открывает `/connect/authorize`; при отсутствии активной сессии Identity показывает HTML-форму `/identity/login`, привязанную к исходному запросу и защищённую antiforgery-токеном. Успешный вход создаёт серверную сессию и cookie, после чего браузер возвращается в `redirect_uri` с одноразовым кодом. Cookie в production имеет `Secure`, `HttpOnly` и `SameSite=Lax`; access token по умолчанию действует 15 минут, код авторизации — 5 минут, браузерная сессия — 8 часов (`Oidc__AccessTokenLifetime`, `Oidc__AuthorizationCodeLifetime`, `Oidc__SessionLifetime`). Refresh token не выдаётся.

`GET /connect/userinfo` без действительного bearer-токена возвращает `401`, с токеном активной исходной сессии — `200` и только `sub`, который не является email. Cookie, код и токен связаны с записью сессии; при её завершении, истечении или несовпадении версии отзыва учётной записи доступ отклоняется. Успешные и неуспешные входы пишутся в аудит без паролей, токенов, cookie и кодов.

## Миграции и PostgreSQL

`SqliteIdentityDatabase` и `PostgresIdentityDatabase` используют общую модель и отдельные миграции. При изменении модели в каталоге `Identity/` обновляйте оба набора:

```bash
dotnet ef migrations add <ИмяМиграции> --context SqliteIdentityDatabase --output-dir Infrastructure/Migrations/Sqlite
dotnet ef migrations add <ИмяМиграции> --context PostgresIdentityDatabase --output-dir Infrastructure/Migrations/PostgreSql
dotnet ef migrations has-pending-model-changes --context SqliteIdentityDatabase
dotnet ef migrations has-pending-model-changes --context PostgresIdentityDatabase
```

Реплики не применяют миграции при старте. Для PostgreSQL передайте `ConnectionStrings__PostgreSql` из защищённой конфигурации и выполните `dotnet ef database update --context PostgresIdentityDatabase` отдельным шагом релиза. Для запуска вне `Development` укажите HTTPS-адрес Gateway в `Confirmation__GatewayOrigin`, настройте HTTPS для Identity и задайте `DataProtection__ApplicationName` (общее имя для реплик одного развёртывания), `DataProtection__CertificatePath` и `DataProtection__CertificatePassword` для PFX с закрытым RSA-ключом. Кольцо ключей хранится в PostgreSQL, его записи шифруются сертификатом.

## Проверки

Из корня репозитория:

```bash
dotnet test src/Services/Identity/Identity.sln
IDENTITY_TEST_POSTGRES='<строка подключения к тестовой БД>' dotnet test src/Services/Identity/Identity.sln
```

По умолчанию тесты применяют миграции к отдельному временному файлу SQLite. При `IDENTITY_TEST_POSTGRES` та же HTTP-интеграция работает на реальном PostgreSQL: каждому тесту выделяется временная схема в указанной БД. Пользователю БД требуется право создавать схемы.
