# Student disciplines (`/me/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/DisciplinesSettingsPage.razor` |
| **Layout** | overrides to MainLayout |
| **Auth** | auth |
| **Archetype** | Tenant-Mobile (settings tab) |
| **Mockup** | removed (#10828 layer 6) — the board is the only visual source, see [`board-index.md`](../../../../redesign/board-index.md) |
| **Эталон** | TRC-ONBOARDING-GATE-001 |
| **Status** | scaffolded — spec pending |

> **D52-X102 (#12978):** the route is a page of the menu «Навчання», no longer a redirect: kicker «Моє», title «Дисципліни», a hint, then the body of the settings category (`StudentDisciplinesSettingsBody`). Boards MyDisciplines / DeskMyDisciplines also draw a list of directions with a panel at 1440; the page still shows the chip cloud of the settings body (see the PR of layer 2).

## Component inventory
- Header · Settings (tab) · `DisciplineGate` (category-drum + `DisciplineMultiSelect` in Inline mode, FlowOS#4104 — see [`../../../../components/DisciplineGate/spec.md`](../../../../components/DisciplineGate/spec.md)) · Plate (Nav-dock)

## Required states
`ready` · `none-selected` (gate: other tabs locked) · `selected` · `saving`

## Behaviour
Discipline-first facet gate — until a discipline is selected, other Settings tabs stay locked. See [`../../../../page-canon.md`](../../../../page-canon.md) onboarding gate.

`DisciplineGate` is passed `MaxSelected="DisciplineSelectionLimit.Max"` (FlowOS#5318, currently 10), matching `StudentProfile.SetDisciplinePreferences`'s own guard — see [`../../../../components/DisciplineMultiSelect/spec.md`](../../../../components/DisciplineMultiSelect/spec.md) for the capped-selection behaviour this forwards into.
