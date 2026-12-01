---
name: kafka-messaging
description: Design reliable asynchronous messaging with Apache Kafka, including integration-event contracts, topic governance, producers, consumers, delivery semantics, retries, dead-letter handling, idempotency, and transactional outbox/inbox patterns.
---

# Skill: Apache Kafka Messaging for .NET

## Mission
Build reliable event-driven communication using Kafka and `Confluent.Kafka`, with explicit delivery, ordering, retry and schema contracts.

## Architecture
- Application depends on messaging ports/contracts, not Confluent.Kafka types.
- Infrastructure implements producers, consumers and hosted worker adapters.
- Kafka is a distributed log with topics, partitions and consumer groups; do not model it as a simple per-message queue.
- Use a topic per event stream/contract boundary where justified. Avoid topic proliferation without ownership/retention policy.

## Producer
- Configure bootstrap servers, security protocol, SASL/TLS and client identity from external configuration.
- Set message key deliberately; key choice controls partition affinity and ordering.
- Use `ProduceAsync` or carefully managed high-throughput production with delivery reports.
- Treat successful enqueue as different from confirmed broker delivery.
- Configure idempotence and acknowledgements intentionally; understand limits of producer idempotence.
- Set bounded retries, delivery timeout and shutdown flush behavior.
- Do not block request threads waiting on unbounded broker retries.

## Consumer
- Use stable, service-specific consumer group IDs.
- Disable automatic offset commit when processing must complete before offsets advance; commit/store offsets only after successful processing.
- Understand at-least-once delivery and design idempotent handlers.
- Handle rebalances, cancellation, graceful shutdown and partition ownership.
- Bound in-flight work and preserve ordering where required.
- Do not process messages concurrently for the same key if ordering is a business invariant.
- Poison messages need a defined retry and dead-letter strategy; do not infinite-loop a failing record.

## Reliability patterns
- Outbox: write state change and outgoing event record in one local DB transaction; dispatcher publishes to Kafka.
- Inbox/deduplication: record processed message identity atomically with consumer-side state changes.
- Retry transient failures with bounded backoff; distinguish transient from permanent failures.
- Dead-letter topics need ownership, alerting, retention and replay procedures.
- A replay must be safe and observable.
- Kafka transactions can provide Kafka-to-Kafka transactional semantics, but do not assume they atomically include an arbitrary relational database.

## Correlation and trace propagation

- Copy the current `X-Correlation-ID` into a Kafka message header such as `correlation-id`; use one canonical casing/name across the platform.
- Preserve the ID through retries and dead-letter routing.
- Consumers extract the header and establish a structured logging scope for the entire message-processing operation.
- Propagate W3C trace context (`traceparent`, and `tracestate` when present) in Kafka headers using OpenTelemetry-compatible propagation. Keep it separate from the correlation ID.
- If a message has no valid correlation ID, generate a local processing correlation ID and record that the original context was missing; do not silently claim it came from the originating HTTP request.
- Do not use correlation IDs as metric labels.

## Event contracts
- Prefer explicit event envelope: event id, event type, schema version, occurred-at UTC, producer, correlation/causation ids, payload.
- Use stable names and compatibility rules.
- Never publish internal EF entities or Domain Event classes directly.
- Choose JSON/Avro/Protobuf based on governance, interoperability and schema evolution needs. Schema Registry is optional, not assumed.
- Document topic owner, key, partition count, retention, cleanup policy, PII classification and consumer groups.

## Operational security
Use TLS and SASL or platform-supported authentication; grant least-privilege ACLs per service/topic/group. Avoid embedding broker credentials in appsettings or logs.

## Tests
Test serialization, key selection, duplicate handling, retry classification, offset behavior, rebalance/shutdown, schema compatibility and Outbox dispatch. Use a real Kafka broker/container for integration tests; mocks alone do not validate broker semantics.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Kafka delivery semantics](references/delivery-semantics.md)
- [Topic governance template](references/topic-governance.md)
