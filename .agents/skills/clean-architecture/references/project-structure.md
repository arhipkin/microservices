# Project structure examples

## Rich domain service

```text
src/
  Ordering.Api/
    Endpoints/
    Contracts/
    Composition/
  Ordering.Application/
    Abstractions/
    Features/
      PlaceOrder/
      CancelOrder/
      GetOrder/
    Behaviors/
  Ordering.Domain/
    Orders/
    Customers/
    Shared/
  Ordering.Infrastructure/
    Persistence/
    Messaging/
    ExternalServices/

tests/
  Ordering.Domain.Tests/
  Ordering.Application.Tests/
  Ordering.Infrastructure.Tests/
  Ordering.Architecture.Tests/
```

## Small CRUD-oriented service

A smaller service may use fewer projects:

```text
src/
  Catalog.Api/
  Catalog.Application/
  Catalog.Infrastructure/
```

Do not create a rich domain model if the domain has no meaningful invariants. Keep business decisions out of controllers even in a simple service.

## Vertical slices

Organize use cases by feature when this improves cohesion:

```text
Application/
  Features/
    RegisterClient/
      RegisterClientCommand.cs
      RegisterClientHandler.cs
      RegisterClientValidator.cs
    RevokeClient/
      RevokeClientCommand.cs
      RevokeClientHandler.cs
      RevokeClientValidator.cs
```

This is compatible with Clean Architecture if dependency direction and domain ownership remain intact. Vertical Slice Architecture is an organization strategy; it does not automatically replace architectural boundaries.
