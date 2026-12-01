# Gateway rate-limiting policy checklist

Use this checklist when designing or reviewing YARP rate limiting.

## Policy dimensions

- Global safety ceiling for the Gateway, if justified by capacity tests.
- Per-route or route-group policies for different traffic classes.
- Per-authenticated-subject and/or OAuth client quotas; do not use display names as identity keys.
- Per-IP limits for anonymous traffic, using only the address resolved through a correctly configured trusted-proxy chain.
- Tighter limits for expensive operations and sensitive endpoints (for example login, password recovery, token issuance, search, report generation and exports).
- Separate service-to-service quotas where workload identity and contracts support them.

## Algorithm selection

- Fixed window: simple and efficient; be aware of boundary bursts.
- Sliding window: smoother rolling-window enforcement.
- Token bucket: permits controlled bursts while bounding sustained throughput.
- Concurrency limiter: bounds simultaneous in-flight work; useful for slow/expensive endpoints.
- Chained policies may enforce more than one dimension, but document ordering and permit-consumption behavior.

Select using measured traffic, downstream capacity, latency objectives and abuse scenarios. Numeric limits are product/operations decisions, not constants to copy from examples.

## Rejection contract

- Return HTTP `429 Too Many Requests` for quota exhaustion.
- Set `Retry-After` when a meaningful retry delay is available.
- Use the common API error response format without disclosing internal state.
- Ensure correlation ID is still returned on rejection responses.
- Avoid large or unbounded in-memory queues at the public edge.

## Distributed deployment

- ASP.NET Core's built-in limiter is process-local; N replicas can each admit their own configured quota.
- Decide whether per-replica limits are sufficient or whether a strict shared quota is required.
- For a fleet-wide quota, use a shared enforcement point or implement/use a distributed limiter with atomic counter updates and expiry. Redis is a possible backing store, not an automatic built-in distributed implementation.
- Specify fail-open/fail-closed behavior if shared state is unavailable, with explicit rationale per route class.
- Verify behavior under replica scale-out, restarts, clock/window boundaries and store/network failures.

## Security and operations

- Trust forwarded client IP headers only from explicitly configured proxies/networks.
- Never partition by unbounded attacker-controlled values such as arbitrary headers or raw user-agent strings; this can create unbounded limiter instances/state.
- Avoid exposing bypass headers or public configuration controls.
- Exempt only narrowly scoped endpoints, and ensure health/readiness endpoints cannot be abused as a bypass path.
- Track allowed/rejected counts by bounded labels such as policy name, route template and status code. Never label metrics with user IDs, IP addresses, API keys or correlation IDs.
- Rate limiting complements, but does not replace, CDN/WAF and provider-level DDoS protection.

## Verification

- Test below, at and above each configured threshold, including burst and sustained traffic.
- Test authenticated and anonymous partition isolation; verify one caller cannot consume another caller's quota.
- Test spoofed forwarded headers and direct access that bypasses the trusted proxy.
- Test `429`, `Retry-After`, API error shape and correlation ID propagation.
- Test multiple Gateway replicas to confirm the documented quota semantics.
- Test shared-store outage and recovery behavior.
- Load-test with realistic concurrency and payload sizes; tune against downstream saturation and latency SLOs.
