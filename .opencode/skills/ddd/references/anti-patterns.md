# DDD anti-patterns

1. **Database-first domain model** — inferring the domain entirely from tables and foreign keys.
2. **One aggregate per table** — treating persistence relationships as consistency boundaries.
3. **One microservice per aggregate/entity** — confusing modeling and deployment boundaries.
4. **Anemic domain by default** — entities are mutable bags while all invariants live in handlers.
5. **God aggregate** — loading a large object graph to update one small fact.
6. **Arbitrary aggregate size rules** — using a fixed child-count limit instead of invariants and transaction needs.
7. **Public setters everywhere** — allowing callers and ORM convenience to bypass business rules.
8. **Primitive obsession** — using strings/decimals for concepts with meaningful validation and semantics.
9. **Value Object explosion** — wrapping every primitive without domain value.
10. **Domain Service as dumping ground** — moving all behavior out of entities and value objects.
11. **Domain Event as command** — naming an instruction as though it has already happened.
12. **Publishing domain objects** — exposing internal model types as broker contracts.
13. **Broker dependency in Domain** — coupling domain code to RabbitMQ/Kafka SDKs.
14. **Synchronous distributed transaction assumption** — assuming multiple services can share one local ACID transaction.
15. **CQRS everywhere** — adding handlers, buses, separate stores, and projections to simple CRUD.
16. **Event Sourcing by fashion** — adopting event logs without business requirements that justify the cost.
17. **Shared Kernel without governance** — creating cross-context coupling through common business classes.
18. **Ubiquitous Language only in code names** — failing to validate terms with domain experts.
