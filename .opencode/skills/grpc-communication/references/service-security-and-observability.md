# gRPC Service Security and Observability

## Service identity and transport security

- Use TLS outside a strictly isolated local development environment.
- Authenticate the calling workload and authorize the requested operation; network location alone is not identity.
- Use narrowly scoped service identities and validate issuer, audience, signature, expiry, and required permissions.
- Consider mTLS when required by the threat model or deployment platform.
- Distinguish service identity from delegated end-user identity. Never forward a user access token by default.
- Keep internal gRPC endpoints private unless a reviewed client scenario requires external exposure.

## Metadata and tracing

- Propagate the system Correlation ID through a documented metadata key such as `x-correlation-id`.
- Validate metadata length and format; do not allow unbounded caller-supplied values.
- Propagate W3C Trace Context (`traceparent`, `tracestate`) with OpenTelemetry instrumentation.
- Prefer automatic trace propagation; add custom interceptors only for gaps not handled by supported instrumentation.
- Include `service.name`, `correlation.id`, `trace_id`, and `span_id` in structured logs where available.
- Never log bearer tokens, client secrets, private keys, or certificate material.

## Operational signals

Monitor request rate, latency, status codes, deadline exceeded, cancellations, active calls, message sizes, and service resource saturation. Avoid high-cardinality metric labels such as user IDs, correlation IDs, and request IDs.
