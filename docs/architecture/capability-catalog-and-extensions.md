# Capability Catalog and Extension Model

Trace IDs: TRC-CAPABILITY-CATALOG-001
Related: #342

## Purpose

Define the capability catalog — the product-facing registry of capabilities, integrations, and add-ons a tenant can discover and enable — and the model by which capabilities extend FlowOS. The technical extension mechanism (provider registry, contracts, rules) is authoritative in `docs/architecture/extensibility.md`; the backend capability coverage in `docs/architecture/backend-capability-architecture.md`; plan gating in `docs/architecture/feature-flags.md`. This document composes them into a catalog + lifecycle + enablement model — it does not introduce arbitrary third-party plugins (a forbidden-without-approval scope guard).

## What a Capability Is

- A **capability** is a named, self-contained product feature (e.g. gamification, content hub, an integration) that can be entitlement-gated, enabled per tenant, and surfaced in a catalog.
- Each catalog entry carries metadata: name/description, category, lifecycle state, the plan/add-on that unlocks it, the role that may enable it, and its capability flag (per `feature-flags.md` conventions).

## Extension Model

- Extensions are **provider-based**, following the Provider Registry Model in `extensibility.md` (Application-layer registry contracts; providers registered at composition). No dynamic/untrusted plugin loading.
- Each extensible area (channels, integrations, payment providers, etc.) exposes a contract; a capability plugs in by implementing it and being registered — never by referencing another module's internals (module-boundary rule).

## Integration Catalog

- Integrations (Google #338, Meta #339, Telegram) are catalog entries with connect/health/revoke surfaced per their blueprints; the catalog is the single discovery point for "what can I connect".

## Optional Add-Ons

- Add-ons are catalog entries that unlock a capability or raise a limit independent of plan tier; purchasing/enabling routes through packaging/billing (`docs/ui/blueprints/packaging-pricing-entitlement-ux.md`, `docs/ui/blueprints/billing-subscription-ux.md`).

## Discovery & Enablement UX

- A catalog surface (under Studio settings, per `docs/ui/blueprints/settings-ux.md`) lets a studio browse capabilities/integrations/add-ons by category and state, see what their plan includes, and enable/disable what they're entitled to.
- Entitlement-gated entries show the locked/add-on state with an upgrade/add path, never hidden (per #332).

## Capability Lifecycle

- Catalog entries carry a lifecycle state: **Preview** (opt-in, may change), **GA** (stable), **Deprecated** (sunset date + migration note). The UI labels state so studios make informed choices; deprecated capabilities warn before removal.

## Tenant Activation Rules

- Enabling/disabling a capability is StudioOwner/Admin only (`docs/ui/blueprints/settings-ux.md` role table); platform defaults define what's on for a new tenant within plan limits.
- Enabling is server-validated against entitlement; the toggle is UX, the entitlement check is the boundary.

## Security Requirements

- Capabilities run in-process within the modular monolith and respect tenant isolation — a capability never reads or writes another tenant's data, and never crosses module boundaries except via domain events/contracts.
- Integration capabilities follow least-privilege scopes and encrypted tenant-scoped token storage (integration blueprints); enabling a capability never broadens a user's authorization.
- All enable/disable actions are auditable (governance model).

## Follow-Up Implementation Tasks

- Model capability catalog metadata (state, plan/add-on, flag, role) over the provider registry.
- Build the catalog discovery/enablement surface in Studio settings with entitlement gating and lifecycle labels.
- Wire add-on enablement to packaging/billing and capability flags.

## References

- `docs/architecture/extensibility.md` (provider registry mechanism)
- `docs/architecture/backend-capability-architecture.md`
- `docs/architecture/feature-flags.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/security.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/billing-subscription-ux.md`
