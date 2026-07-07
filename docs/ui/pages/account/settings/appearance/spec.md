# Appearance settings (`/account/settings/appearance`) — page spec

| field | value |
|---|---|
| **Route** | `/account/settings/appearance` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/AppearanceSettingsPage.razor` |
| **Layout** | MainLayout (app-shell settings, not the auth funnel — page-canon §8 layout-selection matrix) |
| **Auth** | auth |
| **Archetype** | Admin (settings surface) |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

**Superseded (smith, 2026-07-07, #2132).** The ratified settings design moves Вигляд (theme · language) **out of settings entirely, into the header** (page-canon §1/§5a) — the top-bar's toggle becomes the *only* control surface, not a quick-toggle duplicate of this full page. This route is a live-migration removal candidate, not something to keep building against; documented here for historical accuracy of what exists today, not as a target to bring to canon.

The **Account → Вигляд** settings destination (theme · language full control — page-canon §5a; the top-bar carries only a quick toggle for the same setting). Same shell pattern as [`../security/spec.md`](../security/spec.md): a thin route wrapping `AppearanceSettingsBody`.

## Component inventory

Header: `flow-back-link` (→ `/me/settings`, with a `FlowIcon Name="arrow_back"`) + eyebrow-less `<h1>`. Body content lives in `Shared/Settings/AppearanceSettingsBody` — out of scope for this route-level spec.

## Behaviour

This page contributes no behaviour beyond the header shell and its back-link — theme/language switching itself is delegated to `AppearanceSettingsBody`.

## Required states (page-canon §8)

Not meaningfully assessable at the route-shell level — defer to `AppearanceSettingsBody`'s own future spec.

## Discrepancies / backlog

- The back-link unconditionally points at `/me/settings`, matching page-canon §8's stated rule exactly — this page is the **positive** reference case; see [`../security/spec.md`](../security/spec.md) Discrepancies for the sibling that's missing it.
- `/me/settings` as a universal back-target assumes every authenticated role considers that the "settings home" — worth confirming this holds for Practitioner/Host facets too (their settings entry points may differ), otherwise the back-link could strand a non-student role.
