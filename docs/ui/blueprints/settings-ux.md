# Settings and Configuration UX

Trace IDs: TRC-SETTINGS-001
Related: #337

## Purpose

Define the settings information architecture and configuration experience for FlowOS: where account, tenant/studio, branding, integration, notification, billing, and gamification settings live, who may see and edit them, and how they are discovered. This document specifies UX and organization; the underlying domain rules, roles, and policies are authoritative elsewhere and are referenced, not restated.

## Contract Boundary

- Settings UI reads and writes application/API contracts; visibility never exceeds authorization (a hidden control is not a security boundary — the server still enforces the policy). See `docs/architecture/authorization-model.md`.
- Tenant-owned settings are scoped to the active tenant; switching tenant reloads tenant settings.
- Platform billing settings are separate from studio↔client payment settings — a hard project rule (`AGENTS.md` → Development Rules), enforced at the domain level per `docs/architecture/saas-readiness.md` → *Payments and Billing Separation Checklist*.

## Two Settings Domains

FlowOS settings split into two clearly separated areas so a user never confuses "my account" with "the studio".

| Area | Owns | Default audience |
|---|---|---|
| **Account settings** (per user) | Profile, credentials/security, connected accounts, personal notification preferences, privacy/data requests | Every authenticated user |
| **Studio settings** (per tenant) | Organization profile, branding, integrations, notification defaults, billing/subscription, gamification, tenant privacy | Host facet (studio operator) |

## Account Settings (per user)

- **Profile** — name, contact, locale/timezone, avatar.
- **Security** — password change, active sessions/sign-out, (future) MFA.
- **Connected accounts** — Telegram/Google/Meta links with revoke (consent + revoke UX owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).
- **Notifications** — personal channel preferences (preference center; see feature #334 and `docs/ui/contracts/data-access-patterns.md`).
- **Privacy & data** — export/deletion requests and consent history (owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).

## Studio Settings (per tenant)

- **Organization profile** — studio name, public details, contact, address; drives the storefront/public page.
- **Branding** — logo, theme, product language within the design system (tokens and limits owned by `docs/ui/design-policy.md`).
- **Integrations** — connect/configure/revoke Google, Meta, Telegram at the tenant level (consent step per #336; capability blueprints #338/#339).
- **Notification defaults** — tenant-level delivery rules and templates (feature #334).
- **Billing & subscription** — plan, payment method, invoices for the studio's platform subscription (owned by `docs/ui/` billing spec, feature #343) — kept separate from studio↔client payments.
- **Gamification** — enable/configure points, rewards, leaderboards for the tenant (feature #439).
- **Tenant privacy** — tenant-scoped privacy options bounded by `docs/architecture/data-retention.md` (see #336).

## Permission & Visibility Rules

Settings sections are gated by identity facet and platform authorization role; the server enforces the same boundary (`docs/architecture/authorization-model.md`). See `authorization-model.md` for the two-dimension model (facets vs platform roles).

| Identity | Account settings | Studio settings | Billing | Notes |
|---|---|---|---|---|
| Host facet (studio operator) | own | full | full | The Host facet is the sole operator of platform billing/subscription for the tenant |
| Teacher facet (Practitioner) | own | none (unless Host facet also active) | none | Sees own profile/sessions only |
| Student facet | own | none | none | Sees own account only |
| Host staff (host representative) | own | host-delegated (operational subset) | none | Represents the Host for operational tasks; no configuration rights |
| Platform authz roles (PlatformAdmin etc.) | per platform role | none | platform billing only | Cross-tenant platform operations; never studio settings |

- A user only ever sees the settings sections their active facets and platform roles can act on; absent sections are not rendered.
- Destructive settings actions (delete studio, revoke integration, change billing) use the confirmation pattern in `docs/ui/component-canon.md`.

## Navigation & Discoverability

- **Account settings** are reached from the user menu (header), available to every authenticated user regardless of studio role.
- **Studio settings** live under the workspace `Settings` destination (the nav `settings` item), visible only to users with the Host facet active (Host-facet-gated like the rest of `/admin/*`).
- Settings use a sectioned layout (left index / tabs) with a single area visible at a time; deep links address a specific section.
- Search/quick-jump within settings is a follow-up enhancement, not required for the first build.

## States

- Unsaved changes prompt before navigating away; save is explicit (no silent autosave for configuration).
- Validation, pending, and error states follow the client-side validation contract in `docs/ui/contracts/frontend-architecture-and-client-experience.md`.
- A studio-less user (see #649) sees only account settings; studio settings appear once a studio exists.

## Follow-Up Implementation Tasks

- Build the account-settings area (profile, security, connected accounts, notifications, privacy).
- Build the studio-settings area (org profile, branding, integrations, notification defaults, gamification) with role gating.
- Wire billing/subscription settings to the billing capability (feature #343), StudioOwner-only.
- Add deep-linkable settings sections and unsaved-changes guards.

## References

- `docs/architecture/authorization-model.md`
- `docs/architecture/tenant-strategy.md`
- `docs/architecture/data-retention.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/design-policy.md`
- `docs/ui/component-canon.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
