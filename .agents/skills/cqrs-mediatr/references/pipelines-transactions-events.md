# Pipelines, Transactions, and Event Boundaries

## Pipeline behavior responsibilities

Use pipeline behaviors for truly cross-cutting technical policies such as request validation, timing, safe structured logging, or an explicitly designed idempotency policy.

Do not put use-case business logic, Aggregate invariants, or service-specific orchestration into a global behavior.

Register behaviors deliberately through the pinned Mediator version's supported `MediatorOptions.PipelineBehaviors` configuration. Define ordering explicitly and verify it through tests. Mediator's source generator does not automatically add pipeline behaviors in the same way it registers ordinary handlers.

Validation boundaries:

- Request/shape validation: Application pipeline or endpoint validation.
- Business invariants: Domain model, always enforced regardless of caller.
- Database uniqueness/concurrency: database constraints and explicit conflict handling, not only pre-validation.

Do not introduce FluentValidation or another validation library without an approved package/dependency decision.

## Transaction ownership

Avoid a global transaction behavior that automatically opens a transaction for every Command.

- A single `SaveChanges` already executes within EF Core's transaction for relational providers when a transaction is needed.
- Add an explicit transaction only when one use case requires multiple database operations to be atomic beyond the normal SaveChanges behavior.
- Keep remote HTTP/gRPC calls and Kafka publishing outside database transactions. A database transaction cannot make arbitrary remote side effects atomic and holding locks during network calls increases contention.
- If a command has to update state and schedule an Integration Event, persist the state and Outbox row atomically in the same local transaction.
- Use retries only when the operation is safe to retry and the transaction/idempotency design supports it.

## Domain Events

A Domain Event is a business fact and belongs to Domain. It must not inherit from `Mediator.INotification` or reference the Mediator package.

An Application-level dispatcher/adapter may translate or route collected domain events to Application handlers. Make the dispatch timing explicit:

- Dispatch before commit when local side effects must participate in the same transaction; test rollback and failure behavior.
- Dispatch after commit when handlers react to already-committed state; define what happens if dispatch fails and whether durable retry is required.

Do not silently choose timing without checking the existing unit-of-work and Outbox design.

## Integration Events and Kafka

An Integration Event communicates a committed fact to another service or bounded context. It is not a local Mediator notification.

Use the Transactional Outbox where reliable publication is required:

1. Update service-owned state.
2. Persist an Integration Event/Outbox record in the same database transaction.
3. Commit.
4. A separate publisher reads pending Outbox records and publishes to Kafka.
5. Mark/advance delivery state according to the implementation's retry policy.
6. Consumers are idempotent and tolerate at-least-once delivery.

Never call Kafka directly from Domain. Do not use `IMediator.Publish` as a distributed event bus.

## Mediator notifications

`INotification` is an in-process notification. Its delivery is not durable and does not provide distributed delivery or exactly-once processing.

- Use `ForeachAwaitPublisher` (the default sequential publisher) unless parallel dispatch is explicitly justified.
- `TaskWhenAllPublisher` executes notification handlers concurrently. Do not use it when handlers share one scoped EF Core `DbContext` or any other non-thread-safe dependency.
- Ensure handlers are independent before enabling parallel execution.
- Do not swallow notification exceptions or fire-and-forget required work. If a side effect must survive process failure, use a durable mechanism such as Outbox/Kafka.
