# CI quality gate outline

1. Restore dependencies.
2. Build Release.
3. Run unit tests.
4. Run application/API integration tests.
5. Start PostgreSQL and Kafka test dependencies.
6. Run PostgreSQL persistence tests and Kafka integration tests.
7. Validate SQLite migrations and integration tests.
8. Check EF pending model changes and provider migration snapshots.
9. Run format/analyzer/security checks.
10. Build container images and run startup/health smoke tests.
