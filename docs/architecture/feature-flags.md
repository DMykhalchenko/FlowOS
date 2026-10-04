# Feature Flags

Trace ID: TRC-FEATURE-FLAGS-001

> This is the **mechanism** (scopes, provider conventions, plan gating). For the **policy** — what must
> be flagged, default-off, and the introduce/enable/remove lifecycle — see
> `docs/process/feature-flags.md` (TRC-PROC-FEATURE-FLAGS-001). The **release flag** that policy relies
> on is not built yet: `Microsoft.FeatureManagement` below is named but unwired — tracked as #6980.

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

**There is ONE paid subscription, not a tier ladder** — `docs/domain/decision-log.md` DEC-093 (owner
correction 2026-08-26), superseding DEC-088. The 500 / 2700 / 5000 UAH figures are its billing
**periods**, not tiers. What the subscription unlocks:

- Shop (#3181)
- Gamification / Achievements (#3182)
- Online payment-provider connect (#4337) — LiqPay / Monobank. Cash, manual record and the in-person
  terminals — PrivatBank «Термінал» and monobank «Термінал by mono» (DEC-151) — stay free permanently
  (`PaymentProviderRail.IsOnline` is false for both).
- Non-revenue integrations (e.g. Telegram reminders, Google Calendar sync) stay core/Free, ungated.

AI Assistant and Advanced Analytics were DEC-088 "Бізнес tier" examples and **do not exist in code**
(#4333's own "Next Action"), so no flag is registered for them — a flag with zero callers is a guard
that decides nothing. When one is built, gate it with the plan-agnostic
`IProEntitlementQuery.IsProAsync` (`FlowOS.BuildingBlocks.Application.Entitlements`) — the check every
Shop / Gamification / payment-provider gate already uses.

**Do not reach for `IsAtLeastAsync` / `SubscriptionTierRank` (#4476).** They were built for DEC-088's
ladder and have **no consumer** — measured 2026-09-01, the chain `IsAtLeastAsync` →
`Subscription.GrantsAtLeast` → `SubscriptionTierRank` is wired end to end with nothing calling the top
of it, against 35 references to `IsProAsync` — and are retained only as a documented dead mechanism. Gating a new capability with them would make it unreachable, because no
plan grants more than another: `Subscription.GrantsPro` reads `Status` and never `Plan`.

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

### Payment providers (`IPaymentFeatureFlags`)

Which studio payment providers the settings tab offers is `IPaymentFeatureFlags` (`StaticPaymentFeatureFlags`,
#2874) — a platform-wide list, not a per-tenant capability. One entry depends on configuration (#6406, DEC-151):
`MonobankTerminal` is offered only while `MonobankTerminal:IntegratorId` is set, because monobank issues that id
to FlowOS and no Tap-to-Phone charge can be built without it. Blank on every stand until monobank issues it —
deliberately not a required environment key.

## Rules

- feature flags do not replace authorization
- tenant context required for tenant-scoped flags
- flag state changes should be auditable
