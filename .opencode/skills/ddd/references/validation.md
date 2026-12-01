# DDD validation checklist

## Domain unit tests

Test:
- Entity/Aggregate invariants;
- valid and invalid state transitions;
- Value Object construction and equality;
- domain calculations and policies;
- domain event creation for meaningful state changes.

Prefer deterministic tests without database, network, broker, or web host dependencies.

## Persistence integration tests

Verify:
- Aggregate persistence and rehydration;
- private setters/backing-field mappings where used;
- owned/value-object mappings;
- concurrency behavior;
- transaction and outbox atomicity;
- migration behavior against the actual database provider.

Use the real relational provider or an appropriate containerized database for behavior that depends on provider semantics. An in-memory provider is not a substitute for relational integration tests.

## Contract and integration tests

Verify:
- integration-event schema compatibility;
- idempotent consumer behavior;
- duplicate and out-of-order delivery handling where relevant;
- retry/dead-letter behavior;
- compatibility during rolling deployments.

## Modeling review

A domain review should show:
- glossary and context boundaries;
- explicit invariants;
- aggregate transaction boundaries;
- context ownership and integration contracts;
- documented consistency expectations.
