# Practitioner schedule (`/practitioner/schedule`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/schedule` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/SchedulePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Desktop (multi-studio calendar) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-CALENDAR-001, component-canon §5 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The teacher's own multi-studio calendar of sessions across every studio they collaborate with — the practitioner's "what am I teaching, where, and when" surface, with Day/Week/Month views and colour-coded studio attribution.

## Entry point (target — #2315 canon decision, not yet built)

This route is **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit) and duplicates the dock's own **Календар** (`/practitioner/calendar`, `HostCalendarPage` — "the ratified month grid over the STUDIO's own schedule," component-canon §5), which today only aggregates the practitioner's *current* tenant, not every active collaboration. Ratified resolution: extend `HostCalendarPage`/`FlowCalendar` to aggregate across all the practitioner's active collaborations (a studio filter/switcher), then retire this route as a duplicate — page-canon defines one Календар per role, not two. Tracked as **#2321**, which also folds in this spec's canon fixes below (canon `FlowCalendar`/`Segment`, partial-failure handling, real studio names). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

Hand-rolled calendar grid/week-columns/day-list — **does not use the canon `FlowCalendar` component** (component-canon §5). View switcher is a custom `.sc-view-btn` tri-state control, not the canon `Segment` (component-canon §2: "state = moving line (spring), not a filled pill"). `FlowIcon` (empty-state icon only).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | 5 skeleton blocks (`.sc-skeleton-block`) + a disabled-looking view switcher skeleton. |
| empty (no active collaborations) | Dedicated empty panel — icon + title + hint + a link to `/practitioner/collaborations` (the only route where the practitioner can gain a studio relationship). |
| empty (day/week/month has no sessions) | Per-slot-list "no sessions" text inline within the view, distinct from the top-level no-collaborations empty state. |
| partial / total failure | **Not handled** — `CollaborationClient`/`ScheduleClient` calls are unguarded; an exception during `OnParametersSetAsync` propagates to the shell's `ErrorBoundary` rather than a page-owned retry panel. |
| forbidden (403) | Not handled by this page — relies entirely on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | If the actor id can't be resolved from the auth state, silently `NavigationManager.NavigateTo("/")` — no forbidden/error message shown. |

## Behaviour

- On param-set: resolves the actor, fetches their **active** collaborations (`Status == "Active"`), and if none exist shows the `NoCollaborations` empty state instead of an empty calendar.
- Loads a rolling window (−1 month to +3 months from today) across every active studio tenant in one call, cached client-side in `_days`.
- **Day** view: prev/next day nav + a flat list of session cards (time · title · studio label · capacity), colour-varied by status class.
- **Week** view: 7 columns (today highlighted), each cell a stack of studio-colour-coded session buttons; clicking a session drills into that day's Day view.
- **Month** view: a grid of day cells, today + has-sessions states highlighted, session count badge per cell; clicking a cell drills into Day view.
- Studio attribution is anonymised to a letter (`StudioLabel` → "Studio A/B/…") keyed by first-seen order of the actor's active tenant ids, not the real studio name.
- Week navigation is clamped to −52 weeks in the past (`disabled="@(_weekOffset <= -52)"`); no forward clamp.

## Discrepancies / backlog

- **Bespoke calendar implementation, not `FlowCalendar`** — page-canon §5/component-canon §5 specify a canon month-grid (fixed day-number baseline, ≤5 event lines + `+N`, today lifted by tone). This page reimplements month/week/day grids independently; drift risk between this and the canon `FlowCalendar` used elsewhere (e.g. `/calendar`, `/discover`).
- **View switcher is a custom tri-state control**, not the canon `Segment` (moving-line state, centre hairline divider) — visually and behaviourally its own thing.
- **No partial-failure or retry UI** — any exception loading collaborations or the calendar bubbles to the shell `ErrorBoundary` instead of a page-scoped error+retry per page-canon §8.
- **`StudioLabel` shows an anonymised letter, not the real studio name** — likely intentional (multi-tenant client-side rendering without a cross-tenant name lookup), but worth confirming with the domain owner; a teacher probably wants to see the actual studio name they're teaching at.
