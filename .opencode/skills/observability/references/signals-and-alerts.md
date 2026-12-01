# Suggested signals

- HTTP: request count, duration histogram, status/error count.
- Runtime: GC, allocation, thread pool, process CPU/memory.
- Database: operation latency, failures, pool pressure, migration status.
- Kafka: consumer lag, rebalance count, produce failures, retry/DLQ volume.
- Outbox: pending count, oldest pending age, dispatch failures.
- Identity: login failure rate, token endpoint errors, suspicious throttling signals (without logging credentials).

Use bounded labels such as service, route template, status class and operation. Never use user id, email, raw URL, token or message id as metric labels.
