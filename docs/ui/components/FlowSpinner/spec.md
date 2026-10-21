# FlowSpinner — spec

| field | value |
|---|---|
| **Type** | `FlowSpinner` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowSpinner.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 — Loading (spinner) |
| **Vocabulary** | *(feedback primitive)* |
| **Board** | `canvas/MotionTokens.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **retired (#2469)** — **deleted**: zero call sites. Waiting is expressed by skeletons that reserve the final layout (the loading spec's 150ms rule), never by a spinner. |

> ⚠ **This component no longer exists.** The file was deleted in #2469 — dead UI code with a live spec is
> **bait**: a future implementer reuses it, and the spec is what tells them it is real. This page is kept as the
> historical record of what the component was and why it went, not as a description of anything in the tree.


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
