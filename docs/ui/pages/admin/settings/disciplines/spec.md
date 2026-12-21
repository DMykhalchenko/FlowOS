# Disciplines gate (`/admin/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Settings/DisciplinesSettingsPage.razor` |
| **Layout** | `MainLayout` — **explicit override** (`@layout MainLayout`), bypassing the folder-default `AdminDisciplineGateLayout`. Still required for the same reason as before #1890: `AdminDisciplineGateLayout` redirects here (`/admin/settings/disciplines`) when its gate is active — if this page inherited that layout, the layout's own gate check would redirect back to itself in a loop. |
| **Auth** | staff (page's own explicit `[Authorize(Policy = StudioStaff)]`, redundant with the folder default on `Admin/_Imports.razor`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Board** | `canvas/SpaceDisc.html`, `canvas/DiscTaxonomy.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/admin/settings/disciplines` is a **deep-link fallback**: the studio-staff role-activation gate (previously rendered here via the shared `DisciplineGate` component) now lives only inside `/admin/settings` (the ring/`SettingsShell` surface, `disciplines` category, rendered via `AdminDisciplinesSettingsBody`). This route exists so external/legacy links and `AdminDisciplineGateLayout`'s own gate-redirect target keep resolving; on load it immediately client-side-navigates to `/admin/settings?active=disciplines`.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` unconditionally calls `Nav.NavigateTo("/admin/settings?active=disciplines")`. No query-string forwarding — there is no inbound param this route needs to carry through.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state.

## Discrepancies / backlog

- Uses `NavigateTo` without `replace: true` — the fallback route lingers in browser history, so back-navigation from `/admin/settings?active=disciplines` returns here and bounces forward again instead of leaving the deep-link hop out of the history stack. Minor UX nit, not a correctness bug.
- **Two "disciplines" concepts still share the word live.** `/admin/settings`'s `disciplines` category (`AdminDisciplinesSettingsBody`, this route's redirect target) = the taxonomy the studio-staff activation gate unlocks on. `/admin/settings`'s `studio` category (`StudioSettingsBody`) has its own separate "Disciplines welcomed" section — the disciplines the *physical space* accepts. Naming collision carried forward from the pre-#1890 pages, not introduced by this redirect; see `../studio/spec.md` Discrepancies.
- `mockup.html` in this folder still shows the pre-#1890 `DisciplineGate`-rendered surface — kept for historical reference, not a current design target.

## The category body — board `SpaceDisc` (#8317)

The body is the board `SpaceDisc`, under the hard gate and outside it: the serif title «Дисципліни простору», one line
saying where it shows (`/s` and the catalogue of spaces), a search «Знайти дисципліну», «Із ваших занять · додаються
самі» (the disciplines the studio's own classes already carry — pills with nothing to tap, hidden while searching),
«Обрані вами» (the chips the space chose; a tap takes one off) and «Напрями» — the catalogue's directions as closed
folds with their chips and «N обрано». Only what the studio's own save accepts is offered (the catalogue also carries
entries the legacy taxonomy does not know).

Outside the gate every tap saves at once (§5a) and the row says «Збережено». Under the hard gate a tap only chooses:
the dock's «Зберегти» is dead until one is chosen and saves them all, then leads on to the surface the gate guards;
a refusal of the save shows as the inline error above the board. The flat `DisciplineMultiSelect` is no longer used
here (the teacher's and the student's bodies keep it). The board's «‹ Налаштування · <простір>» head belongs to the
settings tree (#8319).
