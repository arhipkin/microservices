# Gateway

YARP проксирует только публичные маршруты Identity, сохраняя метод, путь, параметры запроса и ответ Identity. Внутренний Admin API через Gateway возвращает `404`. Список маршрутов задан в [IdentityProxyServiceCollectionExtensions.cs](Gateway/Proxy/IdentityProxyServiceCollectionExtensions.cs); для JWKS используется стандартный путь OpenIddict `/.well-known/jwks`, который Identity публикует в Discovery.

## Correlation ID

Gateway принимает ровно одно значение `X-Correlation-ID` в формате UUID (`D`, 36 символов) и сохраняет его регистр. Если значение отсутствует или недопустимо, Gateway генерирует UUID. Итоговый ID записывается в logging scope, передаётся в Identity и возвращается клиенту, включая `404`. Публичный CORS разрешает браузерному коду прочитать заголовок ответа.

## Локальный запуск

Из корня репозитория с .NET 10 SDK:

```bash
dotnet run --project src/Services/Gateway/Gateway -- --environment Development
```

Gateway слушает `http://localhost:5080` и ожидает Identity-совместимый upstream на `http://localhost:5081`. Адрес upstream можно переопределить переменной `Identity__Address` или параметром `--Identity:Address`. Укажите origin без пути, query, fragment и credentials.

```bash
curl -i http://localhost:5080/.well-known/openid-configuration
curl -i -X OPTIONS http://localhost:5080/connect/userinfo \
  -H 'Origin: https://app.example' \
  -H 'Access-Control-Request-Method: GET' \
  -H 'Access-Control-Request-Headers: Authorization'
curl -i -X POST http://localhost:5080/internal/admin/accounts/search
```

Discovery передаётся в Identity. Preflight обслуживается в Gateway и возвращает `204` с `Access-Control-Allow-Origin: *` и разрешением `Authorization` без `Access-Control-Allow-Credentials`. Последний запрос возвращает `404` даже без запущенного upstream.

## TLS в production

Настройте HTTPS-адрес прослушивания Kestrel и сертификат Gateway через стандартные параметры ASP.NET Core, например `ASPNETCORE_URLS=https://0.0.0.0:8443` и `Kestrel__Certificates__Default__Path`. Задайте `Identity__Address=https://<адрес-identity>` и обеспечьте доверие к сертификату Identity на хосте Gateway. Вне `Development` Gateway отклоняет входящие запросы по HTTP и отказывается запускаться с HTTP-адресом Identity; YARP использует штатную проверку сертификата upstream.

Настройте в Identity публичный origin Gateway для issuer, адресов в Discovery и ссылок подтверждения. YARP передаёт исходные host и scheme в `X-Forwarded-Host` и `X-Forwarded-Proto`. При обработке этих заголовков Identity должен доверять только известным прокси.

## Ограничения текущего этапа

Rate Limiting ещё не реализован: числовые лимиты и профиль нагрузки не утверждены ([ARCHITECTURE.md, §6.2](../../../ARCHITECTURE.md)).

## Проверки

```bash
dotnet test src/Services/Gateway/Gateway.sln
```

Тесты поднимают Gateway и тестовый upstream на временных loopback-портах, проверяют публичные методы, отсутствие Admin API, CORS, запрет HTTP в production и успешное проксирование по HTTPS с проверкой сертификатов на обоих соединениях. Реальный OIDC-вход проверяется при локальной приёмке с Identity.
