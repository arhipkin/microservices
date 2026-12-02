# gRPC Deadlines, Retries, and Idempotency

## Deadline budget

- Every outbound RPC must have a finite deadline.
- Allocate the downstream budget from the caller's overall request budget; leave time for response mapping and cleanup.
- Propagate cancellation and remaining deadline where supported.
- Do not start detached work that outlives the RPC unless it is handed to a durable background mechanism.

## Retry policy

- Retry only plausibly transient failures.
- Bound attempts and total elapsed time; use exponential backoff with jitter.
- Respect the overall deadline and avoid retry amplification across service layers.
- Do not retry validation, authentication, authorization, or other permanent failures.
- Do not enable retries for side-effecting commands unless the operation has an explicit idempotency strategy.

## Idempotency

- Identify the operation's side effects before enabling retries.
- Use a caller-supplied idempotency key or a domain-level deduplication mechanism when repeated commands must not repeat effects.
- Make deduplication records atomic with the state change where possible.
- Do not assume transport-level retries or producer idempotence make downstream database writes exactly-once.

## Failure mapping

Use stable gRPC status semantics. Avoid leaking stack traces, SQL details, secrets, or sensitive internal state in status descriptions. Keep detailed diagnostics in structured server-side logs with trace and Correlation ID context.
