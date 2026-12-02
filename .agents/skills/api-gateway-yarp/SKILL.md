---
name: api-gateway-yarp
description: Design and implement YARP API Gateway routing and edge policies, including authentication boundaries, Correlation ID propagation, rate limiting, forwarding, resilience, and Gateway security.
---

# Skill: API Gateway with YARP

## Mission
Configure YARP as a reverse proxy and edge routing component without turning it into the owner of business workflows.

## Responsibilities
- Route external requests to service clusters.
- Apply deliberate path/host transforms.
- Propagate trusted forwarded headers and correlation context.
- Apply edge-level authentication, coarse authorization, rate limiting and request constraints. Rate limiting is a required design concern for public/high-traffic APIs; explicitly document when a route is intentionally exempt.
- Expose safe health/diagnostic behavior.
- Keep service-specific business authorization inside the target service.

## Configuration
- Inspect actual YARP and ASP.NET Core versions before using APIs.
- Prefer configuration-driven routes/clusters for operationally managed routing.
- Validate route destinations and transforms at startup.
- Protect configuration reload/update paths.
- Do not expose internal cluster addresses or diagnostics to untrusted callers.
- Use service discovery or controlled configuration; avoid hardcoded developer machine addresses.

## Security
- Trust forwarded headers only from known proxies/networks.
- Do not blindly forward caller-supplied identity headers.
- If the Gateway transforms tokens/headers, document trust boundaries and test spoofing attempts.
- Do not terminate TLS or strip authentication context without a clear architecture decision.
- Gateway authentication is not a substitute for downstream authorization.

## Correlation ID and trace propagation (mandatory)

The Gateway is the authority for the application-level `X-Correlation-ID` on inbound requests.

1. Read the incoming header.
2. Accept it only if it matches the documented safe format and maximum length (prefer a UUID/Guid format for externally supplied values).
3. If missing or invalid, generate a new UUID.
4. Store the effective value in the request context/logging scope.
5. Return the effective value as `X-Correlation-ID` in the response.
6. Forward exactly that effective value to the selected downstream service; do not allow an untrusted caller to override it after validation.
7. Ensure error responses also contain the effective ID where the response pipeline permits.
8. For internally initiated requests, propagate the current correlation context.

Use ASP.NET Core middleware or a well-defined YARP integration point so the behavior applies consistently to successful requests, proxy failures and relevant error paths. Do not rely only on a route transform if it cannot cover all response/error paths.

Keep `X-Correlation-ID` distinct from W3C `traceparent` / `tracestate`. OpenTelemetry instrumentation should create/continue spans and propagate W3C context. Do not manually replace a valid trace context with the correlation ID. Include both identifiers in structured logs when available.

Do not trust arbitrary client-provided IDs: cap length, validate characters/format, and replace invalid values. Never use correlation IDs as metric labels because they create unbounded cardinality.

## Rate limiting and overload protection (mandatory design concern)

Treat rate limiting as a first-class Gateway responsibility: reject excess traffic before it consumes downstream service, database or Kafka capacity. Do not rely on downstream services alone to absorb abusive or accidental request bursts.

- Use ASP.NET Core rate-limiting middleware with YARP route-level `RateLimiterPolicy` where route-specific limits are needed; a global limiter may provide a coarse baseline. Verify the actual .NET/YARP version and middleware ordering against official documentation.
- Define explicit policies by traffic class and operation: anonymous/public endpoints, authenticated users, OAuth clients/API keys, expensive endpoints (search, reports, exports, login/token endpoints) and internal/service-to-service traffic. Avoid one arbitrary limit for every route.
- Partition limits by a stable, trusted identity: authenticated subject or client ID where available; otherwise client IP for anonymous traffic. Derive client IP only from correctly configured trusted forwarded headers/proxies. Never trust arbitrary `X-Forwarded-For` or caller-controlled identity headers.
- Consider combining a time-window algorithm (fixed/sliding window or token bucket) with a concurrency limiter for expensive or long-running requests. Choose algorithm, burst allowance, queue length and rejection behavior from measured workload and product SLOs; do not invent universal numeric limits.
- At the edge, prefer bounded or zero-length queues unless there is a measured reason to queue. Unbounded queues convert overload into latency and memory pressure.
- Return `429 Too Many Requests` consistently and include `Retry-After` when the retry interval is known. Keep the error body aligned with the API error contract; do not leak internal limiter details.
- Make limits configurable per environment and operationally adjustable. Document exemptions (for example, narrowly scoped health probes) and ensure exemptions cannot become public bypasses.
- Important scale-out caveat: the built-in ASP.NET Core limiter stores counters in process memory. With multiple Gateway replicas, each replica enforces its own bucket, so the aggregate allowance can multiply. If a strict fleet-wide quota is required, use a shared/distributed limiter or enforce the quota at a shared edge layer. Redis may be considered as shared counter/state storage, but it is not a built-in drop-in distributed limiter: define atomicity, key expiry, failure mode and consistency explicitly.
- Define behavior when the shared limiter/store is unavailable (fail-open vs fail-closed) per route risk; document the availability/security trade-off. Do not silently disable protection.
- Rate limiting is not DDoS protection. Combine it with CDN/WAF/provider-level protections where exposure and threat model require them.
- Emit low-cardinality metrics for allowed/rejected requests by policy/route class and alerts for sustained rejection spikes. Do not use user IDs, IPs, API keys, correlation IDs or raw paths as metric labels.

See `references/rate-limiting-policy.md` for the policy checklist.

## Resilience
- Configure timeouts, health-aware routing and load balancing based on service needs.
- Avoid retries for non-idempotent operations unless idempotency is guaranteed.
- Avoid retry amplification across multiple proxy/service layers.
- Ensure graceful behavior when a cluster is unavailable.

## Validation
Test route match, transforms, auth propagation, header spoofing, correlation ID generation/validation/response/forwarding, W3C trace propagation, rate-limit partitions and boundaries, 429/Retry-After behavior, trusted-proxy IP extraction, multi-replica quota behavior, limiter-store outage policy, timeouts, unavailable clusters, health checks, CORS boundaries and large/invalid requests. Load-test policies before production rollout.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Correlation ID contract](references/correlation-id-contract.md)
- [Gateway boundary decisions](references/gateway-boundaries.md)
- [Gateway rate-limiting policy checklist](references/rate-limiting-policy.md)
