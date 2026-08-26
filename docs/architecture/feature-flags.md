# Feature Flags

Trace ID: TRC-FEATURE-FLAGS-001


Use `Microsoft.FeatureManagement`.

## Flag Scopes

- per-tenant feature toggles
- beta feature rollout
- SaaS plan-based feature access
- emergency kill switches

## Rollout Strategy

- dark launch
- internal enablement
- limited tenant rollout
- broader rollout after telemetry validation

## Kill Switch Strategy

- immediate disable path for unstable capabilities
- documented owner and rollback procedure per critical flag

## SaaS Plan Features

Examples, resolved to the three-tier ladder (`SubscriptionPlan.Starter/Pro/Business`) by
`docs/domain/decision-log.md` DEC-088:
- Shop — Розвиток (`Pro`) tier
- Gamification — Розвиток (`Pro`) tier
- AI Assistant — Бізнес tier
- Advanced Analytics — Бізнес tier
- Integrations — split: payment-provider connect is Старт-gated (revenue); non-revenue integrations
  (e.g. Telegram reminders, Google Calendar sync) stay core/Free, ungated

None of AI Assistant, Advanced Analytics, or the revenue-adjacent Integrations slice exist in code
yet (#4333's own "Next Action"), so no flag is registered here for them — a flag with zero callers
is a guard that decides nothing. When one of the three is built, gate it with
`IProEntitlementQuery.IsAtLeastAsync(subject, ProTier.Business, ct)` (#4476,
`FlowOS.BuildingBlocks.Application.Entitlements`) — the tier-rank-aware check, not the plain
`IsProAsync` any-paid-tier check every Shop/Gamification/payment-provider gate already uses.

## Provider / Capability Flag Conventions

External provider integrations are gated by `ExternalCapability` flags. These are distinct from general feature flags — they represent whether a provider integration is licensed, configured, and active for a tenant.

### Naming convention

```
ExternalCapability.<Provider>
```

| Flag | Controls |
|---|---|
| `ExternalCapability.Meta` | Meta (Facebook/Instagram) webhook and API access |
| `ExternalCapability.Google` | Google OAuth, Calendar sync, Analytics, Tag Manager |
| `ExternalCapability.Telegram` | Telegram Bot and Mini App for this tenant |
| `ExternalCapability.LiqPay` | LiqPay checkout and webhook processing |
| `ExternalCapability.Messaging` | General messaging channel capability (Telegram, Messenger) |

### Check pattern

```csharp
// Always check before any provider operation in Application layer
if (!await _capabilityRegistry.IsEnabledAsync(tenantId, ExternalCapability.Telegram))
    return Result.Failure("integration.telegram.not_enabled");
```

### Rules

- `ExternalCapability` flags are **always tenant-scoped** — there is no global enable/disable that bypasses per-tenant settings.
- Capability flags are distinct from SaaS plan flags. A tenant on the correct plan may still have a capability disabled if they haven't configured the provider.
- Changing a capability flag state is audited (see `docs/security/audit-system.md`).
- Capability flag checks are the first guard in any integration command handler — before domain validation, before provider API calls.
- Infrastructure must not call provider APIs when the capability flag is disabled, even if credentials are present.

## Rules

- feature flags do not replace authorization
- tenant context required for tenant-scoped flags
- flag state changes should be auditable
