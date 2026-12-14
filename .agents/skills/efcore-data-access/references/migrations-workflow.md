# PostgreSQL migrations workflow

1. Make the model change.
2. Scaffold a migration for `PostgresIdentityDatabase` in `Migrations/PostgreSql`.
3. Review generated operations, SQL and the model snapshot.
4. Apply migrations to a fresh PostgreSQL database. Once there is a previous release, also test updating from that release's schema.
5. Check for pending model changes and run PostgreSQL integration tests.
6. Record deployment order and rollback limitations.

Never silently delete or regenerate migration history to resolve a mismatch. Investigate the model snapshot and deployed schema first.
