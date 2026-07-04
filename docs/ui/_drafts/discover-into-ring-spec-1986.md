# Spec — Discover as a flow-feed group in the Стрічка ring (#1986)

Status: **APPROVED (Smith, 2026-07-04) — section A implemented; section B split to #2004.**
Parent: #1414 · Source: staging #1983 (Smith, file_17/18/21) · Canon: component-canon §6a, page-canon §2/§gate.

## Problem (from staging)

- **file_17**: "Discover is not a feed inside Стрічка — it's a separate SCROLLING page." Today Discover is a standalone route `/discover` (`DiscoverPage.razor`) rendering a **FlowCalendar week view**, wholly outside the Стрічка feed-group ring.
- **file_21**: on a feed-item click the web shows a **bottom panel instead of master-detail** (desktop should be master-detail; mobile a bottom-sheet).

Both violate canon: §6a says Стрічка is a **ring of flow-feed groups**, each activating into the **vertical drum**; the layout law says drill-in detail is **narrow → bottom-sheet, wide → master-detail** (page-canon §2, component-canon §82).

## Design rationale (frontend-ux Step 1)

1. **Who & where**: Student, iPhone-first (the primary Стрічка consumer); must not break tablet/desktop. Discover = "what's happening around me I'm not yet subscribed to."
2. **Primary action**: browse the Discover feed and open one item to act on it (book/detail). One feed active at a time; opening an item is the single drill-in.
3. **Placement logic**:
   - *Convention/§6a*: Discover becomes **a ring cell** beside «Актуальне» (+ any role feeds). Default active stays «Актуальне» — Discover never steals default focus.
   - *Hierarchy*: ring (context) → toolbar (only when items) → drum (content). No standalone scroll page, no title header (the ring already names the group).
   - *Proportion/Convention*: detail follows the layout law — **wide = master-detail pane** (`FlowMasterDetail`), **narrow = bottom-sheet** that pushes the drum up, never an overlay.
4. **Interaction flow**:
   - Activate Discover ring cell → drum displaces to the Discover feed (snap ratchet, по одному).
   - Open an item → **wide**: detail pane fills the master-detail's detail slot (the same feed-item expanded, page-canon §94); **narrow**: bottom-sheet slides up (drag-dismiss, back top-left), drum occupies top half.
   - Close → back to the drum with focus preserved. All states: default/hover/focus-visible/active; skeleton on load; empty + error states.
5. **What I'm NOT adding**: no new Discover-specific card style (reuse `FlowCard`/`FlowFeedItem`); no C# `if(IsMobile)` (CSS breakpoint only); no calendar inside Discover (calendar lives at `/calendar`); no full-width buttons.

## The change (canon-aligned)

### A. Discover → ring feed-group  *(the core of #1986)*
1. `FeedGroupPolicy.cs` — add `DiscoverId = "discover"` and a `FeedRole.Discover` descriptor in `Resolve(...)` for the Student role (order: Актуальне first, Discover after).
2. `DefaultActiveFeedStore.cs` — inject `DiscoveryFeedSource`; in `GetGroups(...)` bind the Discover descriptor to `DiscoveryFeedSource.GetAsync`. **De-risked**: `DiscoverySlotFeedItemDto` already implements `IEventFeedItem` (`DiscoveryFeedSource.cs`), so it binds directly as a `FeedGroup.Loader` — no projection layer needed. Decide `AggregateAsync` inclusion (calendar) — likely include Discover as forward events (Q3).
3. `FeedPage.razor` `GroupLabel` — map `DiscoverId → Localizer["Feed.GroupDiscover"]` (new resource key, uk/en).
4. Retire the standalone `/discover` **as a redirect, not a delete** — it has 4 inbound links (`DashboardPage.razor:80`, `StudentProfilePage.razor:55`, `MyMembershipPage.razor:38`, and the feed-assist target `RoleBasedFeedAssistProvider.cs:12`) plus tests (`DiscoverPageTests`, `FeedAssistRoutingGuardTests`). Plan: `FeedPage` accepts a `?group=` query param to pre-activate a group; `/discover` becomes a thin redirect to `/me/feed?group=discover`. Repoint the 4 links to `/me/feed?group=discover` (or leave them on `/discover` and let the redirect handle it); update sitemap.md:69 and the tests. This preserves every entry point while removing the standalone calendar surface.

### B. Item-click detail = master-detail / bottom-sheet  *(scope decision pending — see Q2)*
5. Replace `FeedPage.OpenItem` full-page nav (`/me/event/{id}`) with a `FlowMasterDetail`-driven in-place detail: master = the drum, detail = the expanded feed-item (same vocabulary, page-canon §94). Breakpoint CSS-only.
6. Rework `EventDetailPage`'s always-bottom-sheet booking panel into the detail-slot content so it renders as a **master-detail pane ≥ md** and a **bottom-sheet < md** — one component per form-factor, breakpoint by CSS (component-canon §128). Preserve the booking/cancel flows.

> **B is feed-wide** (all groups open the same detail), not Discover-only. Recommend splitting B into its own task with its own spec (see Q2); then #1986 = section A only, and its DoD is trimmed to "Discover is a ring feed-group; opening an item drills in per the existing pattern," with B tracked separately.

## Canon citations
- component-canon §6a (`docs/ui/component-canon.md:94,98,99`) — ring of flow-feed groups, one active, default «Актуальне».
- Layout law (`page-canon.md:43`, `component-canon.md:82,83`) — narrow bottom-sheet / wide master-detail; sheet pushes content, never overlays.
- One component per form-factor, CSS breakpoint not `if(IsMobile)` (`component-canon.md:128`, `page-canon.md:161`).
- Detail = same item expanded (`page-canon.md:94`). `FlowMasterDetail.razor` = the primitive (currently unused).

## Open questions (Smith)
- **Q1**: Discover becomes a drum feed and `/discover` calendar view is retired (calendar stays at `/calendar`)? (Recommend yes per §6a + file_17.)
- **Q2**: Master-detail rework (B) — do it feed-wide in #1986, or split into a separate task and keep #1986 = Discover-into-ring only? (Recommend split.)
- **Q3**: Does Discover project into the calendar aggregate (`AggregateAsync`) or stay feed-only like NewStudents?

## Test plan
- Component (bUnit): Discover group appears in `GetGroups` for a Student; ring renders a Discover cell; default active = Актуальне (not Discover); activating Discover loads `DiscoveryFeedSource` items into `.fd`.
- If B in-scope: `FlowMasterDetail` renders detail in-pane ≥ md and as sheet < md (CSS assertion) with no `if(IsMobile)`.
- Visual: 390px + 1440px, both themes (frontend-ux Step 4).
