# Student disciplines (`/me/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/DisciplinesSettingsPage.razor` |
| **Layout** | overrides to MainLayout |
| **Auth** | auth |
| **Archetype** | Tenant-Mobile (settings tab) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | TRC-ONBOARDING-GATE-001 |
| **Status** | scaffolded — spec pending |

## Component inventory
- Header · Settings (tab) · `DisciplineGate` (category-drum + `DisciplineMultiSelect` in Inline mode, FlowOS#4104 — see [`../../../../components/DisciplineGate/spec.md`](../../../../components/DisciplineGate/spec.md)) · Plate (Nav-dock)

## Required states
`ready` · `none-selected` (gate: other tabs locked) · `selected` · `saving`

## Behaviour
Discipline-first facet gate — until a discipline is selected, other Settings tabs stay locked. See [`../../../../page-canon.md`](../../../../page-canon.md) onboarding gate.
