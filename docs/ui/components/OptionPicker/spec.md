# OptionPicker\<TValue\> — spec

> **D47 (DEC-350, owner 2026-10-13):** the one component for a choice from a list — a popover under the field on the desktop (≤ 8 rows), a sheet on a phone; a multiple choice with chips in the field and «Очистити»; search from 8 items; an unavailable item is muted with a reason; `combobox` with `aria-activedescendant`. The name `FlowSelect` is not revived.

| field | value |
|---|---|
| **Type** | `OptionPicker<TValue>` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/OptionPicker.razor` (+ `.razor.css`), `PickerOption.cs`, `PickerMode.cs` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §0a (the named "no fills" exception this control is), §2 (fields & selection) |
| **Vocabulary** | Editor-Form *(primitive)* |
| **Board** | `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/PickerRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (TS-001, #5844 follow-up) |

## What it is

TS-001 (owner-ratified 2026-09-17): the choice-control primitive that replaces `FlowSelect` for new
fields. One component; presentation is **derived from `Options.Count`**, never chosen per call site
— the same field code renders differently as a studio's roster grows, rather than a page author
guessing "select or chips" up front and guessing wrong as data changes.

**The defect this replaces.** `FlowSelect`'s native mobile `<select>` (`.fs-native`) carries no
`width` rule at all — a native `<select>` shrinks to its own content by default. On
`/admin/schedule/new`'s block-redesigned layout (#5844 follow-up) four such selects stacked in one
column drew **six different right edges on one screen**, and picking a longer option label visibly
**resized the tap target mid-interaction** (`Йога-скульпт` widens the control; `Танці` narrows it
back) — measured live, not theorised. `component-canon.md` §2's own `--select-w` token was written
for the **desktop** custom trigger and never reached the native element touch actually renders.

## Modes — the only branch in C#

```csharp
private PickerMode EffectiveMode => Mode != PickerMode.Auto ? Mode : Options.Count switch
{
    <= 1 => PickerMode.Static,
    _ when Options.Count <= InlineLimit => PickerMode.Inline,
    _ => PickerMode.Sheet,
};
```

- **Static** (≤ 1 option) — not a control. Renders the existing §4a "label: value · Змінити" idiom
  (`CreateSlotPage`'s own Місткість override already uses this shape). A **Змінити** press sets
  `_promoted = true`, which forces at least `Inline` for the rest of this component instance's life
  — there is nothing further to fetch; it renders the same (single) option as an interactive chip.
- **Inline** (2–`InlineLimit`, default 12) — `role="radiogroup"`/`role="radio"`, in one of two
  languages picked by **the number of radios on screen** (options plus the `Clearable` radio):
  - **2–3 radios — Segment** (#6727, owner ruling 2026-10-01; §2 Segment row). Equal columns across
    the whole field, labels wrap inside their column, active label `--take-ink` bold + glow, a `--take`
    line under it that slides on selection, **no fill and no border**. The container carries
    `.opt-seg`; the line is `.opt-seg-line`, positioned by `:has()` + `:nth-child` (no inline style,
    #602) and hidden while nothing is selected. No check glyph — the line is the non-colour cue.
    See *Segment for 2–3 radios* below for the measurements behind the shape.
  - **4+ radios — chips** (`.opt-chip`, the §0a fill). Chips wrap and clamp to two rows
    (`max-height`) until `opt-overflow.js`'s `ResizeObserver` sets `data-overflow="true"` on the
    container, which is the ONLY thing that reveals the sibling **"Показати всі"** button (CSS `~`
    selector — no `.NET` round-trip for this).
    **Without that measurement there is no clamp** (#11756): when the module does not load or
    `observe` fails, the component sets `data-expanded="true"` — every chip shows and «Показати всі»
    is not drawn. A failed load costs the measurement, never an option. The clamp is declared on
    `.opt-inline[data-expanded="false"]`, so a page that borrows the chips without the component
    (the duration rows) is never clamped.

  The buttons keep the class `opt-chip` in both languages: it is the option hook tests and probes
  select by, and `.opt-seg` undoes what a chip paints. The 2–3-option "segmented plate" on a
  `--paper-2` подложка (#6723) stays retired — a segment has no plane under it.
- **Sheet** (> `InlineLimit`) — a **line + chevron trigger** (unchanged §2 law, not a chip) opens a
  sheet that obeys [component-canon §4d](../../component-canon.md) — **no ×**: it closes by swipe-down
  and by a tap on the scrim, no dock close key (Escape too; from 640px a backdrop click), with a search input
  filtering `Options` client-side by label and a `role="listbox"` list. It is a positioned sheet with its
  own scrim **below the dock**, not a modal `<dialog>` — a top-layer dialog would cover the dock. Focus moves into the sheet on open and back to the trigger on close; Escape is handled by the
  sheet. Picking a value commits and closes, as before.

**`Mode` can be forced** (skipping the count-based resolution) for a caller with a reason —
e.g. always-Sheet for a roster the caller knows will grow past `InlineLimit` even when currently
small. **Per-studio persisted mode (TS-001 §4.4, "freeze auto once resolved via a migration") is
NOT implemented.** That needs a settings row and a schema migration a UI-layer component has no
business owning on its own initiative; `Auto` recomputes from live `Options.Count` on every render,
which is correct and sufficient for what this pass needed. Flagged here as a deliberate scope cut,
not a silent gap.

## Spacing ownership (#6723)

Who owns the space around the control was unstated until #6723, so each call site decided for
itself. The rule, measured against `FlowLineField` (the field every picker sits next to):

- **Between options — the component's.** Inline's container is `.opt-inline` (app.css, global):
  `gap: 8px`, wrapped, for chips; a segment (`.opt-seg`) has no gap — its columns share the field. A call site never spaces
  chips itself. **The container class is `opt-inline`, the same one the page-local Тривалість row
  uses** — #6723's root cause was the component rendering `op-inline` while every rule was written
  for `.opt-inline`, so the Inline container computed `display: block; gap: normal` and chips sat
  0px apart at every call site (measured: `/practitioners` «Місто» 5 chips, gap 0; `/admin/schedule/new`
  «Тип події» 3 chips, gap 0 — while Тривалість on the same page measured 8px).
- **Above a labelled field — the component's.** `.op-label` carries `padding-top: 18px`, the same
  18px `FlowLineField`'s `.lf` reserves, so a picker and a line-field stacked in either order keep
  one rhythm with no wrapper.
- **Below, and above a label-less picker — the container's.** `.op-field` has no bottom margin and a
  label-less picker has no top padding: the next field's own 18px, an `.op-row`'s `gap`, or the
  surface's stack `gap` supplies it. A picker followed by something that is *not* a field (an action
  row, a hint) is spaced by that neighbour's own margin, never by a margin on the picker — a
  component-owned bottom margin would double inside every `.op-row` and stack gap that already has one.
- **A trailing caption owns 12px below itself.** The chip row is never the last line of its block when
  a caption follows it («до 19:00 · змінити вручну» under Тривалість, a `FlowLineField` `Hint`); that
  caption — not the chips, not the next field — carries the 12px, because the next field's floating
  label sits 2px into its own box (measured on the event edit form: caption → «Адреса» label 12px
  across a hairline, caption → «Місткість» label 2px).
- **A link on the control holds the right edge (#6723).** Static's «Змінити» is pushed to the row's
  right edge (`margin-left: auto`), where Sheet's chevron sits; the same law covers a caption link
  under a chip row («змінити вручну»).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Label` | `string?` | `null` | §4a field label above the control. |
| `Options` | `IReadOnlyList<PickerOption<TValue>>` (required) | — | `PickerOption<TValue>(Value, Label, Color?, AvatarUrl?)`. Pre-sorted by the caller — this component does not reorder. |
| `Value` / `ValueChanged` | `TValue?` | — | Two-way (`@bind-Value`). |
| `Placeholder` | `string?` | `null` | Empty-state text (Static's own value, the Sheet trigger's unselected text, the Clearable chip's label). |
| `Name` | `string?` | `null` | Wired through for test/automation selectors (not yet consumed internally — reserved for a future `EditContext` integration, unlike `FlowSelect`'s `InputBase<string?>` base, which `TValue` genericity does not allow without a per-`TValue` parser). |
| `Required` | `bool` | `false` | Suppresses the Clearable chip. **Does not touch the label text** — every current caller's `Label` already carries its own required marker baked into the localized string (`"Discipline *"`, matching `FlowSelect`'s own convention, which never had a `Required` parameter at all); auto-appending a second `" *"` produced a live `"Дисципліна * *"` duplicate, caught in this pass's own screenshot verification. |
| `Clearable` | `bool?` | `!Required` | Renders a leading "no selection" chip in Inline mode. |
| `OnAddNew` | `EventCallback` | — | The add action. **Inline: a text link on its own row under the chips, at the right edge, outside the radiogroup** (#6727, owner 2026-10-01 — as a dashed chip in the option row it read as one more value to pick); **Sheet: the last row of the list, under a hairline.** **Static mode with a genuinely EMPTY roster (`Options.Count == 0`, distinct from exactly one option) renders this directly** instead of the "Змінити" promotion link — there is nothing for "Change" to reveal when the list is empty. |
| `AddNewHref` | `string?` | `null` | Static-mode-only: when set, the empty-roster add action renders as a real `<a href>` (right-click/middle-click/no-JS all work) instead of a button whose only mechanism is the `OnAddNew` callback. Inline/Sheet's own add rows always stay buttons — a real link inside an interactive option list would be an unexpected navigation affordance next to plain option buttons. |
| `AddNewLabel` | `string?` | localized "Додати" | Overrides the add-row's label. |
| `InlineLimit` | `int` | `12` | The DOM-volume fuse, not a design threshold — the point past which a flat chip list stops being scannable and a search sheet is the better tool. |
| `Mode` | `PickerMode` | `Auto` | Forces a mode, skipping the count-based resolution. |

## States

`Static` · `Inline` (segment or chip: `default`/`hover`/`:active`/`:focus-visible`/selected/`disabled`) · `Sheet` (trigger states
identical to `FlowSelect`'s desktop trigger; the sheet's open/closed is component state). Every
interactive target is ≥ 44px (chips `min-height: 44px`, sheet rows `min-height: 44px`; Static's 12 px «Змінити» reaches 44×44 through an invisible `::after`, #11475). The sheet has
no close button of its own (component-canon §4d).

## Accessibility

- **Inline**: `role="radiogroup"` on the container, `aria-labelledby` pointing at the field's own
  label id; each chip `role="radio"` + `aria-checked`; roving `tabindex` (the selected or, absent a
  selection, the first chip is `0`, every other chip `-1`) with `ArrowLeft`/`ArrowUp` /
  `ArrowRight`/`ArrowDown` moving AND committing the selection (a radiogroup's arrow-key semantics
  select as they move, per the native `<input type=radio>` group behaviour this mirrors) — Tab
  leaves the group entirely, landing on whatever follows in document order.
- **Sheet**: the native `<dialog>` supplies `aria-modal` behaviour, a real focus trap, and focus
  restoration to the trigger on close — for free, via `showModal()`/`close()`. This component adds
  no JS of its own for any of that.
- **Selection is never conveyed by colour alone** — a segment's selected option has the line under it
  and a heavier weight; a selected chip carries a border-colour
  change AND a `FlowIcon Name="check"`, matching component-canon's own "status = colour + text/dot,
  never colour alone" rule (§4) applied to a chip instead of a status row.
- `prefers-reduced-motion` — `.opt-chip`'s border/background transition and the sheet's native
  dialog entrance both respect it by inheriting the browser/OS-level reduced-motion behaviour already
  in place for `<dialog>` and CSS `transition`; no bespoke override needed.

## Segment for 2–3 radios (#6727, owner ruling 2026-10-01)

The owner picked **shape B** — the Segment language stretched to the field, labels wrapping — from the
three drawn in `mockup.html` part 2. What was measured before the ruling, in the product font (Onest),
at a field width of 358px (390px viewport) and 640px (§4a form column at 1440px):

| Field | Options | A needs | fits 358 | fits 640 | B, lines at 358 |
|---|---|---|---|---|---|
| Тип події (`CreateSlotPage`) | 3 | 299px | yes | yes | 1 |
| Роль підписанта (`SubscriptionSettingsBody`) | 2 | 347px | yes | yes | 2 |
| Причина блокування (`AccountControlSheet`) | 2 | 403px | **no** | yes | 2 |
| Пробне заняття (`PaymentsSettingsBody`) | 3 | 457px | **no** | yes | 2 |
| Час оплати (`PaymentsSettingsBody`) | 3 | 746px | **no** | **no** | 3 |

- **A — Segment as `FlowSegmented` draws it** (label-width items, one line). Not chosen: it fits 2 of 5
  on a phone, so it needed a fallback to chips and one field would change language by viewport.
- **B — equal columns, labels wrap.** Chosen. **The rule for a label that does not fit one line is:
  it wraps, with no threshold and no fallback** — up to three lines at 358px for the longest real set.
- **C — chips at every count.** Not chosen.

Consequences that come with B, accepted rather than hidden:

- **A data-driven picker changes language at the 3→4 boundary.** Halls, instructors, disciplines and
  the public directory's city filter are segments while they have 2–3 radios and chips from the 4th.
- **The `Clearable` radio counts.** Two options plus «no selection» are three segments; three plus it
  are four chips.
- **A Required picker with no value shows no line** until something is picked.

## Discrepancies / backlog

- **Frequency-based ordering (TS-001 §10 R5)** — not implemented. `Options` render in whatever order
  the caller supplies; a caller wanting "most-used first, selected pinned" computes that itself.
  Needs a usage counter per studio/field that does not exist yet — phase 2, per TS-001's own
  admission, not silently assumed here.
- **`Name` carries no `EditContext` validation wiring** — unlike `FlowSelect` (which extends
  `InputBase<string?>`), `OptionPicker<TValue>`'s generic `TValue` cannot share one `InputBase<T>`
  base across every consumer's concrete type without a per-instantiation parser. Every current call
  site treats the field as required-by-convention (checked at submit, same pattern `CreateSlotPage`
  already uses for Дисципліна/Простір/Викладач) rather than via `DataAnnotationsValidator`. Revisit
  if a consumer genuinely needs inline `ValidationMessage` wiring.
- **Migration is incremental, not a flag-day rewrite.** `FlowSelect` stays documented in
  component-canon §2 until its last call site migrates; this spec and that one coexist deliberately
  during the transition.

## Inline add action (#7170)

In inline mode the add action («Додати …», `OnAddNew`) is its own row under a `--line-1` hairline spanning the chips, left-aligned in the accent ink with a plus. At the chips' right edge as a small link it merged with the names; as a dashed chip in the option row (#6727) it read as one more value. Canon: `component-canon.md` §4a-event. Sheet mode is unchanged. The event forms pass `OnAddNew` for Викладач and Простір, which open a sheet instead of navigating.

## The desktop popover (#7658, D47-L1…L3, DEC-350)

> Mockup: `mockup.html` → Part 3. This section is the spec for the whole of #7658; it lands in three PRs — **A** the popover and its keyboard, **B** multiple choice, **C** the disabled reason and the search threshold — and each says below which it is.

**What changes, and what does not.** The popover replaces **only the Sheet mode** (more than `InlineLimit` options; 12 by default) **from 640 px**; a phone keeps the sheet. The Inline languages — the segment for 2–3 radios and chips for 4–12 — were ratified on their own (#6727) and are not touched; neither is Static. A picker with 4–12 options therefore stays chips on a desktop. The 32 call sites keep their API: nothing here changes a parameter they pass.

**Phone or desktop** is decided **once, when the picker opens**, with `matchMedia('(min-width: 640px)')` — the same 640 px line the sheet's own swipe/backdrop rules use (§4d). Where `matchMedia` is unavailable (no JS, a test host) the sheet path runs, unchanged. The choice is not re-evaluated while it is open.

### Anatomy (A)

- **Trigger** — unchanged: the line + chevron button, now `aria-haspopup`, `aria-expanded`, `aria-controls` = the list. `aria-haspopup` is `listbox` where the browser answered «desktop» when the trigger rendered, `dialog` on a phone — the promise is made before the press, and opening asks again. `width: 100%`, so its footprint never depends on the value.
- **Panel** — under the field, the field's own width, the surface of `FlowAccountMenu`'s panel (`--paper-1`, `--line-1`, 14px radius, the soft shadow). It opens **under** the trigger; when it does not fit below the viewport it opens **above** (measured at open and on resize, never by guess). No scrim and no focus trap: it is a popover, not a dialog.
- **Top layer.** The panel is `popover="manual"` and is shown with `showPopover()` before it is measured. A merely `position: fixed` box takes the page as its containing block only when no ancestor has a `transform`, `filter` or `contain` — and a picker sits inside sheets that **end their entrance animation on `transform: translateY(0)`** and clip with `overflow`. Measured in an open `FlowSheetPanel` (1440 px): a fixed child at (100, 100) was drawn at (541, 350.5) and clipped, and the same child in the top layer at (100, 100). `manual` means the browser dismisses nothing itself; the outside press and Escape are the component's. Where the Popover API is absent the panel is a fixed box, as before.
- **Search** — the first row, always present in this mode (more than 12 options is already past the 8-item threshold of D47-L2). It is the `combobox`.
- **List** — `role="listbox"`, rows `min-height: 44px` (the touch rule holds on a laptop with a touchscreen), **at most 8 rows tall, then it scrolls** (`overscroll-behavior: contain`). The selected row carries the **✓** and the heavier weight; the **keyboard cursor** is a **ring**, a different thing — the selection is never conveyed by the cursor, and the cursor is never conveyed by colour alone.
- **Add row** — `OnAddNew`, the last row under a hairline, as in the sheet.
- **Nothing found** — a real empty line, «Нічого не знайдено», not a blank list.

### Keyboard and ARIA (A)

Focus **stays in the search field** while the popover is open; the list is never tabbed into. The search field is the `combobox` (`role="combobox"`, `aria-expanded="true"`, `aria-controls`, `aria-autocomplete="list"`, `aria-activedescendant` = the id of the row under the cursor). Each row is `role="option"` with `aria-selected`.

| Key | On the trigger (closed) | In the open popover |
|---|---|---|
| ↓ · Enter · Space · Alt+↓ | opens, cursor on the selected row (else the first) | ↓ moves the cursor to the next visible row; Enter picks the row under the cursor, closes, returns the focus to the trigger |
| ↑ | — | the cursor to the previous visible row |
| Home · End | — | the first / last visible row |
| a printable character | opens and seeds the search with it | it is the search: the list narrows, the cursor goes to the **first match** |
| Esc | — | closes **without** picking and returns the focus to the trigger |
| Tab | moves on | closes and moves on (no trap) |
| a click outside | — | closes |

«Type-ahead» (D47-L3, «набор букв — переход к пункту») **is** the search here: a separate letter-jump would fight the field the focus is already in. The search is the one the sheet always had — the options whose label **contains** the text, case-insensitively, not a prefix match — and the cursor goes to the first of them. The cursor never lands on a muted row (C) and wraps neither at the top nor at the bottom — it stops, the way a native list does.

### Multiple choice (B)

Opt-in, so no call site changes: `Multiple="true"` with `Values` / `ValuesChanged` (`IReadOnlyList<TValue>`); `Value` / `ValueChanged` stay the single-choice pair. The field shows the picked options as **chips with ×** (each a 44px target, each removable from the keyboard with Backspace on an empty search or its own × key), (filled green, `--take-ink`) and a row of the list is a **tick box on the left** — filled green with ✓ when picked, an empty square when not — never a ✓ on the right as in a single choice. **«Очистити» is one**, at the foot of the popover beside «N обрано» (board `SelectDesk`). The list **does not close** on a pick; the row toggles its ✓. The popover ends in a footer line «N обрано · Очистити». **On a phone** the same list is in the sheet and the pick is a **draft**: «Готово» (top right of the sheet) applies it, the sheet head reads «Скасувати» · the field title · «Готово» and under the list «N обрано · Очистити» (board `SelectPhoneMulti`); «Скасувати» (top left) and a swipe leave the value as it was (board `PickerRules`). Enter toggles the row under the cursor; Esc closes the popover (a desktop pick was already applied); Backspace on an **empty** search removes the last chip. `Multiple` always resolves to the Sheet mode, whatever the option count — chips in the field are the only way to say which are picked. `MaxValues` (optional) caps the pick: a pick past it does nothing, a picked row still toggles off; the domain keeps its own bound (#8179, built: the above; the disabled reason (C) is not).

### The disabled reason and the search threshold (C)

`PickerOption<TValue>` gains `DisabledReason` (`string?`, default `null`; a non-null value means the option is unavailable). An unavailable row is **muted, not hidden**, carries its reason as a second line, is `aria-disabled="true"` with the reason in `aria-describedby`, cannot be picked and is skipped by the cursor. **Search shows from 8 options** (D47-L2): below that the popover and the sheet omit it. Today the sheet always shows search, so for 9–12 options — which are chips anyway — nothing changes; the threshold matters only once the Sheet mode can be forced (`Mode="Sheet"`) on a short list.

### What this does not do

- It does not touch `FlowDateTimeField` / `FlowTimeField` (#7659) or revive `FlowSelect`.
- It does not change when the Sheet mode is chosen (`InlineLimit`).
- It does not persist a per-studio mode (TS-001 §4.4, unchanged scope cut).

## The static SSR form without a circuit (#7662, D47-L4)

Not built. Where there is no circuit (for example `/bring-flowos`), a choice from a list is **a group of radio chips**, not a `<select>`: a `fieldset` with a `legend`, `input type=radio` styled as chips, the ✓ at the chosen one as in D47-L2; it works without JS. With more than 8 options this needs a separate decision of the owner (D47-L4, accepted 2026-10-16).
