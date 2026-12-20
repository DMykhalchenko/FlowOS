# FlowSegmented — spec

| field | value |
|---|---|
| **Type** | `FlowSegmented` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowSegmented.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Segment (moving line, not a filled pill) |
| **Vocabulary** | *(field variant)* |
| **Board** | `canvas/EventWhen.html`, `canvas/PlanNew.html`, `canvas/StatesLight.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Toggle / segmented control (TRC-UI-CONTROLS-001). State is a **line that slides to the active item (spring)** — **never a filled pill**. Active label text is `--take-ink` bold + minimal glow (component-canon §2, #6340). Optional centred vertical hairline divider.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Items` | `string[]` | — | Segment labels. |
| `ActiveIndex` | `int` | `0` | Active segment (two-way). An index outside the items (e.g. `-1`) means **nothing selected**: no `.seg-on` item and the underline is hidden (`.seg-none`, #7124) rather than parked under the first segment. |
| `ActiveIndexChanged` | `EventCallback<int>` | — | Change handler. |
| `Divided` | `bool` | `false` | Centre vertical hairline divider (two-item case). |
| `Filled` | `bool` | `false` | §4a form treatment: selected = `--take-lo` bg + `--take` border/text (lines not boxes). |
| `LockedIndex` | `int?` | `null` | Index of a locked (disabled) option — muted, cannot be selected, carries `LockedHint`. Surfaces a deferred choice without letting it be chosen. |
| `LockedHint` | `string?` | `null` | Small "soon" badge shown on the locked option (e.g. «незабаром»). |
| `AriaLabel` | `string?` | `null` | The radiogroup's accessible name when no visible `Label` is wanted (falls back to `Label`). Added for the feed's period scope (#6172), whose segments name themselves. |
| `Class` | `string?` | `null` | Extra CSS. |

## States

- **Active:** label in **`--take-ink`, bold (600) + `text-shadow: 0 0 8px var(--take-glow)`** — not plain `--take` (that line was already wrong against the shipped CSS, which was `--sumi` bold with no glow at all; #6340 fixes the mismatch and layers in the reconciliation with `FlowRing`'s active-cell language, §6a, in one move). The **underline bar still slides** to the active item with a spring (`transform`+`width` transition, `--take`, unaffected) as the control's positional/non-colour state cue — kept deliberately: unlike `FlowRing`'s centred active cell, a segment does not reposition on selection, so the line is what a non-colour eye tracks, and it is why the line is not retired now that the label also carries colour (WCAG 1.4.1). Inactive = `--sumi-2` (was `--sumi-3`, under AA in both themes — 2.96:1 light / ~3.25:1 dark; fixed #3493). Hover = `--sumi`, one step darker than the resting `--sumi-2` so the hover state still reads as a change. **The Filled variant (§4a) is unchanged** — it already ships `--take-ink` text on a `--take-lo` plane with a `--take` border, which is the treatment this reconciliation generalizes to the default variant; adding a glow on top of an already-bordered, already-tonal chip would be a fourth signal for no gain, so Filled stays as-is.
- No fill, no pill. `Divided` adds a centred `--line-1` hairline; when the divider is on the semantic axis (page centre) use `grid:1fr auto 1fr`.
- **Locked** (`LockedIndex`): the option renders at reduced opacity with a `not-allowed` cursor and a rounded `LockedHint` badge; clicks are ignored (`disabled`) so selection never moves to it. Used for a deferred option (e.g. CreateClient «Запросити як учня», gated on #2168).
- `prefers-reduced-motion` → the bar jumps (no slide).
- **Script missing or failing (#12177):** placing the pill (`flowSegmentedPlace`) and moving focus (`flowSegmentedFocus`) are cosmetic. If either JS call fails, the pill stays on its CSS place (the equal slot of the chosen index) and the control keeps working. The failure never ends the circuit; it did once on prod, on 2026-12-04, in a browser without `flowSegmentedPlace`.

- **Touch target (§1, #7000):** every item is at least **44px high** in every variant. The default variant used to
  set only `padding: 6px 14px` and rendered ~30px, with the 44px floor on `.seg-filled .seg-item` alone; the floor
  is now on the base `.seg-item`, so no caller has to override it. `FlowSegmentedTouchTargetGuardTests` asserts it.

## Composition

- **Composed by:** the **recurrence picker** (Тиждень/Місяць, §4a), the feed's **period scope** «Сьогодні · Тиждень · Усе» (`FlowFeedToolbar`, #6172), a cell's **sub-view axis** (`FlowFeedToolbar`, component-canon §6a-subview, #6267), view toggles, binary mode switches. Distinct from **Tabs** (§2: underline moves between tabs — arguably the same primitive; see below).

- **Form mode switch, navigating (#6615).** `Filled`, two items, at the top of both create-event pages («Організатор»: the studio's name | the person's own name — see `EventCreateModeSwitch`). Selecting an item navigates to the sibling page (`replace`); it never navigates on focus. It carries an `AriaLabel` because a radiogroup needs a name.

## Discrepancies / backlog

- **Overlaps with Tabs** (§2 tabs = moving line-underline on the active tab) and with the **FlowFeedGroupBar ring** (also "active + moving indicator"). Segment = fixed small set with a sliding bar; ring = wrap-around peek drum. Confirm they stay distinct or share a moving-indicator base. (#1882/#1886)
- **`Truncate` (#7208).** For items that are names: the row is split evenly, a long item ends in an ellipsis and its full text is the button's `title`. Off by default.
