# FlowHeaderSearch — spec

> **RETIRED from the application header by DEC-200 (D13-F3, owner 2026-10-12):** search is the filter category «Пошук» (`?q=` unchanged). The only header search that remains is the global one on the public `/p` page (DEC-206 P2, «Пошук викладачів і просторів»). #6172 is kept as the record.

| field | value |
|---|---|
| **Type** | `FlowHeaderSearch` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowHeaderSearch.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 — top-bar; [`../../component-canon.md`](../../component-canon.md) §6a — the plate it left |
| **Vocabulary** | *(shell chrome)* |
| **Mockup** | [`../../pages/me/feed/header-search.mockup.html`](../../pages/me/feed/header-search.mockup.html) — the whole flow lives on one page mockup, because every result of this control lands in the feed |
| **Status** | spec-done (#6172, owner-ratified 2026-09-24) |

The top-bar search, `[search][bell][account]`, mounted by `MainLayout` on **every authenticated page** (owner, 2026-09-24). It searches **every feed cell the actor reaches in the active facet** (roles never mix, #2061), so it belongs to no one page — which is why it left the feed's pinned plate.

## API

None. It reads the actor from the cascading `AuthenticationState` (actor claim, tenant claim, `ActiveFacetRoles` — the same identity `FeedPage` resolves) and the current URI.

## Behaviour

- **Collapsed** to a 44×44 icon at every width. Tap → the field takes the whole bar, over the wordmark and the bell (opaque `--paper`), focused. On a wide screen the field sits in the bar's empty centre (§1), capped at 640px. Back (‹) or Esc closes; ✕ clears.
- **While typing — cells, not rows.** The actor's cells whose localized name contains the text (up to five). Answered from the ring's own descriptors, so nothing loads per keystroke. A last row, «Шукати «…» у всіх стрічках», runs the content search. Tapping a cell opens it (`/me/feed?group=<id>`).
- **Enter / that row — rows, grouped by cell.** `CrossFeedSearch` loads every cell over **that cell's own window** (`FeedWindowPolicy`) and matches with **the feed's own predicate** (`FeedFilter.MatchesText`: title · studio · instructor) — so a hit is never a row the cell it opens cannot show. Groups carry the match count first and the first three rows. A group, or any of its rows, opens its cell already filtered: `/me/feed?group=<id>&q=<text>`.
- **A cell with sub-views searches each of them (#6267, component-canon §6a-subview).** Every sub-view is loaded and matched as a cell of its own and returns its own group, named «<cell> · <sub-view>» («Абонементи · Види»); it opens that sub-view — `/me/feed?group=<id>&view=<view>&q=<text>`, with no `&view=` for the default one. Without this a fold would silently drop the absorbed cell's rows from search: `CrossFeedSearch` walks ring cells, and a folded sub-view is no longer one.
- **No new read path, no new visibility.** Each cell is loaded by the loader the cell already runs for this actor; the search only reaches further across cells the ring already offers.
- **A child DI scope per call.** The control lives beside whatever page is open, and in Blazor Server one scope is the circuit — loading every cell on the circuit's `DbContext`s while the page loads its own would race on them (#2453, ADR-0014). Cells are loaded **sequentially** inside that scope for the same reason. A cell that throws is skipped (logged), not allowed to blank the answer for the rest.
- **It holds the feed's filter.** The feed has no search box of its own, so while `/me/feed` carries `?q=` this field is open with that text; ✕ or ‹ removes `?q=` and with it the filter. On any other page a `?q=` means nothing to it and it stays collapsed.
- **States:** suggestions · searching («Шукаю…») · results · no results («Нічого не знайдено за «…» у ваших стрічках.» — names where it looked, never reads as an empty feed) · failed («Пошук не вдався…» — the ring itself could not be resolved).
- **The panel overlays the page** from under the bar on a `--paper-1` tone step; it moves nothing pinned (#3332), so closing the search leaves the page exactly where it was. Rows are 44px targets; hover and focus-visible are the `--key-press` tone.

## Composition

- **Composes:** `FlowIcon` (search · chevron-left · close).
- **Composed by:** `MainLayout` (top-bar, left of the bell).
- **Depends on:** `CrossFeedSearch` (Web/Feed), `FeedWindowPolicy`, `FeedFilter` — the two last are shared with `FeedPage` so the search and the cell cannot drift apart.

## Discrepancies / backlog

- **Cells from the active facet only.** A host who also teaches finds the teaching cells after switching facet, not from the host facet's search — the same rule as the ring (#2061), recorded here so it is not mistaken for a gap.
- **No keyboard arrow navigation through the panel** yet — Tab walks the rows in order. Not asked for; recorded rather than silently absent.
