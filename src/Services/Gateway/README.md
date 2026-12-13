# Gateway

`Gateway` — один исполняемый проект ASP.NET Core. Маршрутизация, корреляция и лимиты организованы в каталогах `Proxy`, `Correlation` и `RateLimiting`, а HTTP-конвейер настраивается в `Hosting`. YARP проксирует только публичные маршруты Identity, сохраняя метод, путь, параметры запроса и ответ Identity. Внутренний Admin API через Gateway возвращает `404`. Список маршрутов задан в [IdentityProxyServiceCollectionExtensions.cs](Gateway/Proxy/IdentityProxyServiceCollectionExtensions.cs); для JWKS используется `/.well-known/jwks`, который Identity публикует в Discovery.

## Correlation ID

Gateway принимает ровно одно значение `X-Correlation-ID` в формате UUID (`D`, 36 символов) и сохраняет его регистр. Если значение отсутствует или недопустимо, Gateway генерирует UUID. Итоговый ID записывается в logging scope, передаётся в Identity и возвращается клиенту, включая `404`. Публичный CORS разрешает браузерному коду прочитать заголовок ответа.

Для диагностики найдите значение `correlation.id` из заголовка ответа в JSON-логах Gateway и Identity. В обоих сервисах запись `HTTP request received` создаётся в этом контексте. W3C Trace Context распространяется отдельно: OpenTelemetry инструментирует входящий HTTP в обоих сервисах и исходящий HTTP-вызов YARP в Gateway.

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

## Rate Limiting

Для `POST /identity/register`, `POST /identity/login` и `POST /identity/resend-confirmation` применяются независимые фиксированные окна на каждой реплике Gateway. `GET /identity/login` не расходует квоту и остаётся доступен после её исчерпания. При отклонении запроса Gateway возвращает `429` без обращения к Identity и добавляет `Retry-After`, если время ожидания известно.

Задайте `Gateway:RateLimits:<операция>:PermitLimit` и `Gateway:RateLimits:<операция>:Window` (`hh:mm:ss`) для `register`, `login` и `resend-confirmation`. Например, ключ переменной окружения для окна входа — `Gateway__RateLimits__login__Window`. Значения в `appsettings.Development.json` предназначены для локального запуска; рабочие пороги подбираются по нагрузке. Изменения политики применяются после перезапуска.

По умолчанию ключ лимита использует IP соединения. Если перед Gateway стоит доверенный прокси, задайте его IP в `Gateway:Forwarding:KnownProxies` (например, переменной `Gateway__Forwarding__KnownProxies__0`). Gateway учитывает `X-Forwarded-For` только от этих прокси и обрабатывает один переход. Прокси должен формировать заголовок из фактического адреса клиента.

## Проверки

```bash
dotnet test src/Services/Gateway/Gateway.sln
```

Тесты поднимают Gateway и тестовый upstream на временных loopback-портах, проверяют публичные методы, отсутствие Admin API, CORS, запрет HTTP в production и успешное проксирование по HTTPS с проверкой сертификатов на обоих соединениях. HTTP-тесты IP-лимитов проверяют `429` без проксирования, восстановление квоты, независимость операций и реплик и учёт IP от доверенного прокси. Реальный OIDC-вход проверяется при [локальной сквозной приёмке Gateway и Identity](../Identity/README.md#сквозная-приёмка-gateway-и-identity).

Сквозная проверка корреляции запускает Gateway и реальный Identity по HTTP и сопоставляет ответ, контексты логов и W3C Trace Context:

```bash
dotnet test src/Services/Identity/tests/Identity.IntegrationTests --filter FullyQualifiedName~GatewayCorrelationTests
```
