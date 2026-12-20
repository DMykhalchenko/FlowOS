# FlowParticipants — spec

| field | value |
|---|---|
| **Type** | `FlowParticipants` (+ `FlowParticipant` record) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowParticipants.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — the «Учасники» section of the form law · §7 (element aura) · §0 (lines, not boxes) |
| **Board** | `canvas/EventTeacher.html`, `canvas/EventOwner.html`, `canvas/EventConfidential.html`, `canvas/EventDesk.html`, `canvas/EventFacets.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2446); settlement marker added #3416 |

## What it is

**The roster section of a form**: a «Учасники · N» section label heading a list of participant rows (element-tinted 34px avatar · name · type/detail · a remove ×), closed by a take-outlined «Додати» add-row.

The count is **in the section label**, not in a badge — the label answers *how many* by being read, which is what a label is for. An empty roster renders «Учасники · 0» **and the add-row**, never a special empty state: an empty section and a full one are the same shape (§6a — an empty feed and a full feed look identical).

## The settlement marker (#3416, DEC-071 as refined 2026-07-31 + DEC-072)

When the class **has a price**, each participant row's detail line carries a **settlement marker** — the
second segment of the line it already had («учень · не оплачено»). It states how this participant is
settled; the host may change it before saving.

| marker | what it means | what is written on save |
|---|---|---|
| **Не оплачено** (ouchre) | Nothing is asserted. The participant owes the class price. | No settlement row. The order keeps its balance, so the student is offered the pay key wherever online payment is available. |
| **Оплачено в студії** (take) | Money was received off-provider — cash, terminal, at the desk. | A cash settlement row (`RecordOfflinePayment`). The order is settled, so no pay key is offered. |
| **Безкоштовно** (sumi) | The studio waives this charge — a guest, a make-good, one of their own. | A zero-amount comp row (`RecordComp`, `SettlementKind.Comp`). The waiver **says so**; it is not an absent row. |

**«Не оплачено» is the default for every row under every tenant payment policy.** DEC-071's text says the
default follows the tenant `PaymentTimingPolicy`, and this is the refinement of that (agreed Zenbook ↔
Tesseract 2026-07-31, recorded on DEC-071 and in #3416): with `PaymentTimingPolicy.Off` there is no online
path for «заплатить онлайн» to mean, and the only other candidate default — «оплачено в студії» — **asserts
that money was received**. A default that writes a receipt nobody confirmed is the same presumption DEC-071
rejected when it rejected always-comped and always-cash; it was merely hiding inside the word "default".
The policy governs whether the *student* is later offered a pay key, nothing more. The two markers that
assert a fact are chosen by a human, every time.

**An unpriced class shows no marker at all** — no price means no order and nothing to settle. «Безкоштовно»
is deliberately **not** rendered as the state of such a row: it would claim a waiver was granted where no
charge ever existed, which is the same fabricated-fact defect one step down.

Nothing is written while the form is open. The settlement rows are recorded on save, alongside the bookings
they belong to, and a settlement that fails leaves its booking intact (the participant is still booked —
the surface says which rows could not be settled rather than silently reverting a seat).

## API

| parameter | type | notes |
|---|---|---|
| `Participants` | `IReadOnlyList<FlowParticipant>` | The rows. `FlowParticipant` carries name, detail, an `Element` (the discipline element that tints the avatar) and a `Settlement`. |
| `ShowSettlement` | `bool` | `false` (default) renders the row exactly as before. The caller sets it only when the class has a price — the component does not know the price and must not guess it. |
| `SectionLabel` / `AddLabel` / `RemoveLabel` | `string?` | Overrides; each falls back to a localized default. |
| `ShowSectionLabel` | `bool` | `true` (default) — renders the component's own `.fp-sec` "Учасники · N" heading exactly as before. **#5844** — `CreateSlotPage` sets this `false` when the section is hosted inside a `FlowAccordion` (`../FlowAccordion/spec.md`), whose own header already carries the "Учасники · N" label + live count, so the two headings never duplicate. |
| `MaxCount` | `int?` | `null` (default) — unbounded, exactly as before. **#6766** — the most rows the list may hold; once `Participants.Count` reaches it the add-row is not rendered. `CreateSlotPage` passes `1` for an «Індивідуальне» session (one seat, INV-SCH-006). |
| `OnAdd` | `EventCallback` | The add-row. |
| `OnRemove` | `EventCallback<FlowParticipant>` | The row's `×`. |
| `OnSettlementChange` | `EventCallback<(FlowParticipant, ParticipantSettlement)>` | Fired when the host picks a settlement. The component holds no state of its own; the caller owns the list. |

## States

Rows are hairline-separated lines, never boxes. The avatar is a **soft element aura** (§7), never a filled disc. Remove buttons and the add-row both carry `min-height: 44px` (§1, and the architecture touch-target guard).

The settlement marker is **text with a dashed underline**, not a pill, switch or trailing button: §0 forbids
the box a pill needs, and a second per-row control would compete with the `×` the row already has. Its hit
area is 44px tall even though the glyph is 12px. Picking a settlement opens a **`FlowSheet`** (§4d, #6851) — a bottom
sheet on a phone, the centred dialog from 640px, closed by swipe-down, the scrim tap and Escape, never a × of its own. It was a bottom sheet on narrow and the same rows inline on wide; the inline
half needed a second mechanism, and §4d's point is that there is one.

**State is never carried by colour alone**: each marker renders a dot *and* the word («не оплачено» /
«оплачено в студії» / «безкоштовно»), so the three separate in monochrome and to a screen reader. Ouchre =
owed, take = settled with money, sumi = waived.

## Discrepancies

- **Removal is immediate and unconfirmed.** The `×` fires `OnRemove` straight away; there is no confirm step and no undo. For a form that has not been submitted this is right (nothing has happened yet), but the component is generic and does not know that — a caller that wires it to a *persisted* roster would get an unconfirmed destructive action, which §1's danger rules would forbid. No such caller exists today. Recorded rather than pre-solved: the fix, if it is ever needed, belongs to the caller or to a `ConfirmRemove` parameter, and inventing it now would be adding a feature under cover of writing a spec.
