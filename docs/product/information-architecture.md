# Information Architecture and Navigation Model

Trace IDs: TRC-UX-IA-001
Related: #325

> **⚠️ SUPERSEDED — historical (2026-07-08, #1851).** This document describes a
> **pre-human-first** route/role model (`/app/*`, `/admin/crm`, `/admin/instructors`;
> StudioAdmin/Receptionist/Client roles as primary) that has been **dissolved** (this
> file already states so at its own §"Navigation visibility" — the legacy Studio role
> model is dissolved). It is retained for history only.
>
> **Current-truth IA is [`information-architecture-and-navigation.md`](information-architecture-and-navigation.md) (TRC-IA-NAV-001, CONFIRMED)**, refined by the three-layer shell (`docs/ui/page-canon.md`, TRC-SHELL-001) and the feed-projection model (TRC-FEED-PROJECTION-001). Routes are `/me/*` (student), `/practitioner/*`, `/admin/*` under the facet model — **not** the `/app/*` groups below. For roles/authorization see `docs/architecture/authorization-model.md`. Do not implement against this file.

## Purpose

Define how FlowOS product surfaces, route groups, workspaces, and navigation rules are organized across Web UI and Telegram entry points.

This document is the IA input for page structure, navigation components, role-specific dashboards, and future UI implementation tasks. It does not define visual styling or implement components.

## IA Principles

- Organize around user workflows and role intent, not module names alone.
- Keep public website, client area, tenant admin, and platform admin as separate workspaces.
- Make tenant context visible wherever tenant-owned data appears.
- Default to tenant-scoped navigation for Host-facet and Teacher-facet users.
- Keep cross-tenant platform operations separate, explicit, and auditable.
- Put high-frequency operational work one level above configuration.
- Use role/permission visibility to reduce noise without hiding deep links from authorized users.
- Telegram entries must hand off to Web UI when a workflow needs full context, complex forms, payment recovery, or admin decisions.

## Top-Level Product Surfaces

| Surface | Route group | Tenant context | Primary users | Notes |
|---|---|---|---|---|
| Public website | `/` and tenant public host/path | Required for tenant public pages | Prospect, Student facet | Custom branded public experience; no Radzen dependency. |
| Booking flow | `/book/*` or tenant public booking path | Required | Student facet, host-staff-assisted Student | Public-to-client bridge; preserves booking intent through auth/payment steps. |
| Client area | `/app/*` | Required | Student facet | Own bookings, memberships, payments, rewards, orders, notifications. |
| Tenant admin | `/admin/*` | Required | Host facet, Teacher facet, host staff | Studio operations and configuration. Host facet has full access; Teacher facet sees own sessions/attendance; host staff see operational subset. |
| Platform admin | `/platform/*` | Global scope | PlatformOwner, PlatformAdmin, SupportAdmin, BillingAdmin | Cross-tenant SaaS operations only. |
| Account/auth | `/account/*` | Mixed: none, tenant, or global depending on flow | All authenticated users | Identity, profile, session, tenant selection, invitation acceptance. |
| Support/error states | `/support/*`, `/error/*` | Explicit per case | All users | Must avoid leaking tenant data across scopes. |

## Route Group Model

### Public Website

Recommended route group:

```text
/
/about
/classes
/schedule
/instructors
/prices
/gallery
/contact
/faq
/book
/payment-result
/privacy
/terms
```

Rules:
- Public pages render with tenant branding when a tenant public context exists.
- Public routes may read tenant public read models only.
- Public lead capture routes create tenant-scoped CRM leads through application contracts.
- Public booking routes must preserve selected class/slot intent through account, membership, and payment steps.

### Client Area

Recommended route group:

```text
/app
/app/bookings
/app/bookings/{bookingId}
/app/memberships
/app/payments
/app/rewards
/app/achievements
/app/orders
/app/notifications
/app/profile
```

Rules:
- Client area uses tenant scope and ownership scope.
- A client sees own resources only unless a future delegated account model explicitly allows otherwise.
- The default landing page should prioritize next booking, membership status, payment state, and useful reminders.
- Complex payment or booking recovery should return to the relevant detail page, not a generic dashboard.

### Tenant Admin

Recommended route group:

```text
/admin
/admin/dashboard
/admin/crm
/admin/crm/leads
/admin/crm/clients
/admin/schedule
/admin/classes
/admin/instructors
/admin/bookings
/admin/attendance
/admin/memberships
/admin/payments
/admin/products
/admin/orders
/admin/notifications
/admin/analytics
/admin/settings
/admin/settings/branding
/admin/settings/localization
/admin/settings/integrations
/admin/settings/team
/admin/settings/audit
/admin/media
```

Rules:
- Tenant admin routes require tenant scope.
- Operational routes appear before configuration routes.
- Teacher-facet navigation should deep-link directly to schedule/session/attendance views instead of exposing full admin structure.
- Host-staff navigation should emphasize CRM, schedule, bookings, attendance, memberships, and payments.
- Host facet can access all settings; host staff have no configuration access by default.

### Platform Admin

Recommended route group:

```text
/platform
/platform/tenants
/platform/tenants/{tenantId}
/platform/onboarding
/platform/billing
/platform/support
/platform/audit
/platform/health
/platform/governance
```

Rules:
- Platform admin routes require global scope and platform permissions.
- Tenant support views must make cross-tenant access explicit and auditable.
- Platform billing must remain separate from studio client payments.
- Platform admin must not expose tenant business workflows as editable shortcuts unless a support policy explicitly permits it.

### Account and Identity

Recommended route group:

```text
/account/sign-in
/account/register
/account/invitations/{token}
/account/tenant-select
/account/profile
/account/security
/account/linked-accounts
/account/telegram-link
```

Rules:
- Sign-in and registration can start without tenant scope.
- Invitation and tenant selection establish tenant scope before tenant-owned operations.
- Telegram account-linking must not show tenant-owned data until identity binding and authorization are complete.

## Workspace Entry Points

Facets drive which workspace an actor enters. A single person may hold multiple facets; the workspace shown reflects the primary active facet for that context.

| Facet / Role | Default entry point | Secondary entry points |
|---|---|---|
| Host facet (studio operator) | `/admin/dashboard` | Analytics, payments, settings, public website preview, platform billing account. |
| Teacher facet (Practitioner) | `/admin/schedule` scoped to own sessions | Class session detail, attendance list, own profile. |
| Host staff (host representative) | `/admin/bookings` or `/admin/crm` | Schedule, attendance, memberships, payments, notifications. |
| Student facet | `/app` | Upcoming booking, memberships, payments, rewards, notifications. |
| PlatformAdmin | `/platform` | Tenants, onboarding, support, audit, health. |

Dashboard content must be role-specific. A single dashboard route may render different panels by role, but authorization must be enforced by policy, not by UI hiding alone.

## Tenant Workspace Navigation

### Tenant Context Display

Tenant-owned workspaces must show:
- active studio name
- tenant branding where applicable
- tenant switcher only for users authorized for multiple tenants
- clear suspended/setup/degraded state indicators

Tenant switch behavior:
- Switching tenant resets tenant-scoped navigation state.
- Deep links into tenant-owned resources must validate the resource belongs to the active tenant.
- A user with one tenant should not see tenant-switcher UI.

### Primary Tenant Admin Navigation

| Group | Items | Accessible by |
|---|---|---|
| Overview | Dashboard, analytics | Host facet |
| Operations | Schedule, bookings, attendance | Host facet, Teacher facet (own sessions), host staff |
| People | CRM, leads, clients, instructors | Host facet, host staff |
| Commerce | Memberships, payments, products, orders | Host facet, host staff |
| Engagement | Notifications, rewards, achievements | Host facet |
| Content | Public website preview, media gallery | Host facet |
| Administration | Settings, branding, localization, integrations, team, audit | Host facet only |

Navigation ordering:
1. Role dashboard or start page
2. Today's operational work
3. Client/member management
4. Commercial workflows
5. Engagement and communications
6. Analytics
7. Settings and audit

## Admin Workspace Navigation

Admin workspace is dense and work-focused. It should avoid marketing-style layouts.

Expected admin patterns:
- persistent sidebar on desktop
- compact top bar with tenant context, search, notifications, account menu
- breadcrumbs for detail pages
- tabs for related subviews within one resource
- explicit action buttons for commands
- status filters or segmented controls for operational queues

Do not use modal dialogs as primary containers for booking, payment, attendance correction, or tenant setup workflows.

## Governance and Tooling Workspace Navigation

Governance/tooling views are platform or internal admin surfaces, not tenant business pages.

Candidate areas:
- project/backlog health
- audit report review
- tenant onboarding status
- integration health
- system health checks
- support diagnostics

Rules:
- Governance views must not become a second project-management source of truth.
- GitHub/project metadata remains operational projection as defined in process docs.
- Tenant business data visible in support/governance views requires global scope, platform permission, and audit trail.

## Facet and Permission Visibility

Navigation visibility combines active facet, platform authorization role, tenant state, feature flags, and ownership scope. The legacy Studio role model (StudioOwner/StudioAdmin/Instructor/Receptionist/Client) is dissolved — see `docs/architecture/authorization-model.md`.

| Area | Host facet | Teacher facet | Host staff | Student facet | Platform roles |
|---|---|---|---|---|---|
| Public website | View/manage preview | View public pages | View public pages | View public pages | Support view only |
| Client area | Own student account if Student facet also active | Own student account if Student facet also active | Own student account if Student facet also active | Own resources | Not applicable |
| Dashboard | Full tenant business dashboard | Session dashboard (own sessions) | Front-desk dashboard | Student overview | Platform dashboard |
| CRM | Full | No default | Lead/student operations | No | Support read only where audited |
| Schedule/bookings | Full | Own sessions / attendance-linked | Manage | Own bookings | Support read only where audited |
| Attendance | Full | Own sessions | Manage/check-in | Own history if exposed | Support read only where audited |
| Memberships/payments | Full | No default | Operational manage | Own memberships/payments | Platform billing only; no studio payment mutation by default |
| Products/orders | Full | No default | Operational manage | Own orders | Support read only where audited |
| Notifications | Full | Own session reminders | Send operational messages | Own notifications | Support diagnostics |
| Settings/team/integrations | Full | No | None by default | Profile only | Tenant support/config only where policy allows |
| Platform admin | No | No | No | No | Yes by platform role |

Rules:
- Hidden navigation is not authorization.
- Direct route access must still enforce policy.
- Tenant suspended/setup state can disable actions while preserving read-only explanation pages.
- Feature flags can hide areas that are not enabled for the tenant.
- Permission names should follow `<context>.<resource>.<action>`.

## Responsive Navigation Behavior

### Mobile

Rules:
- Use bottom navigation or compact task-first navigation for client area high-frequency actions.
- Use a collapsible admin navigation drawer for tenant admin.
- Keep tenant context visible in the top bar or drawer header.
- Put search and urgent notifications in the first navigation level where operationally important.
- Avoid dropdown-heavy navigation; use full-screen pickers or dedicated selection pages when choices are long.

Client mobile priority:
1. Home
2. Book
3. Membership
4. Notifications
5. Profile

Staff mobile priority:
1. Today
2. Schedule
3. Clients/bookings
4. Attendance
5. More

### Tablet

Rules:
- Use adaptive sidebar or split navigation depending on width.
- Preserve list/detail layouts for CRM, schedule, bookings, and attendance.
- Keep primary action visible without pushing content below excessive navigation chrome.

### Desktop

Rules:
- Use persistent sidebar for admin workspaces.
- Use top navigation for public website and client area when appropriate.
- Keep breadcrumbs for nested admin details.
- Support keyboard navigation and visible focus states.

## Telegram Entry Points and Web Handoff

Telegram supports lightweight entry and reminder workflows only.

Allowed Telegram entry points:
- upcoming booking reminder
- booking confirmation/cancellation link
- membership status link
- payment link generated by backend payment flow
- support/contact handoff
- attendance/session quick link for authorized staff where enabled
- account linking entry point

Web handoff rules:
- Every Telegram deep link must carry enough context to restore tenant and workflow intent after auth.
- Tenant identity must be resolved before tenant-owned data is displayed.
- If Telegram identity is not linked, route to account-linking before showing resource details.
- Payment status and callbacks remain backend/Web-owned; Telegram can link to payment or result pages only.
- Complex recovery flows must open Web UI or Mini App with full validation and messaging.

Examples:

| Telegram interaction | Web handoff target |
|---|---|
| Student receives class reminder | `/app/bookings/{bookingId}` |
| Student taps renew membership | `/app/memberships` or checkout flow |
| Student receives payment link | backend-generated checkout/payment route |
| Teacher (Practitioner) opens class reminder | `/admin/schedule/{sessionId}` or attendance route |
| User starts account linking | `/account/telegram-link` |

## Follow-Up Implementation Tasks

Future implementation issues can be derived from this IA:

- Define route constants and route group ownership for Web UI.
- Build tenant-aware layout shell with tenant context display.
- Build role-specific navigation model and authorization-backed menu filtering.
- Build admin sidebar/topbar layout.
- Build client mobile navigation.
- Build route guards for tenant, global, and ownership scope.
- Build Telegram deep-link intent model and Web handoff validation.
- Add responsive navigation tests for desktop/tablet/mobile breakpoints.
- Add authorization tests proving direct route access is denied when navigation is hidden.

## References

- `docs/product/personas-and-workflow-journeys.md` - persona and journey source for IA decisions.
- `docs/product/ux-ia.md` - baseline UX rules and page inventory.
- `docs/architecture/authorization-model.md` - roles, scopes, and permission naming.
- `docs/architecture/tenant-context.md` - tenant scope and guard requirements.
- `docs/architecture/tenant-strategy.md` - tenant ownership and SaaS isolation rules.
- `docs/channels/telegram.md` - Telegram channel adapter boundaries.
