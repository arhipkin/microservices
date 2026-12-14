---
name: efcore-data-access
description: Design and review Entity Framework Core persistence with PostgreSQL, including DbContext usage, migrations, transactions, query translation, constraints, and concurrency.
---

# Skill: EF Core and PostgreSQL

## Provider and configuration

- Use PostgreSQL through `Npgsql.EntityFrameworkCore.PostgreSQL` in development, testing and production.
- Register the context in Infrastructure. Validate `ConnectionStrings:PostgreSql` at startup and supply credentials through environment variables or a secret store.
- Keep EF Core, SQL and provider-specific exception handling out of Domain and Application.
- Verify EF Core and Npgsql package compatibility before upgrades.

## Mapping and transactions

- Review generated values, data types, nullability, precision, collations and indexes. Use UTC for instants persisted as `timestamp with time zone`.
- Verify query translation and constraints on PostgreSQL. Keep provider-specific SQL isolated in Infrastructure.
- Use `DbContext` as the local unit of work. Persist Outbox records in the same transaction as business state, and test concurrent operations and rollback on PostgreSQL.

## Migrations and testing

- Keep one migration set and model snapshot. Check for pending model changes, run migrations on an empty PostgreSQL database and, after the first release, verify upgrades from the previous released schema.
- Apply production migrations once per deployment via the release step, before starting new replicas.
- Run integration and acceptance tests with real PostgreSQL. Set `IDENTITY_TEST_POSTGRES` to a dedicated test database with permission to create schemas. Missing infrastructure must fail the tests that require it.

## Supporting reference files

- [PostgreSQL migrations workflow](references/migrations-workflow.md)
