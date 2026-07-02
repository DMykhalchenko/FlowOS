# FlowSpinner — spec

| field | value |
|---|---|
| **Type** | `FlowSpinner` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowSpinner.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 — Loading (spinner) |
| **Vocabulary** | *(feedback primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Inline activity spinner — a **take ring** for async work (§4).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Size` | `string` | `md` | `sm` / `md` / `lg`. |

## States

Spinning (take ring). `prefers-reduced-motion` → **static dots, no rotation**. `role="status"`, `aria-live="polite"`.

## Composition

- **Composed by:** buttons/keys in async state, inline saving (`FlowCheckbox` ChildContent), any pending action. Use `FlowSkeleton` for content-shaped loads, spinner for discrete async.

## Discrepancies / backlog

- `Size` is a magic string (`sm`/`md`/`lg`) — consider an enum for parity with `FlowButtonSize`. (#1883)
