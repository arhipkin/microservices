---
name: grpc-communication
description: Design, implement, secure, test, and operate synchronous service-to-service gRPC communication in .NET microservices. Use for .proto contracts, ASP.NET Core gRPC servers and clients, service authentication, deadlines, retries, metadata propagation, health checks, and telemetry.
---

# gRPC Communication for .NET Microservices

## Purpose

Apply consistent engineering practices to synchronous RPC communication between backend services in the `microservices` system.

This skill covers:
- gRPC service and client design in ASP.NET Core / .NET.
- Protocol Buffers contracts and their evolution.
- Service-to-service authentication and authorization.
- Deadlines, cancellation, retries, error handling, and resource limits.
- Correlation ID and W3C Trace Context propagation.
- Health checks, testing, and operational concerns.

Do not assume that every internal call must use gRPC. Select the communication mechanism according to the interaction pattern.

## 1. Communication decision

Use the following project-level defaults:

| Mechanism | Preferred purpose |
|---|---|
| gRPC | Synchronous backend-to-backend request/response when the caller needs an immediate result |
| Kafka | Asynchronous communication, integration events, and workflows that should not wait for an immediate response |
| HTTP/REST | Public client APIs, external integrations, and internal cases where HTTP/JSON is more appropriate |

Before introducing an RPC call, ask:
1. Does the caller genuinely need an immediate response?
2. Can the operation instead be represented as an event or asynchronous command?
3. Does the call create a long synchronous dependency chain?
4. Is the called capability owned by the target service?
5. Is the latency and availability dependency acceptable?

Avoid chatty APIs and fine-grained RPCs. Prefer coarse-grained operations that represent a meaningful service capability.

Do not use gRPC as a substitute for domain boundaries, an event-driven workflow, or a shared database.

## 2. .NET implementation baseline

For the project's .NET 10 / ASP.NET Core stack, prefer the supported `Grpc.AspNetCore` and `Grpc.Net.ClientFactory` ecosystem.

Typical responsibilities:
- Server: `Grpc.AspNetCore`.
- Client: `Grpc.Net.Client` and `Grpc.Net.ClientFactory`.
- Code generation: `Grpc.Tools` and `Google.Protobuf`.
- Dependency injection and managed client configuration: `AddGrpcClient<TClient>()`.
- OpenTelemetry: ASP.NET Core and gRPC client instrumentation supported by the selected package versions.

Use Central Package Management from the repository root. Do not hardcode package versions in individual service projects when `Directory.Packages.props` is enabled. Verify package compatibility with the target .NET version before adding or upgrading packages.

Prefer contract-first `.proto` definitions for service APIs. Code-first approaches that depend on .NET-specific types are not the default for independently deployable microservices or systems that may become polyglot.

## 3. Contract design and ownership

### Contract ownership

- The service that provides a capability owns and evolves its gRPC API contract.
- Keep contracts focused on capabilities and use cases exposed by that service.
- Do not expose Domain entities, EF Core entities, persistence models, or internal Application models directly.
- Do not create a global shared DTO model that couples independently deployable services.
- Reuse shared Protobuf definitions only for genuinely stable, technology-neutral concepts with clear ownership and compatibility policy.
- Avoid turning `BuildingBlocks` into a central dumping ground for service contracts.

Choose a contract distribution strategy deliberately:
- A service-owned contract package can be published for consumers where independent versioning and distribution are needed.
- A repository-local contract reference can be acceptable in a monorepo if ownership remains with the providing service and dependency direction is explicit.
- Do not make a consumer depend on the provider's implementation project merely to obtain generated message types.

### `.proto` design

- Use explicit `syntax = "proto3";`.
- Use stable, service-specific protobuf package names, for example `identity.v1`.
- Use a language package option such as `csharp_namespace` to control generated C# namespaces.
- Use request and response messages that express the operation's intent.
- Use `google.protobuf.Timestamp` for timestamps and well-known types where appropriate.
- Use `oneof` when a field is genuinely mutually exclusive.
- Use pagination for potentially large result sets.
- Avoid exposing internal database IDs or implementation details unless they are part of the service contract.
- Do not use field names or enum values as a substitute for documented semantics.

### Compatibility and evolution

Treat `.proto` files as versioned public contracts between independently deployed services.

- Never change the field number of an existing field.
- Never reuse a deleted field number or name; reserve them.
- Add new fields in a backward-compatible manner.
- Do not change a field's type or wire semantics incompatibly.
- Be careful when changing `optional`, `oneof`, enum values, or message structure.
- Add enum values in a way that clients tolerate unknown values; do not assume every consumer is upgraded simultaneously.
- Prefer additive evolution and expand/contract deployment when a breaking change is unavoidable.
- Keep old and new consumers compatible during rolling deployments.
- Use an explicit API version in the protobuf package/service namespace when a new incompatible contract is required (for example `identity.v1`, then `identity.v2`).
- Add automated breaking-change checks to CI when the repository adopts a suitable Protobuf lint/compatibility tool.

Do not version every message or every field independently. Version the service API when compatibility requirements justify it.

## 4. Server implementation

- Host gRPC services in ASP.NET Core using `AddGrpc()` and `MapGrpcService<T>()`.
- Keep transport-specific request/response mapping in the gRPC endpoint/service layer.
- Delegate use-case execution to the Application layer.
- Do not put domain rules, persistence logic, or orchestration directly into generated service base implementations.
- Apply authentication and authorization explicitly to protected methods/services.
- Configure maximum receive/send message sizes based on actual use cases; do not increase limits indiscriminately.
- Use streaming only where the data flow benefits from it.
- For streaming, handle cancellation, backpressure, bounded buffering, and resource cleanup.
- Implement graceful shutdown so in-flight work is handled within the service's shutdown budget.

## 5. Client implementation

- Register typed clients through `Grpc.Net.ClientFactory` and dependency injection.
- Configure service addresses through configuration/service discovery, not hardcoded source constants.
- Reuse managed channels; do not create a new channel for each RPC.
- Keep client configuration centralized per logical downstream service.
- Use client interceptors or delegating infrastructure for cross-cutting metadata, logging, and authentication where appropriate.
- Do not leak generated gRPC client types throughout the Domain layer. Keep transport dependencies at the application/infrastructure boundary according to the service's architecture.
- Do not introduce a generic RPC abstraction solely to hide gRPC. Add an application port only when it represents a meaningful dependency boundary or enables a real testing/architecture benefit.

## 6. Deadlines, cancellation, retries, and resilience

### Deadlines and cancellation

- Every outbound RPC must have a finite, realistic deadline.
- Derive deadline budgets from the caller's overall request budget and expected downstream latency.
- Propagate cancellation tokens.
- When a service handles an inbound gRPC call and makes downstream calls, propagate the remaining deadline and cancellation context where appropriate; in ASP.NET Core gRPC client factory scenarios, evaluate `EnableCallContextPropagation()`.
- Do not start detached work that outlives the RPC unless it is deliberately handed off to a durable background mechanism such as Kafka or a job system.
- Remember that cancellation does not roll back side effects already committed by the server.

### Retries

- Do not add blanket retries to every gRPC client.
- Retry only failures that are plausibly transient and only when the operation is safe to retry.
- Prefer retries for idempotent reads or explicitly idempotent operations.
- For commands with side effects, require an idempotency strategy before enabling retries.
- Use bounded attempts, backoff, and jitter; respect the overall deadline.
- Avoid retry amplification across multiple service layers.
- Do not retry permanent failures such as validation, authorization, or not-found errors.
- Understand the configured gRPC retry policy and which status codes trigger it.
- Do not use hedging by default; it can duplicate work and increase load.

### Error handling

- Map expected application outcomes to appropriate gRPC status codes.
- Use `INVALID_ARGUMENT` for invalid request input, `UNAUTHENTICATED` for missing/invalid authentication, `PERMISSION_DENIED` for insufficient permissions, `NOT_FOUND` for missing resources, `ALREADY_EXISTS` for conflicts where appropriate, and `FAILED_PRECONDITION` for unmet state requirements.
- Use `UNAVAILABLE` for temporary service unavailability and `DEADLINE_EXCEEDED` for elapsed deadlines.
- Do not expose stack traces, secrets, SQL details, or sensitive internal information in status descriptions.
- Log detailed diagnostics server-side with trace and correlation context.
- Keep error semantics stable as part of the contract.

## 7. Security

- Use TLS for service-to-service gRPC communication outside a strictly isolated local development environment.
- Do not treat network location as authentication.
- Authenticate the calling workload/service and authorize the requested operation.
- Use OAuth 2.0 Client Credentials with narrowly scoped service identities where it fits the trust model.
- Consider mTLS when workload identity and mutual transport authentication are required by the threat model or platform.
- OAuth client authentication and mTLS solve related but distinct concerns; do not assume one automatically replaces the other.
- Apply least privilege to service identities, scopes, audiences, and permissions.
- Validate token issuer, audience, signature, expiry, and required scopes/roles at the receiving service.
- Do not forward an end-user access token to another service automatically. Decide explicitly whether downstream calls act as the service, on behalf of the user, or use a token-exchange/delegation model.
- Never log bearer tokens, client secrets, private keys, or certificate material.
- Keep internal gRPC endpoints private by default. Do not expose them through the public Gateway without an explicit use case, protocol support validation, and security review.

## 8. Metadata and observability

### Correlation ID

- Propagate the application's Correlation ID through gRPC metadata using a documented lowercase metadata key, such as `x-correlation-id`.
- Use the same Correlation ID convention already established at the Gateway.
- If an inbound request has no trusted Correlation ID, the system's ingress policy should generate one; downstream services must not silently replace a valid propagated value.
- Validate metadata length and format; do not accept arbitrary unbounded values.
- Include the Correlation ID in structured logs and logging scopes.
- Do not confuse Correlation ID with distributed trace identifiers.

### W3C Trace Context and OpenTelemetry

- Propagate W3C Trace Context (`traceparent` and `tracestate`) through supported OpenTelemetry instrumentation.
- Prefer standard automatic instrumentation and propagation over manually copying trace headers.
- Ensure gRPC client and server spans are captured and exported through the project's OpenTelemetry pipeline.
- Correlate logs with `trace_id`, `span_id`, `service.name`, and `correlation.id` where available.
- Avoid high-cardinality metric labels such as user IDs, correlation IDs, or request IDs.

### Interceptors

Use client/server interceptors for genuinely cross-cutting concerns such as:
- Correlation ID metadata propagation and extraction.
- Consistent structured logging.
- Metrics or custom diagnostics not already covered by instrumentation.
- Authentication metadata where a standard credential handler is not more appropriate.

Do not duplicate OpenTelemetry propagation manually if automatic instrumentation already handles it.

## 9. Service discovery, load balancing, and health

- Resolve service endpoints through configuration or the selected service-discovery/platform mechanism.
- Do not assume a single fixed IP address or pod address in production.
- Verify HTTP/2 support end-to-end through proxies, ingress, and load balancers.
- Select load-balancing behavior based on the deployment environment and gRPC client capabilities.
- Consider the standard gRPC Health Checking Protocol where client-side health-aware routing or standardized health reporting is needed.
- Integrate health status with the service's readiness/liveness model; do not report a service as healthy if it cannot serve its required dependencies.
- Do not create aggressive per-client health-check polling that overloads a fleet.

## 10. Testing

For each gRPC service, choose tests proportionate to its contract and risk:

- Unit-test application use cases independently of gRPC transport.
- Test gRPC endpoint mapping and status-code behavior.
- Add integration tests that host the actual ASP.NET Core gRPC server and invoke it with a real generated client.
- Verify authentication and authorization for protected methods.
- Verify deadlines, cancellation, and retry behavior where configured.
- Test metadata propagation for Correlation ID and trace context.
- Add contract compatibility checks when contracts are consumed by independently deployed services.
- Test backward compatibility across representative old/new client-server combinations for risky contract changes.
- Avoid relying only on mocks; mocks cannot validate HTTP/2, serialization, interceptors, metadata, or generated contract compatibility.

## 11. Performance and operational limits

- Measure before optimizing.
- Set explicit request/response message size limits.
- Avoid unbounded streaming buffers and unbounded concurrency.
- Prefer pagination or streaming for large datasets, based on the use case.
- Monitor request rate, latency, status codes, deadline exceeded, cancellations, active calls, and resource consumption.
- Apply server-side concurrency/resource limits where needed to protect downstream dependencies.
- Avoid long synchronous RPC chains; use asynchronous messaging or workflow orchestration when it reduces availability coupling.
- Do not enable compression indiscriminately; assess CPU cost and compression side-channel risks for sensitive/dynamic content.

## 12. Gateway and external clients

The Gateway primarily exposes HTTP/REST endpoints to external clients.

- Keep internal service gRPC endpoints private by default.
- Do not assume browsers can call native gRPC directly; browser scenarios may require gRPC-Web or an HTTP/JSON API.
- Do not introduce gRPC-Web or JSON transcoding unless a concrete client scenario requires it.
- If gRPC is proxied through YARP or another proxy, verify HTTP/2 end-to-end, trailers, streaming behavior, timeouts, and authentication behavior.
- Do not make the Gateway a mandatory hop for internal service-to-service gRPC traffic unless there is a specific architectural reason.

## 13. Implementation workflow

When asked to design or implement gRPC communication:

1. Identify the caller, provider, business capability, and whether the interaction must be synchronous.
2. Compare gRPC with Kafka and HTTP/REST for this use case.
3. Confirm service ownership and define the contract boundary.
4. Design `.proto` messages and RPC methods without leaking internal domain/persistence models.
5. Review compatibility and versioning before implementation.
6. Define authentication, authorization, TLS, and service identity.
7. Define deadline budget, cancellation, retry policy, and idempotency behavior.
8. Define Correlation ID and trace propagation.
9. Implement the server adapter and typed client using the project's established layering and DI.
10. Add unit, integration, security, and contract tests.
11. Add operational configuration, health checks, and telemetry.
12. Document important architectural trade-offs in an ADR when they affect multiple services or establish a project-wide standard.

Do not invent service APIs, business operations, ports, contracts, or package versions without requirements. Ask for missing business semantics when they materially affect the contract.

## 14. Reference implementations and documentation

Prefer official documentation and maintained upstream examples. Check current compatibility with the project's target .NET version before copying code.

### Microsoft and .NET

- gRPC for .NET: https://learn.microsoft.com/aspnet/core/grpc/
- gRPC client factory: https://learn.microsoft.com/aspnet/core/grpc/clientfactory
- gRPC client calls and deadlines: https://learn.microsoft.com/aspnet/core/grpc/client
- Authentication and authorization: https://learn.microsoft.com/aspnet/core/grpc/authn-and-authz
- gRPC testing: https://learn.microsoft.com/aspnet/core/grpc/test-services
- .NET gRPC source and examples: https://github.com/grpc/grpc-dotnet

### GitHub examples

- grpc-dotnet examples index: https://github.com/grpc/grpc-dotnet/tree/master/examples
  - Greeter: unary calls.
  - Counter: client/server streaming.
  - Interceptor: client and server metadata/interceptors.
  - Ticketer: JWT authentication, authorization, and client certificates.
  - Worker: typed client factory in a worker service.
  - Aggregator: nested calls, deadline/cancellation propagation, optional OpenTelemetry.
  - Tester: unit and functional testing.
  - Vigor: gRPC health checking.
  - Retrier: retry configuration.
  - Liber: sharing Protobuf definitions as an example; do not interpret this as a mandate to centralize all service contracts.
- grpc-dotnet repository: https://github.com/grpc/grpc-dotnet
- Current .NET eShop sample: https://github.com/dotnet/eShop
- eShopOnContainers architecture (archived historical reference): https://github.com/dotnet-architecture/eShopOnContainers/wiki/Architecture

The eShopOnContainers architecture is an older, archived sample. Use it as a pattern reference only, not as a source of current package versions or .NET 10 implementation details.

### gRPC protocol guidance

- Deadlines: https://grpc.io/docs/guides/deadlines/
- Health checking: https://grpc.io/docs/guides/health-checking/
- Core concepts: https://grpc.io/docs/what-is-grpc/core-concepts/

---

## Decision checklist

Before approving a new gRPC integration, verify:

- [ ] Synchronous RPC is the correct interaction pattern.
- [ ] Provider service owns the capability and contract.
- [ ] `.proto` contract is explicit and does not expose internal models.
- [ ] Compatibility and versioning have been considered.
- [ ] Client is registered through DI / `Grpc.Net.ClientFactory` where appropriate.
- [ ] Channel reuse is handled.
- [ ] A finite deadline and cancellation propagation are configured.
- [ ] Retry behavior is bounded and safe for the operation.
- [ ] TLS and service identity/authz are defined.
- [ ] Correlation ID and W3C Trace Context are propagated.
- [ ] Logs, traces, metrics, and health are covered.
- [ ] Integration and contract tests are present.
- [ ] Internal endpoint is not publicly exposed by default.

## Supporting reference files

Read the relevant supporting document when designing contracts, resilience, security, or observability. These files are not loaded automatically.
- [Protobuf Contract Ownership and Evolution](references/proto-contract-evolution.md)
- [gRPC Deadlines, Retries, and Idempotency](references/deadlines-retries-and-idempotency.md)
- [gRPC Service Security and Observability](references/service-security-and-observability.md)

