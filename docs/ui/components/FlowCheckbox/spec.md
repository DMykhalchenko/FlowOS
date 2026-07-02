# FlowCheckbox — spec

| field | value |
|---|---|
| **Type** | `FlowCheckbox` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCheckbox.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Checkbox (native, accent-color) |
| **Vocabulary** | *(field variant)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Washi checkbox (#939): a label-wrapped **native** `<input type="checkbox">` tinted to `--take` via `accent-color` — one consistent control across admin surfaces, **no custom box chrome** (§2). Plain `Value`/`ValueChanged` (not `InputBase`), so it works in a matrix of cells with no per-cell backing field.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` | `bool` | `false` | Checked state. |
| `ValueChanged` | `EventCallback<bool>` | — | Toggle handler. |
| `Disabled` | `bool` | `false` | Disabled. |
| `Label` | `string?` | `null` | Label (wraps the box — implicit association). |
| `Title` | `string?` | `null` | Tooltip. |
| `ChildContent` | `RenderFragment?` | — | Adjacent content (e.g. saving spinner / inline error). |

## States

`unchecked` · `checked` (`accent-color:--take`) · `disabled` · with `ChildContent` (spinner/error beside the box). Native focus ring; ≥ 44px hit-area via the label wrap.

## Composition

- **Composed by:** admin matrices, settings toggles (where a switch isn't warranted), consent rows.

## Discrepancies / backlog

- Distinguish from the canon **Switch** (§2: track+knob by tone) — checkbox = discrete/matrix selection; switch = an on/off setting. No `FlowSwitch` component exists yet (candidate gap if switches are needed). (#1882)
