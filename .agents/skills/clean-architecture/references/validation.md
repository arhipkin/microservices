# Validation checklist

## Static dependency validation

Use project references and architecture tests to enforce the intended graph. Example tools include NetArchTest or ArchUnitNET; select a maintained version compatible with the solution's target framework and verify its API before adding it.

Example test intent (illustrative, adapt namespaces and tool API):

```csharp
// Domain must not depend on framework or infrastructure namespaces.
// Application must not depend on Infrastructure.
// Keep architecture tests aligned with actual project boundaries.
```

## Build and test

Run the repository's documented commands. Typical commands:

```bash
dotnet restore
dotnet build --no-restore
dotnet test --no-build
dotnet format --verify-no-changes
```

Do not assume these exact commands work for every repository; inspect solution and CI configuration.

## Review evidence

A review should identify:
- Project references and package references.
- Any framework types crossing into Domain.
- Any Infrastructure references from Application.
- API endpoints that contain business decisions.
- Persistence models exposed through API/event contracts.
- Cross-service database access.
- Transaction boundaries and event publication order.
- Tests that prove key invariants and dependency rules.
