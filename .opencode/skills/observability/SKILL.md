---
name: observability
description: Design and implement observability for .NET microservices using structured logging, Serilog, OpenTelemetry traces and metrics, Correlation IDs, and centralized ELK ingestion, dashboards, and alerts.
---

# Skill: Observability for .NET

## Mission
Make system behavior diagnosable across HTTP, database, Kafka and background processing using structured logs, metrics and distributed traces.

## Centralized logging with ELK

Use Elasticsearch for indexed log storage/search, Logstash (or a supported Elastic Agent/Beats ingestion pipeline) for ingestion and transformation where appropriate, and Kibana for search, dashboards and operational views.

- Emit structured JSON logs from services; avoid parsing free-form text where structured fields are available.
- Prefer stdout/stderr collection in containers and a node/sidecar agent or collector pipeline. Avoid making every request synchronously dependent on Elasticsearch.
- Standardize fields: `@timestamp` (UTC), `message`, `log.level`, `service.name`, `service.version`, `deployment.environment`, `correlation.id`, `trace.id`, `span.id`, `http.request.method`, `url.path` (sanitized), and relevant outcome/error fields.
- Use a consistent schema (ECS-compatible field naming is recommended where practical).
- Configure retention/data-stream lifecycle, index templates/mappings, access control, PII redaction and ingestion-failure monitoring.
- Do not log secrets, bearer tokens, cookies, passwords, authorization codes, private keys or unrestricted request/response bodies.
- Kibana dashboards should support filtering by `correlation.id`, `trace.id`, service, environment and time range.
- Correlation IDs and trace IDs are high-cardinality values: use them in logs/traces, never as metric dimensions.

## Correlation context

`X-Correlation-ID` is the application-level join key for log records. The Gateway validates or generates it, returns it to the caller and propagates it to downstream HTTP services. Services preserve it in logging scopes and outgoing calls. Kafka producers copy it to message headers (and/or the governed event envelope); consumers extract it and add it to the processing log scope.

W3C Trace Context (`traceparent` / `tracestate`) is separate. OpenTelemetry owns trace/span creation and propagation. A correlation ID does not replace a trace ID, and a trace ID does not replace a business correlation ID.

## Signals
- Logs explain discrete events.
- Metrics show aggregate behavior and alertable trends.
- Traces connect work across process boundaries.
Use all three; none replaces the others. ELK is the centralized log platform; OpenTelemetry provides traces and metrics and may also feed a collector/backend pipeline.

## .NET implementation
- Use OpenTelemetry APIs/SDK and appropriate instrumentation packages.
- Export through a controlled collector/backend configuration.
- Use Serilog for structured application logs where selected by the solution; integrate correlation and trace context rather than creating a parallel identity scheme.
- Instrument custom business operations with low-cardinality dimensions.
- Propagate W3C trace context across HTTP and Kafka headers where supported by the messaging contract.

## Logging
- Use structured templates and stable event names.
- Include trace/span/correlation identifiers when available.
- Never log passwords, tokens, cookies, client secrets, private keys or sensitive personal data.
- Avoid high-cardinality or unbounded values as metric labels.
- Set retention and access controls.

## Metrics
Track request rate, error rate, latency percentiles, saturation, dependency health, database pool/connection behavior, Kafka consumer lag, processing failures, retry/DLQ counts and Outbox backlog.
Define service-level objectives before alert thresholds where possible.

## Tracing
Instrument inbound/outbound HTTP, EF/database operations, Kafka producer/consumer and background jobs. Avoid recording sensitive payloads. Ensure spans are correctly linked for asynchronous message processing; do not assume a message consumer span is a synchronous child of the producer in every topology.

## Health
Separate liveness from readiness. Readiness may include critical dependency checks; liveness should not cause restart loops merely because a transient external dependency is down.

## Validation
Use a local collector/backend to verify traces, metrics and logs end-to-end. Test propagation across Gateway -> service -> Kafka consumer, query Kibana by one correlation ID to confirm the full chain, verify W3C trace continuity, and ensure sensitive fields are redacted.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [ELK structured log field contract](references/elk-field-contract.md)
- [Suggested signals](references/signals-and-alerts.md)
