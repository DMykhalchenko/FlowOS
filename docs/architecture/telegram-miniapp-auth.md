# Telegram Mini App Authentication

Trace IDs: FLOWOS-TELEGRAM-MINIAPP-AUTH, FLOWOS-AUTH-BOUNDARY, FLOWOS-TENANT-ISOLATION
Related: #157, #154, #155, #156

## Overview

When a user opens the FlowOS Mini App inside Telegram, Telegram passes `initData` — a URL-encoded, HMAC-SHA256-signed payload containing user identity and session metadata. The FlowOS backend is the **only trusted authority** for identity, tenant, role, and session decisions.

**Nothing from the client is trusted without backend validation.** TenantId, ClientId, roles, and permissions are never accepted from the frontend, query string, or localStorage.

---

## Authentication Flow

```
Telegram client
    │  opens Mini App with initData in URL hash
    ▼
FlowOS Mini App (frontend)
    │  POST /api/telegram/miniapp/auth  { initData }
    ▼
TelegramMiniAppAuthService (Application layer)
    │  1. Validate initData HMAC-SHA256 signature
    │  2. Check auth_date expiry (max 5 minutes)
    │  3. Resolve TenantId from request context
    │  4. Resolve or create TelegramIdentityBinding
    │  5. Issue FlowOS JWT (via OpenIddict token endpoint)
    ▼
FlowOS JWT returned to Mini App
    │
    ▼
All subsequent API calls use FlowOS JWT — initData is never sent again
```

---

## initData Validation

Telegram signs `initData` using HMAC-SHA256 with a derived key:

```
secret_key = HMAC-SHA256(key="WebAppData", data=bot_token)
signature  = HMAC-SHA256(key=secret_key, data=data_check_string)
```

Where `data_check_string` is all `initData` fields except `hash`, sorted alphabetically by key, joined with `\n`.

**Service contract:**

```csharp
public interface ITelegramMiniAppAuthService
{
    TelegramInitDataValidationResult ValidateInitData(
        string initData,
        string botToken);
}

public sealed record TelegramInitDataValidationResult(
    bool IsValid,
    TelegramUserInfo? User,
    long AuthDate);

public sealed record TelegramUserInfo(
    long Id,
    string? FirstName,
    string? LastName,
    string? Username,
    string? LanguageCode);
```

**Validation steps:**

1. Parse `initData` as URL-encoded key-value pairs.
2. Extract `hash` — reject if missing.
3. Build `data_check_string` from remaining fields sorted by key.
4. Derive `secret_key` using bot token.
5. Compute expected HMAC — reject if it does not match `hash`.
6. Parse `auth_date` (Unix timestamp) — reject if older than 300 seconds (5 minutes).

`ITelegramMiniAppAuthService` is an Application-layer interface. Infrastructure provides the implementation using `System.Security.Cryptography.HMACSHA256`. The bot token is never passed outside Infrastructure.

---

## Tenant Resolution

TenantId is resolved server-side from request context — never from `initData` or client-supplied parameters.

Resolution strategy (in order):
1. Subdomain: `{tenantSlug}.app.flowos.io` → resolve TenantId from slug.
2. Path prefix: `/t/{tenantSlug}/...` → resolve TenantId from slug.
3. Configured default for a known bot token: the webhook registration maps each `BotToken` to a `TenantId`.

If TenantId cannot be resolved, the auth request is rejected with `401 Unauthorized`. The error must not reveal tenant existence or non-existence to the caller.

---

## Session / JWT Exchange

After validating `initData` and resolving TenantId:

1. Look up or create `TelegramIdentityBinding` for `(TenantId, TelegramUserId)`.
2. Resolve or create the associated FlowOS principal (ClientId or FlowOSUserId).
3. Issue a short-lived FlowOS JWT via OpenIddict custom grant type `telegram_miniapp`.

**Token characteristics:**
- Expiry: 15 minutes (same as standard FlowOS access tokens).
- Refresh token: issued alongside access token for standard silent refresh.
- Claims: standard FlowOS JWT claims (sub, tenant_id, roles, client_id where applicable).
- No Telegram-specific claims are embedded in the JWT.

**OpenIddict integration approach:**

Register a custom grant type `urn:flowos:telegram_miniapp` that accepts validated `TelegramUserInfo` and `TenantId`, looks up the FlowOS principal, and issues tokens using the standard OpenIddict pipeline.

```csharp
// Application layer — called by the custom grant handler
public sealed class IssueTelegramMiniAppSessionCommand
{
    public TenantId TenantId { get; init; }
    public long TelegramUserId { get; init; }
    public TelegramUserInfo UserInfo { get; init; }
}
```

---

## Replay and Tampering Protection

| Risk | Mitigation |
|---|---|
| Replay of valid initData | `auth_date` check — reject if older than 300 seconds |
| Forged initData | HMAC-SHA256 signature validation with bot token |
| Man-in-the-middle | HTTPS enforced; initData only accepted over TLS |
| Stolen JWT | Short expiry (15 min) + refresh token rotation |
| TenantId spoofing | TenantId resolved server-side only, never from client input |
| Cross-tenant identity reuse | TelegramIdentityBinding is (TenantId, TelegramUserId) unique |

---

## Secure Error Handling

| Failure | Response | Log level |
|---|---|---|
| Invalid HMAC signature | 401 — generic auth failure message | Warning |
| Expired auth_date | 401 — generic auth failure message | Information |
| Unknown TenantId | 401 — generic auth failure message | Warning |
| Binding lookup failure | 500 — internal error | Error |
| No associated FlowOS principal | 403 — account not linked | Information |

Error messages returned to the Mini App must be localized (minimum `uk-UA`) and must not reveal internal identifiers, tenant names, or binding state.

---

## Test Plan

| Scenario | Type | Expected |
|---|---|---|
| Valid initData, known tenant | Unit | 200, JWT issued |
| Valid initData, auth_date = 301s ago | Unit | 401 |
| Tampered hash | Unit | 401 |
| Missing hash field | Unit | 401 |
| Unknown tenant slug | Integration | 401 |
| TelegramUserId not yet bound | Integration | 403 with account-not-linked error |
| Valid initData, Active binding | Integration | 200, JWT with correct tenant claim |
| Cross-tenant: same TelegramUserId, two tenants | Integration | Each returns tenant-scoped JWT |

---

## References

- `docs/adr/0005-telegram-channel-adapter-architecture.md` — channel adapter decisions
- `docs/architecture/telegram-identity-binding.md` — identity binding model
- `docs/architecture/telegram-bot-runtime.md` — runtime architecture
- `docs/architecture/tenant-strategy.md` — tenant isolation rules
- `#155` — Telegram Foundation Architecture ADR
- `#156` — Tenant-Aware Telegram Identity Binding
