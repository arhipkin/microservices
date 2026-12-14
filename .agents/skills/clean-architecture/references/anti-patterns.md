# Anti-patterns

- Domain entities annotated with infrastructure-specific persistence behavior without a deliberate trade-off.
- Application project referencing Infrastructure.
- Controllers implementing business workflows.
- Generic repository plus UnitOfWork wrappers that add no semantics over DbContext.
- One microservice per entity.
- Shared database writes across independently deployed services.
- Interface-per-class without a substitution or boundary need.
- Treating tests with mocked persistence as proof of PostgreSQL behavior.
