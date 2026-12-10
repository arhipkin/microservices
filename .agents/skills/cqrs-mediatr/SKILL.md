---
name: cqrs-mediatr
description: Use when designing, implementing, or reviewing in-process CQRS with Martin Othamar's Mediator source-generator library in this .NET microservices repository. Covers commands, queries, handlers, dependency injection, pipeline behaviors, transaction boundaries, domain events, Outbox/Kafka boundaries, testing, and telemetry while preserving the project's Clean Architecture and DDD rules.
---

# CQRS with Mediator

## Purpose and scope

Use this skill when a task explicitly uses CQRS with [Martin Othamar's Mediator](https://github.com/martinothamar/Mediator), or when modifying an existing service that already uses it.

This skill defines how to apply the library inside this repository. It does **not** make CQRS or Mediator mandatory for every service, endpoint, or CRUD operation.

Before implementation, read the relevant project instructions and architecture decisions:

- `AGENTS.md`
- `ARCHITECTURE.md`
- the target service's specification and relevant ADRs
- `.editorconfig`
- the relevant project-specific Skills, especially `dotnet-backend`, `clean-architecture`, `ddd`, `efcore-data-access`, and `testing-quality`

Read the supporting references linked below when their subject is relevant. Do not assume that loading this skill automatically loads its reference files.

## Non-negotiable repository boundaries

1. Mediator is an **in-process dispatch mechanism**. It is not a replacement for gRPC, Kafka, HTTP, or a distributed message broker.
2. Domain must not reference `Mediator.Abstractions`, `Mediator.SourceGenerator`, `IMediator`, `ICommand`, `IQuery`, `INotification`, or any other library-specific type.
3. Application may reference `Mediator.Abstractions` for messages, handlers, and pipeline abstractions when CQRS with Mediator is approved for that service.
4. Infrastructure implements Application ports. Application handlers must not depend on concrete Infrastructure types.
5. API and Worker hosts are outermost adapters. They invoke Application messages through the generated Mediator entry point.
6. Do not introduce a generic repository, shared contracts project, additional BuildingBlock, or abstraction solely to accommodate Mediator.
7. Preserve the repository's file organization rule: one primary type per file, with feature-oriented folders. Keep private methods inside their owning type; do not create one file per method.
8. Do not add or upgrade packages, change `Directory.Packages.props`, or adopt a prerelease package unless the Issue/specification authorizes that change.

## Decide whether CQRS is justified

Use CQRS when separating business writes from read projections improves clarity, protects domain invariants, or gives reads and writes materially different requirements.

Do not introduce a command and query pair just to wrap trivial CRUD operations or to make every endpoint call `IMediator`. A direct Application service or a simpler endpoint-to-application flow may be more appropriate when the behavior is genuinely simple and the existing architecture permits it.

Start with **simplified CQRS in one service and one data store**. Separate read/write databases, event sourcing, materialized-view projections, eventual consistency, and independent scaling are advanced choices. Require explicit requirements, trade-off analysis, and an approved decision before introducing them.

## Message design

Prefer the library's explicit CQRS abstractions:

- `ICommand` / `ICommand<TResponse>` for state-changing use cases.
- `IQuery<TResponse>` for read-only use cases.
- `ICommandHandler<TCommand>` / `ICommandHandler<TCommand, TResponse>` for commands.
- `IQueryHandler<TQuery, TResponse>` for queries.

Use the library's `IRequest` abstractions only for a request that is genuinely neither a command nor a query, and document why that distinction is appropriate. Do not blur read and write intent for convenience.

### Commands

- Name commands after a business intention, such as `RegisterUserCommand`, `ChangeUserEmailCommand`, or `CancelOrderCommand`.
- A command represents one use case, not a low-level generic property mutation.
- A command handler performs application orchestration: load the relevant Aggregate Root through an appropriate port/repository, invoke domain behavior, and persist the result through the established persistence boundary.
- Keep business invariants and decisions in Domain entities, value objects, and domain services—not in controllers, pipeline behaviors, or a large command handler.
- Return only the result needed by the caller. Use a meaningful result type where it improves the contract; do not return an EF entity or a Domain Aggregate to the API.
- Do not perform unrelated business actions by dispatching another command through `IMediator` from inside a handler. Prefer one explicit use case orchestration or extract a cohesive Application/domain service. Nested dispatch is allowed only when there is a clear, tested reason and no hidden transaction or authorization ambiguity.

### Queries

- Queries must not change persistent state or produce business side effects.
- Return a read DTO/projection tailored to the consumer, not a tracked Domain Aggregate.
- Use efficient database-side projection and filtering. Use `AsNoTracking()` when EF Core tracking is unnecessary.
- Keep EF Core and concrete persistence implementations in Infrastructure. If a Query needs a specialized read path, define a focused Application port and implement it in Infrastructure; do not leak `IQueryable` across architectural boundaries.
- A read model may be simpler than the write model. It does not need to reconstruct an Aggregate when the caller only needs a projection.

### Message types and files

- Keep messages immutable; sealed records are a suitable default for simple command/query data.
- Keep API request/response contracts distinct from Application messages/results, Domain types, and Integration Event contracts.
- Use a feature-oriented layout, for example:

```text
Application/
└── Users/
    ├── Register/
    │   ├── RegisterUserCommand.cs
    │   ├── RegisterUserHandler.cs
    │   ├── RegisterUserResult.cs
    │   └── RegisterUserValidator.cs
    └── GetById/
        ├── GetUserByIdQuery.cs
        ├── GetUserByIdHandler.cs
        └── GetUserByIdResult.cs
```

Do not put commands, handlers, validators, DTOs, interfaces, and helper types into a single catch-all file. Do not create a separate file for each private method.

## Handler implementation

- Implement the exact handler interface corresponding to the message type.
- Follow the library's `ValueTask`-based handler signatures; do not copy MediatR examples that use `Task<T>` or MediatR-specific delegates.
- Pass the provided `CancellationToken` to every cancellable asynchronous dependency and EF Core operation.
- Await asynchronous operations; never use `.Result`, `.Wait()`, or fire-and-forget work in a request handler.
- Keep handlers cohesive and small, but do not move domain rules into handlers merely to make handlers appear thin.
- Do not inject a long list of unrelated dependencies. Reconsider the use-case boundary or extract cohesive Application services when constructor dependencies indicate multiple responsibilities.
- Do not store request-specific mutable state in handler fields.

Illustrative shape (adapt names and ports to the actual service; do not copy blindly):

```csharp
public sealed record RegisterUserCommand(
    string Email,
    string Password) : ICommand<Guid>;

public sealed class RegisterUserHandler(
    IUserRepository users,
    IPasswordHasher passwordHasher)
    : ICommandHandler<RegisterUserCommand, Guid>
{
    public async ValueTask<Guid> Handle(
        RegisterUserCommand command,
        CancellationToken cancellationToken)
    {
        var passwordHash = passwordHasher.Hash(command.Password);
        var user = User.Register(command.Email, passwordHash);

        await users.AddAsync(user, cancellationToken);

        return user.Id;
    }
}
```

The example is intentionally illustrative. Match the repository's actual domain model, result conventions, repository interfaces, and Unit of Work/SaveChanges boundary.

## Package placement and source-generator setup

Follow the upstream package-placement guidance:

- `Mediator.Abstractions` belongs in projects that define Mediator messages, handlers, or pipeline abstractions—normally the service's Application project.
- `Mediator.SourceGenerator` belongs only in the outermost executable host that generates the Mediator implementation and DI registration—normally the service API host or Worker host.
- Do **not** install `Mediator.SourceGenerator` in every project of the same deployed service. Upstream explicitly warns that this can cause generator errors.
- Keep the two package versions aligned and centrally managed through the repository's `Directory.Packages.props` when Central Package Management is enabled.
- Mark the source-generator package as private/analyzer build asset according to the current upstream installation instructions.
- Pin a stable version. Do not adopt a prerelease version without explicit approval and compatibility validation.
- Inspect generated source and compiler diagnostics when adding or moving messages/handlers. The source generator should discover the intended Application assembly.

Use explicit assembly selection in the host when it makes message discovery predictable. A marker type can live in Application and be referenced from the host configuration.

Illustrative host configuration:

```csharp
builder.Services.AddMediator(options =>
{
    options.Assemblies = [typeof(ApplicationAssemblyMarker)];
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.PipelineBehaviors =
    [
        typeof(ValidationBehavior<,>),
        typeof(PerformanceBehavior<,>)
    ];
});
```

Adapt the configuration to the installed library version and actual behavior types. Do not register pipeline behaviors twice through both `MediatorOptions` and manual DI registration.

### Dependency-injection lifetime

The library defaults to `Singleton` and upstream recommends it for stateless handlers. This repository commonly uses EF Core `DbContext`, repositories, and other scoped dependencies. Therefore:

- Use `ServiceLifetime.Scoped` as the safe default for service hosts whose handlers consume scoped dependencies.
- Never register a handler/behavior as singleton when it captures a scoped DbContext, repository, unit of work, or request-scoped state.
- Consider singleton only after verifying that every registered handler and behavior is stateless and depends exclusively on singleton-safe services.
- In a `BackgroundService` or other singleton worker, create an `IServiceScope` per message/work item before resolving the Mediator and handlers. Do not capture a scoped Mediator or DbContext in the hosted service constructor.
- Add a DI integration test that resolves and executes a representative handler in the actual host registration.

See [Mediator library integration](references/mediator-library-integration.md) for package versions, generator placement, DI, and supported APIs.

## Pipeline behaviors

Use `IPipelineBehavior<TMessage, TResponse>` for genuinely cross-cutting behavior shared by multiple requests, not for business use-case logic.

Potential behaviors include:

- validation of request shape and application-level input;
- safe structured logging and duration measurement when not already covered by host instrumentation;
- authorization checks that are truly cross-cutting and do not replace resource/business authorization;
- carefully designed idempotency or transaction concerns when explicitly required.

Rules:

1. Keep the pipeline small. Add a behavior only when at least two or more use cases need the same concern or the policy is intentionally global.
2. Domain invariants remain in Domain. A validator must not be the only enforcement point for a business invariant.
3. Behaviors must call `next(message, cancellationToken)` and preserve cancellation.
4. Do not catch and suppress exceptions merely to return a success-shaped response. Exception-to-HTTP mapping belongs at the API boundary unless a specific application result contract says otherwise.
5. Define and test behavior order explicitly. The order can affect validation, transactions, logging, and exception handling.
6. Register behaviors using the source generator's `MediatorOptions.PipelineBehaviors` configuration when appropriate for the installed version, especially for Native AOT compatibility. Upstream documents that behaviors are not auto-registered with ordinary handlers.
7. Test generated discovery/registration. There is an upstream issue concerning source-generator discovery for pipeline behaviors constrained to custom message interfaces; do not assume custom generic constraints work without a compile-time test against the pinned version.
8. Avoid a `TransactionBehavior` that blindly wraps every command. Define transaction ownership at the use-case/persistence boundary.

Do not introduce FluentValidation or another validation library solely because an example uses it. Use the project's approved validation approach; if none exists, discuss the dependency before adding it.

## Transactions, EF Core, and Outbox

- Treat one command/use case as the natural application transaction boundary when its consistency requirements demand it.
- EF Core `DbContext` already provides Unit of Work semantics. Do not add a generic Unit of Work wrapper mechanically.
- Use explicit EF Core transactions only when multiple database operations require a transaction beyond the normal `SaveChanges` transaction, or when the use case clearly requires it.
- Keep external HTTP/gRPC calls and Kafka publishing outside a database transaction unless a documented design specifically requires otherwise. Do not hold database locks while waiting on remote services.
- For reliable integration-event publication, write the aggregate changes and Outbox record in the same local database transaction. A separate publisher delivers the Outbox record to Kafka; consumers must be idempotent.
- Do not publish Integration Events through Mediator notifications. Mediator is in-process; Kafka is the inter-service asynchronous transport.
- Do not assume EF Core transaction boundaries automatically cover Kafka or external APIs.

See [Pipelines, transactions, and event boundaries](references/pipelines-transactions-events.md).

## Domain Events and Mediator notifications

Keep these concepts distinct:

- **Domain Event:** a domain fact, defined in Domain and independent of Mediator/Kafka/Infrastructure.
- **Mediator Notification:** an in-process message delivered to local notification handlers.
- **Integration Event:** a versioned cross-service contract delivered through Kafka or another approved integration transport.

Rules:

- Domain event types must not implement `Mediator.INotification` and Domain must not reference Mediator.
- Dispatch domain events from an Application/persistence orchestration boundary through an explicit adapter/dispatcher. Define whether handlers run before or after commit; the choice changes atomicity and failure semantics.
- If local domain-event side effects must participate in the same transaction, dispatch them within the documented transaction boundary and test rollback behavior.
- If an event represents a committed fact for other services, translate it to an Integration Event and persist it to Outbox atomically with the state change.
- Mediator `INotification` is suitable for local, in-process reactions. It is not durable, distributed, exactly-once, or a substitute for Outbox/Kafka.
- Keep notification handlers idempotent when retries or repeated publication are possible.
- The default `ForeachAwaitPublisher` invokes notification handlers sequentially. `TaskWhenAllPublisher` invokes them concurrently; use parallel publication only when handlers are independent, safe for concurrent execution, and do not share non-thread-safe scoped dependencies such as one EF Core `DbContext`.
- Never use fire-and-forget notification dispatch that loses exceptions or application shutdown/cancellation signals.

See [Pipelines, transactions, and event boundaries](references/pipelines-transactions-events.md).

## Queries, streaming, and telemetry

- Prefer ordinary `IQuery<TResponse>` for normal request/response reads.
- Use `IStreamQuery<TResponse>` only when the consumer genuinely needs incremental asynchronous results and the entire result must not be buffered.
- Be aware that the upstream `StreamMessagePostProcessor` buffers stream responses to provide an `IReadOnlyList<TResponse>` to the post-processor. Do not apply it to large or unbounded streams without understanding the memory cost.
- The library can emit metrics and activities using `System.Diagnostics.Metrics` and `ActivitySource`. Enable and register these with OpenTelemetry deliberately; avoid duplicate instrumentation if the host already records the same operation.
- Keep W3C Trace Context and the repository's Correlation ID propagation at the host/integration boundary. Do not add transport metadata to Command/Query payloads just to propagate tracing.

## Testing and quality gates

For each message/handler change:

1. Unit-test domain behavior independently of Mediator.
2. Unit-test handler orchestration with focused test doubles for Application ports where useful.
3. Integration-test EF Core persistence and transaction behavior using the appropriate provider/test strategy.
4. Test actual host registration and generated handler discovery through `AddMediator`.
5. Test pipeline behavior order, cancellation propagation, and exception propagation where configured.
6. Test Outbox persistence atomically with state changes when relevant.
7. Verify compiler/source-generator diagnostics: missing handlers, duplicate handlers, or undiscovered messages must not be ignored.
8. Run the relevant build, tests, analyzers, and `dotnet format` checks required by repository standards.

Do not mock the Mediator source generator or test generated internals. Validate behavior through the public Mediator API and the actual DI setup.

See [Testing and diagnostics](references/testing-and-diagnostics.md).

## Implementation workflow

Before coding:

1. Confirm CQRS/Mediator is within the approved Issue/specification scope.
2. Inspect existing service structure and package versions.
3. Choose commands and queries based on business intent and read/write behavior.
4. Identify ports, Aggregate boundaries, transaction ownership, and expected events.
5. Plan files using the repository's one-primary-type-per-file rule.
6. Configure packages and generated DI at the correct project boundary.

After coding:

1. Review the diff for layer violations, mixed type files, accidental abstractions, and direct domain dependencies on Mediator.
2. Verify generator diagnostics and DI lifetime safety.
3. Run unit/integration tests and build checks.
4. Confirm no request/notification path is being used as a substitute for gRPC or Kafka.
5. Update documentation/ADR only when the Issue changes an approved architectural decision; do not silently make a new decision.

## Supporting references

- [Mediator library integration](references/mediator-library-integration.md)
- [CQRS and Clean Architecture in this repository](references/cqrs-clean-architecture.md)
- [Pipelines, transactions, and event boundaries](references/pipelines-transactions-events.md)
- [Testing and diagnostics](references/testing-and-diagnostics.md)
- [Official sources and version notes](references/official-sources.md)
