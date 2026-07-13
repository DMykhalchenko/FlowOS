# FlowParticipants — spec

| field | value |
|---|---|
| **Type** | `FlowParticipants` (+ `FlowParticipant` record) |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowParticipants.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — the «Учасники» section of the form law · §7 (element aura) · §0 (lines, not boxes) |
| **Mockup** | none — rows follow §6a's row vocabulary and the avatar follows §7's aura |
| **Status** | spec-done (#2446) |

## What it is

**The roster section of a form**: a «Учасники · N» section label heading a list of participant rows (element-tinted 34px avatar · name · type/detail · a remove ×), closed by a take-outlined «Додати» add-row.

The count is **in the section label**, not in a badge — the label answers *how many* by being read, which is what a label is for. An empty roster renders «Учасники · 0» **and the add-row**, never a special empty state: an empty section and a full one are the same shape (§6a — an empty feed and a full feed look identical).

## API

| parameter | type | notes |
|---|---|---|
| `Participants` | `IReadOnlyList<FlowParticipant>` | The rows. `FlowParticipant` carries name, detail and an `Element` (the discipline element that tints the avatar). |
| `SectionLabel` / `AddLabel` / `RemoveLabel` | `string?` | Overrides; each falls back to a localized default. |
| `OnAdd` | `EventCallback` | The add-row. |
| `OnRemove` | `EventCallback<FlowParticipant>` | The row's `×`. |

## States

Rows are hairline-separated lines, never boxes. The avatar is a **soft element aura** (§7), never a filled disc. Remove buttons and the add-row both carry `min-height: 44px` (§1, and the architecture touch-target guard).

## Discrepancies

- **Removal is immediate and unconfirmed.** The `×` fires `OnRemove` straight away; there is no confirm step and no undo. For a form that has not been submitted this is right (nothing has happened yet), but the component is generic and does not know that — a caller that wires it to a *persisted* roster would get an unconfirmed destructive action, which §1's danger rules would forbid. No such caller exists today. Recorded rather than pre-solved: the fix, if it is ever needed, belongs to the caller or to a `ConfirmRemove` parameter, and inventing it now would be adding a feature under cover of writing a spec.
