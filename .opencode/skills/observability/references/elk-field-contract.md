# ELK structured log field contract

Recommended common fields (ECS-compatible naming where practical):
- `@timestamp`: UTC event time
- `message`
- `log.level`
- `service.name`
- `service.version`
- `deployment.environment`
- `correlation.id`: application correlation identifier
- `trace.id` and `span.id`: OpenTelemetry trace context
- `event.id` / `event.action` where useful
- `error.type`, `error.message`, `error.stack_trace` with redaction controls

Do not put IDs, user identifiers, email addresses, raw URLs or arbitrary exception text into metric labels. Define mappings/templates and retention before production ingestion.
