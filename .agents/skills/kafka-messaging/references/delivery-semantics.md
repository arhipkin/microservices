# Kafka delivery semantics

Default mental model: consumers may see duplicates. Commit an offset only after successful processing to achieve at-least-once behavior. Committing before processing risks message loss (at-most-once). Automatic offset commit can lose or duplicate work depending on failure timing.

Producer idempotence protects against certain duplicate writes caused by producer retries within Kafka's protocol; it does not make an arbitrary consumer's database side effects exactly-once. Exactly-once claims must state the full boundary and mechanism.
