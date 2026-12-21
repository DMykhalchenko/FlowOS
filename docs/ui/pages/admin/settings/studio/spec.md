# Studio settings (`/admin/settings/studio`) — page spec

> **D23 (DEC-259, owner 2026-10-13):** the page has a preview of the `/s` card, the accent of 6 colours + «Свій» with a server-checked contrast ≥ 4.5, the cover and «Під назвою · до 2».

| field | value |
|---|---|
| **Route** | `/admin/settings/studio` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Settings/StudioSettingsPage.razor` |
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

## The accent of the space (#7439, DEC-259 / D23-P2)

The domain holds it as `Tenant.Accent` (`TenantAccent`, the column `platform.tenants.accent_hex`, null = not chosen = the default olive). Six ready colours — olive `#58733a`, blue `#3d5a80`, plum `#8a4f7d`, terracotta `#a65828`, teal `#2f6f6a`, graphite `#4a4a4a` — and a custom one. A colour is saved only when the text of the key holds AA (4.5 : 1) on it, on the server (`UpdateTenantAccentCommand` → `Tenant.SetAccent`, a refusal is `tenant.accent_low_contrast` carrying the ratio) as on the screen. The text of the key is derived: the light ink `#f8f3ea`, or the dark `#181712` when only that holds AA (the rule of `Booking.WidgetColour`). **The terracotta is a step darker than the board's swatch (`#b5652c`: 3.9 on the light ink, 4.2 on the dark one — under AA both ways)**, because a ready colour must always be valid; the board's swatch is to be redrawn by the owner. The screen (preview, swatches, «Контраст кнопки») is #7444.
