# Consistency and events

Use local ACID transactions inside a service boundary. For cross-service workflows, model state transitions and compensating actions explicitly. Kafka provides durable ordered records within a partition; it does not create a global transaction spanning arbitrary databases and services.

Outbox: persist business state and an outgoing event record in one database transaction; a dispatcher publishes pending records and marks them sent. Consumers should persist an inbox/deduplication marker in the same transaction as their state change where practical.
