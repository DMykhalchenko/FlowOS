# Telegram Identity Binding

Trace IDs: FLOWOS-TELEGRAM-IDENTITY-BINDING, FLOWOS-TELEGRAM-M0-FOUNDATION, FLOWOS-TENANT-ISOLATION
Related: #156, #154, #155

## Overview

A `TelegramIdentityBinding` records that a specific Telegram user (identified by `TelegramUserId`) is linked to a FlowOS contact (`ClientId`) and optionally a FlowOS user account (`FlowOSUserId`) within a specific tenant.

The binding is **always tenant-scoped**. The same Telegram user ID may legitimately appear in multiple tenants; each binding is independent.

---

## Entity Model

```csharp
public sealed class TelegramIdentityBinding : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public long TelegramUserId { get; private set; }
    public long? TelegramChatId { get; private set; }  // private chat with bot
    public Guid? ClientId { get; private set; }        // resolved FlowOS contact
    public Guid? FlowOSUserId { get; private set; }    // resolved FlowOS user account (optional)
    public TelegramBindingStatus Status { get; private set; }
    public string? DisplayName { get; private set; }   // Telegram first_name + last_name snapshot
    public string? LanguageCode { get; private set; }  // Telegram user locale hint
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? LastSeenAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
}

public enum TelegramBindingStatus
{
    Pending,   // binding initiated, identity not yet confirmed
    Active,    // binding confirmed and in use
    Revoked    // binding revoked by admin or user request
}
```

**Rules:**
- `TelegramUserId` is the Telegram API `user.id` field — always present, long integer.
- `TelegramChatId` is the private chat `chat.id` — may differ from `TelegramUserId` in group contexts; used for outbound messages.
- `ClientId` is nullable — a Telegram user may interact before being linked to a FlowOS contact.
- `FlowOSUserId` is nullable — links to a staff/admin FlowOS user account when applicable.
- `DisplayName` and `LanguageCode` are informational snapshots, not authoritative identity data.

---

## Tenant-Aware Uniqueness

The combination `(TenantId, TelegramUserId)` is unique. One Telegram user can have at most one binding per tenant.

EF Core configuration:

```csharp
builder.HasIndex(x => new { x.TenantId, x.TelegramUserId })
       .IsUnique()
       .HasDatabaseName("IX_telegram_identity_bindings_tenant_user");
```

All queries on `TelegramIdentityBinding` must filter by `TenantId` first:

```csharp
// Correct — TenantId is always the first filter
await _db.TelegramIdentityBindings
    .Where(b => b.TenantId == tenantId && b.TelegramUserId == telegramUserId)
    .FirstOrDefaultAsync();

// NEVER — cross-tenant lookup
await _db.TelegramIdentityBindings
    .Where(b => b.TelegramUserId == telegramUserId)  // missing TenantId
    .FirstOrDefaultAsync();
```

---

## Binding Lifecycle

```
[Telegram /start received]
         │
         ▼
    Pending binding created
    (TelegramUserId + TenantId known, ClientId = null)
         │
         ▼
    Client linking performed
    (ClientId resolved via phone number, FlowOS lookup, or manual admin match)
         │
         ▼
    Active
         │
         ▼  (admin revocation or GDPR deletion request)
    Revoked
```

Transitions:
- `Pending → Active`: `BindTelegramIdentity` command with resolved `ClientId`.
- `Active → Revoked`: `RevokeTelegramBinding` command.
- `Revoked` is terminal — a new `Pending` binding must be created for re-binding.

---

## Application-Layer Contracts

| Contract | Direction | Purpose |
|---|---|---|
| `ResolveTelegramBinding(TenantId, TelegramUserId)` | Query | Find Active binding for incoming update |
| `BindTelegramIdentity(TenantId, TelegramUserId, ClientId)` | Command | Link Telegram user to FlowOS contact |
| `RevokeTelegramBinding(TenantId, TelegramUserId)` | Command | Revoke binding (admin or GDPR) |
| `UpdateLastSeen(TenantId, TelegramUserId)` | Command | Update `LastSeenAt` on each interaction |

All commands and queries live in the Application layer. Infrastructure resolves them from EF Core. Domain does not reference Telegram-specific types.

---

## Domain Events

| Event | Raised when |
|---|---|
| `TelegramIdentityBindingCreated` | A new Pending binding is created |
| `TelegramIdentityBindingUpdated` | ClientId or FlowOSUserId is linked (Pending → Active) |
| `TelegramIdentityBindingRevoked` | Binding is revoked |

---

## EF Core Migration Requirements

- Table: `telegram_identity_bindings`
- Required columns: `id`, `tenant_id`, `telegram_user_id`, `telegram_chat_id`, `client_id`, `flow_os_user_id`, `status`, `display_name`, `language_code`, `created_at`, `updated_at`, `last_seen_at`, `revoked_at`
- Unique index: `(tenant_id, telegram_user_id)`
- Index for outbound message lookup: `(tenant_id, telegram_chat_id)` where `status = Active`
- Row-level tenant filter on all queries

Migration must be created in `FlowOS.Modules.Telegram.Infrastructure` migrations folder. No cross-module table access.

---

## Security and Privacy Constraints

- `TelegramUserId` is never stored outside `telegram_identity_bindings` in plain form. It is not a user-visible identifier within FlowOS.
- `DisplayName` and `LanguageCode` are snapshots for UX only; they must not be used as authoritative identity attributes.
- GDPR deletion request must revoke the binding and null-out `DisplayName`, `LanguageCode`, `TelegramChatId` (soft anonymisation). `TelegramUserId` is retained in revoked state for audit integrity, with a retention policy decision required at M4.
- Audit log must record: binding creation, client linking, revocation, and last-seen updates that change date by more than 24 hours (to avoid per-message audit noise).

---

## Cross-Tenant Lookup Mitigations

All infrastructure query methods must:
1. Accept `TenantId` as a required parameter — never optional.
2. Apply `TenantId` as the first predicate in any LINQ/SQL query.
3. Throw `InvalidOperationException("telegram.binding.tenant_required")` if `TenantId` is default/empty.

Architecture tests must verify no query method signature omits `TenantId`.

---

## References

- `docs/adr/0005-telegram-channel-adapter-architecture.md` — channel adapter decisions
- `docs/architecture/telegram-bot-runtime.md` — runtime update processing
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
- `docs/channels/telegram.md` — GitHub org model and checklists
- `#155` — Telegram Foundation Architecture ADR (accepted)
- `#157` — Telegram Mini App Authentication (uses identity binding)
