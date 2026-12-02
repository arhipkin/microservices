# Provider and adapter boundaries

Keep provider selection in Infrastructure or the host composition root. Application should depend on abstractions such as `IApplicationDbContext` only when that abstraction is useful and stable; do not leak `DbSet`-heavy abstractions into every layer by default.

SQLite and PostgreSQL are adapters for the same persistence contract, not a promise that every SQL behavior is identical. Isolate provider-specific functions, SQL, concurrency handling and migration logic.
