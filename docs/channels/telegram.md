# Telegram Channel

Trace IDs: FLOWOS-CHANNEL-TELEGRAM, FLOWOS-TELEGRAM-M0-FOUNDATION

## Overview

Telegram Bot and Telegram Mini App are **client-channel adapters** in FlowOS, not a separate business subsystem.

```
FlowOS.Telegram.* → FlowOS.Application → FlowOS.Domain
```

Domain logic must not reference Telegram-specific concepts. Telegram handlers must call FlowOS application-layer commands/queries or public API endpoints — never bypass the use-case layer.

---

## GitHub Organizational Model

**Epic:** `#154` — Telegram Channel Integration

**Labels:**

| Label | Purpose |
|---|---|
| `domain:telegram` | All Telegram-related issues |
| `domain:telegram-bot` | Telegram Bot adapter sub-domain |
| `domain:telegram-miniapp` | Telegram Mini App sub-domain |
| `risk:tenant-isolation` | Cross-tenant isolation risk present |
| `risk:security` | Security or authentication concern |

**Issue naming convention:**

```
[Telegram][M<n>] <imperative description>
```

Examples:
- `[Telegram][M0] Define Telegram foundation architecture ADR`
- `[Telegram][M1] Implement /start onboarding flow`
- `[Telegram][M2] Add LiqPay payment link generation for Telegram`

**Required checklist items for every Telegram issue:**

- [ ] Tenant isolation impact reviewed
- [ ] Security impact reviewed (bot token, webhook secret, identity binding)
- [ ] Application-layer boundary enforced (no domain bypass)
- [ ] Localization requirements identified (minimum `uk-UA`)
- [ ] Idempotency requirement stated (for commands/callbacks)

**Required checklist items for every Telegram PR:**

- [ ] Bot token and webhook secret not in source code
- [ ] `TenantId` resolved and validated before any tenant-scoped operation
- [ ] No cross-tenant lookup without explicit boundary validation
- [ ] Telegram Bot API SDK referenced only from Infrastructure projects
- [ ] Handler returns HTTP 200 to Telegram regardless of internal outcome

---

## Architecture Boundaries

### Telegram Bot

- Receives updates via **webhook** (not long-polling). See `docs/architecture/telegram-bot-runtime.md`.
- Webhook endpoint lives in `FlowOS.Web` (composition root).
- `TelegramUpdateDispatcher` is an Application-layer service — it does not perform I/O; it delegates to command/query handlers.
- The Telegram Bot API client SDK is an **Infrastructure** dependency only.
- Domain and Application projects must not reference the SDK.

### Telegram Mini App

- A presentation client. Calls FlowOS public API endpoints.
- Must not duplicate business logic owned by the Application layer.
- Tenant identity resolution must happen before any tenant-scoped API call.

### Allowed FlowOS application contracts

Telegram handlers may call:

- `GetClientSchedule`, `CreateBooking`, `CancelBooking`
- `GetMembershipStatus`
- `GetPaymentLink`
- `GetNotifications`
- Any other public Application command/query defined for external clients

### What Telegram must NOT do

- Call domain aggregates or repositories directly.
- Store conversation state in Domain entities.
- Perform cross-tenant lookups without explicit tenant validation.
- Expose bot tokens or webhook secrets outside Infrastructure.
- Handle payment callbacks from Telegram (these must go through the backend payment integration).

---

## Milestone Sequencing

| Milestone | Scope |
|---|---|
| M0 | Foundation: GitHub org, architecture ADR, module boundary rules, tenant isolation design, webhook/secrets strategy |
| M1 | Core Bot/Mini App: `/start`, tenant selection, client binding, schedule view, booking, reminders |
| M2 | Payments: membership status, LiqPay payment link, payment callback via backend |
| M3 | Engagement: achievements, progress notifications, shop/catalog view |
| M4 | Hardening: role/permission hardening, GDPR support, rate limits, audit logging |

---

## Tenant Isolation Requirements

- `TenantId` must be resolved and validated before processing any update.
- Bot configuration (token, webhook secret) is tenant-scoped and stored encrypted.
- Feature flag `ExternalCapability.Messaging` must be enabled for the tenant before any update is processed.
- Updates for unknown or suspended tenants are dropped with logging; HTTP 200 is still returned to Telegram.
- No cross-tenant lookup may be performed from Telegram handlers without explicit tenant boundary validation.

---

## Security Requirements

- Bot token stored only in secrets/configuration — never in source code or logs.
- Webhook secret validated at HTTP middleware level before reaching the dispatcher.
- Telegram identity binding must be tenant-aware (see `#156`).
- Payment callbacks handled by backend payment integration, not Telegram callbacks.

---

## References

- `docs/architecture/telegram-bot-runtime.md` — runtime architecture, update processing, routing, configuration
- `docs/architecture/telegram-identity-binding.md` — identity binding model, lifecycle, EF Core plan, audit
- `docs/architecture/telegram-miniapp-auth.md` — Mini App initData validation, JWT exchange, tenant resolution
- `docs/architecture/telegram-observability.md` — logging, health checks, metrics, audit requirements
- `docs/architecture/notification-architecture.md` — notification pipeline used for Telegram replies
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
- `docs/architecture/module-boundaries.md` — dependency rules enforced by architecture tests
- `docs/planning/development-roadmap.md` — M0–M4 Telegram track
- `#154` — Telegram Channel Integration epic
- `#153` — Telegram GitHub org and documentation foundation (M0)
- `#155` — Telegram Foundation Architecture ADR (M0)
- `#156` — Tenant-aware Telegram identity binding (M1)
- `#157` — Telegram Mini App authentication (M1)
- `#158` — Telegram observability and operations (M1)
- `#159` — Telegram Bot runtime implementation (M1)
