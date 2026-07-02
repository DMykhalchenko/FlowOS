# Discipline settings (`/practitioner/settings/disciplines`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings/disciplines` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/DisciplinesSettingsPage.razor` |
| **Layout** | `MainLayout` (overrides the folder's `PractitionerGateLayout` — this page IS the gate's own destination, so it must render outside the gate to avoid a redirect loop) |
| **Auth** | auth (`[Authorize]` on the page + `AuthorizationPolicies.Practitioner` inherited from `Pages/Practitioner/_Imports.razor`) |
| **Archetype** | Tenant-Mobile/Desktop — settings surface (category-drum + contextual dock + Guide, page-canon §5a) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §5a (onboarding-gate = settings surface, not a separate wizard) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Teacher-role activation/soft-gate surface (page-canon §5a "Роль і студії"): select disciplines from the taxonomy, save to activate the practitioner role and unlock the rest of the shell. Reuses the same `DisciplineGate` component as the first-run hard gate, parameterized with `CloseTarget="/practitioner/profile"`.

## Component inventory

`DisciplineGate` (single composed component — chip taxonomy, save action, hard-gate banner variant) — no other page-level markup; everything is delegated.

## Behaviour

On load, resolves the actor's practitioner profile; if none exists, redirects to `/activate` (the true first-run flow lives there, not here). Populates `_selected` from the profile's current disciplines, fetches the taxonomy, and renders `DisciplineGate`. Toggling a chip adds/removes it from `_selected`. Save calls `SetDisciplinesAsync` then `ActivateProfileAsync`, clears the hard-gate state (`ShellGate.SetHardGate(false)`), and navigates to `/practitioner/profile`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain `<p aria-busy="true">` loading text (no skeleton) while resolving profile + taxonomy |
| no profile | Redirect to `/activate` before any render (not a page-level empty-state) |
| hard-gate active | `DisciplineGate`'s `HardGate` prop drives a locked-surface banner (per page-canon §5a: dock/other categories dimmed until saved) |
| validation/mutation failure | `Error` prop surfaces the domain error inline inside `DisciplineGate`; component stays on-screen, editable |
| mutation success | Navigates away to `/practitioner/profile` — no inline success state |

## Discrepancies / backlog

- No distinct empty-state if the taxonomy itself returns zero entries — `DisciplineGate` is trusted to handle that internally; not verified from this page alone.
- Layout override (`MainLayout` instead of the folder's `PractitionerGateLayout`) is intentional and correct (avoids the gate redirecting to itself) but is easy to miss when reading route tables in isolation — worth a one-line comment in code pointing here.
