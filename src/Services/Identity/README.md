# Identity

Identity создаёт неподтверждённую учётную запись и сохраняет запрос на отправку письма в одной транзакции. `POST /identity/register` возвращает `201` сразу после фиксации. Фоновый обработчик публикует запрос из Outbox в Kafka; в `Development` по умолчанию используется тестовый ящик. Контракт ошибок описан в [спецификации](../../../docs/specifications/self-registration.md#публичные-маршруты-identity).

`Identity.Api` — исполняемый HTTP-хост; `Identity.Application` содержит команды, запросы, обработчики Mediator и порты; `Identity.Domain` — бизнес-правила; `Identity.Infrastructure` — адаптеры Identity/OpenIddict, EF Core, Redis, Kafka и тестового почтового ящика.

## Локальный запуск с PostgreSQL

Подготовьте локальную БД `identity` и пользователя, которому разрешено изменять её схему. Например, запустите PostgreSQL 18 в Docker: задайте `POSTGRES_PASSWORD` в окружении и выполните команду ниже. Если PostgreSQL уже запущен, используйте его адрес и учётные данные.

```bash
docker run -d --name identity-postgres -p 127.0.0.1:5432:5432 \
  -e POSTGRES_DB=identity -e POSTGRES_USER=identity -e POSTGRES_PASSWORD postgres:18
docker exec identity-postgres pg_isready -h 127.0.0.1 -U identity -d identity
```

Когда PostgreSQL начнёт принимать соединения, задайте `ConnectionStrings__PostgreSql` (формат: `Host=127.0.0.1;Port=5432;Database=identity;Username=identity;Password=<пароль>`). Из корня репозитория:

```bash
dotnet run --project src/Services/Identity/Identity.Api -- migrate-postgresql
dotnet run --project src/Services/Identity/Identity.Api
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

В `Development` документ OpenAPI доступен по `/openapi/v1.json`, а Scalar — по `/scalar/v1` на адресе Identity. Для проверки UserInfo в Scalar используйте действительный access token в схеме Bearer. Запросы для ручной проверки собраны в [Identity.http](Identity.Api/Identity.http).

Через несколько секунд откройте файл `<messageId>.json` в `<LocalApplicationData>/microservices/identity-mailbox` (`~/.local/share/microservices/identity-mailbox` по умолчанию в Linux). Путь можно переопределить через `DevelopmentMailbox__Directory`. В файле находятся `messageId`, `recipientEmail`, `confirmationUrl` и `expiresAtUtc`. Ссылка строится из `Confirmation__GatewayOrigin` (по умолчанию `http://localhost:5080`), действует 24 часа (`Confirmation__Lifetime`) и содержит штатный токен ASP.NET Core Identity. Переход по ссылке (`GET /identity/confirm-email`) подтверждает email в любом браузере без исходной cookie и без повторного ввода пароля и возвращает HTML `200` с сообщением «Email подтверждён», в том числе при повторном открытии. Истёкшая или недействительная ссылка возвращает HTML `400` с сообщением «Ссылка недействительна или истекла. Запросите новое письмо» и не меняет запись. Подтверждение не создаёт браузерную сессию и не выдаёт токены.

Чтобы выключить операцию, задайте `Registration__Enabled=false` и перезапустите Identity. Вне `Development` регистрация по умолчанию выключена, тестовый ящик отсутствует. Конфигурация валидируется на старте: `Confirmation__GatewayOrigin` должен быть абсолютным origin, `Confirmation__Lifetime` — положительным.

`POST /identity/resend-confirmation` принимает `email` без аутентификации и всегда возвращает нейтральный `200` с сообщением «Если адрес ожидает подтверждения, проверьте почту» для неизвестного, подтверждённого и ожидающего подтверждения адреса. Новый запрос в Outbox создаётся только для неподтверждённого адреса после паузы `Confirmation__ResendPause` (по умолчанию 1 минута). Пауза и новый запрос фиксируются одной транзакцией; внутри паузы ответ тот же, но письмо не создаётся. Новое письмо получает новый `messageId`, а прежняя действующая ссылка не аннулируется и не продлевается. Ошибки JSON API возвращают `ProblemDetails` с `code`: `invalid_input` для некорректного email и `dependency_unavailable` при недоступной БД.

## Публикация Outbox в Kafka

Вне `Development` Kafka обязательна. Для подключения укажите `ConfirmationKafka__BootstrapServers` (список `host:port` через запятую) и `ConfirmationKafka__Topic` (один заранее созданный топик с правом записи для Identity). В `Development` те же настройки используются при `ConfirmationKafka__Enabled=true`; в таком режиме сообщения записываются только в Kafka.

Вне `Development` используется TLS (`ConfirmationKafka__SecurityProtocol=Ssl` по умолчанию; путь к дополнительному CA — `ConfirmationKafka__SslCaLocation`). Для `SaslSsl` задайте `ConfirmationKafka__SaslMechanism` (`Plain`, `ScramSha256` или `ScramSha512`) и передайте `ConfirmationKafka__SaslUsername` и `ConfirmationKafka__SaslPassword` через защищённую конфигурацию. `ConfirmationKafka__MessageTimeoutMs` ограничивает время ожидания результата Kafka (по умолчанию 10 секунд).

Контракт описан в [ADR-0007](../../../docs/adr/0007-confirmation-mail-kafka.md). Ключ Kafka — `messageId`; `correlation-id`, `traceparent` и `tracestate` передаются отдельными заголовками при наличии. Полезная нагрузка содержит адрес и ссылку с токеном: ограничьте доступ к топику. Запись в Outbox отмечается после подтверждения Kafka (`acks=all`). При отказе или неопределённом результате фоновый обработчик журналирует сбой без адреса и ссылки и повторяет тот же запрос. Сбой между подтверждением Kafka и обновлением БД или параллельная работа реплик могут дать дубли с тем же `messageId`. Состояние Kafka не меняет HTTP-ответ зафиксированной операции и не входит в `/health/ready`.

## OIDC-вход и UserInfo

Identity публикует OpenID Connect Discovery, Authorization Code + PKCE `S256`, token endpoint и UserInfo. Публичный issuer и адреса берутся из `Oidc__Issuer` и должны совпадать с внешним origin Gateway; локально это `http://localhost:5080`. Discovery доступен по `/.well-known/openid-configuration`, JWKS — по `/.well-known/jwks`.

Доверенные клиенты задаются конфигурацией: `Oidc__Clients__<index>__ClientId` и `Oidc__Clients__<index>__RedirectUris__<index>` с точными адресами возврата. В `Development` уже настроен клиент `swagger-ui` с redirect URI `http://localhost:5080/swagger/oauth2-redirect.html`. Неизвестный клиент или незарегистрированный `redirect_uri` отклоняется без перенаправления на переданный адрес. После изменения конфигурации перезапустите реплики Identity: удалённый из неё клиент или URI сразу после перезапуска не принимается при авторизации и обмене кода, даже если прежняя запись OpenIddict осталась в БД.

Сценарий входа: клиент открывает `/connect/authorize`; при отсутствии активной сессии Identity показывает HTML-форму `/identity/login`, привязанную к исходному запросу и защищённую antiforgery-токеном. Успешный вход создаёт серверную сессию и cookie, после чего браузер возвращается в `redirect_uri` с одноразовым кодом. Cookie в production имеет `Secure`, `HttpOnly` и `SameSite=Lax`; access token по умолчанию действует 15 минут, код авторизации — 5 минут, браузерная сессия — 8 часов (`Oidc__AccessTokenLifetime`, `Oidc__AuthorizationCodeLifetime`, `Oidc__SessionLifetime`). Refresh token не выдаётся.

`GET /connect/userinfo` без действительного bearer-токена возвращает `401`, с токеном активной исходной сессии — `200` и только `sub`, который не является email. Cookie, код и токен связаны с записью сессии; при её завершении, истечении или несовпадении версии отзыва учётной записи доступ отклоняется. Срок access token не превышает время до окончания исходной сессии. Успешные и неуспешные входы пишутся в аудит без паролей, токенов, cookie и кодов. Для подтверждённой учётной записи стандартный ASP.NET Core Identity lockout по умолчанию срабатывает после 5 неудачных попыток на 5 минут. Порог и длительность настраиваются через `Identity__Lockout__MaxFailedAccessAttempts` и `Identity__Lockout__DefaultLockoutTimeSpan`; временный lockout не меняет ручную блокировку.

## Отзыв сессий и Redis

БД Identity — источник истины для состояния сессии. Если задан `SessionRevocation__RedisConnectionString`, Identity кэширует в Redis только отметки о подтверждённом завершении сессий (`SessionRevocation__MarkerLifetime`, по умолчанию 8 часов). Локально Redis не требуется: без строки подключения отметки не кэшируются, а проверка идёт по БД.

После подтверждённой фиксации выхода в БД Identity пишет отметку best-effort; ошибка Redis логируется и не отменяет выход. При промахе или недоступности Redis состояние проверяется по БД. Для действительного bearer-токена известная отметка даёт `401`, а невозможность проверки при недоступной БД — `503` без данных пользователя. Те же правила применяются к cookie, обмену кода и Admin API.

## Назначение первого администратора

После применения миграций запустите служебную команду с ID существующей учётной записи, у которой уже подтверждён email. Из корня репозитория для локального развёртывания:

```bash
dotnet run --project src/Services/Identity/Identity.Api -- assign-administrator "<accountId>"
```

В развёрнутой среде запустите `dotnet Identity.Api.dll assign-administrator "<accountId>"` из каталога приложения с конфигурацией целевого развёртывания Identity, включая его подключение к БД. Команда завершается после одной операции и не запускает HTTP-сервер.

Код выхода `0` означает, что роль `Administrator` назначена или уже была назначена. В остальных случаях код ненулевой. Новый аудит создаётся только при изменении роли и сохраняется вместе с назначением; Correlation ID успешной операции выводится командой и записывается в аудит.

## Поиск учётной записи через Admin API

Настройте отдельный серверный OAuth-клиент через `Oidc__AdminClient__ClientId`, точный HTTPS callback через `Oidc__AdminClient__RedirectUris__0` и секрет через `Oidc__AdminClient__ClientSecret`. Передайте секрет через защищённую конфигурацию Identity и клиента. Если секция клиента не задана, административные токены не выдаются. Для локальной проверки HTTPS на внутреннем адресе Identity добавьте к запуску `-- --urls "http://localhost:5081;https://localhost:7081"` и настройте доверенный сертификат разработки ASP.NET Core.

1. Откройте `/connect/authorize` с ID этого клиента, его callback, `scope=openid identity.admin` и PKCE `S256`. Войдите с подтверждённой учётной записью администратора, назначенного командой выше.
2. Сервер клиента обменивает код на `/connect/token` **по HTTPS**, используя `client_secret_basic` и исходный `code_verifier`. Токен для `identity-admin` действует до 15 минут (`Oidc__AdminAccessTokenLifetime`) и не дольше исходной сессии.
3. Отправьте `POST /internal/admin/accounts/search` **напрямую в Identity**, с `Authorization: Bearer …` и телом `{"email":"reader@example.org"}`. Ответ содержит `accountId` и `emailConfirmed`. Повторите поиск после подтверждения: меняется только `emailConfirmed`. Примеры запросов — в [Identity.http](Identity.Api/Identity.http), коды ошибок — в [спецификации Admin API](../../../docs/specifications/internal-admin-api.md#первый-сценарий-mvp-диагностика-входа).

## Миграции и PostgreSQL

У `PostgresIdentityDatabase` один набор миграций в `Identity.Infrastructure`. Установите EF CLI для .NET 10 (`dotnet tool install --global dotnet-ef --version 10.0.14`). При изменении модели выполните из каталога `Identity.Api/`:

```bash
dotnet ef migrations add <ИмяМиграции> --project ../Identity.Infrastructure --startup-project . --context PostgresIdentityDatabase --output-dir Migrations/PostgreSql
dotnet ef migrations has-pending-model-changes --project ../Identity.Infrastructure --startup-project . --context PostgresIdentityDatabase
```

### Шаг выпуска PostgreSQL

1. Возьмите опубликованный артефакт `Identity.Api` той же версии, которую будете запускать. Запустите команду **один раз на целевое развёртывание**, из каталога артефакта, до запуска новых реплик. Передайте `ConnectionStrings__PostgreSql` из защищённой конфигурации шага; используйте учётную запись с правами на изменение схемы целевой БД. Для команды не нужны EF CLI, Kafka, Redis или сертификаты Identity.

   ```bash
   dotnet Identity.Api.dll migrate-postgresql
   ```

2. Продолжайте выпуск только при коде `0`: схема актуальна. Код `1` останавливает выпуск — выясните причину, проверьте состояние БД и только после исправления повторите шаг. Например, в shell-сценарии выпуска используйте `dotnet Identity.Api.dll migrate-postgresql || exit $?` перед операцией запуска реплик. У реплик обычный запуск (`dotnet Identity.Api.dll`): они не применяют миграции и должны получать собственную строку подключения к той же БД.

Если миграция несовместима со старой версией, до шага миграции остановите старые реплики в плановое окно обслуживания. Новую версию запускайте только после успеха. Перед изменением схемы подготовьте резервную копию и план восстановления; возврат исполняемого артефакта сам по себе не откатывает схему. См. [ADR-0006](../../../docs/adr/0006-identity-ef-core-migrations.md).

Отдельная проверка шага выпуска (из корня репозитория):

```bash
IDENTITY_TEST_POSTGRES='<строка подключения к тестовой БД>' \
  dotnet test src/Services/Identity/Identity.sln --filter FullyQualifiedName~PostgresMigrationTests
```

Проверка создаёт временные схемы в тестовой БД, запускает команду с соединением только для чтения и с разрешённой записью, затем проверяет готовность Identity и регистрацию. Отдельно проверяет, что обычный запуск на пустой схеме не создаёт таблицы. После появления первого выпущенного релиза дополнительно проверяйте обновление с предыдущей выпущенной схемы.

### Запуск реплик вне Development

Укажите HTTPS-адрес Gateway в `Confirmation__GatewayOrigin`, настройте HTTPS для Identity и задайте `DataProtection__ApplicationName` (общее имя для реплик одного развёртывания), `DataProtection__CertificatePath` и `DataProtection__CertificatePassword` для PFX с закрытым RSA-ключом. Кольцо ключей хранится в PostgreSQL, его записи шифруются сертификатом.

Вне `Development` укажите также `Oidc__Issuer` (публичный HTTPS origin Gateway) и передайте OpenIddict два отдельных PFX с закрытыми ключами: `Oidc__SigningCertificatePath` / `Oidc__SigningCertificatePassword` и `Oidc__EncryptionCertificatePath` / `Oidc__EncryptionCertificatePassword`. Все реплики одного развёртывания используют те же сертификаты; ключ Data Protection отличается от обоих ([ADR-0005](../../../docs/adr/0005-openiddict-production-certificates.md)). Для развёртывания используйте ASP.NET Core runtime 10.0.16 или более свежий патч .NET 10.

### Плановая ротация сертификата Data Protection

У каждого независимого развёртывания свои PostgreSQL-база Identity, `DataProtection__ApplicationName` и сертификаты. Реплики одного развёртывания используют одну базу и одно имя приложения. Передавайте PFX с закрытыми RSA-ключами как защищённые файлы, отдельно от БД и её резервных копий, а пароли — через защищённую конфигурацию.

1. Доставьте новый PFX всем репликам и добавьте его в список сертификатов для чтения: `DataProtection__DecryptionCertificates__0__Path` и, если PFX защищён паролем, `DataProtection__DecryptionCertificates__0__Password`. Для нескольких сертификатов используйте последовательные индексы (`__1__`, `__2__`, …). Оставьте действующий сертификат в `DataProtection__CertificatePath` / `DataProtection__CertificatePassword` и перезапустите все реплики. Теперь каждая сможет читать записи, зашифрованные новым сертификатом, даже пока сама пишет со старым.
2. Переключите `DataProtection__CertificatePath` / `DataProtection__CertificatePassword` на новый PFX, а в список для чтения поместите прежний PFX и все ещё нужные более ранние сертификаты. Перезапустите реплики. Не меняйте имя приложения или подключение к БД при ротации.
3. На двух репликах проверьте через тот же HTTPS origin Gateway, что cookie, выданная до ротации, позволяет начать новый OIDC flow без повторного ввода пароля, а ещё не истёкшая ссылка подтверждения открывается с `200 OK`. Повторите после перезапуска принимающей реплики. После выхода повтор старой cookie должен снова потребовать вход.

Новый сертификат шифрует только новые записи ключей: ASP.NET Core продолжает использовать пригодные ключи кольца и создаёт новые в штатном режиме. Ротация не перешифровывает старые записи. Сохраняйте прежний закрытый ключ, пока он нужен для чтения записей в действующей БД или для восстановления любой поддерживаемой резервной копии ([ADR-0004](../../../docs/adr/0004-data-protection-key-ring.md)). При откате на прежний сертификат для записи сохраните новый в списке для чтения, если он уже мог зашифровать записи.

Отдельная проверка на PostgreSQL (из корня репозитория, со строкой подключения из защищённой конфигурации):

```bash
IDENTITY_TEST_POSTGRES='<строка подключения к тестовой БД>' \
  dotnet test src/Services/Identity/Identity.sln --filter FullyQualifiedName~DataProtectionRotation
```

Тест генерирует временные PFX и запускает экземпляры Identity в `Production` с общей временной схемой. Он принудительно создаёт новую запись кольца, чтобы не ждать штатного обновления ключей, и проверяет сохранение старой записи, расшифровку новых записей новым сертификатом, действующие cookie и ссылки после перезапуска, изоляцию по имени приложения и отзыв сессии. Ссылки берутся из Outbox; внешний Kafka для этой проверки не нужен.

### Плановая ротация сертификатов OpenIddict

Пара `Oidc__SigningCertificatePath` и `Oidc__EncryptionCertificatePath` определяет ключи для новой выдачи. Дополнительные сертификаты участвуют в проверке подписей и расшифровке, но не используются для новой выдачи. JWKS публикует публичные ключи активного и дополнительных сертификатов подписи. Для подписи, шифрования и Data Protection используйте разные ключи, в том числе в дополнительных списках. Передавайте PFX как защищённые файлы, а пароли — через защищённую конфигурацию.

1. Доставьте новые PFX на все реплики. Добавьте их в `Oidc__AdditionalSigningCertificates__0__Path` и `Oidc__AdditionalEncryptionCertificates__0__Path`, при необходимости задайте `__Password` на тех же индексах. Используйте следующие индексы для остальных нужных сертификатов. Оставьте текущую пару активной и перезапустите все реплики. Проверьте, что JWKS каждой реплики содержит оба ключа подписи и что клиенты смогут получить обновлённый JWKS к моменту переключения.
2. Перенесите новые сертификаты и их пароли в настройки активной пары, а прежние — в дополнительные списки. Перезапустите реплики. Во время постепенного переключения обе конфигурации принимают коды и токены обеих пар. При откате оставьте новую пару в дополнительных списках, если она уже могла использоваться для выдачи.
3. После того как последняя реплика прекратила выдачу со старой парой, сохраняйте её до истечения всех выданных с ней кодов и токенов, включая ID tokens и токены Admin API. Учитывайте сроки, действовавшие при выдаче, и допустимое расхождение часов при проверке. Пока клиентам нужен старый ключ подписи, оставляйте его в JWKS. Затем удалите отслужившие записи из дополнительных списков и перезапустите реплики.

Отдельная приёмка на PostgreSQL (из корня репозитория):

```bash
IDENTITY_TEST_POSTGRES='<строка подключения к тестовой БД>' \
  dotnet test src/Services/Identity/Identity.sln --filter FullyQualifiedName~OpenIddictCertificateRotation
```

Тест генерирует временные PFX, запускает реплики в `Production` с общей временной схемой и проверяет предварительную публикацию ключа в JWKS, обмен старого кода на переключившейся реплике, новую выдачу, проверку обеих подписей по JWKS и доступ старого и нового токенов к UserInfo во время переключения. Выход по-прежнему отзывает старый токен. Внешний Kafka не нужен. См. [ADR-0005](../../../docs/adr/0005-openiddict-production-certificates.md).

## Проверки состояния

Запрашивайте эти маршруты напрямую на внутреннем адресе Identity:

| Запрос | Результат |
|---|---|
| `GET /health/live` | `200 OK`, если HTTP-хост отвечает. Доступ к БД не проверяется. |
| `GET /health/ready` | `200 OK`, если PostgreSQL доступен и миграции применены; иначе `503 Service Unavailable`. |

Конфигурация проверяется при запуске. Сбои Redis и Kafka диагностируются отдельно и не меняют эти сигналы.

С [настроенным тестовым PostgreSQL](#проверки) выполните из корня репозитория:

```bash
dotnet test src/Services/Identity/Identity.sln --filter FullyQualifiedName~HealthCheckTests
```

## Сквозная приёмка Gateway и Identity

Из корня репозитория с .NET SDK из `global.json` и [настроенным тестовым PostgreSQL](#проверки) выполните:

```bash
dotnet test src/Services/Identity/Identity.sln --filter FullyQualifiedName~MvpAcceptanceTests
```

Команда сама поднимает оба сервиса на временных loopback-портах Kestrel, применяет миграции во временной схеме PostgreSQL и читает ссылки, которые штатный Outbox записывает в тестовый почтовый ящик. Сертификат HTTPS и секрет конфиденциального клиента генерируются на время прогона. Сертификату доверяют только HTTP-клиенты прогона и YARP; добавлять его в системное хранилище не требуется. Браузер и callback-страницы заменены HTTP-клиентами с отдельными cookie jars. CORS проверяется и на preflight, и на фактических запросах UserInfo с заголовком `Origin`.

Внешние Kafka и Redis не нужны: отказ Redis моделируется на уровне его подключения, отказ PostgreSQL — при открытии соединения. Оба отказа переключаются после выдачи токенов, без перезапуска хостов.

| Сценарий | Проверяемый результат |
|---|---|
| Публичный путь | Регистрация → письмо из Outbox → подтверждение → Authorization Code + PKCE → UserInfo → выход. Discovery, JWKS и ссылка указывают на Gateway. ID token проверяется по опубликованным ключам. UserInfo с другого origin возвращает `401` без токена, `200` и только `sub` с действительным токеном. После выхода тот же токен отклоняется. |
| Политики Gateway | Correlation ID возвращается в ответе и виден в логах Identity. Исчерпание квоты регистрации даёт `429` с `Retry-After`; другой IP, вход и повторная отправка сохраняют свои квоты. |
| Внутренний Admin API | Конфиденциальный клиент получает токен по HTTPS (`client_secret_basic`). Поиск, блокировка и разблокировка доступны напрямую; Gateway возвращает `404` даже с действительным административным токеном. Разблокировка не восстанавливает прежние сессии. |
| Отказ и восстановление | UserInfo и Admin API возвращают `401` при известном отзыве и `503`, если обязательную проверку завершить нельзя. При отказе БД readiness возвращает `503`, liveness — `200`; после восстановления БД readiness снова возвращает `200` даже при недоступном Redis. |

## Проверки

Локально запустите PostgreSQL, например по [инструкции выше](#локальный-запуск-с-postgresql) с `POSTGRES_DB=identity_test` в отдельном контейнере или создайте отдельную тестовую БД в уже запущенном экземпляре. Для тестового пользователя требуется право `CREATE` на тестовой БД; тесты применяют миграции к временным схемам и удаляют схемы по завершении. Из корня репозитория:

```bash
export IDENTITY_TEST_POSTGRES='<строка подключения к тестовой БД>'
dotnet test src/Services/Identity/Identity.sln
```

В CI запустите PostgreSQL 18 как сервис задания с отдельной БД `identity_test`. Дождитесь успешного `pg_isready`, передайте строку подключения к этому сервису в `IDENTITY_TEST_POSTGRES` и выполните ту же команду `dotnet test`. Предварительно накатывать миграции не требуется. Если переменная не задана или БД недоступна, тесты, которым нужна БД, завершаются ошибкой.
