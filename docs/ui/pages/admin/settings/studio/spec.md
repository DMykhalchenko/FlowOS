# Studio settings (`/admin/settings/studio`) — page spec

> **D23 (DEC-259, owner 2026-10-13):** the page has a preview of the `/s` card, the accent of 6 colours + «Свій» with a server-checked contrast ≥ 4.5, the cover and «Під назвою · до 2».

| field | value |
|---|---|
| **Route** | `/admin/settings/studio` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/StudioSettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default, **not overridden** — this page declares no `@layout` of its own). Nests `MainLayout`. If the studio-staff discipline gate is active for the tenant, `AdminDisciplineGateLayout` intercepts and redirects to `/admin/settings/disciplines` **before** this page's own `OnInitialized` ever runs — see Behaviour. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited from `Admin/_Imports.razor`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing, when it renders at all) |
| **Board** | `canvas/SpacePage.html`, `canvas/SpacePageBad.html`, `canvas/Policies.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/admin/settings/studio` is a **deep-link fallback**: studio business-profile settings (address/phone/timezone, Google Business Profile link, disciplines welcomed, social sign-in toggles — now `StudioSettingsBody`) live only inside `/admin/settings` (the ring/`SettingsShell` surface, `studio` category). This route exists so external/legacy links keep resolving; on load it immediately client-side-navigates to `/admin/settings?active=studio`.

## Component inventory

None — the page renders nothing, it only redirects (subject to the layout gate below).

## Behaviour

- Unlike `/admin/settings/disciplines`, this page does **not** override its layout — it inherits `AdminDisciplineGateLayout` from `Admin/_Imports.razor`. That layout resolves the tenant's discipline gate itself: if active, it redirects to `/admin/settings/disciplines` and this page's own `@code` block never runs. Only when the gate is **not** active does `AdminDisciplineGateLayout` render `@Body`, at which point `OnInitialized` fires and calls `Nav.NavigateTo("/admin/settings?active=studio")`.
- No query-string forwarding on the page's own redirect — there is no inbound param this route needs to carry through.

## Required states (page-canon §8)

N/A — the route never renders content of its own; either the layout redirects to the discipline gate, or the page immediately redirects onward to `/admin/settings?active=studio`.

## Discrepancies / backlog

- Uses `NavigateTo` without `replace: true` on its own redirect — the fallback route lingers in browser history, so back-navigation from `/admin/settings?active=studio` returns here (and, if the gate is inactive, bounces forward again) instead of leaving the deep-link hop out of the history stack. Minor UX nit, not a correctness bug.
- **Two parallel "disciplines" concepts, but no longer two parallel controls.** `/admin/settings`'s `studio` category's "Disciplines welcomed" section (the disciplines the *studio space* accepts) now uses the same `DisciplineMultiSelect` component (Dropdown mode in /admin/settings/studio, Inline mode in /admin/settings disciplines category — FlowOS#4104) as `/admin/settings`'s `disciplines` category (the studio-staff activation gate, the *practitioner's own* disciplines) — the previously-flagged raw `<input type="checkbox">` grid has been replaced. The naming collision between the two concepts remains (two different "disciplines" lists sharing the word), but the pre-canon control gap is resolved; see `../disciplines/spec.md` Discrepancies for the naming-collision note.
- `mockup.html` in this folder still shows the pre-#1890 full-page `StudioSettingsBody` render (including the retired raw-checkbox disciplines grid) — kept for historical reference, not a current design target.
