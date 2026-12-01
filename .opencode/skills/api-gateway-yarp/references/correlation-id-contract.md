# Correlation ID contract

Canonical HTTP header: `X-Correlation-ID`.

Recommended value: UUID in canonical textual form. At the Gateway boundary:
- Accept a caller-supplied value only if it passes strict UUID parsing and size checks, or choose the stricter policy of always generating a new ID for public traffic.
- Generate a new UUID when missing/invalid.
- Store it in request context and logging scope.
- Return it on the response.
- Forward it to downstream services.
- Do not confuse it with W3C Trace Context.

Kafka header: `correlation-id`. Keep naming consistent across producers, consumers, retry and dead-letter flows.

If preserving caller-provided IDs is required for client-side support workflows, document that trust decision and still enforce format/length limits. For security-sensitive audit correlation, consider retaining a separate server-generated request ID.
