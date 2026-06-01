# Integration Guidelines

## Purpose

Define the canonical reliability strategy for event publication and cross-module processing in FlowOS before durable domain workflows are broadly implemented.

This document is the primary architecture baseline for issue `#100`.

## Scope and non-goals

In scope:
- outbox strategy
- inbox strategy
- idempotency and duplicate handling
- retry and dead-letter handling
- correlation/traceability requirements
- tenant context preservation in async/event flows
- Wolverine integration expectations

Out of scope:
- production implementation details
- external broker adoption
- microservices topology

## Reliability principles

- Preserve module boundaries: publish/consume contracts, never foreign aggregate mutation.
- Prefer at-least-once delivery with idempotent consumers over best-effort fire-and-forget.
- Treat duplicates and out-of-order delivery as normal conditions.
- Preserve tenant and correlation context across async boundaries.
- Keep failure observable and recoverable with explicit dead-letter and replay policy.

## Event publication strategy (Outbox)

### Why outbox

Outbox prevents the dual-write problem between:
- transactional state mutation
- event publication to downstream handlers

### Outbox baseline contract

For operations that publish cross-module events:
- persist aggregate state change and outbox message in the same local transaction
- dispatch outbox messages asynchronously after commit
- mark message state transitions (`Pending -> Dispatched -> Failed/DeadLettered`) with audit trail

### Outbox record minimum fields

- `MessageId` (stable dedupe key)
- `TenantId` (required for tenant-owned events)
- `EventType`
- `OccurredAtUtc`
- `CorrelationId`
- `CausationId` (recommended)
- `SourceModule`
- `Payload` (contract body)
- `SchemaVersion`
- dispatch attempt counters and timestamps

### Ordering and batching

- no global ordering guarantee across all tenants/modules
- preserve per-aggregate or per-stream logical order where business requires it
- dispatch in bounded batches to protect throughput and recovery behavior

## Event consumption strategy (Inbox)

### Why inbox

Inbox ensures consumer-side deduplication and reliable processing under retries and re-delivery.

### Inbox baseline contract

For each consumed integration event:
- resolve tenant context first
- check inbox by `MessageId` (+ consumer scope)
- if already processed, acknowledge and skip side effects
- if new, process handler behavior and persist inbox completion marker atomically with local side effects when possible

### Inbox record minimum fields

- `MessageId`
- `ConsumerName`/handler scope
- `TenantId`
- `CorrelationId`
- processed status and timestamps
- failure summary for diagnostics

### Duplicate and out-of-order handling

- duplicates: safe no-op due to inbox check + idempotent handler behavior
- out-of-order events: handler must validate state transition preconditions and defer/retry/dead-letter when required

## Idempotency guidance

Idempotency must be enforced at multiple layers:
- contract/message identity (`MessageId`, idempotency key)
- handler logic (state transition guard)
- persistence patterns (idempotent upsert/revision checks)

Required for high-risk flows:
- payments/webhooks
- membership usage consumption
- notification delivery state updates

## Retry and dead-letter guidance

### Retry baseline

- transient failures: bounded automatic retries with exponential backoff
- non-transient/domain-invalid failures: stop retry and route to dead-letter
- retry policy defaults are centralized; module-level override allowed for justified risk profiles

### Dead-letter baseline

- persist dead-lettered message with full diagnostic context
- include tenant and correlation metadata for safe investigation
- support controlled replay after root-cause remediation

### Failure isolation

- one failing consumer must not block unrelated consumers
- retries/dead-letter apply per-consumer scope, not globally

## Correlation and traceability requirements

Every outbox/inbox flow must preserve:
- `Trace IDs` linkage from issue/PR governance (for architecture work: `TRC-001`)
- `CorrelationId` across command -> event -> handler chain
- `CausationId` when event is derived from prior event
- `TenantId` in message metadata and logs

Observability expectations:
- structured logging per attempt and outcome
- metrics for publish/consume latency, retry count, dead-letter count
- replay actions must be auditable

## Tenant context preservation requirements

- tenant-owned messages must always carry `TenantId`
- consumers must restore explicit tenant context before business logic
- processing must fail closed when tenant context is missing or mismatched
- cross-tenant processing is forbidden in normal module flows

Related invariants:
- `INV-X-001` tenant isolation
- `INV-X-003` tenant-owned events include `TenantId`
- `INV-X-004` auditable critical transitions

## Wolverine integration expectations

Wolverine is the canonical messaging runtime for this strategy.

Expected usage pattern:
- command handler mutates aggregate + writes outbox record in transaction boundary
- dispatcher publishes pending outbox messages through Wolverine transport/runtime
- Wolverine handlers consume messages, enforce inbox/idempotency policy, and persist outcome

Design constraints:
- keep domain rules in aggregates, not in Wolverine plumbing
- keep transport/runtime concerns in application/infrastructure layers
- no external broker requirement in the initial baseline

## Webhook handling within reliability model

- verify signature/authenticity before any domain mutation
- normalize provider payload through integration boundary contract
- assign deterministic idempotency key/message id
- route through inbox/handler path with tenant context enforcement

## Payload versioning and anti-corruption mapping

- keep explicit schema versions in event contracts
- evolve additively first
- use anti-corruption mapping at integration boundary to avoid leaking provider schema into core domains

## Integration-specific notes

### LiqPay
- signature validation mandatory
- webhook + reconciliation flow
- payment state transitions auditable and idempotent

### Telegram
- optional channel, not primary UX
- tenant-configurable and policy-aware

### Meta
- webhook normalization and token hygiene
- no direct provider schema leakage to CRM core

### Google
- treat quotas/policies as changeable
- graceful degradation for optional capabilities

### n8n
- orchestrate external workflows only
- do not move core transactional invariants to n8n

## Issue #100 acceptance mapping

- Architecture document exists/updated:
  - this document
- Event publication strategy documented:
  - `Event publication strategy (Outbox)`
- Event consumption strategy documented:
  - `Event consumption strategy (Inbox)`
- Tenant safety guidance documented:
  - `Tenant context preservation requirements`
- Traceability guidance documented:
  - `Correlation and traceability requirements`
