# SQLite and PostgreSQL differences to review

SQLite provider limitations documented by EF Core include lack of schema and sequence support, no database-generated concurrency tokens, differences in type translation (including DateTimeOffset, TimeSpan, ulong and decimal behavior), and restrictions on some migration operations. SQLite also has different concurrency and locking characteristics.

PostgreSQL supports schemas, sequences, richer types and different concurrency behavior. Do not infer PostgreSQL production behavior from SQLite-only tests.

For every persisted property, ask:
- What is the CLR type and database type on each provider?
- Is precision/scale explicit?
- Are nullability, collation and case sensitivity consistent?
- Is the query translated by both providers?
- Are indexes and constraints equivalent?
- Are generated values and concurrency semantics equivalent?
