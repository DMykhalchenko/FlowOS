# Telegram Observability and Operations

Trace IDs: FLOWOS-TELEGRAM-OBSERVABILITY, FLOWOS-TENANT-ISOLATION
Related: #158, #154, #155

## Overview

Observability for Telegram integration must respect FlowOS tenant isolation — log entries, metrics, and audit records must never mix data across tenants or expose one tenant's Telegram activity to another.

---

## Logging

### Required structured properties

Every log entry produced by Telegram integration code must include:

| Property | Type | Notes |
|---|---|---|
| `TenantId` | string (GUID) | Always. Never log without tenant context. |
| `TelegramUpdateId` | long | Unique update identifier from Telegram for correlation |
| `UpdateType` | string | `message`, `callback_query`, `my_chat_member`, etc. |
| `HandlerType` | string | Name of the handler processing the update |
| `CorrelationId` | string (GUID) | FlowOS request correlation ID |

### Rules

- `TelegramUserId` must **not** appear in log messages at `Information` or lower — only at `Debug` level behind a feature flag.
- `TelegramChatId` must not appear in production logs.
- Bot token, webhook secret, and `initData` values must never appear in any log.
- All Telegram-originating log entries must use the structured logger; no raw `Console.WriteLine` or string interpolation.

### Log levels

| Situation | Level |
|---|---|
| Update received and dispatched | Debug |
| Handler completed successfully | Debug |
| Update skipped (unknown tenant, suspended) | Information |
| Handler returned expected business error | Information |
| Duplicate update_id detected and skipped | Information |
| Handler threw unexpected exception | Error |
| Webhook registration failed | Error |
| initData validation failed | Warning |

---

## Health Checks

### Webhook registration health

A dedicated health check (`TelegramWebhookHealthCheck`) verifies that the Telegram Bot API reports the webhook URL as correctly registered for each active tenant bot.

- Category: `degraded` (not `unhealthy`) when webhook is not registered — the app can still serve other requests.
- Checked on `/health/deep` endpoint only — not on `live` or `ready`.
- Results are tenant-scoped: one check per active tenant bot.
- Bot API calls are cached for 60 seconds to avoid rate-limiting on repeated health queries.

### Capability flag health

A lightweight check verifies that the `ExternalCapability.Messaging` feature flag configuration is readable for active tenants. Fails as `degraded` if the flag store is unreachable.

---

## Metrics

All metrics use the `flowos_telegram_` prefix and carry a `tenant_id` label.

| Metric | Type | Labels | Description |
|---|---|---|---|
| `flowos_telegram_updates_received_total` | Counter | `tenant_id`, `update_type` | Total Telegram updates received via webhook |
| `flowos_telegram_updates_processed_total` | Counter | `tenant_id`, `update_type`, `handler` | Updates successfully processed |
| `flowos_telegram_updates_failed_total` | Counter | `tenant_id`, `update_type`, `error_type` | Updates that resulted in handler error |
| `flowos_telegram_updates_skipped_total` | Counter | `tenant_id`, `reason` | Updates skipped (duplicate, unknown tenant, disabled) |
| `flowos_telegram_handler_duration_seconds` | Histogram | `tenant_id`, `handler` | Handler processing duration |
| `flowos_telegram_miniapp_auth_total` | Counter | `tenant_id`, `result` (`success`/`invalid`/`expired`) | Mini App auth attempts |
| `flowos_telegram_identity_bindings_active` | Gauge | `tenant_id` | Count of Active identity bindings per tenant |

**Cardinality note:** `tenant_id` is a required label. Do not add `telegram_user_id` or `telegram_chat_id` as metric labels — cardinality would be unbounded.

---

## Audit Requirements

The following operations must produce audit log entries (via the FlowOS audit pipeline):

| Operation | Audit entry content |
|---|---|
| `TelegramIdentityBindingCreated` | TenantId, TelegramUserId (hashed), BindingId, timestamp |
| `TelegramIdentityBindingUpdated` (client linked) | TenantId, BindingId, ClientId, timestamp |
| `TelegramIdentityBindingRevoked` | TenantId, BindingId, reason, revoking actor, timestamp |
| `TelegramMiniAppSessionCreated` | TenantId, BindingId, session expiry, timestamp |
| Webhook registration change | TenantId, action (registered/deregistered), timestamp |
| Bot token rotation | TenantId, timestamp (no token value in audit log) |

`TelegramUserId` in audit log entries is stored as HMAC-SHA256(`TelegramUserId`, tenant-specific salt) — not in plain form. This prevents cross-tenant correlation of Telegram identities via audit log access.

---

## Operational Diagnostics

### update_id deduplication

The Telegram runtime must maintain a processed `update_id` store (Redis or EF Core table) per tenant. Metrics (`flowos_telegram_updates_skipped_total` with `reason=duplicate`) expose deduplication hit rate. Alert if rate exceeds 5% of received updates over a 5-minute window.

### Webhook gap detection

If no updates are received for a tenant's active bot within a configurable idle window (default 30 minutes), a diagnostic log entry at `Information` level is emitted. This is not an alert — it distinguishes "no activity" from "webhook not receiving."

### Bot API rate limit tracking

When the Telegram Bot API returns `429 Too Many Requests`, log at `Warning` with `retry_after` value. Track via `flowos_telegram_updates_failed_total` with `error_type=rate_limited`. Implement exponential backoff per tenant.

---

## References

- `docs/architecture/telegram-bot-runtime.md` — runtime update processing
- `docs/architecture/telegram-identity-binding.md` — binding model and audit expectations
- `docs/operations/observability-audit.md` — FlowOS observability baseline
- `docs/operations/health-checks.md` — FlowOS health check conventions
- `#155` — Telegram Foundation Architecture ADR
- `#156` — Tenant-Aware Telegram Identity Binding
