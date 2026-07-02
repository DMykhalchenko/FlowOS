# FlowSkeleton — spec

| field | value |
|---|---|
| **Type** | `FlowSkeleton` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowSkeleton.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 — Loading (skeleton) |
| **Vocabulary** | *(feedback primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Skeleton placeholder for data loads — **warm paper-tone pulsing blocks**. Canon §4: skeletons **reserve the exact final dimensions (zero layout shift)** with a **150ms show-delay**.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Lines` | `int` | `3` | Number of placeholder lines; the last renders short. |

## States

Pulsing (warm paper tone). `prefers-reduced-motion` → **static, no pulse**. `role="status"`, `aria-busy="true"`.

## Composition

- **Composed by:** list/feed/detail loads that must not shift layout (`FlowFeed` loading state uses skeleton cards). Spinner for discrete async; skeleton for content-shaped waits.

## Discrepancies / backlog

- Only a line-shape skeleton; feed/card loads hand-roll their own skeleton markup (see `FlowFeed` `ff-skel-*`). Consider shape variants (avatar/card) or a `FlowSkeleton` composed by `FlowFeed`. Verify the **150ms show-delay** is implemented (canon §4). (#1883)
