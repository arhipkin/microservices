# CI quality gate outline

1. Restore dependencies.
2. Build Release.
3. Run unit tests.
4. Start PostgreSQL and any Kafka test dependencies; wait for readiness.
5. Export `IDENTITY_TEST_POSTGRES` for Identity tests and run application/API integration and acceptance tests.
6. Validate PostgreSQL migrations and check for pending EF model changes.
7. Run format/analyzer/security checks.
8. Build container images and run startup/health smoke tests.
