# .NET Engineering Skills for OpenCode

Engineering guidance for the Identity Platform and related .NET services.

## Baseline

- .NET 10 / C# 14 (verify SDK, package and hosting compatibility before pinning versions).
- ASP.NET Core; YARP Gateway.
- Identity Provider: ASP.NET Core Identity + OpenIddict.
- EF Core with SQLite as the default local/development provider and PostgreSQL as the production provider.
- Apache Kafka using the Confluent.Kafka .NET client.
- Redis where a concrete caching, coordination or ephemeral-state requirement exists.
- ELK Stack (Elasticsearch, Logstash, Kibana) for centralized log storage, ingestion and search; OpenTelemetry for distributed tracing and metrics.
- Docker / Docker Compose for local infrastructure and reproducible environments.

## Installation

Copy the `.opencode/skills/` directory into the root of your OpenCode workspace. Keep this README as the index for the skill pack.

## Skills

| Skill | Purpose |
|---|---|
| `clean-architecture` | Dependency direction, layers, ports/adapters |
| `ddd` | Strategic and tactical domain modeling |
| `dotnet-backend` | ASP.NET Core service implementation |
| `efcore-data-access` | EF Core, SQLite/PostgreSQL provider strategy |
| `security-identity` | Identity, OpenIddict, OAuth2/OIDC, API security |
| `kafka-messaging` | Kafka integration, delivery semantics, Outbox/Inbox |
| `api-gateway-yarp` | YARP routing and gateway boundaries |
| `infrastructure` | Containers, configuration, deployment readiness |
| `observability` | Structured logs, traces, metrics, diagnostics |
| `testing-quality` | Test strategy, quality gates, provider/contract tests |

## Non-negotiable engineering rules

1. Do not invent requirements, business rules, project files, package versions or runtime behavior. Inspect the repository first.
2. Do not modify code before describing the intended change and its impact when the task is an audit or architecture review.
3. Domain and Application must not depend on infrastructure vendors (EF Core, Kafka, Redis, ASP.NET Core).
4. Do not introduce abstractions without a concrete use case.
5. Treat distributed delivery as at-least-once by default. Design consumers to be idempotent.
6. Persist outgoing integration events with business changes using an Outbox when reliable publication is required.
7. SQLite is the default local provider; PostgreSQL is the production target. Provider-specific behavior must be isolated and tested.
8. Do not assume one EF migration set is portable between providers. Maintain and validate provider-specific migrations when schema behavior differs.
9. Never put secrets, private keys, tokens or real credentials in source control, logs, examples or test fixtures.
10. Validate claims against official documentation and the versions actually used by the repository.
11. Gateway owns the inbound `X-Correlation-ID`: validate an incoming value or generate a new UUID, return it to the caller, and propagate it downstream.
12. Propagate W3C Trace Context (`traceparent` / `tracestate`) independently of the application Correlation ID.
13. Every service and Kafka consumer must include Correlation ID and trace context in structured logs where available. Never use these IDs as metric labels.
14. Centralize application logs in ELK using structured JSON and a managed ingestion path (for example stdout -> Filebeat/Elastic Agent/Fluent Bit -> Logstash/Elasticsearch); Kibana is for search and dashboards.

## Database provider policy

Select the provider through validated configuration (for example `Database:Provider=Sqlite|PostgreSql`). Keep provider registration in Infrastructure/composition root. Do not branch business logic on provider names.

- Local default: SQLite.
- Production: PostgreSQL via `Npgsql.EntityFrameworkCore.PostgreSQL`.
- Use separate migration sets/assemblies if provider-generated migrations diverge.
- Run integration tests against both providers; SQLite tests alone do not prove PostgreSQL compatibility.
- Avoid provider-specific SQL in shared paths unless isolated behind a clearly named implementation.
- Review SQLite limitations (schemas, sequences, concurrency tokens, type translation, migration operations) before choosing mappings.

## Correlation and logging policy

- `X-Correlation-ID` is the application-level identifier for joining log records across one request/workflow.
- Gateway validates inbound values against a conservative format/length limit; otherwise it creates a UUID. Do not trust arbitrary unbounded header contents.
- Gateway returns the effective ID in the response and forwards it to downstream HTTP services.
- Services preserve the ID for internal calls and add it to Kafka message headers/envelopes when publishing integration events.
- Consumers extract it and place it in the logging scope for message processing.
- W3C Trace Context is a separate distributed-tracing mechanism; do not overwrite or synthesize `traceparent` manually when OpenTelemetry instrumentation owns propagation.
- Use structured JSON logs, consistent field names, UTC timestamps, service/environment identifiers and redaction. Avoid logging tokens, credentials or sensitive payloads.
- Prefer stdout/stderr JSON plus a log shipper/agent or a supported collector pipeline over tightly coupling application request paths to Elasticsearch availability.
- Define index/data-stream lifecycle, retention, access controls, ingestion failure handling and Kibana dashboards/alerts.

## Gateway rate-limiting policy

- Apply global safety limits where justified and route-specific/partitioned limits for public APIs, authenticated users/clients and expensive operations.
- Use trusted authenticated identity or client IP as partition keys; trust forwarded IP headers only from configured proxies.
- Select fixed/sliding window, token bucket and/or concurrency limiting based on load tests and service SLOs; avoid unbounded queues.
- Return `429 Too Many Requests` and `Retry-After` when known. Preserve the Gateway Correlation ID on rejected responses.
- ASP.NET Core's built-in limiter is process-local. For strict fleet-wide quotas across Gateway replicas, use a shared enforcement layer or a deliberately designed distributed limiter. Redis can back such a design but is not a built-in drop-in distributed limiter.
- Define fail-open/fail-closed behavior for limiter-store outages. Rate limiting complements rather than replaces CDN/WAF/DDoS protection.
- See `.opencode/skills/api-gateway-yarp/references/rate-limiting-policy.md`.

## Messaging policy

Kafka is the event streaming backbone. Use `Confluent.Kafka` behind application-facing ports. Define topic naming, key/partition strategy, schema evolution, retention, consumer groups, retry and dead-letter policy explicitly. Do not treat Kafka as a drop-in queue with implicit per-message acknowledgement.

## Suggested repository validation

- `dotnet restore`
- `dotnet build`
- `dotnet test`
- formatting/analyzers configured by the repository
- provider-specific migration validation
- integration tests with real PostgreSQL and Kafka in CI or an equivalent controlled environment
- container build and startup/health verification

## Source status

These Skills are authored engineering guidance informed by the official documentation linked from each Skill. They are not copied third-party Skills and do not certify that the current project already follows these rules.
