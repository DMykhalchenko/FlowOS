# FlowFeedToolbar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedToolbar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedToolbar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — feed toolbar |
| **Vocabulary** | *(feed chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Sits between the ring and the drum, **only when the feed has items**. A tonal plate (`--paper-1` across the middle, dissolving to the page's `--paper` at both edges — the ring's edge law, §6a-edge/#2975) holding, left→right: **adaptive search** · **«Створити»** (creator feeds only). No title header — the active group is already named in the ring.

*(Corrected in the canon-rot sweep #2460: this spec used to claim the toolbar also carried a **scroll-mode switch** (по одному / вільно, canon Switch §2). `FlowFeedToolbar.razor` has no such control and never exposed the `ScrollFree` parameters — see Discrepancies.)*

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `AllowsCreate` | `bool` | `false` | Creator feed → show «Створити». |
| `IsHost` | `bool` | `false` | Host vs teacher create-sheet variant. |
| `SearchText` / `OnSearch` | `string?` | — | Search value + handler. |
| `OnCreateType` | `EventCallback<string>` | — | Chosen event type from the create-sheet. |
| Label params (search / create / confirm / reset / host + teacher hints) | `string` | — | Labels. |

*(No `ScrollFree` / `ScrollFreeChanged` / `ByOneLabel` / `FreeLabel` — the scroll-mode switch does not exist in the component; removed in the canon-rot sweep #2460.)*

## Behaviour (§6a)

- **Adaptive search:** consumer feeds → full line-field + no «Створити». Creator feeds → search **collapses to an icon** (bar is crowded by «Створити»); tap **expands it across the bar** with a ✓ confirm (✕ resets).
- **«Створити»** opens a **role-specific bottom-sheet** of event types (Заняття · Серія · Майстер-клас); host sheet shows «зал + викладач», teacher omits it.
- Empty feeds carry **no toolbar** (only the assist drum).

## Composition

- **Composes:** the search input + its `FlowIcon` lead, `FlowButton` («Створити»).
- **Composed by:** the feed host (between ring and drum).

## Discrepancies / backlog

- **Search is still a raw `<input>`, not `FlowLineField`** *(narrowed, canon-rot sweep #2460)*. The **leading icon shipped** (`FlowFeedToolbar.razor:11` renders `<FlowIcon Name="search">`), so that half of the old bullet is done; but the field itself is still a raw `<input class="ftb-input">` (`:12`) rather than the ratified `FlowLineField` search variant. Route it through the component. (#1886)
- **LIVE — this spec's API/Behaviour sections still describe «Створити»/`AllowsCreate`/`IsHost`, which #2497 already removed from the component entirely** (`FlowFeedToolbar.razor`'s own top comment: "It is now ONLY search"). Found while fixing #2701 (search-icon position + edge-fade) — out of that fix's scope, flagging rather than silently leaving a spec that describes a control the component doesn't have.
- **#2701 (fixed):** the collapsed search icon had `margin-left:auto`, a leftover from when «Створити» shared the row and the icon needed to reserve the right side for it — with nothing left to make room for, it just drifted to the far right. Now sits at flex-start. The toolbar's own edge-fade (this doc's Composition line implied it inherits the ring's) had never actually been declared — added the same `mask: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent)` `FlowRing.razor.css` uses.
- **#2701 → #2959 → #2975, one argument settled in three moves.** #2701 added a `mask` here; #2959 removed it, because this plate is a pinned **occluder** and a mask fades its own opaque background, letting scrolling avatars bleed through the band's sides. #2959's conclusion — *«unlike the ring, the search has no peek labels to dissolve, so it needs no fade at all»* — traded one defect for another: the flat plate then ended in a hard straight edge against the page tone, a stroke drawn in tone (§0.2), which is what the staging report in #2975 pointed at. The settled answer is neither a mask nor a flat fill: an **opaque tone gradient** in the plate's own background (`--paper` → `--paper-1` → `--paper`). Opaque everywhere, so nothing bleeds; arrived at the page's tone by the plate's edge, so there is no edge to see. **Do not reintroduce a `mask` on this plate** — that is the move this trail already reversed once.
- **LIVE — the scroll-mode switch this spec described was never built (canon-rot sweep #2460).** The spec's body claimed the toolbar carries a «по одному / вільно» switch (canon Switch §2) and listed `ScrollFree`/`ScrollFreeChanged` in its API. `FlowFeedToolbar.razor` contains **only** the search field and «Створити» — no switch, no such parameters anywhere. The spec has been corrected to describe the shipped toolbar; **whether the scroll-mode switch is still wanted is an open design question**, not a bug filed here.
