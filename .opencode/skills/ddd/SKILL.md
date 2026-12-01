---
name: ddd
description: Discover and model business domains with Strategic and Tactical Domain-Driven Design. Use for subdomains, bounded contexts, context maps, aggregates, entities, value objects, domain events, and consistency boundaries.
---

# Skill: Domain-Driven Design for .NET

## Mission
Use DDD to model business complexity, not as a mandatory class/folder template.

## Workflow
1. Discover domain language, business goals, actors, policies and lifecycle.
2. Identify subdomains and candidate bounded contexts.
3. Define context boundaries and ownership before designing aggregates.
4. Model invariants and consistency boundaries.
5. Implement tactical patterns only where they clarify business behavior.
6. Validate the model with domain examples and tests.

## Strategic DDD
- Distinguish core, supporting and generic subdomains.
- A bounded context owns a consistent model and ubiquitous language.
- A bounded context is not automatically a microservice; deployment boundaries also depend on autonomy, scaling, team ownership and operational cost.
- Document context relationships and published contracts.
- Avoid a shared "common domain model" across contexts.

## Tactical DDD
- Entity: identity and lifecycle matter.
- Value Object: defined by values, immutable where practical.
- Aggregate: consistency boundary around invariants; access through its root.
- Domain Service: business operation that does not naturally belong to one entity/value object.
- Domain Event: fact meaningful inside the domain model.
- Integration Event: externally published contract; not the same type or lifecycle as a Domain Event.

## Aggregate rules
- Keep aggregates small enough to enforce invariants in one transaction.
- Reference other aggregates by identity where appropriate.
- Do not load an entire object graph merely because tables are related.
- Cross-aggregate and cross-service workflows usually require eventual consistency or explicit orchestration.
- Do not use aggregates as a synonym for database tables.

## Events and persistence
- Domain events are technology-independent.
- Translate domain events into integration contracts at an application/infrastructure boundary.
- Use an Outbox when a database update and Kafka publication must not be lost independently.
- Consumers must handle duplicate delivery and retries safely.
- Event contracts need compatibility/versioning rules.

## EF Core
Persistence mapping belongs in Infrastructure. Keep domain invariants enforced by domain methods, not only EF constraints. Use EF configuration classes and explicit conversions where needed. Verify mappings against both SQLite and PostgreSQL.

## Avoid
- DDD by folder naming alone.
- Aggregate per table.
- Event Sourcing by default.
- CQRS for every CRUD endpoint.
- Anemic models where important invariants are scattered across handlers.
- Publishing internal domain objects as public Kafka contracts.
- Synchronous distributed transactions across services.

## Review output
Map each aggregate to invariants, transaction boundary, persistence behavior and emitted events. Call out uncertain business rules rather than inventing them.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Consistency and events](references/consistency-and-events.md)
- [Modeling checklist](references/modeling-checklist.md)
