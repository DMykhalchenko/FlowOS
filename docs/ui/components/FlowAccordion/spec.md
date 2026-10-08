# FlowAccordion — spec

| field | value |
|---|---|
| **Type** | `FlowAccordion` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAccordion.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — Editing-surface accordion |
| **Vocabulary** | Editor-Form *(primitive)* |
| **Mockup** | `mockup.html` |
| **Status** | spec-done (#5844) |

## What it is

The editing surface's first progressive-disclosure primitive. No accordion/collapse control existed
anywhere in a FlowOS create/edit form before #5844 — every §4a form field is flat and always visible.
The closest precedent was §4's generic **"Group / collapse"** law, written for feed groups: *"a group
header is a collapse toggle: expanded shows `−`, collapsed shows `+`"* (muted glyph, not a coloured
tick). `FlowAccordion` is that same law applied to a **form section** instead of a feed group — a
plain text glyph (`−`/`+`), not a `FlowIcon` (the icon set has no minus glyph, and this rule predates
it), muted `--sumi-3` tone throughout, never a coloured tick or badge.

**Why a form section needed this now, and not before:** §4a's whole editing-surface law is "flat
line-fields, always visible" — every field on a create/edit form is on screen at once, by design, so
there was never a section to collapse. #5844 introduced two form sections (Учасники, Оформлення) that
are genuinely optional on the common path and, per the owner's 2026-09-13 walkthrough, crowd a
first-run mobile screen when always expanded. This is a narrow, named exception to "always visible" —
not a retraction of it. Every other §4a field stays flat and always-open.

**Lines, not boxes (§0).** The section is bounded by a single hairline above its header — no card, no
fill, no shadow — matching every other §4a field boundary.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Label` | `string` (required) | — | The section's uppercase eyebrow label. |
| `Count` | `int?` | `null` | Renders a live `· N` after the label (e.g. `Учасники · 0`). Omitted (`null`) when the section carries no count. |
| `Expanded` | `bool` | `false` | Collapsed/expanded state — caller-owned (`@bind-Expanded`), not internal, so a page can compute its own default-open logic (edit-mode-with-existing-data, #5844 open question 5) rather than the component guessing. |
| `ExpandedChanged` | `EventCallback<bool>` | — | Fires on header click with the new state. |
| `HeaderAside` | `RenderFragment?` | `null` | Content right-aligned in the header, left of the `±` glyph (#7157) — a status pill, a short hint, a link. It sits **beside** the header button, not inside it (a link in a `<button>` is invalid), laid over the header row's right end; the label keeps the left. Keep it one short line — it shares the row with the label on a 390px screen. |

Slots (`RenderFragment`): `ChildContent` — the section's body, rendered only while `Expanded` (the
collapsed state renders no markup for its body at all, not a `display:none` block — a collapsed
accordion costs nothing to keep off-screen).

## States

`collapsed` (`+` glyph, no body) · `expanded` (`−` glyph, body rendered) — obeys the press/interaction
law (component-canon §1): the whole header row is the hit area (`min-height: 44px`, §1's touch-target
floor), not just the glyph.

## Accessibility

The header is a native `<button>` (not a `div` with a click handler) carrying `aria-expanded` and
`aria-controls` pointing at the body's id, so a screen reader announces the toggle's state and target
the same way any native disclosure widget does. Keyboard: Tab reaches the header, Enter/Space toggles
it (native button semantics — no custom key handling needed). Focus-visible follows the shared
`:focus-visible` outline every other interactive control in this system uses; `FlowAccordion` adds no
override of its own.

## Consumers

- `CreateSlotPage` (`docs/ui/pages/admin/schedule/new/spec.md`, #5844) — first consumer; §4a create/edit form.
- `BookingSettingsBody` (`../BookingSettingsBody/spec.md`, #7157) — the only consumer of `HeaderAside`: the
  «Онлайн» panel tells the Pro requirement on the right of its header.
- `SecuritySettingsBody` (`../SecuritySettingsBody/spec.md`, #6952) — first §5a **settings-category**
  consumer: «Безпека» groups six concerns into sections, default-open caller-computed from the
  account-key gate and arriving redirect codes. Extends the primitive beyond §4a forms without changing
  its own law (component-canon §4a).

## Discrepancies

None.
