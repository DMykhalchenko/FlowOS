# FlowRoleBadge — spec

> **RETIRED by DEC-203 (D13-N5, owner 2026-10-12).** The role is a filter category («Роль»), not a mode; there is no role switch in the bar. Activation rows live in the menu until the thing exists («Відкрити студію» while there is no space, «Стати викладачем» until a teacher). Kept as the record of #7053 until the component is removed by the navigation issue.

| field | value |
|---|---|
| **Type** | `FlowRoleBadge` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowRoleBadge.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 · TRC-SHELL-001 · TRC-IA-NAV-001 |
| **Board** | `canvas/Menu.html`, `canvas/Statuses.html`, `canvas/StatesLight.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done — built (#7053, epic #6941) |

The header's **role badge**: a small pill showing the facet you are in now (role icon + label), which opens a dropdown to **switch** to another held facet or to **activate** one you do not hold yet. It sits **at the left of the bar, directly after the wordmark** — `[wordmark][badge] … [search][bell][account]` — left-aligned, the control nearest the logo (owner, 2026-10-07, after #7053 first shipped it beside the account trigger: the role is the *context* the whole page is in, so it reads with the brand, while the right side keeps the actions).

**#7053 (owner, epic #6941, 2026-10-07) reverses #2611 and #2890 in part, and #2691's trigger.** #2611 moved the facet switch out of the top-bar label into the account menu; #2890 put the activation rows there; #2691 made the account trigger itself wear the active role's icon. All three put one fact — *which role am I in* — behind another control. The owner reversed that: the role is a **visible badge** with its own dropdown, and `FlowAccountMenu` goes back to being only the account (Налаштування · Вийти · gated rows). The badge is **not** the retired display-only `RoleFacetMenu` (#2611): it is a control, and the top bar carries it again as the one exception to "the bar is system minimum" — it indicates the thing most worth seeing without opening anything.

## Anatomy

- **Trigger** — `<button class="frb-trigger" aria-haspopup="menu" aria-expanded>`: the active facet's role icon (`role-teacher` / `role-student` / `role-host`, 18px, `--take-ink` + glow, the #6340 pairing) followed by its label (13px, 600) and a small chevron. A pill (`border-radius: 999px`), tone-lifted (`--paper-2`), **no border, no shadow**; press = sunken key (`--key-press`). Height 36px inside a 44px hit-area (touch target ≥ 44px).
- **Narrow screens (≤ 420px).** The brand cluster holds wordmark + badge on the left and the three actions on the right; at 390px that is ~95 + 8 + ~100 against ~132 — it fits, and the label truncates (`max-width: 8.5em`) before it would collide. The label stays — the owner's ask is a *badge*, a word, not another icon — and the chevron STAYS (#7218: without it the badge does not read as a list on a phone) — the label truncates with an ellipsis at `max-width: 7em` instead. At 390px the bar holds wordmark + search + bell + badge + account.
- **Dropdown** — `role="menu"`, anchored under the trigger, **left-aligned to it** (`left: 0`; it opens toward the page, never off the left edge), `min-width: 200px`, the same plate as `FlowAccountMenu`'s panel (`--paper-1`, `--line-1`, 14px radius, the one panel shadow).
  1. **Other held facets** — one `button.frb-item` per held facet that is **not** the active one (#2057: you cannot switch to the role you are in; it is the badge, so it is not listed). Role icon at 18px + label.
  2. A hairline, then **activation rows** for every facet the account does **not** hold (#2890, moved here from the account menu): «стати викладачем» is a full-page **POST** `<form action="/account/activate-teacher">`; «відкрити студію» is a plain `<a href="/onboarding/host">`. PLUS crest and the `--take-ink` accent (#3015: an activation must not read as a switch). Nothing renders when the account holds every facet.
- **A single-facet account still gets the badge.** A student who has not activated anything sees «Учень ▾», and the dropdown holds only the activation rows — that is where a new teacher or host is made. The dropdown is never empty: with three facets, an account always has either another held facet or a facet to activate, so the badge is always a button. (If both lists were ever empty it would render as a plain label, not a button opening an empty panel.)

## Why the activation rows live here, not in the account menu

The issue left their new home open. They moved with the role, not with the account, for the reason #2890 itself gave: activating a facet is an identity action *about roles*, the same family as switching. Splitting "switch" from "get a new one" across two controls would be #2611's problem again in the other direction. Settings is not the home either — #2890 retired «Роль і студії» precisely because an activation is not a setting.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `AriaLabel` | string (required) | `aria-label` on the trigger and the panel (`Header.RoleBadge`). |
| `HeldFacets` | IReadOnlyList\<FacetOption\> (required) | The facets the user holds — must include the active one (its `Label` backs the badge). |
| `ActiveFacetValue` | AppFacet | The facet in force; rendered in the trigger, never as a row. |
| `ActivatableFacets` | IReadOnlyList\<FacetActivation\> | Facets not yet held, each with its activation mechanism. Empty when the account holds every facet. |

## Behaviour

- **No JS interop** — a `bool` flips on trigger click, same idiom as `FlowAccountMenu`/`CreateMenu`. Closing: the trigger again, any item, `Escape`, or the invisible full-viewport catch-click behind the panel.
- **Switching persists before navigating (#2583), and lands on the new facet's home (#4794).** Moved verbatim from `FlowAccountMenu`: `IActiveFacetClient.SetAsync` first (through `DomainAction.TryAsync` — #2715: a rejection must not take the shell down, the switch simply does not take), then `ActiveFacetState.SetFacet`, then `NavigationManager.NavigateTo(FacetRoutes.Home(facet))`.
- **Hard gate.** Under a hard gate (page-canon §5) the badge is the same control as everywhere; the gate's own surface withholds the body, and the dock lock covers navigation. The badge is not special-cased.

## Discrepancies / backlog

- None currently tracked.
