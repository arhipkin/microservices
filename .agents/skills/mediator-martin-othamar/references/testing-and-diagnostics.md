# Testing and Diagnostics

## Unit tests

- Test Domain invariants directly against Domain types, without Mediator or EF Core.
- Test Command Handler orchestration with focused test doubles for Application ports where this gives useful isolation.
- Test Query Handler mapping and read behavior; use realistic query tests for database projection and provider-specific behavior.
- Test validators and pipeline behaviors independently where they contain meaningful policy.
- Test cancellation propagation and exception propagation for async handlers/behaviors.

Do not assert private methods or generated implementation details. Test observable behavior and public contracts.

## Integration tests

- Start the actual executable host/DI registration or a representative service provider and resolve `IMediator` plus a representative command/query handler.
- Verify that the source generator discovers messages and handlers from the Application assembly selected in `MediatorOptions.Assemblies`.
- Verify that all required pipeline behaviors are discovered and run in the intended order.
- Validate that scoped dependencies such as `DbContext` are not captured by singleton handlers or behaviors.
- For Worker hosts, verify that each work item obtains a fresh dependency-injection scope.
- Test transaction rollback and Outbox atomicity when the feature uses those boundaries.
- Test with the production EF Core provider in CI for behavior that differs between SQLite and PostgreSQL. SQLite remains the local/dev default but does not prove complete PostgreSQL compatibility.

## Source-generator diagnostics

Treat generator diagnostics as build failures when they indicate:

- missing handler for a message;
- multiple/ambiguous handlers;
- message or handler not discovered in selected assemblies;
- pipeline behavior not generated/registered;
- compile-time configuration mismatch.

Inspect generated source (`Mediator.g.cs` or the generated output location exposed by the IDE/build) when registrations are unclear. Do not fix discovery issues by placing the SourceGenerator package in every layer; fix assembly selection, references, or configuration according to upstream guidance.

## Performance and concurrency

- Do not assume Mediator dispatch is a meaningful bottleneck without measurement.
- Avoid concurrent use of one `DbContext`; EF Core does not support parallel operations on the same context instance.
- Be careful with `TaskWhenAllPublisher` and multiple notification handlers that share a scoped unit of work.
- Do not add custom caches or singleton handler lifetimes solely to chase benchmark results.

## Telemetry

Mediator can emit metrics and traces using `System.Diagnostics.Metrics` and `System.Diagnostics.ActivitySource`. Enable these intentionally through Mediator options and register the corresponding meter/activity source with OpenTelemetry if needed.

The repository already uses OpenTelemetry. Check existing instrumentation before enabling additional sources to avoid duplicate spans/metrics. Do not put Correlation ID, user identifiers, or other high-cardinality values into metric dimensions without a deliberate observability design.
