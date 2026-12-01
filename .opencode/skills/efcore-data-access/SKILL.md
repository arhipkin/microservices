---
name: efcore-data-access
description: Design and review Entity Framework Core persistence, DbContext usage, migrations, transactions, query performance, provider-specific behavior, and SQLite/PostgreSQL compatibility.
---

# Skill: EF Core Data Access — SQLite default, PostgreSQL production

## Mission
Implement persistence with EF Core while preserving the ability to run locally on SQLite and in production on PostgreSQL.

## Provider policy
- Default provider: SQLite for local development and lightweight environments.
- Production provider: PostgreSQL using `Npgsql.EntityFrameworkCore.PostgreSQL`.
- Provider selection is configuration-driven, validated and performed in the composition root/Infrastructure.
- Business logic must not branch on provider name.
- Pin EF Core provider packages to compatible major versions. Verify the Npgsql provider's compatibility matrix for the chosen EF Core version before upgrading.

Example configuration:
```json
{
  "Database": { "Provider": "Sqlite" },
  "ConnectionStrings": {
    "Sqlite": "Data Source=identity-local.db",
    "PostgreSql": "Host=localhost;Database=identity;Username=app;Password=use-secret-store"
  }
}
```

Example registration (illustrative; adapt to repository structure):
```csharp
var provider = configuration["Database:Provider"];

services.AddDbContext<AppDbContext>((sp, options) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    switch (provider)
    {
        case "Sqlite":
            options.UseSqlite(config.GetConnectionString("Sqlite"));
            break;
        case "PostgreSql":
            options.UseNpgsql(config.GetConnectionString("PostgreSql"));
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported database provider '{provider}'.");
    }
});
```

## Portability rules
- Treat SQLite as a development provider, not a perfect PostgreSQL emulator.
- Avoid SQLite-specific SQL and PostgreSQL-specific SQL in shared application paths.
- Review schema support, generated values, data types, collations, case sensitivity, JSON support, decimal precision, concurrency and transaction semantics.
- Prefer UTC `DateTime` storage conventions and document conversion rules.
- Define precision explicitly for money/decimal values and test arithmetic/rounding on PostgreSQL.
- Avoid relying on SQLite's lack of schemas/sequences or its permissive typing.
- Use provider-neutral LINQ where feasible; verify translation on both providers.

## Migrations
EF tooling scaffolds migrations for the active provider. If generated operations or provider-specific annotations differ, maintain separate migration sets (for example `Migrations/Sqlite` and `Migrations/PostgreSql`) and generate a migration for each provider for every model change.
Do not assume a migration generated for SQLite is valid for PostgreSQL or vice versa.
Document which migration assembly is active for each provider. CI must detect pending model changes and validate both migration sets.
SQLite has migration limitations and does not support idempotent migration scripts in the same way as providers with procedural SQL. Use an explicit deployment procedure appropriate to each provider.
Do not automatically run production migrations from every application replica at startup. Prefer a controlled migration job/release step.

## Transactions and concurrency
- Use DbContext as the local Unit of Work.
- Keep transactions local to one service/database.
- Use optimistic concurrency where supported and test provider-specific behavior.
- Do not assume identical locking or isolation semantics between SQLite and PostgreSQL.
- Coordinate Outbox persistence in the same local transaction as business state.

## Testing
- Unit tests should not depend on EF provider behavior.
- Integration tests must run against SQLite and PostgreSQL.
- A SQLite in-memory test is useful for fast tests but is not proof of PostgreSQL compatibility.
- Use a real PostgreSQL instance/container for PostgreSQL integration tests.
- Test migrations from an empty database and from the previous released schema.
- Test unique constraints, indexes, transactions, concurrency and query translation.

## Review checklist
Provider config validation; correct package compatibility; provider-specific migration sets; no provider branching in Domain/Application; both-provider integration coverage; no production auto-migration race; secrets externalized.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Multi-provider migrations workflow](references/migrations-workflow.md)
- [SQLite and PostgreSQL differences to review](references/sqlite-postgresql-differences.md)
