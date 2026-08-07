# Platform Administration & Operations Console UX

Trace IDs: TRC-ADMIN-CONSOLE-001
Related: #341

## Purpose

Define the **platform** operations console used by platform staff (not studios) to administer tenants, subscriptions, integrations, audit, support, and health. This is distinct from a studio's own Studio settings (`docs/ui/blueprints/settings-ux.md`): it operates across tenants and is gated to platform roles. Governance and audit models are authoritative in `docs/architecture/governance-operating-model.md` and `docs/architecture/architecture-governance-domain-model.md`; subscription and entitlement behavior in the billing/packaging specs.

## Access & Boundary

- Reachable only by platform roles (PlatformOwner / PlatformAdmin / SupportAdmin / BillingAdmin — see `docs/architecture/authorization-model.md`); never by studio roles. Server-enforced; the console is not rendered for non-platform principals.
- Cross-tenant by design, but every cross-tenant access is least-privilege, logged, and auditable; tenant data is shown for administration, never exported into other tenants.
- Platform billing/revenue stays separate from studio↔client payments (project rule).

## Tenant Administration

- List/search tenants with status (active, trialing, past-due, suspended), plan, owner, created date, key usage.
- Tenant detail: profile, subscription, integrations, recent audit, health — read-first; mutations (suspend, recover, adjust) are confirmed and audited.

## Subscription Administration

- View a tenant's subscription state and history; apply support overrides (comp plan, extend trial, raise a limit, manual past-due resolution) — overrides are auditable and never silently change what the tenant is charged (per `docs/ui/blueprints/packaging-pricing-entitlement-ux.md` admin-override rules and `docs/ui/blueprints/billing-subscription-ux.md`).
- BillingAdmin scope is limited to billing/subscription actions.

## Integration Status Monitoring

- Cross-tenant view of integration health (Google/Meta/Telegram): token validity, last sync, error rates, needs-reconnect counts (data from the integration blueprints #338/#339); drill into a tenant's connection to diagnose.

## Audit Access

- Searchable, read-only access to the platform audit trail (admin actions, consent events, billing transitions, integration events), filterable by tenant/actor/type/time; the audit is append-only and authoritative (governance model).

## Operational Dashboards, Health & Diagnostics

- Platform health: service/dependency status, error rates, queue/webhook backlogs, background-job health.
- Operational metrics: active tenants, signups, trials, churn, dunning outcomes (platform growth/revenue metrics, separate from studio business reporting).
- Diagnostics surface correlation IDs and recent failures to support investigation (ties to observability).

## Support Workflows

- Support can triage and act on tenant issues: view state, leave internal notes, request info, and (where permitted) assist via a consented, time-bound, fully-audited support-access mode — never silent impersonation.
- A `needs-info` status and clear resolution path support the governance audit flow.

## Tenant Suspension & Recovery

- Suspend a tenant (billing or policy) → read-only/core-only access for that tenant, data preserved, never deleted, export never blocked (GDPR; per `docs/ui/blueprints/billing-subscription-ux.md` and `privacy-consent-legal-ux.md`).
- Recovery restores entitlement and reactivates the tenant; both transitions are confirmed and audited.

## Platform Notifications

- Platform staff receive operational alerts (integration failures, dunning escalations, health incidents) through the notification model (`docs/ui/blueprints/notifications-ux.md`), with critical-bypass for incidents.

## States & Accessibility

- Read/empty/loading/error and confirmation patterns follow `docs/ui/component-canon.md` and `frontend-architecture-and-client-experience.md`; destructive cross-tenant actions always confirm and name the affected tenant.

## Follow-Up Implementation Tasks

- Build the platform-role-gated console shell (separate from studio admin).
- Build tenant list/detail with suspend/recover and audited subscription overrides.
- Build cross-tenant integration-health and platform-health dashboards.
- Build the consented, time-bound, audited support-access mode and `needs-info` workflow.

## References

- `docs/architecture/authorization-model.md`
- `docs/architecture/governance-operating-model.md`
- `docs/architecture/architecture-governance-domain-model.md`
- `docs/ui/blueprints/billing-subscription-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
