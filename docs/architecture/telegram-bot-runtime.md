# Telegram Bot Runtime Foundation

Trace IDs: FLOWOS-TELEGRAM-BOT-RUNTIME
Related: #159, #154

## Purpose

Define the runtime architecture for Telegram Bot integration in FlowOS: how incoming Telegram updates are received, routed, and processed while preserving tenant isolation and respecting FlowOS application-layer contracts.

---

## 1. Runtime Architecture

FlowOS receives Telegram updates via **webhook** (not long-polling). Telegram delivers each update as an HTTP POST to a registered URL; the bot runtime receives it and dispatches it to application handlers.

```
Telegram servers
    │ HTTPS POST /telegram/webhook/{tenantToken}
    ▼
FlowOS Web (Webhook Endpoint)
    │ parse update, resolve tenant
    ▼
TelegramUpdateDispatcher (Application layer)
    │ route by update type
    ▼
Command / Callback / Message Handler
    │ use FlowOS application contracts
    ▼
Domain / Notifications / CRM / etc.
```

**Key design rules:**

- The webhook endpoint lives in `FlowOS.Web` (composition root), not in domain or application layers.
- `TelegramUpdateDispatcher` is an application-layer service. It does not perform I/O directly; it delegates to application command/query handlers.
- The Telegram Bot API client (`Telegram.Bot` SDK or equivalent) is an infrastructure dependency. Domain and Application projects must not reference it.
- All tenant resolution happens before dispatch. An update for an unknown or suspended tenant is dropped with logging; no error is returned to Telegram (returning 200 prevents Telegram from retrying).

---

## 2. Update Processing

Telegram sends a stream of `Update` objects. Each update has exactly one populated field indicating its type.

**Supported update types for M1 baseline:**

| Update type | FlowOS intent |
|---|---|
| `message` | Incoming text commands and user interactions |
| `callback_query` | Inline keyboard button responses |
| `my_chat_member` | Bot added/removed from a chat (lifecycle events) |

**Processing contract:**

1. Parse `Update` from request body.
2. Resolve `TenantId` from the webhook path token or a registered mapping.
3. Validate tenant is active and Telegram capability is enabled.
4. Dispatch to the appropriate handler via `TelegramUpdateDispatcher`.
5. Acknowledge to Telegram with HTTP 200 regardless of internal outcome (Telegram does not retry on 5xx from webhook).
6. Log failures internally.

**Idempotency:** Each update carries a unique `update_id`. Duplicate delivery (Telegram retries on non-200) must be handled by checking `update_id` against a processed set or relying on idempotent command handlers.

---

## 3. Routing

Routing is determined by the update type and the message content.

**Command routing** (text messages starting with `/`):

```
/start      → TelegramBotStartCommandHandler
/help       → TelegramBotHelpCommandHandler
/<custom>   → registered command table (loaded per-tenant)
```

**Routing rules:**

- Routes are registered as a table in the Application layer. Infrastructure resolves them; Domain does not know about routes.
- Unknown commands receive a standard "unknown command" reply using the notification pipeline.
- Callback queries route by `data` field prefix (e.g., `booking:confirm:123`).
- All routing is tenant-scoped: two tenants may register different commands for the same prefix.

**Interface contract:**

```csharp
public interface ITelegramUpdateHandler
{
    bool CanHandle(Update update);
    Task HandleAsync(TenantId tenantId, Update update, CancellationToken cancellationToken);
}
```

Implementations live in Application; they call FlowOS commands/queries and must not call Telegram Bot API directly. Telegram replies (send message, answer callback) are routed via the Notifications module.

---

## 4. Localization

Telegram Bot messages must respect FlowOS tenant localization settings.

**Rules:**

- User-facing reply text is never hardcoded in handlers. All text is resolved via the FlowOS localization pipeline (`ILocalizer` or equivalent).
- The default locale for a bot interaction is:
  1. The user's preferred locale (if FlowOS can resolve the Telegram user to a FlowOS user with a saved locale preference).
  2. The tenant's default locale.
  3. `en` as fallback.
- Template keys follow FlowOS notification template naming: `telegram.command.start.reply`, `telegram.error.unknown_command`, etc.
- Inline keyboard button labels are localized via the same pipeline.
- No Telegram-specific translation files are maintained separately; all copy lives in the shared FlowOS localization resource set.

---

## 5. Configuration

Bot configuration is tenant-scoped and stored as part of the Integration settings (via `TenantIntegration` with `Provider = Telegram`).

**Required settings per tenant:**

| Setting | Description |
|---|---|
| `BotToken` | Telegram Bot API token (stored encrypted, referenced by `AccessTokenRef`) |
| `WebhookSecret` | Telegram webhook secret header value for request validation |
| `WebhookPath` | Registered URL suffix for this tenant's bot |
| `DefaultLocale` | Fallback locale for bot messages |
| `EnabledCommands` | Allowlist of enabled command prefixes for this tenant |

**Configuration access rules:**

- Bot tokens are never exposed outside the Infrastructure layer.
- Webhook secret is validated at the HTTP middleware level before the update reaches `TelegramUpdateDispatcher`.
- Configuration is read via `ITelegramBotConfigurationProvider` (Application interface); Infrastructure resolves it from the `TenantIntegration` registry.
- Feature flag `ExternalCapability.Messaging` must be enabled for the tenant before any update is processed.

---

## 6. Integration Boundaries

The Telegram module integrates with FlowOS via the following cross-module contracts:

| Dependency | Purpose | Coupling |
|---|---|---|
| Notifications module | Deliver replies and outbound messages via the notification pipeline | Via `INotificationSender` abstraction |
| CRM module | Resolve/create FlowOS contact from Telegram user identity | Via `IContactResolver` abstraction |
| Platform / Auth | Resolve tenant context from webhook token | Via `ITenantResolver` in web layer |
| Integration registry | Validate capability enabled, read bot config | Via `IProviderCapabilityRegistry` and `ITenantIntegrationRepository` |

**What the Telegram module must NOT do:**

- Call the Telegram Bot API SDK directly from Application or Domain layers.
- Store conversation state in Domain entities (use a dedicated `TelegramConversationState` infrastructure store if needed).
- Reference foreign module internal types.

---

## 7. References

- `docs/architecture/notification-architecture.md` — notification pipeline that Telegram replies flow through
- `docs/architecture/tenant-strategy.md` — tenant isolation rules that apply to all bot interactions
- `docs/architecture/module-boundaries.md` — dependency rules enforced by architecture tests
- `#154` — Telegram Channel Integration epic
- `#156` — Tenant-aware Telegram identity binding (security review required before implementation)
- `#157` — Telegram Mini App Authentication (security review required before implementation)
