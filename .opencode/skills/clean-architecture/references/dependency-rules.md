# Dependency rules and boundaries

## Dependency rule

Source-code dependencies must point toward policies and business rules, not toward implementation details.

A practical .NET reference graph:

```text
                 +----------------------+
                 |      Service.Api     |
                 +----------+-----------+
                            |
                            v
                 +----------------------+
                 | Service.Application  |
                 +----------+-----------+
                            |
                            v
                 +----------------------+
                 |    Service.Domain    |
                 +----------------------+

                 +----------------------+
                 | Service.Infrastructure|
                 +----------+-----------+
                            | implements
                            v
                 Application ports / Domain contracts
```

The composition root references all concrete projects to wire dependencies. This does not mean inner projects reference outer projects.

## Port ownership

- The consumer of a capability owns the abstraction when the abstraction exists to express what that consumer needs.
- Infrastructure owns concrete adapter implementations.
- Avoid abstractions that simply mirror every method of a vendor SDK.
- Keep port contracts small and use-case oriented.

Example:

```csharp
public interface ICustomerReadStore
{
    Task<CustomerSummary?> FindSummaryAsync(
        CustomerId customerId,
        CancellationToken cancellationToken);
}
```

This is preferable to exposing `IQueryable<Customer>` across an architectural boundary. Returning `IQueryable` leaks query-provider behavior and allows the caller to compose persistence-specific queries.

## Domain purity

Prefer domain types that are plain C# and do not require a dependency-injection container, database, HTTP context, or clock singleton to enforce invariants.

If time is a domain input, pass it explicitly or use a domain-level abstraction whose implementation is supplied from outside. Do not call `DateTime.UtcNow` deep inside business logic when deterministic behavior matters.

## Avoid false boundaries

A project boundary is useful only when it prevents unwanted dependencies or clarifies ownership. Do not create a project for every folder or pattern.
