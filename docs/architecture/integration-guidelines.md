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
- outbox integration expectations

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

## Outbox integration expectations

The transactional outbox is the delivery mechanism for this strategy — in-house, no transport and no
broker. Mechanism and the consumer census: [`domain-event-outbox.md`](domain-event-outbox.md);
decision: [ADR-0015](../adr/0015-domain-events-as-the-feed-backbone.md).

Expected usage pattern:
- an application command handler mutates the aggregate; the aggregate raises its events into
  `DomainEvents`
- `DomainEventOutboxInterceptor` drains those events into the outbox table **inside the same
  `SaveChanges` transaction** — the write and its events are one commit, so the "record in the
  transaction boundary" the previous version asked a handler to arrange is structural here
- `OutboxDrainWorker` dispatches each row to every `IOutboxEventHandler` registered for that event
  type, which enforces its own idempotency and persists the outcome

Design constraints:
- keep domain rules in aggregates, not in the outbox plumbing
- keep dispatch concerns in application/infrastructure layers
- **`IOutboxEventHandler` is NOT generic** — it declares a `string EventType`, so a search for
  `IOutboxEventHandler<T>` finds nothing and that zero reads exactly like "no subscribers exist"
- most event types have no handler, and the drainer marks those handled-with-no-subscriber
  deliberately rather than as an error, so a missing consumer is silent — run the census, never
  infer it
- no external broker requirement in the initial baseline

> This section described **Wolverine** as "the canonical messaging runtime" until #4747 — the exact
> present-tense claim #4710 removed from [`eventing.md`](eventing.md), in a file that fix did not
> reach. Wolverine has **zero** references in `src/`; [ADR-0003](../adr/0003-use-wolverine-for-application-messaging.md)
> is superseded.

## Webhook handling within reliability model

- verify signature/authenticity before any domain mutation
- normalize provider payload through integration boundary contract
- assign deterministic idempotency key/message id
- route through inbox/handler path with tenant context enforcement

## Payload versioning and anti-corruption mapping

- keep explicit schema versions in event contracts
- evolve additively first
- use anti-corruption mapping at integration boundary to avoid leaking provider schema into core domains

---

## External Provider Adapter Architecture

Trace IDs: TRC-INT-001, TRC-INT-002, TRC-INT-003, TRC-INT-004

### Provider adapter boundaries

An external provider adapter is the only layer that speaks the provider's protocol. It translates provider-specific payloads into FlowOS application contracts and must not leak provider types into Application or Domain layers.

```
External Provider (Meta, Google, LiqPay, Telegram, n8n)
    │  HTTP / webhook / SDK
    ▼
FlowOS.Modules.<Name>.Infrastructure  ← provider SDK lives here only
    │  normalised FlowOS command/event
    ▼
FlowOS.Modules.<Name>.Application     ← orchestration, no provider types
    │
    ▼
FlowOS.Domain                         ← no provider knowledge
```

**Rules:**
- Provider SDK packages are dependencies of Infrastructure projects only. Application and Domain projects must not reference them.
- Provider-specific DTOs (e.g. `LiqPayCallbackPayload`, `MetaWebhookEntry`) are mapped to FlowOS contracts at the Infrastructure boundary. They must not appear in Application command/query handlers.
- One `TenantId` per adapter call — multi-tenant processing requires explicit iteration, never implicit.

### Application-layer orchestration rules

Integration commands and queries follow the same CQRS contracts as all other FlowOS commands:

| Contract | Purpose |
|---|---|
| `ConnectExternalProvider(TenantId, Provider, credentials)` | Persist encrypted provider credentials; emit `ExternalProviderConnected` |
| `DisconnectExternalProvider(TenantId, Provider)` | Revoke and remove credentials; emit `ExternalProviderDisconnected` |
| `DisableTenantIntegration(TenantId, Provider, Capability)` | Tenant admin revoke workflow; disable capability, revoke stored credentials, and emit `TenantIntegrationDisabled` |
| `RefreshExternalToken(TenantId, Provider)` | Refresh OAuth access token; update stored credential |
| `ProcessIntegrationWebhook(TenantId, Provider, rawPayload, signature)` | Validate, normalise, and route webhook payload |
| `GetTenantIntegrations(TenantId)` | Read active provider configurations for a tenant |
| `GetTenantIntegrationAdminStatus(TenantId)` | Tenant admin status view containing provider, capability, connection status, last sync, diagnostics, capability enabled state, and revoke availability. It must never expose access tokens, refresh tokens, credential references, or provider secrets. |
| `GetIntegrationStatus(TenantId, Provider)` | Connectivity and capability status for a provider |
| `GetIntegrationAuditLog(TenantId, Provider)` | Lifecycle and webhook audit entries |

All commands run in the context of an authenticated tenant. Cross-tenant operations are forbidden.

Tenant admin integration routes:
- `GET /admin/integrations` renders the tenant admin integration status page.
- `GET /admin/integrations/status` returns the same status as JSON for UI refresh/testing.
- `POST /admin/integrations/{provider}/{capability}/revoke` executes the tenant-scoped revoke workflow.

These routes require authenticated tenant context plus `StudioOwner` or `StudioAdmin` role. Missing tenant context fails closed with `tenant.context_required`.

### Webhook rules

1. **Authenticate first:** verify provider signature/HMAC before any domain mutation. Return HTTP 200 immediately on auth failure (prevents provider retry storms and avoids information leakage).
2. **Assign a deterministic idempotency key** from provider-supplied identifiers (e.g. `LiqPay order_id`, `Meta X-Hub-Signature-256` body hash, Telegram `update_id`). Never generate a random key.
3. **Route through inbox** — treat every incoming webhook as an at-least-once delivery.
4. **Normalise at boundary** — map to `ProcessIntegrationWebhook` command with a typed `IntegrationWebhookPayload` record. Never pass raw provider JSON into Application or Domain.
5. **Acknowledge synchronously, process asynchronously** — return 200 within 5 seconds; move processing to background if the handler may take longer.

### Idempotency key conventions

| Provider | Idempotency key source |
|---|---|
| LiqPay | `order_id` + `action` |
| Meta | `X-Hub-Signature-256` hash of raw body |
| Google (webhooks) | `X-Goog-Channel-ID` + `X-Goog-Resource-State` |
| Telegram | `update_id` (per tenant) |

### Retry and dead-letter for external adapters

- Transient provider errors (5xx, timeout): bounded retry with exponential backoff, max 5 attempts.
- Auth failures (401/403): do not retry; emit `ExternalProviderAuthFailed` event and alert.
- Dead-lettered webhooks: stored with full raw payload, signature, and tenant context for manual replay.
- Token refresh failures: mark integration as `Degraded`; retry on next background refresh cycle.

### Payload retention policy

| Payload type | Retention | Notes |
|---|---|---|
| Raw webhook payloads | 30 days | For replay and debugging; never exposed to end users |
| Normalised integration events | Per event retention policy | Same as other domain events |
| OAuth access tokens | Until revocation or expiry + 1 day | Encrypted at rest |
| OAuth refresh tokens | Until revocation | Encrypted at rest; audit on use |
| Provider error responses | 7 days | For diagnostics |

Raw payloads must be stored encrypted. Provider credentials are never included in raw payload retention.

---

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
