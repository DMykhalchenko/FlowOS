# Packaging, Pricing, and Entitlement UX

Trace IDs: TRC-PACKAGING-001
Related: #332

## Purpose

Define how FlowOS packaging (plans, add-ons, limits, trials) maps to product capabilities and how users experience available, locked, trial, paid, and expired features. The flag/gating mechanism is authoritative in `docs/architecture/feature-flags.md` (SaaS Plan Features) and the capability model in `docs/architecture/backend-capability-architecture.md`; this document specifies the **UX** over them. Concrete plan names and prices are a business/product decision held outside this spec.

## Contract Boundary

- Entitlement is enforced server-side: a hidden or disabled control is UX affordance, never the security boundary (mirrors the authorization rule in `docs/ui/blueprints/settings-ux.md`).
- The UI resolves entitlement through capability flags (per `feature-flags.md` provider/capability conventions), not hard-coded plan checks scattered in pages.
- Platform subscription billing is separate from studio↔client payments (a hard project rule; see `saas-readiness.md` Payments and Billing Separation).

## Plan & Package Model (UX shape)

- Capabilities are grouped into **plans** (tiers). A plan unlocks a set of capabilities and sets **limits** (quotas). Optional **add-ons** unlock individual capabilities or raise a limit independent of tier.
- The product describes plans on a comparison surface (capabilities × plans) used both publicly (marketing) and in-app (upgrade).
- A capability is presented in exactly one of these entitlement states: **available**, **add-on available**, **trial**, **locked (plan upgrade)**, or **suspended (billing)**.

## Locked / Unavailable Feature UI States

The core UX: a capability the tenant is not entitled to is **shown but gated**, not silently hidden, so the path to unlock is discoverable.

| State | Treatment |
|---|---|
| Available | Normal. |
| Locked (needs higher plan) | Visible but disabled, with a lock affordance and an "Upgrade to unlock" CTA → plan comparison. Never a dead 403. |
| Add-on available | Visible with an "Add this" CTA → add-on purchase. |
| Trial | Available, with a non-blocking trial indicator (what's included, time/usage remaining). |
| Limit reached | Action blocked at the point of use with a clear "limit reached" message + upgrade/raise-limit path; existing data stays readable. |
| Suspended (billing) | See Expired Subscription Behavior. |

Locked states pair an icon with text (never colour alone) and use the inline-message/dialog patterns in `docs/ui/component-canon.md` and `docs/ui/contracts/frontend-architecture-and-client-experience.md`.

## Trial Behavior

- A trial grants a defined capability set for a fixed period/usage; the UI shows remaining time/usage non-intrusively and escalates the prompt as it nears the end.
- On trial end the affected capabilities move to **locked**; data created during the trial remains readable (no destructive lockout).
- Trials never auto-charge without an explicit confirmed payment step.

## Tenant Limits

- Each quota (e.g. members, bookings, storage) shows current usage against the limit in the relevant area and in billing/settings.
- Approaching a limit surfaces a non-blocking warning; reaching it blocks only the limit-exceeding action, with a raise-limit/upgrade path.

## Upgrade & Downgrade UX

- **Upgrade** takes effect immediately; newly unlocked capabilities become available without re-login where possible (entitlement refresh).
- **Downgrade** is confirmed with a clear summary of what will be lost or limited, and when (end of period vs immediate); over-limit data is preserved read-only, not deleted.
- All plan changes are StudioOwner-only (per `docs/ui/blueprints/settings-ux.md` role table) and routed through the billing flow (feature #343).

## Expired Subscription Behavior

- A graduated path, not an immediate hard cut: **active → past-due (grace, full access + prominent notice) → suspended (read-only / core-only access with a restore-billing CTA)**.
- Suspension never deletes tenant data; it restricts write/premium capabilities until billing is restored.
- Studio↔client payment flows already in progress are handled per the payments rules, independent of the platform subscription state.

## Integration & Gamification Entitlement

- Telegram/Google/Meta integrations and gamification are entitlement-gated like any capability: the connect/enable control shows the locked/add-on state when the plan doesn't include them (consent UX still owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).

## Admin Override & Support

- Platform support/admin can grant overrides (comp plan, extend trial, raise a limit) that the tenant sees as an active entitlement; every override is auditable (aligns with the consent/audit approach and `governance-operating-model.md`).
- Overrides never silently change billing the tenant is charged for.

## Follow-Up Implementation Tasks

- ~~Define capability→plan→add-on mapping~~ — done: `docs/domain/decision-log.md` **DEC-093** (owner
  correction 2026-08-26, superseding DEC-088). **ONE paid subscription**, priced by commitment length
  — 500 ₴/month · 2700 ₴/6 months · 5000 ₴/year are the same tier's billing **periods**, not three
  tiers. It unlocks Shop (#3181), Gamification (#3182) and online payment-provider connect (#4337).
  Concrete names/prices live there, not in this spec — implement the entitlement resolver below against
  the plan-agnostic `IProEntitlementQuery.IsProAsync`, never against a tier rank.
- Build the entitlement resolver/UI hook (available / locked / add-on / trial / limit / suspended) and the reusable locked-feature affordance + upgrade CTA.
- Build the plan comparison surface (public + in-app) and the upgrade/downgrade flows over billing (#343).
- Build trial countdown, limit usage meters, and the past-due/suspended states.

## References

- `docs/architecture/feature-flags.md` (SaaS Plan Features; capability flag conventions)
- `docs/architecture/backend-capability-architecture.md`
- `docs/architecture/saas-readiness.md` (billing separation)
- `docs/architecture/governance-operating-model.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/component-canon.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
