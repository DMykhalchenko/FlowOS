# Flow Workspace — spec

| field | value |
|---|---|
| **Route** | `/me/workspace` *(proposed — not yet wired; no `.razor` exists)* |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/WorkspacePage.razor` — not yet created (#5335) |
| **Layout** | StudentMeLayout (same shell family as `/me/feed`) |
| **Auth** | auth |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — SHELL-tier, sibling of [`../me/feed/spec.md`](../me/feed/spec.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001 (destination naming) |
| **Status** | pending — spec + mockup done, `.razor` not started |

## What this is

A **role-aware app-launcher grid**: one squircle tile per destination the actor's active facet can
reach, iOS-homescreen-style (4 tiles/row on mobile). Owner-requested (Danylo, 2026-09-07, iterated
live as an Artifact preview before landing here) because the `/me/feed` ring's own scaling limit —
Host resolves 19 cells, Teacher 16 (`FeedGroupPolicy.HostRankOrder`/`TeacherRankOrder`) — doesn't
page well by swipe alone. The grid shows every reachable destination **at once**, zero gestures,
instead of one-at-a-time by ratchet.

**Workspace REPLACES Стрічка as the dock's home key.** This was **not** the starting design — the
first iteration kept Workspace as an *additional* surface alongside the ring — but the owner
corrected this mid-review: the ring's own paging problem is the reason Workspace exists, so keeping
both means the paging problem is still there, just one tap further away. «Актуальне» is now an
**ordinary tile** in the grid, identical in treatment to every other tile — not a special anchor, not
a separate dock destination. Opening it is how you reach the chronological stream; the stream itself
(the ring, `FeedGroupPolicy`'s fan-out, #2902/#2904) is unchanged *as a destination*, only how you
arrive at it changes.

## Canon exception — scoped, and narrower than it first looked

**`component-canon.md` §0 (law 3) forbids a rectangular content box:** *"Lines and tone, not cards
(the default for everything)... never stacked rounded boxes/cards... If you reach for a box, stop."*
The approved design is **not** the violation the first iteration proposed, though — three rounds of
live feedback narrowed it to something already inside canon's own stated exception:

1. **First proposal**: filled/coloured iOS-style tiles — squarely the forbidden shape, would have
   needed a brand-new, unprecedented exception.
2. **Owner correction 1**: no boxes at all — bare/ringed icons, no fill. Explored three options
   (circular ring · neutral crest · bare glyph); owner picked a **squircle outline**, closer to §7's
   avatar-ring language (circular avatars already carry a thin `currentColor` ring) than to a card.
3. **Owner correction 2**: give the tiles the **same tone-fill** the nav-dock already uses
   (`--paper-1`/`--dock`). This is the version that ships.

**Why version 3 is not a new exception.** §0 already names one surface allowed a rounded `--paper-1`
fill: *"reserved for the dock / FlowPlate button-group and the Guide strip only; it is never a
content card."* A launcher grid **is** a button group — the same category the dock and `FlowPlate`
already occupy — so filling its tiles with that same tone is an **application** of the existing
named exception, not a second one invented for this page. The precedent for a scoped, *named*
exception at all (rather than a silent violation) remains §3's email-CTA fill — this page's
cross-reference in §0 should say "button-group fill, same as the dock" rather than "second
exception," since that is the more accurate claim.

**What stays a hard rule, unchanged by any of this:** tiles carry **no per-tile colour** — monochrome
icon (`--sumi-2` stroke) on the shared tone, no discipline-hue coding. §7's element-colour language
(wood/fire/water/earth/metal) is deliberately **not** extended to this surface; a 20+-tile host grid
in five hues would read as decoration, not information — the hues mean something specific
(discipline) elsewhere and would mean nothing here.

## Content — real destinations, not placeholders

Feed tiles are drawn from `FeedGroupPolicy`'s per-role rank order
(`src/Web/FlowOS.Web/Feed/FeedGroupPolicy.cs`) — same source of truth the ring itself resolves from,
so the grid is a second projection of the same destination set, not a competing one.

| Role | Feed tiles (`FeedGroupPolicy`) | + role-specific extra | Total | Rows @ 4/row |
|---|---|---|---|---|
| Student | Актуальне · Обране · Досліджуй (`StudentRankOrder`, 3) | **Абонемент** (`/me/membership`) · **Мої записи** (`/me/bookings`) · **Моя історія** (`/me/history`) · **Дисципліни** (`/me/settings/disciplines`) | 7 | 2 |
| Teacher | `TeacherRankOrder` (16) | — | 16 | 4 |
| Host | `HostRankOrder` (19, Pro-gated cells drop for non-Pro tenants same as the ring, #4325) | — | 19 | 5 |

**The extra tiles are Student-only, and deliberately not a generic per-role filler.** The first
attempt at fixing Student's sparse 3-tile screen added 4 *universal* app tiles (Calendar/Profile/
Settings/Support) to every role. The owner rejected this on sight: Calendar and Profile are already
**dock keys**, so repeating them in the grid is the exact "same button twice on one screen" problem
being solved. The corrected fix adds only what's genuinely missing — four of the Student's **own
existing pages** (`Components/Pages/Student/{MyMembershipPage,MyBookingsPage,MyHistoryPage,
DisciplinesSettingsPage}.razor`) that are real, shipped routes today but have no entry point outside
being buried under settings/profile. Teacher and Host get nothing added: they were never sparse, and
inventing filler for them would reproduce the same mistake in the other direction.

## Layout

- **Mobile: 4 tiles per row.** Squircle tile: 54×54px, `border-radius: 22%`, filled `--paper-1` (no
  border) — the nav-dock/`FlowPlate` tone plane, not a new fill. Icon: 32px line glyph, `--sumi-2`
  stroke, 1.6px weight, no fill — monochrome, no per-discipline colour.
- **Label**: single line, `white-space: nowrap; overflow: hidden; text-overflow: ellipsis`, same rule
  `AssistRow` titles use (#5169) — a wrapping label would change the tile's height, which is exactly
  the row-law reasoning #5169 already established for a different component; reused here rather than
  re-litigated. Label width matches the tile's own grid-column width (the tile stretches to fill its
  column; the label is `width: 100%` inside it).
- **Wide:** same 4-per-row rhythm kept rather than stretched — matches the phone reference the owner
  named; widening the grid on desktop is open follow-up, not decided here.
- No search, no toolbar — this is a scan-and-tap surface, not a filtered list.

## States

`ready` (grid) only, for this pass. `loading`/`empty`/`error` are open — an "empty" case barely
exists (Student's 7-tile floor, feed + extras, is the minimum any facet resolves) but is not yet
designed.

## Discrepancies / backlog

- **Not wired to a route yet.** No `.razor` should be written until the open questions below are
  settled — this spec is mockup-first per the UI canon-change discipline.
- **`docs/ui/pages/me/feed/mockup.html`'s illustrative dock updated** (this task) to show
  `Воркспейс · Календар · Профіль`, so the two mockups agree.
- **`page-canon.md` §1's dock law (line ~26) deliberately NOT touched by this task.** That paragraph
  is the ratified, test-backed destination law — `FlowDock.razor`'s hardcoded `/calendar`/etc. hrefs,
  `AccountRedirectTests` (guards `/` and post-login resolving to `/me/feed`), `PageTitleSuffixTests`
  all key off it. Replacing "Стрічка = the home" with "Воркспейс = the home" there is a real
  routing/redirect change with its own test blast radius (mirroring #2230's own scope when it made
  the *opposite* change, calendar→feed) — it needs its own Feature, not a mockup task's sign-off.
  This spec and the illustrative mockups above record the **intent**; `page-canon.md` and the actual
  redirect/dock code are out of scope here, explicitly, until that Feature exists.
- **Open questions for the owner:**
  - Nav entry point to `/me/workspace` — is the dock's first key now literally labelled "Воркспейс",
    or does "Стрічка" get renamed in place and point at the new route? (This spec assumes the former,
    matching the artifact iteration, but the dock spec itself hasn't been touched to confirm it.)
  - Per-tile badge/count (unread, pending) — the ring shows counts today (`FlowFeedGroupBar`'s `cnt`);
    does a workspace tile need the same? The mockup includes an illustrative badge on 3 tiles
    (Клієнти/Черга/Сповіщення) as a sketch, not a ratified treatment.
  - Does `FlowFeedAssist`'s empty-state catalog interact with this page at all, or is it purely a
    ring concern now that the ring is one tap away instead of the landing surface? Not addressed here.
- Related: `../me/feed/spec.md` (the ring this now sits in front of), #2902/#2904 (ring fan-out),
  #2230 (feed-is-home — the decision this page's dock change most directly revises), #5330 (epic),
  §0/§7 (`component-canon.md`).
