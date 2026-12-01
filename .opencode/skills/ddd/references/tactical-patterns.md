# Tactical DDD patterns

## Value Object example

```csharp
public readonly record struct Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money Create(decimal amount, string currency)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        if (string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("Currency is required.", nameof(currency));

        return new Money(amount, currency.Trim().ToUpperInvariant());
    }
}
```

This is illustrative only. Currency precision, negative values, rounding, and supported currency codes must come from the actual domain rules.

## Aggregate example

```csharp
public sealed class Order
{
    private readonly List<OrderLine> _lines = [];

    public OrderId Id { get; }
    public IReadOnlyCollection<OrderLine> Lines => _lines.AsReadOnly();
    public OrderStatus Status { get; private set; }

    private Order(OrderId id)
    {
        Id = id;
        Status = OrderStatus.Draft;
    }

    public static Order Create(OrderId id) => new(id);

    public void AddLine(ProductId productId, int quantity, Money unitPrice)
    {
        if (Status != OrderStatus.Draft)
            throw new InvalidOperationException("Only draft orders can be changed.");

        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));

        _lines.Add(new OrderLine(productId, quantity, unitPrice));
    }

    public void Place()
    {
        if (Status != OrderStatus.Draft)
            throw new InvalidOperationException("Order is not a draft.");

        if (_lines.Count == 0)
            throw new InvalidOperationException("An order must contain at least one line.");

        Status = OrderStatus.Placed;
        // Record an OrderPlaced domain event using the project's chosen event mechanism.
    }
}
```

This example intentionally omits EF Core mapping, domain event implementation, ID types, and full error modeling. Adapt the model to the real invariants; do not copy it as a generic template.

## Repository guidance

A repository should represent meaningful persistence operations for an aggregate boundary. Avoid exposing `IQueryable<T>` or arbitrary table CRUD as a domain abstraction.

A read query may use a separate projection/read-store interface rather than loading an aggregate.
