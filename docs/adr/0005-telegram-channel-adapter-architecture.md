# ADR-0005: Telegram Channel Adapter Architecture

- Status: Accepted
- Date: 2026-06-02
- Trace IDs: FLOWOS-TELEGRAM-M0-FOUNDATION, FLOWOS-CHANNEL-TELEGRAM
- Related: #154, #155

## Context

FlowOS needs a Telegram delivery channel to reach clients and studio staff via Telegram Bot and Telegram Mini App. The risk is treating Telegram as a separate product with its own business logic, which would create duplicate invariants, tenant isolation gaps, and maintenance burden.

Telegram integration must be placed so it cannot bypass FlowOS use cases, cannot perform cross-tenant operations without explicit validation, and can evolve independently from core business modules.

## Decision

Telegram Bot and Telegram Mini App are **client-channel adapters**. They call FlowOS application-layer commands/queries; all business logic stays in the domain and application layers.

### Module dependency direction

```
FlowOS.Modules.Telegram.Infrastructure
    → FlowOS.Modules.Telegram.Application
    → FlowOS.Application (commands/queries)
    → FlowOS.Domain

FlowOS.Web
    → FlowOS.Modules.Telegram.Infrastructure  (webhook endpoint registration)
```

Domain and Application projects must not reference `Telegram.Bot` SDK or any Telegram-specific types.

### Webhook over long-polling

Telegram updates are received via **webhook**, not long-polling.

Reasons:
- Stateless receiver compatible with hosted/cloud deployment.
- No background thread required; updates arrive as HTTP POST.
- Simplifies health checks and observability.

Webhook endpoint lives in `FlowOS.Web` (composition root). Each tenant has a distinct webhook path that encodes a secret token: `/telegram/webhook/{tenantToken}`.

### Tenant resolution

Tenant is resolved from the webhook path token before any update is dispatched. Updates for unknown or suspended tenants are dropped silently (HTTP 200 returned to Telegram to prevent retries).

`ExternalCapability.Messaging` feature flag must be enabled for the tenant before an update is processed.

### Bot instance scope (DEC-063)

Two separate bot instances are used:

- **Tenant bot** (this ADR) — per-studio, config in `TenantIntegration { Provider = Telegram }`, webhook path `/telegram/webhook/{tenantToken}`. Used for studio client-facing communications and broadcast.
- **Platform bot** — FlowOS-operated, single instance, config is platform-scoped (no `TenantId`). Used for practitioner personal DMs (cross-studio notifications). Webhook path does not carry a tenant token. Identity binding is `PlatformActorId`-scoped. ~~Platform bot config model is defined when Telegram feature work begins.~~ **Defined and built in FlowOS#4823** (DEC-101): config is `PlatformTelegramBotOptions` — configuration, not a table, because a single FlowOS-operated instance should not have to answer "which row is the real one" — the binding is `PlatformTelegramBinding : IPlatformOwned`, and the webhook is `/telegram/platform-webhook/{token}`, whose path segment only authenticates rather than resolving anything. Its first job is phone verification (#4788); the practitioner DMs named above are still ahead of it. **Registering that webhook with Telegram is a manual operator step, not code** — there is no connect flow to hang a `setWebhook` call off of the way the per-tenant bot does, and this was lost silently once in prod before a health check existed to catch it (#5399: `PlatformTelegramWebhookHealthCheck`, `docs/operations/telegram-setup.md` → *Platform bot webhook*).

### Configuration and secrets

Bot configuration is tenant-scoped and stored as part of `TenantIntegration` with `Provider = Telegram`. Required fields per tenant: `BotToken` (encrypted), `WebhookSecret`, `WebhookPath`, `DefaultLocale`, `EnabledCommands`.

Bot tokens are never logged, never exposed outside Infrastructure, and never stored in source code.

### Application contracts

Telegram handlers may call any public FlowOS application command or query. Specifically:

- `GetClientSchedule`, `CreateBooking`, `CancelBooking`
- `GetMembershipStatus`
- `GetPaymentLink`
- `GetNotifications`

Telegram replies are sent via the Notifications module (`INotificationSender`). Telegram handlers must not call the Bot API SDK directly from Application layer.

### Identity binding

Telegram user identity is bound to a FlowOS contact per tenant. The binding is tenant-scoped: the same Telegram user ID can be bound to different FlowOS contacts in different tenants. See #156 for implementation.

### Security model

- Webhook secret validated at HTTP middleware level before reaching the dispatcher.
- TenantId validated before every tenant-scoped operation.
- No cross-tenant lookup permitted without explicit boundary validation.
- Payment callbacks handled by the backend payment integration, not by Telegram callback queries.
- Telegram-specific DTOs must not leak into Domain entities.

### Idempotency

Each Telegram update carries a unique `update_id`. Duplicate delivery (Telegram retries on non-200) must be handled by checking `update_id` against a processed-updates store or by relying on idempotent command handlers.

## Considered Options

1. **Channel adapter with application-layer contracts** (selected) — Telegram handlers delegate entirely to FlowOS commands/queries; no business logic in Telegram layer.
2. **Telegram as a separate module with own domain** (rejected) — would duplicate booking, membership, and notification logic; introduces cross-tenant risk; significantly higher maintenance surface.
3. **Long-polling bot runner** (rejected) — requires background thread per tenant, complicates health checks, and is harder to scale and observe.

## Consequences

Positive:
- Telegram cannot bypass FlowOS invariants or tenant isolation.
- Bot and Mini App can evolve independently; swapping the transport layer does not affect domain.
- Shared observability, localization, and notification pipeline with other channels.
- Single source of truth for business rules.

Trade-offs:
- Every Telegram handler requires a corresponding FlowOS command/query contract. Cannot shortcut through domain directly.
- Webhook infrastructure requires publicly accessible HTTPS endpoint and Telegram secret rotation capability.

## Rollback / Revisit Criteria

Revisit if:
- Webhook-based delivery proves insufficient for real-time latency requirements after M1 load testing.
- Multi-tenant webhook path model creates operational complexity that outweighs the isolation benefit.

Any change to the channel adapter model requires a new ADR.

## Related Documents

- `docs/channels/telegram.md` — GitHub org model, naming conventions, checklists
- `docs/architecture/telegram-bot-runtime.md` — runtime update processing, routing, localization
- `docs/architecture/module-boundaries.md` — global module dependency rules
- `docs/architecture/notification-architecture.md` — notification pipeline used for Telegram replies
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
- `#156` — Tenant-aware Telegram identity binding
- `#157` — Telegram Mini App authentication
- `#158` — Telegram observability and operations
