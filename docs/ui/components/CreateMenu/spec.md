# CreateMenu — spec

| field | value |
|---|---|
| **Type** | `CreateMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CreateMenu.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — nested create-menu (drill-in law) · §6a (assist rows) |
| **Uses** | `AssistRow` — both the trigger and every option (its spec is pending, #2446) |
| **Board** | `canvas/MenuPlacesSpace.html`, `canvas/DeskMenuPlacesSpace.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **RETIRED — component deleted (#3304, owner ruling 2026-07-28).** The event type is now chosen inside the create form; the create affordance is a plain `AssistRow` straight to it. This spec is kept as the record of why, not as a description of anything shipped. |

## Why it was retired

The component existed to make a **one-of-three** choice before the form opened. #3304 moved that choice **into** the form, where the selected type drives which controls render, and the menu had nothing left to offer: a sheet with a single option is not a drill-in, it is a link.

Two concrete faults, both of which the fold removes:

- **The vocabulary existed twice.** Заняття · Серія занять · Майстер-клас lived here *and* implicitly in the form the menu opened — the exact duplication component-canon otherwise forbids. #3304's DoD named it: *no two competing create vocabularies*.
- **Choosing outside the form was a dead end.** The type could not be changed once inside, so picking wrong meant backing out and starting again. Inside the form it is revisable, and the entry point may still **preselect** via `?type=` without deciding.

**What survives.** The §6b drill-in law is unchanged — this retires one *application* of it, not the law; nesting remains `FlowMasterDetail`'s job wherever a row genuinely opens rows. And the bug this component's own fold exposed survives with it: `FlowMasterDetail`'s parent→child rules use the **child combinator**, not descendant selectors, guarded by `FlowMasterDetailTests.ParentChildRules_UseTheChildCombinator_SoNestingSurvives`. That guard is not about `CreateMenu` and must not be deleted with it.

---

*Historical description, for the record.* The **nested create-menu**: an `AssistRow` trigger («Додати подію») that opened a sheet of `AssistRow` options (Заняття · Серія занять · Майстер-клас). It was the component behind the law component-canon §6b called the "nested create-menu drill-in" — the law was written before any component existed, and until this spec named none.

The options are `ChildContent`, so the assist-row vocabulary simply **nests one level deep**: a row that opens rows. Picking an option is the row's own `OnClick`/`Href` — `CreateMenu` itself never routes.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `TriggerTitle` | `string` | — | **EditorRequired.** The trigger row's title («Додати подію»). |
| `TriggerIcon` | `string` | `"plus"` | Trigger row icon. |
| `TriggerContext` / `TriggerDetail` | `string?` | `null` | Optional eyebrow / detail line on the trigger row. |
| `Hint` | `string?` | `null` | Short heading at the top of the open sheet («Що створюємо?»); doubles as the dialog's aria-label. |
| `ChildContent` | `RenderFragment?` | `null` | The option rows — supply `<AssistRow>` items. |

No `IsOpen` parameter: the open/closed state is the component's own (`_open`), toggled by the trigger and cleared by the scrim. Nothing outside it needs to know.

## Form factors

- **Narrow** — a bottom sheet over a dimmed scrim (`.cm-sheet`, grip + hint + options), rising from the bottom edge.
- **Wide (≥ 720px)** — the same sheet becomes a **centred floating panel** (440px, bottom-anchored with a gap), not an edge-to-edge sheet. Tone + shadow, no hard frame.

A **CSS breakpoint, never `if (IsMobile)`** — one component, two layouts, per the §6b/§6b-family rule.

## States

`Closed` (trigger row only) · `Open` (scrim + sheet). The trigger toggles; the scrim closes. There is no loading or error state — the menu owns no data.

## Where it is used

The **empty creator feed** (`pages/me/feed`): when a teacher/host feed has no items the toolbar is suppressed, so the create affordance surfaces as a `CreateMenu` whose options open the three `CreateSlotPage` variants by `?type=` (#2171). On a **populated** creator feed the create affordance is still the toolbar's own button (`FlowFeedToolbar`) — see Discrepancies.

## Discrepancies / backlog

- ~~**§6b says `FlowMasterDetail`; the code is a self-owned sheet/panel.**~~ **RESOLVED (#2467).** Raised as an explicit either/or (canon stale vs. code wrong) rather than settled by a spec picking a side; **smith ruled the code was wrong**. `CreateMenu` now opens its options through a **second-level `FlowMasterDetail`** — narrow → bottom sheet over the dimmed trigger, wide → detail pane beside it — and the hand-rolled `.cm-scrim`/`.cm-sheet` (which became a centred 440px floating panel at ≥720px) is deleted, not kept.
  - **The fold exposed a real bug in `FlowMasterDetail` itself.** Its parent→child rules used **descendant** selectors, so a *closed outer* instance (`.fmd:not(.fmd-detail-open)`) matched the *nested* menu's `.fmd-detail` and set `display:none` on it: the menu opened **invisibly** on wide — DOM said open, screen showed nothing. The law demands nesting; a descendant selector cannot survive it. All such rules now use the child combinator, guarded by `FlowMasterDetailTests.ParentChildRules_UseTheChildCombinator_SoNestingSurvives`. Worth noting how it was caught: the unit tests were green (they assert markup, not layout) — the **live** check saw it.

- **The create affordance is a toolbar button on a populated feed.** §6a/§6b say a creator feed carries the create affordance as an **assist row in the stream, not a toolbar button** — which is what `CreateMenu` implements, but only on the *empty* feed. A populated creator feed still shows `FlowFeedToolbar`'s own «Створити» button. Known and already tracked in `pages/me/feed/spec.md` (the "#2130 target: search only" note); listed here because a reader of *this* component will otherwise wonder why the menu appears in only one of the two states.
