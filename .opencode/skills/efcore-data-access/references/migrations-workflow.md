# Multi-provider migrations workflow

1. Make the model change.
2. Scaffold the SQLite migration using SQLite as the active provider.
3. Scaffold the PostgreSQL migration using PostgreSQL as the active provider.
4. Review generated operations and SQL; adjust provider-specific operations intentionally.
5. Apply each migration set to a fresh database of its provider.
6. Upgrade a database created from the previous release.
7. Run integration tests on both providers.
8. Record deployment order and rollback limitations.

Never silently delete or regenerate migration history to resolve a mismatch. Investigate the model snapshot and deployed schema first.
