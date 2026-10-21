# FlowSelect — spec

> **D47 (DEC-350):** in every D-document «FlowSelect» reads as [`OptionPicker`](../OptionPicker/spec.md); the name is not revived.

| field | value |
|---|---|
| **Type** | `FlowSelect` |
| **Source** | ~~`src/Web/FlowOS.Web/Components/Shared/FlowSelect.razor`~~ — deleted |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — superseded by `OptionPicker<TValue>` |
| **Vocabulary** | *(field variant, retired)* |
| **Board** | `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/PickerRules.html`, `canvas/ScrollRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **retired (TS-001, #5848)** — **deleted**: zero call sites anywhere in `src/`. `OptionPicker<TValue>` ([`../OptionPicker/spec.md`](../OptionPicker/spec.md)) replaced it as the canonical choice-control primitive; #5848 migrated the last of seven remaining call sites, at which point the `DeadComponentGuardTests` architecture guard caught the component as dead and this deletion followed. |

> ⚠ **This component no longer exists.** The file was deleted in #5848 — dead UI code with a live spec is
> **bait**: a future implementer reuses it, and the spec is what tells them it is real. This page is kept as
> the historical record of what the component was and why it went, not as a description of anything in the
> tree. See [`../OptionPicker/spec.md`](../OptionPicker/spec.md) for the control that replaced it, and
> `component-canon.md` §0a for the defect (`FlowSelect`'s native mobile `<select>` sizing to its own
> content, drawing a different right edge per control) that motivated the replacement.

The rest of this document (API, states, behaviour) is left below verbatim as the historical record of
what `FlowSelect` was.

---

## What it was

Washi select — a [FlowLineField](../FlowLineField/spec.md) sibling. Extended `InputBase<string?>` (worked standalone via `Value`/`ValueChanged` and inside an `EditForm`). The caller supplied an `Options` list (value + label); `FlowSelect` rendered the native `<select>` on touch and a custom washi listbox on desktop from that one source.

Its own component (`FlowSelectOption`, `FlowSelectTrailingAction`) and CSS (`FlowSelect.razor.css`, the global `.flow-select` rule in `app.css`) were removed alongside it in #5848.
