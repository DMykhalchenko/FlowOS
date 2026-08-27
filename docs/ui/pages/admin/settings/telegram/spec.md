# Telegram settings (`/admin/settings/telegram`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/telegram` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/Telegram/TelegramSettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default, **not overridden** — this page declares no `@layout` of its own). Nests `MainLayout`. If the studio-staff discipline gate is active for the tenant, `AdminDisciplineGateLayout` intercepts and redirects to `/admin/settings/disciplines` **before** this page's own `OnInitialized` ever runs — see Behaviour. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited from `Admin/_Imports.razor`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing, when it renders at all) |
| **Mockup** | *(none — pure redirect, nothing to mock; `mockup.html` in this folder documents the pre-#1890 full-render surface and is historical only)* |
| **Эталон** | TRC-SHELL-001 |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/admin/settings/telegram` is a **deep-link fallback**: connecting/disconnecting a studio's own Telegram bot for notifications (now `TelegramSettingsBody`) lives only inside `/admin/settings` (the ring/`SettingsShell` surface, `telegram` category). This route exists so external/legacy links keep resolving; on load it immediately client-side-navigates to `/admin/settings?active=telegram`.

## Component inventory

None — the page renders nothing, it only redirects (subject to the layout gate below).

## Behaviour

- Like `/admin/settings/studio` (and unlike `/admin/settings/disciplines`), this page does **not** override its layout — it inherits `AdminDisciplineGateLayout` from `Admin/_Imports.razor`. That layout resolves the tenant's discipline gate itself: if active, it redirects to `/admin/settings/disciplines` and this page's own `@code` block never runs. Only when the gate is **not** active does `AdminDisciplineGateLayout` render `@Body`, at which point `OnInitialized` fires and calls `Nav.NavigateTo("/admin/settings?active=telegram")`.
- No query-string forwarding on the page's own redirect — there is no inbound param this route needs to carry through.

## Required states (page-canon §8)

N/A — the route never renders content of its own; either the layout redirects to the discipline gate, or the page immediately redirects onward to `/admin/settings?active=telegram`.

## Discrepancies / backlog

- Uses `NavigateTo` without `replace: true` on its own redirect — the fallback route lingers in browser history, so back-navigation from `/admin/settings?active=telegram` returns here (and, if the gate is inactive, bounces forward again) instead of leaving the deep-link hop out of the history stack. Minor UX nit, not a correctness bug.
- `mockup.html` in this folder still shows the pre-#1890 full-page `TelegramSettingsBody` render (status `<dl>`, connect form, Connect/Disconnect buttons) — kept for historical reference, not a current design target.
- **Loading state is indistinguishable from "not connected" — still true live, now tracked at the component level.** `TelegramSettingsBody`'s status block renders a proper "Loading…" text while `_status is null`, but the separate connect-form section is gated only on `_status is null || !_status.IsConnected` — so while the status fetch is in flight, a studio with an already-connected bot renders the "Connect your bot" form section simultaneously with the loading text, on every load of this category. This was flagged in the pre-#1890 page spec; it hasn't been fixed, it has simply moved with the component into `/admin/settings`'s `telegram` category. A component-level spec for `TelegramSettingsBody` now exists (`docs/ui/components/TelegramSettingsBody/spec.md`, #4529) and carries this gap forward under its Connect section — read there, not here, for the component's own canon.
