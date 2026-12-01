---
name: testing-quality
description: Plan and implement testing and quality practices for .NET microservices, including unit, integration, contract, architecture, security, provider-compatibility, and CI quality-gate tests.
---

# Skill: Testing and Quality Engineering

## Mission
Provide confidence in business behavior, provider compatibility, security, messaging and deployability without relying on mocks for every boundary.

## Test pyramid
- Unit tests: domain invariants, value objects, policies and pure application logic.
- Application tests: use-case orchestration with controlled ports.
- Integration tests: real EF provider, HTTP pipeline, Kafka and external adapters.
- Contract tests: API/event schema compatibility between independently deployed services.
- End-to-end tests: a small number of critical user journeys.

## Database matrix
For persistence changes, run integration tests against:
1. SQLite (default developer/local provider).
2. PostgreSQL (production provider).
Do not use EF Core InMemory as a substitute for relational-provider testing. Verify query translation, migrations, constraints, transactions, precision, concurrency and generated values on both providers.

## Kafka tests
Use a real broker in integration tests for serialization, partition keys, consumer groups, offset behavior, rebalances, retries, DLQ and shutdown. Unit-test pure handlers separately. Verify idempotency by delivering the same event more than once.

## Identity/security tests
Test OAuth/OIDC protocol flows and negative cases: invalid redirect URI, missing PKCE, wrong issuer/audience, expired token, insufficient scope/permission, refresh-token reuse and key rotation.

## API tests
Use `WebApplicationFactory` or equivalent test host where appropriate. Test middleware order, auth, validation, error contracts, CORS, rate limits and health behavior. For Gateway limits, cover partition isolation, threshold/burst behavior, 429 and Retry-After, trusted-proxy IP handling, multi-replica semantics and shared-store failure policy.

## Correlation and ELK tests

- Gateway generates an ID when the header is absent.
- Gateway replaces malformed/oversized/untrusted IDs according to the agreed validation policy.
- Gateway returns the effective ID and forwards the same value downstream.
- Services include the ID in structured log scopes and outbound calls.
- Kafka producer preserves correlation ID and W3C trace headers; consumer restores both contexts.
- Error paths and proxy failures retain correlation metadata where possible.
- A smoke test can query the centralized log store/Kibana view and verify that one correlation ID joins the expected service records.
- Verify that correlation/trace IDs are not metric labels and that secrets/PII are redacted.

## Quality gates
- Restore/build/test on supported SDK.
- Treat compiler warnings and analyzers according to repository policy.
- Format and lint consistently.
- Detect pending EF model changes.
- Validate migrations for both providers.
- Run dependency/security scanning in CI.
- Build container image and smoke-test startup.
- Keep tests deterministic; avoid sleeps and shared mutable test state.

## Test design
Assert externally observable behavior, not private implementation details. Use fixtures with clear lifecycle. Clean up broker topics/test data. Avoid mocks that duplicate implementation logic.

## Output
For a proposed change, list tests added/updated and commands/results actually executed. Never claim tests passed if they were not run.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [CI quality gate outline](references/ci-quality-gates.md)
