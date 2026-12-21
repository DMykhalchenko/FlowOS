# Discipline settings (`/practitioner/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/DisciplinesSettingsPage.razor` |
| **Layout** | `MainLayout` — explicit override of the folder's `PractitionerGateLayout` (`Practitioner/_Imports.razor`). Still required for the same reason as before #1890: `PractitionerGateLayout` redirects here (`/practitioner/settings/disciplines`) when its own hard gate is active — if this page inherited that layout, the layout's own gate check would redirect back to itself in a loop. |
| **Auth** | auth (page's own `[Authorize]` + `AuthorizationPolicies.Practitioner` inherited from `Pages/Practitioner/_Imports.razor` — both apply) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Board** | `canvas/TeachDisc.html`, `canvas/TeachDiscDetail.html`, `canvas/DiscTaxonomy.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §5a (onboarding-gate = settings surface, not a separate wizard) |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/practitioner/settings/disciplines` is a **deep-link fallback**: disciplines editing (the Teacher-role activation/soft-gate surface, page-canon §5a "Роль і студії") now lives only inside `/practitioner/settings` (the ring/`SettingsShell` surface, `disciplines` category). This route exists so external/legacy links and the folder's own gate-redirect target keep resolving; on load it immediately client-side-navigates to `/practitioner/settings?active=disciplines`.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` unconditionally calls `Nav.NavigateTo("/practitioner/settings?active=disciplines")`. No query-string forwarding (unlike `/account/settings/security`'s equivalent redirect, which forwards its own query string for an OAuth-link status banner) — there is no comparable inbound-param use case here.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state.

## Discrepancies / backlog

- Uses `NavigateTo` without `replace: true`, unlike the equivalent `/account/settings/security` redirect — the fallback route lingers in browser history, so back-navigation from `/practitioner/settings?active=disciplines` returns here and bounces forward again instead of leaving the deep-link hop out of the history stack. Minor UX nit, not a correctness bug.
- `mockup.html` in this folder still shows the pre-#1890 `DisciplineGate`-rendered surface — kept for historical reference, not a current design target.
