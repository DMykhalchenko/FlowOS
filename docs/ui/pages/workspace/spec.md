# Flow Workspace — spec

| field | value |
|---|---|
| **Route** | `/me/workspace` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/WorkspacePage.razor` |
| **Layout** | StudentMeLayout (same shell family as `/me/feed`) |
| **Auth** | auth |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — SHELL-tier, sibling of [`../me/feed/spec.md`](../me/feed/spec.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001 (destination naming) |
| **Status** | shipped (#5335) |

## What this is

A **role-aware app-launcher grid**: one squircle tile per destination the actor's active facet can
reach, iOS-homescreen-style (4 tiles/row on mobile). Owner-requested (Danylo, 2026-09-07, iterated
live as an Artifact preview before landing here) because the `/me/feed` ring's own scaling limit —
Host resolves 19 cells, Teacher 17 (`FeedGroupPolicy.HostRankOrder`/`TeacherRankOrder`) — doesn't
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
| Student | Актуальне · Обране · Досліджуй (`StudentRankOrder`, 3) | **Дисципліни** (`/me/settings/disciplines`) | 4 | 1 |
| Teacher | `TeacherRankOrder` (17 — includes «Учні»/`NewStudentsId`, restored by #4953 after this table was first drafted) | — | 17 | 5 |
| Host | `HostRankOrder` (19, Pro-gated cells drop for non-Pro tenants same as the ring, #4325) | — | 19 | 5 |

**The extra tile is Student-only, and deliberately not a generic per-role filler.** The first
attempt at fixing Student's sparse 3-tile screen added 4 *universal* app tiles (Calendar/Profile/
Settings/Support) to every role. The owner rejected this on sight: Calendar and Profile are already
**dock keys**, so repeating them in the grid is the exact "same button twice on one screen" problem
being solved.

**#5335 implementation review found the second attempt made the same mistake for a different
reason.** The corrected fix as drafted here added four of the Student's "own existing pages"
(`Components/Pages/Student/{MyMembershipPage,MyBookingsPage,MyHistoryPage,
DisciplinesSettingsPage}.razor`), on the claim that they were real, shipped routes with no entry
point outside settings/profile. Three of the four are not: `MyMembershipPage`/`MyBookingsPage`/
`MyHistoryPage` are dead-end redirect stubs to `/me/profile` and `/me/feed` respectively, folded
there by #2903/#2912 — well before this spec was drafted. Wiring tiles to them would have reproduced
the exact duplicate-destination problem this section already rejected once, just via a stale
premise instead of a universal-filler one. Only `DisciplinesSettingsPage` (`/me/settings/disciplines`)
is a real, standalone, currently-unsurfaced page, so it is the Student's only extra tile — Student's
grid is 4 tiles (1 row), not 7. Teacher and Host get nothing added: they were never sparse, and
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
exists (Student's 4-tile floor, feed + the Дисципліни extra, is the minimum any facet resolves) but
is not yet designed.

## Discrepancies / backlog

- **Wired (#5335).** `WorkspacePage.razor` implements `/me/workspace`; the dock's first key is now
  literally labelled "Воркспейс" and routes there (below resolves the nav-entry-point question this
  section used to leave open).
- **`docs/ui/pages/me/feed/mockup.html`'s illustrative dock updated** (this task) to show
  `Воркспейс · Календар · Профіль`, so the two mockups agree.
- **Icon set replaced (#5381).** 13 of 21 tile glyphs (`WorkspaceTileIcons.cs`) were weak or outright
  duplicated: `new-students` (Учні) had no glyph of its own and reused `clients`'s path verbatim since
  #4953, `practitioners` was near-identical to `clients`, `bookings` was a bare checkmark
  indistinguishable from any generic "done" state, `slots` (Записи) read as an apps/dashboard grid
  rather than time slots. Replaced with verbatim Lucide (lucide.dev, MIT) path data, re-stroked to this
  page's 1.6px convention — not hand-retraced. `mockup.html`'s `ICONS` updated to match; also fixed
  `EXTRA_IDS`/`FEED_IDS` there, which still listed the three dropped Абонемент/Мої записи/Моя історія
  extras and was missing `new-students` from the Teacher ring (both pre-existing staleness, unrelated
  to the icon swap, caught only because removing the orphaned icon defs would have broken the mockup).
  Iterated with the owner live via an Artifact preview before landing, matching this page's own
  original design process.
- **`page-canon.md` §1's dock law (line ~26) updated for the dock key only (#5335); the post-login/`/`
  redirect stays untouched.** The dock destination sentence now names Воркспейс as the dock's home
  key. `AccountRedirectTests` (guards `/` and post-login resolving to `/me/feed`) was deliberately
  **not** touched — replacing the actual landing route is the bigger, separately-scoped change this
  section originally flagged (mirroring #2230's own scope when it made the *opposite* change,
  calendar→feed), and #5335's acceptance criteria named only the dock key. Whether Workspace should
  also become the post-login landing is still open, for a future Feature.
- **Open questions for the owner:**
  - Per-tile badge/count (unread, pending) — the ring shows counts today (`FlowFeedGroupBar`'s `cnt`);
    does a workspace tile need the same? The mockup includes an illustrative badge on 3 tiles
    (Клієнти/Черга/Сповіщення) as a sketch, not a ratified treatment.
  - Does `FlowFeedAssist`'s empty-state catalog interact with this page at all, or is it purely a
    ring concern now that the ring is one tap away instead of the landing surface? Not addressed here.
- Related: `../me/feed/spec.md` (the ring this now sits in front of), #2902/#2904 (ring fan-out),
  #2230 (feed-is-home — the decision this page's dock-key change touches without revising; the
  post-login landing #2230 ratified is still `/me/feed`, see Discrepancies above), #5330 (epic),
  §0/§7 (`component-canon.md`).
