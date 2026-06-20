# Shell — OS-like three-layer navigation + feed-path + focus-detail

Trace ID: TRC-SHELL-001
Status: CONFIRMED (owner 2026-06-19, revised). The application shell: how navigation, the feed, and
detail compose across devices. Mockups: `docs/ui/_mockup-17-shell-final.html` (nav/dock/fade),
`docs/ui/_mockup-18-feed-path-detail.html` (feed-path + focus-detail), `docs/ui/_mockup-16-dock-edge.html`
(fade study). Builds on TRC-IA-NAV-001, TRC-FEED-VOCAB-001, TRC-FEED-PROJECTION-001,
TRC-AVATAR-OUROBOROS-001, TRC-CALENDAR-001. Code: `FlowFeed.razor` already has a Week/Month toggle +
day-grouping.

> REVISION NOTE (owner 2026-06-19): the dock is **three** buttons, not four (Пошук removed until used;
> may return later as "shortcuts" to feed projections). **Календар is split out into its own button**
> (no longer a toggle inside Стрічка). Стрічка absorbs the stacks (it IS the stacks page). See
> "Nav-dock" and "Стрічка as the unified window of available feeds" below — these supersede the earlier
> "Стрічка and Календар are ONE thing / Week-Month toggle" framing in this doc.

---

## Three layers (OS-like), top to bottom

1. **Top bar** (thin, Linux-style system strip): facet-switcher (role) · context/title · bell
   (Сповіщення, with unread badge) · gear (settings). System minimum for active actions. NOT section
   navigation. Notifications live HERE (out of the dock).
2. **Content container** (middle): the working area — the feed / master-detail.
3. **Nav-dock** (bottom, floating island): the section buttons. Floats over the lower edge with a blur
   backdrop, like an OS dock.

The "window" effect is created by **transparency at the dock edge**, not frames or shadows: content
**fades** into the background at the dock level (FADE chosen over BLUR — cheap, clean, works on weak
Android; "depth via transparency" not heavy backdrop-filter). On mobile a launched feed is a window
between the top bar and the dock; both system layers stay visible.

## Top-bar shows the ACTIVE FEED (owner — mobile and web)

The top-bar context must indicate **which feed is currently open** — the active "window title", in the
OS metaphor. Today the context shows only the studio name ("My Studio"); it must also show the active
feed (Стрічка / a specific launched feed / Календар). Applies on **both mobile and web**. This is the
user's "where am I" anchor: open the payments feed → the top-bar says so; back to Стрічка → it says
Стрічка. Keep it compact (it shares the thin strip with facet · bell · gear); on narrow screens the
studio name may collapse in favour of the active-feed label. It is an INDICATOR, not a control — tapping
section buttons stays in the dock.

## Nav-dock = THREE buttons (owner, revised)

**Стрічка · Календар · Профіль.**
- Пошук is **removed** until there is a real use for it (owner: don't ship an empty button). It may
  return later as **"shortcuts"** — pinned ярлики to specific feed projections (desktop-icon style),
  not a generic search. Open product question deferred.
- The dock may have fewer than four; system items (Сповіщення, settings, facet) live in the TOP BAR.
- **Button form is IDENTICAL on all devices** (owner): vertical — icon above label. Desktop does NOT
  switch to a horizontal pill. Only the DOCK WIDTH changes, never the button shape.
- **Dock width adapts** (owner): mobile = same width as a feed-item card (one vertical axis; dock and
  cards share the column); large screens = proportional (wider dock, same vertical buttons).

## Стрічка as the unified window of available feeds (owner — HATEOAS as a metaphor)

Стрічка is NOT merely "a list of events." It is the **unified window of the user's currently AVAILABLE
feeds**, structured by projection. The mental model is **HATEOAS as a metaphor** (not a literal
protocol — no hypermedia controls in JSON): a state exposes the transitions available from it. Here,
when a user opens a feed they take one that is **available to them**; Стрічка **structures those
available feeds by projection**.

- "Availability" is computed **on the server by projection rules** (by facet/role and by state — e.g.
  an unpaid balance makes a payments feed available; new students make their feed available). The UI
  just renders what is available; it does not implement a literal hypermedia transport.
- The **stacks** (TRC-FEED-VOCAB-001) live HERE — Стрічка is the stacks page. The feed-path (week,
  focus on the nearest event = "наступний крок") is one projection within Стрічка; the type-stacks are
  the structuring of what's available.
- **Per-facet projections** (owner): one person, several roles. Someone who TEACHES yoga (teacher
  facet) and LEARNS karate (student facet) sees, in each role, the projections of THAT role. The flow
  principle: **if we know the next action, we assist via the flow-feed.** Focus = the role's next step.
- A quick **"+ Подія"** (create) action lives in the feed toolbar.

## Календар = its own button (owner, revised)

Календар is **split out into its own dock button** — a separate month/grid projection, not a toggle
inside Стрічка. It is still the calendar described in TRC-CALENDAR-001 (grid of dates, cells show feed
TYPE spines, date → mini-menu → launch a typed feed), now reached directly from the dock rather than
via a Week/Month toggle. Стрічка and Календар are two PROJECTIONS of the same underlying events, but
they are two separate destinations (two buttons), because they are different ways of looking.

## Layout law (single, cross-cutting — owner)

**Narrow screen → extra information expands compactly at the BOTTOM (sheet/layer).**
**Wider screen → MASTER-DETAIL (master + detail beside it).**
One mechanism, layout chosen by CSS breakpoint / container width — never a C# `if(IsMobile)`.
Spines consistency: full mode (desktop) = bars; collapsed (mobile) = dots.

## Adaptive volume + a link to more (owner — applies to former-table surfaces too)

For dense surfaces (what used to be FlowDataGrid tables — CRM, payments, etc.): do NOT decide
"keep table vs. force cards." Instead show **the volume the device allows**, then a **link loads the
details** — at the BOTTOM on narrow, in the MASTER/detail on wide. Same layout law. The card/feed-item
shows what fits; the rest is one link away.

## Master width is FIXED; detail is elastic (owner)

On large screens, do NOT stretch feed-items wide (a stretched card = dead space between avatar and
time, hurts reading). Instead:
- **Feed (master)** keeps a width close to mobile — a comfortable reading column (~400px); it does not
  grow.
- The remaining space goes to **detail** (elastic). master fixed, detail rubbery.
- Breakpoints: mobile = feed only (detail = bottom layer); tablet/narrow-desktop = feed + detail begin
  to fit; wide-desktop = feed stays ~400px, detail takes the rest.

## Detail default = the focused event (owner) — NOT a separate digest

When nothing is selected, the detail pane shows the **focused event** (by default the nearest one, the
same one highlighted in the feed). It is the focused event expanded, not a separate "day digest" widget.
Selecting another card moves the focus; detail follows. Feed (path, focus on nearest) on the left ↔
detail (the focused step) on the right.

## Icons: type-icon vs person-avatar (distinct shapes, one light language)

- **Person** (feed-item, profile) = ouroboros ring (TRC-AVATAR-OUROBOROS-001): open tapered ring of the
  person's discipline-light around the first letter.
- **Feed-type** (calendar/menu type icon) = **squircle**: a thin solid contour (rounded/cut-corner
  square), no fill, the type icon inside in the type colour. Different entities → different shapes; both
  are thin-contour light, one family.
- Card accent = discipline gradient at −20% (rgba fixed-stop technique), NOT a left colour bar.
- Icon PACK = **Solar** (MIT, bold-duotone), sourced via a thin adapter (TRC-ICON-ADAPTER-001). One
  set, no hybrid. Person avatar (ouroboros) is NOT from this set.

## CODE / IMPLEMENTATION FLAGS

1. One shell component tree: top bar + content + nav-dock (THREE: Стрічка · Календар · Профіль). Layout
   by CSS breakpoint/container query; no server width branch. Dock button = one component, vertical,
   identical everywhere; only dock width varies (mobile = card width; desktop = proportional).
2. Стрічка = unified window of AVAILABLE feeds, structured by projection (stacks live here; feed-path is
   one projection). Availability computed server-side by projection rules (by facet + by state) — a
   data/read-model concern, NOT a literal HATEOAS transport. Per-facet projections (one person, several
   roles; each role shows its own projections).
3. Календар = separate destination (own button), the month/grid projection (TRC-CALENDAR-001:
   date → mini-menu → launch). Two projections of the same events, two buttons.
4. Focus model (flow): the feed marks the role's next step (nearest upcoming) as focus; detail binds to
   the focused event by default; selecting a card re-binds focus. No separate digest component.
5. Adaptive volume for dense surfaces: show what the device allows, then a link loads details (bottom on
   narrow, master/detail on wide). Replaces the "delete vs keep FlowDataGrid" question.
6. master fixed ~400px; detail `flex:1`. Do not widen feed-items on large screens.
7. FADE mask at the dock level (gradient to `--paper`); not blur. Bell + gear + facet in the top bar.
8. Type icon = squircle thin-contour; person = ouroboros ring. Keep the two shapes distinct.
9. Top-bar context shows the ACTIVE FEED (mobile + web): active-window-title indicator (Стрічка / a
   launched feed / Календар), compact, collapses studio name on narrow. Indicator, not a control.
10. Icons via the Solar adapter (TRC-ICON-ADAPTER-001): `FlowIcon` + `IIconRegistry`, embedded JSON,
    semantic names; person avatar (ouroboros) stays separate.

## Status

Confirmed (revised). Canonical shell: dock = Стрічка · Календар · Профіль; Стрічка = unified window of
available feeds (HATEOAS-as-metaphor; stacks + feed-path live here, per-facet projections); Календар =
its own month/grid projection button. Пошук deferred (may return as pinned shortcuts). Adaptive-volume
+ link supersedes the table-vs-cards question.
