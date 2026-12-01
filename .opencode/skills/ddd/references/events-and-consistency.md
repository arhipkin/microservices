# Events and consistency

## Event categories

| Concept | Meaning | Typical scope |
|---|---|---|
| Domain Event | A meaningful fact inside the domain model | One bounded context |
| Integration Event | A published fact for another context/service | Cross-service |
| Command | An instruction/request to perform work | Application/API/message boundary |
| Notification | A technical in-process signal | Implementation detail |

Do not use these terms interchangeably.

## Reliable publication

A typical Outbox flow:

```text
Application command
       |
       v
Aggregate changes + domain event
       |
       v
One local database transaction
  - persist aggregate state
  - persist outbox record
       |
       v
Commit
       |
       v
Background publisher
       |
       v
Broker
       |
       v
Idempotent consumer
```

Important design questions:
- Is the outbox row committed in the same transaction as aggregate changes?
- How are retries bounded and observed?
- How is duplicate delivery handled?
- Is ordering required per aggregate/key?
- How are poison messages handled?
- How are integration-event contracts versioned?
- How are schema changes rolled out compatibly?

## Event timing

In-process domain event handlers that run before commit can participate in the same unit of work, but can also make transaction behavior hard to reason about. Handlers that run after commit cannot roll back the original change. Choose and document semantics; do not assume one timing is universally correct.

## Eventual consistency

When a workflow crosses aggregate or service boundaries, state the expected consistency model and user-visible behavior. Use explicit workflow states, retries, compensating actions, or a process manager when the business process requires them.
