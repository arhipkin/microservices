# Mediator Library Integration

## Library identity

This skill targets **Martin Othamar's `Mediator`** repository:

- Repository: https://github.com/martinothamar/Mediator
- Namespace: `Mediator`
- NuGet packages: `Mediator.Abstractions` and `Mediator.SourceGenerator`
- License: MIT (verify the upstream `LICENSE` file when reviewing dependency policy)

Do not confuse it with `MediatR`. Do not copy MediatR-specific package names, namespaces, interfaces, delegates, or registration extensions into this project.

## Package responsibilities

The upstream README describes two packages:

- `Mediator.Abstractions`: message, handler, and pipeline interfaces. Reference it in projects that define those types, normally Application.
- `Mediator.SourceGenerator`: generates the Mediator implementation and DI registrations. Reference it in the outermost executable host, such as the ASP.NET Core API or Worker project.

Do not add `Mediator.SourceGenerator` to every project in the same deployed application. Upstream explicitly warns against this arrangement because it can produce generator errors.

For `Mediator.SourceGenerator`, follow the current upstream PackageReference asset guidance and keep it private to the host. For this repository, centralize versions in `Directory.Packages.props` when CPM is active and keep both package versions aligned.

### Version policy

At the time this skill was prepared (2026-12-06), NuGet search results showed `3.0.2` as the latest stable package and `3.1.0-rc.1` as a prerelease. Verify both package pages before adding/updating dependencies; use a stable, matching pair by default. A prerelease requires explicit approval, compatibility testing, and a recorded reason.

Do not hard-code a package version in generated examples or silently change the repository's existing package version.

## API model

Mediator exposes CQRS-oriented message abstractions:

- `ICommand` and `ICommand<TResponse>`
- `IQuery<TResponse>`
- `ICommandHandler<TCommand>` and `ICommandHandler<TCommand, TResponse>`
- `IQueryHandler<TQuery, TResponse>`
- `INotification` and `INotificationHandler<TNotification>`
- `IPipelineBehavior<TMessage, TResponse>`
- `IStreamQuery<TResponse>` and related stream abstractions

The library also has general `IRequest` abstractions. Prefer explicit command/query abstractions where the use case has read/write semantics.

Handler methods use `ValueTask`/`ValueTask<TResponse>` and receive a `CancellationToken`. Preserve this signature and propagate cancellation. Do not copy `Task<T>` signatures from MediatR examples.

## Source-generator registration

Call the generated `AddMediator` extension from the executable host. Use an Application marker type to select the assembly containing messages and handlers when explicit scanning improves clarity.

Example (adapt the namespace and actual behavior types):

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

The options are consumed by the source generator and must be available as compile-time configuration. Check generated source and diagnostics after configuration changes.

The generator automatically registers ordinary message handlers discovered in configured assemblies. Pipeline behaviors, including pre/post/exception processing, require explicit registration; prefer the `MediatorOptions` pipeline lists when supported by the pinned version and required for Native AOT compatibility. Avoid duplicate registration by both generator options and manual DI setup.

## Service lifetime

The library defaults to `Singleton` and recommends it for stateless handlers when their complete dependency graph is singleton-safe.

This repository's common Application handlers use scoped EF Core contexts and scoped repositories. Use `ServiceLifetime.Scoped` by default in such service hosts. Do not allow singleton handlers or behaviors to capture scoped services.

For a singleton hosted service, create a scope per message/work item using `IServiceScopeFactory` before resolving handlers/Mediator. EF Core `DbContext` is scoped by default and is not thread-safe.

## Generated diagnostics and known caveat

The source generator reports cases such as a missing request handler or multiple handlers for a request. Treat generator diagnostics as actionable build feedback.

An upstream issue has reported source generation not finding a pipeline behavior constrained to a custom message interface. Verify constrained generic behaviors against the exact pinned package version with a compile-time integration test. Start with documented constraints and simple behavior registration; do not build a complex marker-interface behavior hierarchy before proving generation works.

## Notifications and streaming

The default notification publisher, `ForeachAwaitPublisher`, dispatches handlers sequentially. `TaskWhenAllPublisher` dispatches in parallel. Do not switch to parallel execution if notification handlers share one scoped EF Core `DbContext` or other non-thread-safe state.

Do not use a custom fire-and-forget publisher that suppresses exceptions or loses cancellation/shutdown signals for application-critical operations.

Use streaming messages only for actual streaming requirements. Upstream documents that `StreamMessagePostProcessor` buffers the stream to pass an `IReadOnlyList<TResponse>` to the post-processor; this is unsuitable for large or unbounded streams unless buffering is explicitly acceptable.
