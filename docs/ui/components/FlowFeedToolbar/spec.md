# FlowFeedToolbar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedToolbar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedToolbar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — feed toolbar |
| **Vocabulary** | *(feed chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The pinned plate between the ring and the list — **present in every cell and state once an actor is resolved, at a fixed 48px height** (a geometry decision, §3332). A tonal plate (`--paper-1` across the middle, dissolving to the page's `--paper` at both edges — the ring's edge law, §6a-edge/#2975).

**Since #6172 (owner-ratified 2026-09-24)** it holds exactly one thing, and only on a cell with a «зараз» axis: the **period scope «Сьогодні · Тиждень · Усе»** (`FlowSegmented`, component-canon §2 — a sliding line, never a pill). On every other cell the plate is **empty** — same height, no control (owner: «пустую плашку», not an inert control; an inert control reading as a working one is what #6167 was filed about). The search it used to hold moved to the top-bar ([`FlowHeaderSearch`](../FlowHeaderSearch/spec.md)); the «Показати минуле» switch (#6140/#6167) is absorbed by the period. No title header — the active group is already named in the ring.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Period` / `OnPeriodChanged` | `FeedPeriod` | `All` | The active period scope; `Today`, `Week`, `All` — segment order on screen. |
| `HasTimelineAxis` | `bool` | `false` | Whether the active cell has a «зараз» axis — the same set `FeedNowMarker` (#5941) covers. `false` → empty plate. |

## Behaviour (§6a)

- **Every segment but «Усе» looks FORWARD from «зараз».** «Сьогодні» = from now to the studio's midnight (`StudioTime`, one configured zone — the #3058 ruling); «Тиждень» = from now to +7 days; «Усе» = the cell's whole loaded window, past included. So hiding the past is not a control of its own: it is any segment but «Усе». Default **«Усе»** — exactly what `ShowPast=true` showed.
- **A narrowed period** drops every row outside it and suppresses `FeedNowMarker` outright (not relocated to the list's end). It composes independently with the text filter the header search hands the feed (`?q=`) — both are predicates over the same row set (`FeedFilter`), order doesn't matter.
- **Not under a search filter.** While the feed carries a header-search filter (`?q=`) the period is not applied and its control leaves the plate (same height): the search counted over the cell's whole window, so a row it promised must not be hidden again by a period chosen for browsing. The persisted choice returns when the filter is cleared.
- **Persisted** by name in the `flowos-feed-period` cookie (+ localStorage mirror), same mechanism as `flowos-theme`; read once per circuit on first render. It **supersedes** #6140's `flowos-show-past` cookie rather than translating it — «hide the past» has no equivalent segment (every narrower one also bounds the future), so an old choice is dropped and the feed starts at «Усе».
- **Period-filtered-empty** (page spec state table): «За цей період нічого немає.» + an inline action labelled with the «Усе» segment's own text that restores it.
- Segments are 44px tall inside the 48px plate (hit-area floor); the radiogroup carries `aria-label` «Період» (`FlowSegmented.AriaLabel`, added for this — the segments name themselves, the group still needs a name).

## Composition

- **Composes:** `FlowSegmented` (the period scope). Nothing else since #6172.
- **Composed by:** `FeedPage` (between the ring and the list, hoisted above the master-detail split, #3299).

## Discrepancies / backlog

- **Search is still a raw `<input>`, not `FlowLineField`** *(narrowed, canon-rot sweep #2460)* — **resolved-by-this-pass, #6140.** The **leading icon shipped** (`FlowFeedToolbar.razor:11` renders `<FlowIcon Name="search">`), so that half of the old bullet was already done; the field itself was still a raw `<input class="ftb-input">` (`:12`) rather than the ratified `FlowLineField` search variant. #6140 bundles the swap with the `ShowPast` switch's own layout change to the same plate — the collapse/expand interaction (tap icon → expand → ✓/✕) is kept as-is, only the markup/CSS of the expanded field itself changes. (#1886)
- **LIVE — the "Adaptive search" Behaviour bullet was stale, found and fixed while working #6140.** It described a consumer/creator split (full line-field vs. collapsed icon) that #2497 already erased — every feed has collapsed-by-default search today, verified live on a student (consumer) account. Recorded here as a canon-rot fix bundled into the same pass that touched this bullet for the `ShowPast` switch, not a second, unexplained change.
- **LIVE — this spec's API/Behaviour sections still describe «Створити»/`AllowsCreate`/`IsHost`, which #2497 already removed from the component entirely** (`FlowFeedToolbar.razor`'s own top comment: "It is now ONLY search"). Found while fixing #2701 (search-icon position + edge-fade) — out of that fix's scope, flagging rather than silently leaving a spec that describes a control the component doesn't have.
- **#2701 (fixed):** the collapsed search icon had `margin-left:auto`, a leftover from when «Створити» shared the row and the icon needed to reserve the right side for it — with nothing left to make room for, it just drifted to the far right. Now sits at flex-start. The toolbar's own edge-fade (this doc's Composition line implied it inherits the ring's) had never actually been declared — added the same `mask: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent)` `FlowRing.razor.css` uses.
- **#2701 → #2959 → #2975, one argument settled in three moves.** #2701 added a `mask` here; #2959 removed it, because this plate is a pinned **occluder** and a mask fades its own opaque background, letting scrolling avatars bleed through the band's sides. #2959's conclusion — *«unlike the ring, the search has no peek labels to dissolve, so it needs no fade at all»* — traded one defect for another: the flat plate then ended in a hard straight edge against the page tone, a stroke drawn in tone (§0.2), which is what the staging report in #2975 pointed at. The settled answer is neither a mask nor a flat fill: an **opaque tone gradient** in the plate's own background (`--paper` → `--paper-1` → `--paper`). Opaque everywhere, so nothing bleeds; arrived at the page's tone by the plate's edge, so there is no edge to see. **Do not reintroduce a `mask` on this plate** — that is the move this trail already reversed once.
- **LIVE — the scroll-mode switch this spec described was never built (canon-rot sweep #2460).** The spec's body claimed the toolbar carries a «по одному / вільно» switch (canon Switch §2) and listed `ScrollFree`/`ScrollFreeChanged` in its API. `FlowFeedToolbar.razor` contains **only** the search field and «Створити» — no switch, no such parameters anywhere. The spec has been corrected to describe the shipped toolbar; **whether the scroll-mode switch is still wanted is an open design question**, not a bug filed here.
- **RESOLVED — the bigger redesign of this plate (#6172, owner-ratified 2026-09-24).** Raised against #6167 as three proposals the owner leaned toward: (a) search leaves this plate for the top-bar and searches every cell ([`FlowHeaderSearch`](../FlowHeaderSearch/spec.md)); (b) the vacated plate absorbs «Показати минуле» into a period scope; (c) «день/тиждень/все» vs. an inline calendar — the 3-segment control was chosen (a calendar would duplicate the dock's «Календар»). Mockup: [`../../pages/me/feed/header-search.mockup.html`](../../pages/me/feed/header-search.mockup.html). The owner's two follow-up answers: on a cell with no time axis the plate is **empty**, not an inert control; the search icon is on **every** authenticated page. With the search out of the pinned stack, #5593's deferred count-gate question has no subject left. The Behaviour bullets above that described the search and the switch were rewritten, not appended to — the trail of those two controls is the bullets below this one.
