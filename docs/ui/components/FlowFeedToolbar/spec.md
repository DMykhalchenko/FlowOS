# FlowFeedToolbar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedToolbar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedToolbar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — feed toolbar |
| **Vocabulary** | *(feed chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Sits between the ring and the drum, **only when the feed has items**. A tonal plate (`--paper-1`) holding, left→right: **adaptive search** · **«Створити»** (creator feeds only). No title header — the active group is already named in the ring.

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
- **LIVE — the scroll-mode switch this spec described was never built (canon-rot sweep #2460).** The spec's body claimed the toolbar carries a «по одному / вільно» switch (canon Switch §2) and listed `ScrollFree`/`ScrollFreeChanged` in its API. `FlowFeedToolbar.razor` contains **only** the search field and «Створити» — no switch, no such parameters anywhere. The spec has been corrected to describe the shipped toolbar; **whether the scroll-mode switch is still wanted is an open design question**, not a bug filed here.
