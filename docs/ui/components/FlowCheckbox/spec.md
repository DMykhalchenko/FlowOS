# FlowCheckbox — spec

| field | value |
|---|---|
| **Type** | `FlowCheckbox` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCheckbox.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Checkbox (native, accent-color) |
| **Vocabulary** | *(field variant)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Washi checkbox (#939; **D52-K16**, board [`NeuControls`](../../redesign/canvas/NeuControls.html)): a label-wrapped **native** `<input type="checkbox">` skinned by `.flow-well` (app.css) — a pressed well 22 px, radius 6, `--key-press` on the page's own face; the ticked one carries a raised `--take` tick with a soft shadow (K6d), no outline. Unavailable = a dashed edge, no shadow. Press = the K12 spring on the tick, the click is `press-sound.js`. The same skin is on the raw checkboxes of SSR forms (`MeFeedback` hand-over) and the select-all of `DisciplineMultiSelect` (its part-selected state is a bar).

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

`unchecked` · `checked` (raised `--take` tick in the well) · `indeterminate` (a bar; select-all only) · `disabled` (dashed edge) · with `ChildContent` (spinner/error beside the box). Native focus ring; ≥ 44px hit-area via the label wrap.

## Composition

- **Composed by:** choosing several items from a list (`DisciplineMultiSelect`, its select-all), acknowledgement / consent rows, form options posted with the form (`MeFeedback`). **D52-K16a:** a single on/off setting that takes effect at once is a **switch** (`FlowSwitch`), never a checkbox — the notification settings (`NotificationsSettingsBody`: quiet hours, digest) and the space defaults (`TenantNotificationDefaultsBody`: operational, email, Telegram, quiet hours) moved to switches in #9870 layer 3.

## Discrepancies / backlog

- Distinguish from the canon **Switch** (§2: track+knob by tone) — checkbox = discrete/matrix selection; switch = an on/off setting. No `FlowSwitch` component exists yet (candidate gap if switches are needed). (#1882)
