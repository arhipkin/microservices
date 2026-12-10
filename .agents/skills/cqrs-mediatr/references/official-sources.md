# Official Sources and Version Notes

The skill was prepared against the following first-party sources. Re-check them when upgrading the Mediator package or changing the architecture.

## Mediator library

- Main repository and README: https://github.com/martinothamar/Mediator
- Package `Mediator.SourceGenerator`: https://www.nuget.org/packages/Mediator.SourceGenerator/
- Package `Mediator.Abstractions`: https://www.nuget.org/packages/Mediator.Abstractions/
- Releases: https://github.com/martinothamar/Mediator/releases
- Issues (check known generator/behavior limitations): https://github.com/martinothamar/Mediator/issues
- MIT license: https://github.com/martinothamar/Mediator/blob/main/LICENSE

Important upstream README topics:

- Package placement: `Mediator.SourceGenerator` in the outermost executable host; `Mediator.Abstractions` where messages and handlers are defined.
- Explicit CQRS interfaces: `ICommand`, `ICommand<TResponse>`, `IQuery<TResponse>` and their handler abstractions.
- `ValueTask` handler signatures and `CancellationToken` propagation.
- Source-generated `AddMediator` setup and assembly selection.
- Explicit pipeline behavior registration.
- Service lifetime options; default is `Singleton`.
- Notification publishers: sequential `ForeachAwaitPublisher` and parallel `TaskWhenAllPublisher`.
- Built-in metrics and tracing support.
- Stream post-processors buffer responses.

## Microsoft architecture guidance

- CQRS pattern: https://learn.microsoft.com/en-us/azure/architecture/patterns/cqrs
- Application layer implementation for DDD/CQRS microservices: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/microservice-application-layer-implementation-web-api
- Designing a microservice Application Layer and Web API: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/microservice-application-layer-web-api-design
- Simplified CQRS and DDD in a microservice: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/apply-simplified-microservice-cqrs-ddd-patterns
- Domain Events design and implementation: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/domain-events-design-implementation
- EF Core DbContext lifetime and threading: https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/

## Important version notes

NuGet results checked during preparation showed `3.0.2` as the stable package line and `3.1.0-rc.1` as a prerelease. This is a point-in-time observation, not a permanent pin. Verify current stable versions and compatibility before package changes; keep `Mediator.Abstractions` and `Mediator.SourceGenerator` aligned.

The upstream repository's open issue list included a report about source generation not discovering an `IPipelineBehavior` constrained to a custom message interface. Verify any such behavior against the exact package version using a compile-time integration test before relying on it.
