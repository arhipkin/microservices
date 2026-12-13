# CQRS and Clean Architecture in This Repository

## CQRS is a design choice, not a mandatory template

Use CQRS with Mediator for every Identity Application scenario, including CRUD. In other services, select CQRS when read and write responsibilities warrant it.

Start with simplified CQRS: separate command and query messages/handlers while retaining one service-owned database. Separate physical read/write stores, materialized projections, eventual consistency, and Event Sourcing require explicit requirements and ADR approval.

## Dependency direction

The repository follows Clean Architecture:

- **Domain**: business model, Aggregate Roots, Entities, Value Objects, domain services, and plain Domain Events. No dependency on Mediator, EF Core, ASP.NET Core, Kafka, or Infrastructure.
- **Application**: use cases, command/query messages, handlers, result models, application ports, and Mediator abstractions. Identity's API project owns the source generator and registration; Domain has no Mediator dependency.
- **Infrastructure**: EF Core mappings, repositories, read-store implementations, external service adapters, Outbox persistence and Kafka adapters.
- **API/Worker**: outermost executable host; transport endpoints and generated Mediator registration.

Do not make Domain reference Application or Mediator merely to publish a notification.

## Command-side responsibilities

A Command Handler orchestrates a use case; it is not the owner of business rules.

A typical command flow:

1. Receive an intent-oriented command.
2. Validate request shape and application-level prerequisites.
3. Load the relevant Aggregate Root through a focused Application port/repository.
4. Invoke a domain method that enforces business invariants.
5. Persist the aggregate changes through the existing persistence boundary.
6. Persist Outbox records in the same local transaction when integration events must be published reliably.
7. Return a result/identifier needed by the caller.

One command should normally represent one use case and a clear consistency boundary. Do not create generic commands such as `UpdateEntityCommand` for unrelated domain operations.

## Query-side responsibilities

Queries retrieve data; they do not mutate persistent state or trigger business side effects.

- Return an Application read DTO tailored to the caller.
- Prefer database-side projection rather than loading an entire Aggregate for a read-only screen/API response.
- Keep concrete EF Core access in Infrastructure under the repository's established Clean Architecture boundaries.
- Define focused Application read ports rather than leaking `IQueryable` or Infrastructure `DbContext` into Application.
- Use `AsNoTracking()` when tracking is not needed.

## Repositories and Unit of Work

Do not introduce generic repositories solely because Commands are being added.

EF Core `DbContext` already has Unit of Work semantics. Continue using the repository's established persistence convention. Focused repositories for Aggregate Roots may be appropriate. Add an explicit Unit of Work abstraction only when the actual architecture and use case require it.

## Feature folders and file boundaries

Organize Application by feature/use case within the Application project. Keep the message, handler, validator, and result in distinct, appropriately named files under the feature folder. Follow the repository's one-primary-type-per-file standard; do not combine API contracts, Application DTOs, Domain model, and Infrastructure implementations in one file.

Do not create a shared `Contracts` or `BuildingBlocks` project solely to share command/query DTOs. Each microservice owns its Application messages. Cross-service contracts are Integration Events or API/gRPC contracts owned and versioned according to their respective boundaries.
