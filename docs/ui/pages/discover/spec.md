# Discover (`/discover`) — page spec

| field | value |
|---|---|
| **Route** | `/discover` — **a redirect, not a page** |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/DiscoverPage.razor` (14 lines: `OnInitialized` → `NavigateTo("/me/feed?group=discover", replace: true)`) |
| **Layout** | MainLayout (never rendered — the redirect fires on init) |
| **Auth** | auth (base `[Authorize]`) |
| **Archetype** | none — the surface is a **flow-feed group**, not a page |
| **Canon** | [`../me/feed/spec.md`](../me/feed/spec.md) → Feed model · page-canon §6a (the Стрічка ring) |
| **Эталон** | TRC-FEED-PROJECTION-001 |
| **Mockup** | [`mockup.html`](mockup.html) — **draws nothing**, deliberately: a redirect has no rendered surface. The Discover surface is drawn in [`../me/feed/mockup.html`](../me/feed/mockup.html). |
| **Status** | **retired as a page (#1986)** — Discover is a cell in the Стрічка ring. Spec rewritten 2026-07-11 (#2449), mockup rewritten 2026-08-05 (#3605). |

## What this route is

**Nothing renders here.** `/discover` exists only so that inbound links written before #1986 (dashboard, profile, membership, feed-assist) still land somewhere sensible: the route redirects to `/me/feed?group=discover`, which pre-activates the **Discover cell** of the Стрічка ring.

The surface itself — browsing bookable slots across the platform, and what happens when you open one — is specified in [`pages/me/feed/spec.md`](../me/feed/spec.md), where Discover is a `FeedGroupPolicy` group like any other. It obeys the feed's row law (`FlowCard` in the `.fd` drum) and the item-open drill-in (`EventDetail`), not a grid of its own.

## History — why this spec used to say otherwise

The previous version of this spec recorded an IA ratification (2026-07-02) that Discover was **"a standalone browse page, not a `FeedGroupPolicy` feed-group tab"**, wrapping `DiscoveryFeedSource` through a `FlowCalendarGrid`, and it documented that page's behaviour (`LoadSlots`, `NavigateToBooking` → `/s/{slug}/book/{id}`) and its gaps. **#1986 reversed that decision** and folded Discover into the ring — but the spec was never updated, so it kept describing, in the present tense, a page whose code had been reduced to a redirect. `NavigateToBooking` has zero hits in the repo today.

That is the failure mode this file is now a record of: **a spec that documents a decision is not the same as a spec that documents the code, and when the decision is reversed the spec must be rewritten, not annotated.** Its three "Discrepancies" (a silent no-op on an empty `StudioSlug`; no facet/role relationship despite requiring auth; "if a future increment folds Discover into Стрічка, that is a product decision, not a documentation fix") all described the retired page — the third one had, in fact, already happened.

**And the rewrite missed half the folder (#3605).** `spec.md` was corrected in #2449; `mockup.html` beside it was not, so for another four weeks it kept drawing the standalone browse page — the slot grid, "Знайти заняття", and the `StudioSlug` silent-no-op discrepancy this section records as retired — while the spec two files away correctly called the route a redirect. `flowos canon /discover` serves **both**, so resolving canon for this route handed you an accurate spec and a picture of a page that had not existed since #1986, and the picture is the artifact people look at first. Rewriting a spec is not finishing the job: **the canon for a surface is the folder, not the file.** Whatever the spec now denies, check that the mockup is not still drawing it.

## Not covered by the fixed-window rule (#6824)

`component-canon.md` §6e (public lists of practitioners and studios keep a fixed window) does **not** apply to this route: it renders nothing, and the Discover cell it redirects to lives inside the shell, where `main.flow-content` already scrolls. A nested scroller there would be a second scrollbar, not a bounded page. The public lists the rule governs are `/practitioners` and the Викладачі region of `/s/{Slug}`.

## Discrepancies / backlog

- None for this route: a redirect has no states, no empty case, and no next-move of its own. Anything about Discover's *behaviour* belongs in [`pages/me/feed/spec.md`](../me/feed/spec.md).
