---
name: dotnet-backend
description: Design, implement, and review ASP.NET Core backend services, including dependency injection, middleware, configuration, API endpoints, background workers, error handling, and runtime behavior.
---

# Skill: .NET Backend Engineering

## Mission
Build maintainable ASP.NET Core services with explicit runtime behavior, safe configuration and observable failure modes.

## Workflow
1. Inspect target framework, SDK, package versions, hosting model and existing conventions.
2. Identify endpoint, middleware, DI, options, background worker and error-handling patterns.
3. Keep endpoint handlers thin; delegate use cases to Application.
4. Validate configuration at startup for required options.
5. Use async APIs end-to-end and pass CancellationToken through I/O boundaries.
6. Add tests for behavior, validation, authorization and failure cases.

## Engineering rules
- Prefer constructor injection and explicit registrations.
- Use Options pattern; validate critical options on startup.
- Do not store mutable request-specific state in singletons.
- Respect DI lifetimes; singleton services must not capture scoped services.
- Use `IHttpClientFactory` for outbound HTTP.
- Use `ProblemDetails` or a consistent error contract; never leak stack traces or secrets.
- Use structured logging; avoid string interpolation in log templates.
- Apply request size, timeout, rate and concurrency limits based on threat/model requirements.
- Propagate cancellation tokens to database, HTTP and messaging operations.
- Do not swallow exceptions; classify, handle or let centralized middleware handle them.
- Use health checks that distinguish liveness from readiness.
- Keep secrets out of appsettings committed to source control.

## Request correlation and logging

- Downstream services must read the validated `X-Correlation-ID` forwarded by the Gateway and include it in a structured logging scope.
- For direct/internal service entry points that can bypass the Gateway (health, jobs, tests, internal listeners), define an explicit fallback policy: validate an existing ID or generate one at the boundary.
- Propagate the current correlation context on outbound HTTP calls; do not manually copy arbitrary inbound headers.
- Include W3C trace context through OpenTelemetry instrumentation.
- Kafka producer/consumer propagation is covered by the Kafka skill.
- Use structured JSON logs suitable for ELK ingestion; do not log secrets or sensitive payloads.

## API design
- Validate input at boundaries.
- Separate transport DTOs from domain entities.
- Use correct HTTP semantics and stable error codes.
- Make write operations idempotent when clients may retry.
- Version public contracts deliberately; document breaking changes.

## Background services
Hosted services are long-lived. Create scopes for scoped dependencies. Implement graceful shutdown, bounded concurrency, retry/backoff and clear health reporting. For Kafka consumers, follow the Kafka skill.

## Review checklist
Configuration validation, DI lifetimes, cancellation, error handling, logging, endpoint authorization, input validation, health checks, graceful shutdown, and tests.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [ASP.NET Core review checklist](references/aspnetcore-checklist.md)
