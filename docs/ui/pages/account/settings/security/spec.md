# Security settings (`/account/settings/security`) — page spec

| field | value |
|---|---|
| **Route** | `/account/settings/security` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SecuritySettingsPage.razor` |
| **Layout** | MainLayout (app-shell settings, not the auth funnel — page-canon §8 layout-selection matrix) |
| **Auth** | auth |
| **Archetype** | Admin (settings surface) |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Account → Безпека** settings destination named in page-canon §5a (email · password) — reached via the gear, not the nav-dock. This page is a thin shell: an eyebrow-labelled header (`flow-eyebrow`/`flow-admin-page-header`, native washi convention) wrapping the real content in the `SecuritySettingsBody` shared component.

## Component inventory

Header: eyebrow + `<h1>` (`flow-admin-page` shell convention, matches the epic #838 native-washi pattern). Body content lives in `Shared/Settings/SecuritySettingsBody` — out of scope for this route-level spec; that component should carry its own inventory when it's specced.

## Behaviour

This page contributes no behaviour of its own beyond the header shell — all interaction (email/password change, etc.) is delegated to `SecuritySettingsBody`.

## Required states (page-canon §8)

Not meaningfully assessable at the route-shell level — defer to `SecuritySettingsBody`'s own future spec for validation/mutation-state handling. The route itself has no loading/empty/error states.

## Discrepancies / backlog

- No back-link to `/me/settings` — unlike its sibling `/account/settings/appearance`, which has a `flow-back-link` in the header (see [`../appearance/spec.md`](../appearance/spec.md)). Page-canon §8 explicitly states the settings-layout back-link goes to `/me/settings`; this page is missing it. Likely a straightforward parity fix once ratified.
- `SecuritySettingsBody` itself is out of this facet's scope (it's a shared component, not a page) — flag for the components-track spec (#1881 lineage) if it isn't already covered there.
