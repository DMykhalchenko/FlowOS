# Integration Guidelines

## Core Principles

- Integrations are boundary adapters, not core domain owners.
- Webhooks are verified before state changes.
- Handlers are idempotent and retry-safe.
- Integration events use stable contracts and versioning strategy.

## Webhook Handling

- Validate signature and source authenticity.
- Parse, normalize, and map payloads through integration boundary.
- Persist processing state to avoid duplicates.

## Retries and Idempotency

- Use bounded retries for transient failures.
- Use idempotency keys/correlation identifiers.
- Duplicate and out-of-order events must be safe.

## Payload Versioning

- Keep explicit contract versions.
- Apply anti-corruption mapping when provider schema changes.

## Integration-Specific Notes

### LiqPay
- signature validation mandatory
- webhook + reconciliation flow
- payment state transitions auditable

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

## Integration Events

- publish normalized integration events to internal contexts
- avoid exposing provider-specific raw internals across contexts
