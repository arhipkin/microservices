# Provider and adapter boundaries

Keep Npgsql registration in Infrastructure or the host composition root. Application should depend on a persistence abstraction only when it is useful and stable; do not leak `DbSet`-heavy interfaces into every layer by default.

Isolate PostgreSQL functions, SQL, concurrency handling and migration logic in Infrastructure, and verify their behavior against PostgreSQL.
