# Disciplines gate (`/admin/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/DisciplinesSettingsPage.razor` |
| **Layout** | `MainLayout` — **explicit override** (`@layout MainLayout` in the file), bypassing the folder-default `AdminDisciplineGateLayout`. This is deliberate, not a drift: `AdminDisciplineGateLayout` redirects here when its gate is active, so this route must escape that layout or it would redirect to itself in a loop. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, explicit on this page too) |
| **Archetype** | Admin (gate surface) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **host-facet hard-gate destination**: page-canon §5 describes onboarding as "not a separate wizard flow" — just filling the mandatory fields on the settings surface. This page *is* that surface for the host/studio-staff facet, reusing the shared `DisciplineGate` component (the same one that powers the practitioner/student onboarding gate). Until the studio has at least one welcomed... **no** — this page sets the *taxonomy entries the discipline-gate itself unlocks on*, i.e. the studio-staff activation gate, distinct from `/admin/settings/studio`'s "disciplines welcomed" checkbox list (see that page's Discrepancies — two different disciplines concepts share the word "disciplines" here).

## Component inventory

`DisciplineGate` (shared component — chip-based `DisciplinePicker` family per component-canon §2: flat wrap, colour-only signal, no per-chip fill). Props: `Entries`, `Selected`, `OnToggle`, `OnSave`, `SaveLabel`, `CloseTarget="/admin/settings"`, `HardGate` (bound to `ShellGateState.HardGateActive`), `Error`.

## Behaviour

- On init: resolves tenant + actor from the auth claims; if no tenant, redirects to `/`.
- Loads existing welcomed-selection and the full taxonomy list (grouped/sorted by element then name).
- Toggling a chip is a pure local set-add/remove (no network call per toggle).
- Save persists the selection, marks the gate cleared (`ShellGateState`/`AdminDisciplineGateState`), and **navigates to `/admin/crm`** — not back to `/admin/settings` despite `CloseTarget` being set to that route. `CloseTarget` is presumably only the in-gate "close/back" affordance shown when `HardGate` is false, not the post-save destination.
- Save is a no-op (guarded) if nothing is selected, already saving, or tenant is unresolved.

## Required states (page-canon §8)

| State | Present? | How |
|---|---|---|
| initial loading | ✅ | Plain `"Loading…"` text (`_loading`) before the taxonomy/selection fetch resolves — same non-skeleton gap as elsewhere in this facet. |
| validation failure | ✅ | `_error` surfaces `InvalidOperationException.Message` from the save call inline via the `DisciplineGate`'s `Error` prop. |
| mutation pending | ✅ | `_saving` guards against double-submit (checked in `SubmitAsync`'s guard, though the flag itself isn't visibly threaded into `DisciplineGate`'s own busy rendering from this file — that's internal to the shared component). |
| mutation success | ✅ | Implicit — navigates away to `/admin/crm` on success rather than showing an inline confirmation on this page. |
| tenant missing | ✅ | Redirects to `/` if no tenant resolves from the claims (harder than the sibling pages' "forbidden panel" pattern — this one leaves the route entirely). |
| hard-gate lock | ✅ (page-canon §5) | `HardGate` prop drives whether the shell nav-dock stays locked while this gate is unresolved — enforced by the shared component/`ShellGateState`, not by this page directly. |

## Discrepancies / backlog

- **Two "disciplines" concepts share the word.** This page = the taxonomy the *discipline-gate* activates on (studio-staff role-activation gate, chip UI, canon-correct). `/admin/settings/studio`'s "Disciplines welcomed" = which disciplines the *physical space* accepts (raw checkbox grid, not canon — see that page's spec). Naming collision is confusing; not something to silently rename here.
- Save navigates to `/admin/crm`, a route unrelated to `CloseTarget="/admin/settings"` — worth confirming this is intentional (e.g. "gate cleared → go straight to the CRM workspace") rather than a copy-paste destination from a different gate call site.
- Not linked from the `/admin/settings` hub (see that page's spec) — reachable only by the gate redirect or a direct URL.
