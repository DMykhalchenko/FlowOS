# FlowFeedToolbar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedToolbar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedToolbar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — feed toolbar |
| **Vocabulary** | *(feed chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Sits between the ring and the drum, **only when the feed has items**. A tonal plate (`--paper-1` across the middle, dissolving to the page's `--paper` at both edges — the ring's edge law, §6a-edge/#2975) holding, left→right: **adaptive search**, and — only on a cell with a «зараз» axis — a **«Показувати минуле» switch** (trailing, canon Switch §2/§4a; its slot is always reserved so the plate's height/width stay invariant across cells, §3332; #6140). No title header — the active group is already named in the ring.

*(Corrected in the canon-rot sweep #2460: this spec used to claim the toolbar also carried a **scroll-mode switch** (по одному / вільно, canon Switch §2). `FlowFeedToolbar.razor` has no such control and never exposed the `ScrollFree` parameters — see Discrepancies.)*

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `AllowsCreate` | `bool` | `false` | Creator feed → show «Створити». |
| `IsHost` | `bool` | `false` | Host vs teacher create-sheet variant. |
| `SearchText` / `OnSearch` | `string?` | — | Search value + handler. |
| `OnCreateType` | `EventCallback<string>` | — | Chosen event type from the create-sheet. |
| `ShowPast` / `OnShowPastChanged` | `bool` | `true` | Whether past rows render in a timelined cell (#6140). |
| `HasTimelineAxis` | `bool` | `false` | Whether the active cell has a «зараз» axis — gates whether the `ShowPast` switch is interactive or inert (#6140). |
| Label params (search / create / confirm / reset / host + teacher hints) | `string` | — | Labels. |

*(No `ScrollFree` / `ScrollFreeChanged` / `ByOneLabel` / `FreeLabel` — the scroll-mode switch does not exist in the component; removed in the canon-rot sweep #2460.)*

## Behaviour (§6a)

- **Adaptive search — corrected here, live-verified while working #6140 (previously undetected staleness, not #2701/#2460's own findings):** this bullet used to claim a consumer/creator split (full line-field vs. collapsed icon), which no longer exists. Since #2497 removed «Створити» from every feed, search **collapses to an icon on every feed alike**; tap **expands it across the bar** with a ✓ confirm (✕ resets). The component's own top comment states the reason directly: with «Створити» gone, there is no reason for a consumer feed and a creator feed to behave differently here.
- **«Показувати минуле» switch (#6140):** shown only on a cell with a «зараз» axis — the same set `FeedNowMarker` (#5941) applies to. On any other cell its slot is reserved but the control renders **inert** (`aria-disabled`, reduced opacity, and — since #6167 — the neutral/off track+knob tone regardless of `ShowPast`'s own value, so a disabled switch never reads as a colourful, working "on" toggle) so the plate's height/width never change across cells (§3332 — the same rule already written for the search count-gate's own possible return). Default `true` (past rows shown — unchanged behaviour until the visitor opts in). Toggling `false` removes every row at/behind «зараз» from the feed and suppresses `FeedNowMarker`; composes independently with search (both are predicates over the same row set — order doesn't matter). See `docs/ui/pages/me/feed/spec.md` → *The «зараз» marker (#5941)* for the effect on the page's own state.
- **Visible caption (#6167):** the switch carries a visible text label (`Feed.ShowPast`, e.g. «Показати минуле») beside it, mirroring the collapsed search icon's own `.ftb-icon-label` treatment — before this the control had only an `aria-label`, the one silent control in the plate with zero sighted-user explanation. The label is decorative (`aria-hidden`); the button's own `aria-label` still carries the accessible name.
- **«Створити»** opens a **role-specific bottom-sheet** of event types (Заняття · Серія · Майстер-клас); host sheet shows «зал + викладач», teacher omits it.
- Empty feeds carry **no toolbar** (only the assist drum).

## Composition

- **Composes:** the search input + its `FlowIcon` lead, `FlowButton` («Створити»).
- **Composed by:** the feed host (between ring and drum).

## Discrepancies / backlog

- **Search is still a raw `<input>`, not `FlowLineField`** *(narrowed, canon-rot sweep #2460)* — **resolved-by-this-pass, #6140.** The **leading icon shipped** (`FlowFeedToolbar.razor:11` renders `<FlowIcon Name="search">`), so that half of the old bullet was already done; the field itself was still a raw `<input class="ftb-input">` (`:12`) rather than the ratified `FlowLineField` search variant. #6140 bundles the swap with the `ShowPast` switch's own layout change to the same plate — the collapse/expand interaction (tap icon → expand → ✓/✕) is kept as-is, only the markup/CSS of the expanded field itself changes. (#1886)
- **LIVE — the "Adaptive search" Behaviour bullet was stale, found and fixed while working #6140.** It described a consumer/creator split (full line-field vs. collapsed icon) that #2497 already erased — every feed has collapsed-by-default search today, verified live on a student (consumer) account. Recorded here as a canon-rot fix bundled into the same pass that touched this bullet for the `ShowPast` switch, not a second, unexplained change.
- **LIVE — this spec's API/Behaviour sections still describe «Створити»/`AllowsCreate`/`IsHost`, which #2497 already removed from the component entirely** (`FlowFeedToolbar.razor`'s own top comment: "It is now ONLY search"). Found while fixing #2701 (search-icon position + edge-fade) — out of that fix's scope, flagging rather than silently leaving a spec that describes a control the component doesn't have.
- **#2701 (fixed):** the collapsed search icon had `margin-left:auto`, a leftover from when «Створити» shared the row and the icon needed to reserve the right side for it — with nothing left to make room for, it just drifted to the far right. Now sits at flex-start. The toolbar's own edge-fade (this doc's Composition line implied it inherits the ring's) had never actually been declared — added the same `mask: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent)` `FlowRing.razor.css` uses.
- **#2701 → #2959 → #2975, one argument settled in three moves.** #2701 added a `mask` here; #2959 removed it, because this plate is a pinned **occluder** and a mask fades its own opaque background, letting scrolling avatars bleed through the band's sides. #2959's conclusion — *«unlike the ring, the search has no peek labels to dissolve, so it needs no fade at all»* — traded one defect for another: the flat plate then ended in a hard straight edge against the page tone, a stroke drawn in tone (§0.2), which is what the staging report in #2975 pointed at. The settled answer is neither a mask nor a flat fill: an **opaque tone gradient** in the plate's own background (`--paper` → `--paper-1` → `--paper`). Opaque everywhere, so nothing bleeds; arrived at the page's tone by the plate's edge, so there is no edge to see. **Do not reintroduce a `mask` on this plate** — that is the move this trail already reversed once.
- **LIVE — the scroll-mode switch this spec described was never built (canon-rot sweep #2460).** The spec's body claimed the toolbar carries a «по одному / вільно» switch (canon Switch §2) and listed `ScrollFree`/`ScrollFreeChanged` in its API. `FlowFeedToolbar.razor` contains **only** the search field and «Створити» — no switch, no such parameters anywhere. The spec has been corrected to describe the shipped toolbar; **whether the scroll-mode switch is still wanted is an open design question**, not a bug filed here.
- **OPEN — a bigger redesign of this plate, raised against #6167, owner-discussed but NOT ratified.** The reporter's «Показати минуле» findings (inert cue too weak, no caption — both fixed in #6167) came with three further proposals the owner leaned toward rather than rejected, in a **bigger, better-scoped form** than originally framed: (a) search relocates out of this toolbar into the page's top header, next to the notification bell, and grows to search **across every feed the visitor can reach**, surfaced as suggested categories rather than one cell's rows — narrower in toolbar terms, broader in search terms; (b) the vacated slot (or the plate itself) is where «Показати минуле» would move, **absorbed into** a period-scope control rather than staying a binary switch; (c) that period control could be a день/тиждень/все selector, or something closer to an inline calendar with periods. None of this is spec'd or built — it needs its own mockup/spec pass (a new header-search behaviour, a period-control pattern canon doesn't have yet) and is tracked as **#6172** (Feature, parented under #5940), not implemented inside #6167. Do not build any of (a)/(b)/(c) against this spec until #6172 ratifies a direction.
  **PROPOSED (#6172, owner go-ahead to mock 2026-09-24 — «давай пробовать»; NOT ratified):** [`../../pages/me/feed/header-search.mockup.html`](../../pages/me/feed/header-search.mockup.html). Search leaves this plate for the top-bar (left of the bell); the plate keeps its height and edge law and carries a `FlowSegmented` period scope «Сьогодні · Тиждень · Усе», looking forward from «зараз» — `ShowPast=false` becomes any segment but «Усе», default «Усе» = today's behaviour, same cookie. On a cell with no time axis the control renders inert (the #6167 cue). If ratified, this spec's API/Behaviour sections are rewritten in the same change as the code, not before.
