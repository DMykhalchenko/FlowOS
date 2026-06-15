# UI Information Architecture

Trace ID: TRC-UI-BLUEPRINT-001
References (does not own): TRC-UX-IA-001 — see `docs/product/information-architecture.md`
Related: #320, #325

## Purpose

Provide UI implementation guidance for the product IA defined in `docs/product/information-architecture.md`.

This file does not replace the product IA source. It translates route groups and navigation rules into Web UI shell expectations.

## App Shells

| Shell | Route group | Navigation model | Component baseline |
|---|---|---|---|
| Public site shell | `/`, public tenant routes | Top navigation, footer, sticky booking CTA where useful | Custom public components |
| Booking shell | `/book/*` | Step workflow, preserved booking intent, minimal distractions | Custom or Flow primitives |
| Client shell | `/app/*` | Top navigation plus mobile bottom nav | Flow wrappers and selected custom cards |
| Tenant admin shell | `/admin/*` | Desktop sidebar, top bar, breadcrumbs, mobile drawer | Flow-wrapped Radzen |
| Platform admin shell | `/platform/*` | Dense admin sidebar, audit-aware tenant support context | Flow-wrapped Radzen |
| Account shell | `/account/*` | Minimal auth/account layout | Custom account components |

## Route Guard Expectations

| Guard | Applies to | Behavior |
|---|---|---|
| Anonymous allowed | public website, sign-in, registration | No user required; tenant public context may still be required. |
| Auth required | client, tenant admin, platform admin | Redirect expired/anonymous sessions to sign-in with return URL. |
| Tenant required | tenant-owned routes | Resolve tenant before rendering tenant data. |
| Global required | platform routes | Require global scope and platform role. |
| Ownership required | client resource details | Verify current user owns or is delegated for the resource. |
| Permission required | privileged actions | Hide or disable action in UI; server remains final authority. |

## Navigation Behavior

- Desktop tenant admin uses persistent sidebar.
- Mobile tenant admin uses a drawer with tenant context in the header.
- Client mobile navigation prioritizes Home, Book, Membership, Notifications, Profile.
- Platform admin is never shown to studio roles.
- Tenant switcher appears only when the authenticated user has multiple tenant memberships.
- Tenant switch clears tenant-scoped cached data and resets navigation to the target tenant start page.

## Deep Links

Deep links must restore:
- route group
- tenant context
- resource id
- workflow intent
- return URL after authentication

Telegram links must route through auth/account linking when identity is not yet trusted.
