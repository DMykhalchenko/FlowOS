# ADR-0023: Release Flags Built on `IConfiguration` and a Typed Registry, Not `Microsoft.FeatureManagement`

Trace ID: TRC-FEATURE-FLAGS-001
Status: Accepted
Related: #6980 (this decision / the mechanism), #6964 (epic: weekly release windows), #6966 (survey that
found the gap), `docs/architecture/feature-flags.md` (the mechanism), `docs/process/feature-flags.md`
(TRC-PROC-FEATURE-FLAGS-001, the policy this depends on)

## Context

The weekly release window (`docs/process/project-management/release-windows.md`) requires that unfinished
user-visible behaviour can be merged to `main` and promoted while staying dark, so the window never has to
choose between shipping broken behaviour and slipping. The policy that governs this — default-off,
introduce/enable/remove lifecycle — is `docs/process/feature-flags.md`. It depended on a **release-flag
mechanism that did not exist**: `docs/architecture/feature-flags.md` named `Microsoft.FeatureManagement`
but it was never wired — no package reference, no `IFeatureManager`, no config section (surveyed for
#6966, 2026-10-04). FlowOS's only runtime gates were `ExternalCapability` (per-tenant provider licensing),
the static provider lists (`IIntegrationFeatureFlags` / `IPaymentFeatureFlags`), and
`IProEntitlementQuery.IsProAsync` (paid-plan gating) — none of which answers *is this behaviour finished
and verified enough to be seen?*

The acceptance criteria for the mechanism (#6980) are specific: a flag's **owner and removal deadline must
be recorded where the flag is declared**; the read must be a **single injected abstraction** usable from
Web and Application; it must be **default-off**; and it must stay **genuinely distinct** from the three
gates above.

## Decision

Build the release flag on `IConfiguration` and a typed in-code registry, and **do not** wire
`Microsoft.FeatureManagement`.

- `ReleaseFlag` (`FlowOS.BuildingBlocks.Application.Releases`) — a typed, validated flag carrying `Name`
  (`Release.<Area>.<Behaviour>`), `Owner`, `RemovalDeadline` and `Purpose`.
- `ReleaseFlags.All` — the catalogue the lifecycle guards run over (unique names; build fails once a flag
  is past its removal deadline).
- `IReleaseFlagGate.IsEnabled(ReleaseFlag)` — the single injected read path, **synchronous and global**,
  in BuildingBlocks (reachable by every module and Web), the same placement as `IProEntitlementQuery`.
- `ReleaseFlagGate` (`...Infrastructure.Releases`) — reads `Release:<Area>:<Behaviour>` from
  `IConfiguration`; an absent or non-`true` value is `false` (default-off). Registered singleton via
  `AddReleaseFlags()`.

## Rationale

1. **Owner and removal deadline must live where the flag is declared.** `Microsoft.FeatureManagement`
   addresses flags as bare config strings with no place for this metadata, so a typed registry is required
   *regardless* of whether FM is present — FM would be redundant scaffolding over the thing actually doing
   the work.
2. **A focused, synchronous, global read keeps the release flag distinct from the other gates.** The other
   gates are async and scoped (per tenant, per subject). A release flag is in-memory configuration, not a
   store query; a sync global `IsEnabled` makes that difference visible at every call site, where
   `IFeatureManager.IsEnabledAsync(string)` would blur into general feature management.
3. **Smaller, more testable, no new package.** A one-line config read over the typed registry adds no
   dependency to wire, audit, or keep version-aligned, honouring "make small, vertical, bounded changes"
   (`AGENTS.md`). Both flag states are unit-testable against an in-memory `IConfiguration`.

## Consequences

- `docs/architecture/feature-flags.md` is updated: the "`Microsoft.FeatureManagement` is named but
  unwired" framing is replaced by this mechanism. That library is not adopted.
- Enabling a flag is a configuration change (`appsettings.*` / stand config), picked up from the live
  `IConfiguration` without redeploying the binary. There is **no UI and no audit trail** for flipping a
  release flag — deliberately: it is a developer/operator release gate, not a tenant-facing capability
  (contrast `ExternalCapability`, whose changes are audited). If a release flag ever needs auditing or a UI,
  that is a new decision, not an assumption this one carries.
- Release flags are **platform/global**. If a flag ever needs tenant scope it reuses the tenant-scoped
  capability pattern (`ExternalCapability`), not a parallel per-tenant release mechanism.
- The removal-deadline guard makes the "remove" lifecycle stage non-optional: a flag left in past its
  deadline fails the build, so it cannot decay into a dead mechanism (the `IsAtLeastAsync` case recorded in
  `docs/architecture/feature-flags.md`).
