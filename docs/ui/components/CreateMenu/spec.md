# CreateMenu — spec

| field | value |
|---|---|
| **Type** | `CreateMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CreateMenu.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — nested create-menu (drill-in law) · §6a (assist rows) |
| **Uses** | `AssistRow` — both the trigger and every option (its spec is pending, #2446) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec — **documents the shipped component (#2171)**; §6b and the code disagree on the wide-screen form, see Discrepancies |

The **nested create-menu**: an `AssistRow` trigger («Додати подію») that opens a sheet of `AssistRow` options (Заняття · Серія занять · Майстер-клас). It is the component behind the law component-canon §6b calls the "nested create-menu drill-in" — the law was written before any component existed, and until now named none, which is why this spec exists.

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

- **§6b says `FlowMasterDetail`; the code is a self-owned sheet/panel.** Canon states the nested create-menu "opens a **second-level `FlowMasterDetail` drill-in** — same sheet/pane law", i.e. a master-detail *pane* on wide. `CreateMenu` instead hand-rolls `.cm-scrim`/`.cm-sheet` and becomes a **centred floating panel** on wide. One of the two is wrong and the choice is a design decision, not a documentation one — **raised with smith 2026-07-11, unresolved at the time of writing.** The two candidate resolutions:
  - **(A) canon is stale** — a centred panel on wide is consistent with the general ergonomics rule (phone → bottom sheet, centred dialogs only ≥ tablet), and `EventDetail` is explicitly allowed its own sub-sheets (booking / cancel / roster). Then §6b should describe the create-menu as a self-owned sheet/panel and stop promising a `FlowMasterDetail` drill-in.
  - **(B) the code violates canon** — the menu should become a real second-level `FlowMasterDetail`. Then this is a bug, and exactly the kind of parallel implementation #2416 spent three PRs removing.

  This spec documents **what ships today** and does not pick a side. Do not "fix" either half without the decision.
- **The create affordance is a toolbar button on a populated feed.** §6a/§6b say a creator feed carries the create affordance as an **assist row in the stream, not a toolbar button** — which is what `CreateMenu` implements, but only on the *empty* feed. A populated creator feed still shows `FlowFeedToolbar`'s own «Створити» button. Known and already tracked in `pages/me/feed/spec.md` (the "#2130 target: search only" note); listed here because a reader of *this* component will otherwise wonder why the menu appears in only one of the two states.
