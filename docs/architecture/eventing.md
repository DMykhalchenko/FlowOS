# Eventing

## Event Types

- Domain Events: within context business facts.
- Integration Events: cross-context communication facts.
- Platform Events: tenant/platform lifecycle facts.

## Naming and Payload Rules

- Past tense fact names (`BookingCreated`, `PaymentSucceeded`).
- Immutable payloads.
- No localized text.
- Include `TenantId` for tenant-owned facts.
- Include correlation/causation identifiers.

## Versioning

- Semantic event schema version field (or contract version).
- Backward-compatible additions preferred.
- Breaking event changes require migration plan.

## Idempotency and Retries

- Consumers must be idempotent.
- Retries bounded with backoff.
- Duplicate and out-of-order delivery must be safe.

## Failure Handling

- Poison event handling route.
- Dead-letter strategy for repeated failures.
- Operational alerts on persistent consumer errors.

## Outbox Strategy

- Use outbox pattern for reliable event publication tied to transaction boundary.
- Inbox/idempotency tracking for consumer-side safety where needed.

## Wolverine

- Primary in-process/message-bus mechanism for command handling and event dispatch.

## Hangfire Relationship

- Hangfire handles scheduled/retry background jobs and can trigger event-driven follow-ups.

## n8n Relationship

- n8n is external orchestration/integration layer; it should consume/publish integration-safe contracts, not own core invariants.
