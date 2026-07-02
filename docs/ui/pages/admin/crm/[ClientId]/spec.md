# Client detail (`/admin/crm/{ClientId}`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/crm/{ClientId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Crm/ClientDetailPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Deep-linkable, full-page view of a single client's card. Functionally this is **the same feature as `/admin/crm`'s inspector**, reachable as its own URL instead of `?id=` on the list — see Discrepancies, this is FlowOS#1864's flagged alt-nav duplicate.

## Component inventory

Same as `/admin/crm`'s inspector: `CrmClientDetail` (header + stat-strip + actions + line-row sections) · a manual back-link row (`<FlowIcon name="arrow_back">` + "CRM" label, hand-rolled — not `FlowAppView`) · the identical inline edit form and inactivate-confirm panel, byte-for-byte the same fields/logic as the list page's inspector.

## Behaviour

Identical to `/admin/crm`'s inspector, minus the master list: load the card by route parameter, show Forbidden/Loading/NotFound/Error/Ready, allow inline edit, inactivate (with confirm), and hand off to `/admin/memberships/new?clientId=…`. The only structural difference is a manual "← CRM" back link instead of `FlowAppView`'s `InspectorOpenChanged` close behaviour.

## Required states (page-canon §8)

Identical set to `/admin/crm`'s inspector states: forbidden, loading, not-found, partial failure (with retry), validation (edit form, same weak client-side guard as the list's inspector), mutation pending/success/failure (inactivate, edit save, note save).

## Discrepancies / backlog

- **This entire page duplicates `/admin/crm`'s inspector** — identical component (`CrmClientDetail`), identical inline-edit fields and logic, identical inactivate-confirm flow, identical membership hand-off. FlowOS#1864 already flags exactly this pair as an "alt-nav — route duplicates a query-param path" reconciliation candidate; this spec confirms the duplication is real in the current code (not stale), down to matching field names and enum shapes (`DetailState` here vs. `InspectorDetailState` on the list page — same four+one values, different type). Reconciling to one implementation (e.g. this route redirects to `/admin/crm?id=…`, or vice versa) removes real maintenance risk: the two copies can already drift (e.g. only the list page shows a "not found" *and* separately tracks list-vs-inspector loading; this page conflates them into one `DetailState`).
- Manual back-link instead of `FlowAppView` — a smaller, standalone inconsistency worth folding into whichever direction #1864 resolves the duplication.
