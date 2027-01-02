# Feature Flags

Trace ID: TRC-FEATURE-FLAGS-001

> This is the **mechanism** (release flags, scopes, provider conventions, plan gating). For the
> **policy** — what must be flagged, default-off, and the introduce/enable/remove lifecycle — see
> `docs/process/feature-flags.md` (TRC-PROC-FEATURE-FLAGS-001).

## Release Flags (`IReleaseFlagGate`)

A **release flag** is a default-off toggle that lets unfinished **user-visible** behaviour be merged to
`main` and promoted while staying dark, until its owner flips it on. It is the mechanism that lets
`main` be released on any day, built in #6980. It is deliberately **distinct** from the other gates below and
answers a question none of them does — *is this behaviour finished and verified enough to be seen?* — so
do not reach for `ExternalCapability`, `IPaymentFeatureFlags` or `IsProAsync` to hide incomplete work.

| Piece | Where | What it is |
|---|---|---|
| `IReleaseFlagGate.IsEnabled(ReleaseFlag)` | `FlowOS.BuildingBlocks.Application.Releases` | the single injected read path, usable from Web and Application (BuildingBlocks is referenced by every module) |
| `ReleaseFlag` | same | a declared flag carrying its `Name`, `Owner`, `RemovalDeadline` and `Purpose` |
| `ReleaseFlags.All` | same | the catalogue of declared flags the lifecycle guards run over |
| `ReleaseFlagGate` | `FlowOS.BuildingBlocks.Infrastructure.Releases` | config-backed implementation, registered singleton via `AddReleaseFlags()` |

**Shape, and why.** The read is **synchronous and global** — a release flag is in-memory configuration,
not a tenant- or subject-scoped store query — which is itself how a reader tells it apart from
`IsProAsync` (async, actor-scoped) and the provider capability registry (async, per-tenant). A flag is
read by its typed `ReleaseFlag`, never by a bare string, so every flag has a declaration that records an
owner and a removal deadline.

**Config convention — default-off.** A flag is named `Release.<Area>.<Behaviour>` and read from
configuration at `Release:<Area>:<Behaviour>`:

```jsonc
// appsettings.*.json on the stand where the behaviour is ready to be seen
"Release": { "Scheduling": { "RecurringSlots": true } }
```

A key that is absent — or set to anything that does not parse as boolean `true` (`true`/`True` count;
`1`, `yes`, `on` do not) — resolves to `false`. Unfinished code is therefore dark on every stand until a
stand's configuration explicitly turns it on; a flag defaults off with no configuration at all. Reading the live `IConfiguration` means a config reload flips a flag
without redeploying the binary.

**Declaring one.** Add a `static readonly ReleaseFlag` to `ReleaseFlags` and include it in `All`:

```csharp
public static readonly ReleaseFlag SchedulingRecurringSlots = new(
    name: "Release.Scheduling.RecurringSlots",
    owner: "platform-scheduling",          // who flips it on and removes it
    removalDeadline: new DateOnly(2026, 11, 30),
    purpose: "recurring-slot editing until the flow is complete and staging-verified");
```

The constructor rejects a name that is not `Release.<Area>.<Behaviour>`, an empty owner, or an empty
purpose — so a malformed flag cannot be declared. The registry guards
(`ReleaseFlagRegistryTests`) then enforce unique names and, crucially, **fail the build once any flag is
past its `RemovalDeadline`** — the "remove" lifecycle stage is not optional, and a flag left in after its
deadline cannot decay silently into a dead mechanism (the `IsAtLeastAsync` case below is exactly that
failure mode).

**Declaring a flag also changes two lists outside `ReleaseFlags`.** flowos-ops forwards each declared flag into
every stand compose from `deploy/flowos/release-flags.txt`, a copy of `ReleaseFlags.All` (flowos-ops#2261); a
flag missing from it ships unforwarded and so dark forever (flowos-ops#2258). That file is not in this repo,
so a mirror sits beside the unit tests: `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`.
`ReleaseFlagOpsListTests` fails when the mirror differs from the `Name`s in `ReleaseFlags.All`, and also when the
mirror differs from the flowos-ops file, if a checkout is present (`FLOWOS_OPS_DIR`, else the sibling
`../flowos-ops`; skipped otherwise, so CI without that checkout checks only the first half). When you declare or
remove a flag, change `ReleaseFlags.cs`, `ops-release-flags.txt` and flowos-ops `deploy/flowos/release-flags.txt`
together.

**Both states are tested.** `ReleaseFlagGateTests` exercises the off (default and explicit) and on
states; any real flag's on/off paths get the same treatment, because users meet the off state in
production until the flip. A hotfix never depends on a flag's position (`docs/process/feature-flags.md`).

**Why `IConfiguration`, not `Microsoft.FeatureManagement`.** The architecture formerly named
`Microsoft.FeatureManagement` but never wired it. A release flag needs an owner and a removal deadline
recorded *where it is declared* — which `Microsoft.FeatureManagement`'s bare config strings have no place
for, so a typed `ReleaseFlags` registry is required regardless — and it needs a focused, synchronous,
distinct read path rather than a general `IFeatureManager.IsEnabledAsync(string)` that would blur into
the other gates. A one-line config read over the typed registry is the smaller, more testable mechanism
and adds no package, so it is what #6980 built. The decision is recorded as
[ADR-0023](../adr/0023-release-flags-on-configuration-not-microsoft-featuremanagement.md).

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
