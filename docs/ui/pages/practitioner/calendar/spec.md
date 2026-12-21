# Practitioner calendar (`/practitioner/calendar`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/calendar` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/HostCalendarPage.razor` |
| **Layout** | `MainLayout` (base, no override) |
| **Auth** | auth (`[Authorize]`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Mockup** | *(none was ever authored for this route — not inventing one now, per AGENTS.md)* |
| **Эталон** | TRC-CALENDAR-001, component-canon §5 |
| **Status** | deep-link fallback (#2321) |

## Purpose

Not a content-rendering page. `/practitioner/calendar` is a **newly-discovered orphan** (zero inbound links from any nav/shell/ring, confirmed by a repo-wide grep during #2321) that a prior audit (#2310/#2311) had incorrectly recorded as "the dock destination itself" — the dock's Календар key has always pointed at `/calendar` (`FlowDock.razor`, hardcoded `href="/calendar"`, no facet branching), never at this route. This page rendered a tenant-scoped month grid of the studio's own scheduled events (`GetTenantLoader` → `HostCommitmentFeedSource`). `/calendar`'s `GetAggregateLoader` already includes that exact same source (via the Host facet's «Актуальне» cell) **unioned** with the studio's own open slots (`HostFeedSource`, via the «Студія» cell) — a strict superset of what this page showed. On load this page immediately client-side-navigates to `/calendar`.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` calls `Nav.NavigateTo("/calendar", replace: true)` — `replace: true` so the fallback hop doesn't linger in browser history.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state.

## Discrepancies / backlog

- **A prior audit's "canon-sanctioned dock destination" claim for this route was never verified against `FlowDock.razor`'s actual markup** — it repeated an assumption instead of checking the dock component's href, and that wrong claim then propagated into `docs/ui/sitemap.md` and `docs/ui/page-canon.md`'s #2315 pass (both corrected in #2321). Worth a reminder for future route audits: "is this reachable from the dock" is a one-line grep, not an inference from a file's own code comment (`HostCalendarPage.razor`'s own comment called itself "the ratified month grid... a thin host" — true of its *implementation*, but said nothing about *reachability*, and the audit conflated the two).
- `IActiveFeedStore.GetTenantLoader` (the **method**) and this page's `.razor.css` were removed as dead code once this page stopped calling them (#2321) — nothing else referenced either. **The `IActiveFeedStore`/`DefaultActiveFeedStore` types themselves are very much alive**: registered in `Program.cs:203` and consumed by `/calendar` (`CalendarPage.razor:11`) and the Стрічка. Clarified in the canon-rot sweep (#2449) — the original wording read as if the types had been deleted.
