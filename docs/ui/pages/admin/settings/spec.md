# Admin settings hub (`/admin/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/SettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default from `Admin/_Imports.razor`) — but that layout has **zero chrome of its own**: it nests `@layout MainLayout` and either renders `@Body` unchanged or redirects to `/admin/settings/disciplines` if the tenant's discipline gate is active. So visually this page renders inside plain `MainLayout` chrome (top-bar + floating nav-dock); the gate is a redirect check, not a different shell. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited from `Admin/_Imports.razor`) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Admin → Налаштування hub: a static list of settings sections the studio staff can jump into. Reached via the gear in the top-bar.

## Component inventory

`flow-admin-page` shell (eyebrow + `<h1>`) + a card grid (`settings-grid`), each card a plain link (`flow-panel settings-card`) with a `FlowIcon`, title, and description. No form, no data fetch — `Sections` is a static in-memory list.

## Behaviour

Renders two cards from a hardcoded list: **Студія** (`/admin/settings/studio`) and **Telegram** (`/admin/settings/telegram`). No loading, no mutation — this page has no async dependency at all.

## Required states (page-canon §8)

None of the table's states apply — no data fetch, no mutation, no gate check of its own (the gate check lives in the layout, not this component). The only "state" is the static card list.

## Discrepancies / backlog

- **`/admin/settings/disciplines` is not listed as a card here.** The `Sections` list in code has exactly two entries (Studio, Telegram) — disciplines settings has no discoverable link from this hub. It's reachable only via (a) the hard-gate redirect when disciplines are unset, or (b) a direct URL. Its own `DisciplineGate`'s `CloseTarget` points back to `/admin/settings`, so a user who reaches it via direct URL (gate not active) has a way back here, but no way *forward* from here into it. Likely an intentional omission (it's meant to be gate-only, not a normal settings destination) rather than a bug — flagging for confirmation, not silently adding a card.
- Compare with `/account/settings` pattern (`/me/settings` hub) if one exists — for consistency of "settings hub lists all its children" as a convention; out of scope to resolve here.
