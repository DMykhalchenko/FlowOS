# FlowSkeleton — spec

| field | value |
|---|---|
| **Type** | `FlowSkeleton` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowSkeleton.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 — Loading (skeleton) |
| **Vocabulary** | *(feedback primitive)* |
| **Board** | `canvas/StatesLight.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Skeleton placeholder for data loads — **warm paper-tone pulsing blocks**. Canon §4: skeletons **reserve the exact final dimensions (zero layout shift)** with a **150ms show-delay**.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Lines` | `int` | `3` | Number of placeholder lines; the last renders short. |

## States

Pulsing (warm paper tone). `prefers-reduced-motion` → **static, no pulse**. `role="status"`, `aria-busy="true"`.

## Composition

- **Composed by:** list/feed/detail loads that must not shift layout. (The feed drum does **not** compose it — it hand-rolls `me-skel` rows; see Discrepancies.) Spinner for discrete async; skeleton for content-shaped waits.

## Discrepancies / backlog

- **Only a line-shape skeleton; feed loads still hand-roll their own markup** — the feed drum renders its own `me-skel` placeholders (`Components/Pages/Student/FeedPage.razor:50-52`). Consider shape variants (avatar/row) or a `FlowSkeleton` the feed composes. (#1883) *(citation corrected, canon-rot sweep #2460: the old `FlowFeed` `ff-skel-*` pointer is dead — `FlowFeed<TItem>` was deleted in #1944; the claim itself still holds, the hand-rolled skeleton just lives in `FeedPage` now.)*
- **LIVE — the 150ms show-delay is not implemented.** Canon §4 requires skeletons to appear only after a 150ms delay (so a fast load never flashes one). `FlowSkeleton.razor.css` carries **only per-line stagger delays** on the pulse animation — no show-delay on the skeleton itself. (#1883, verified canon-rot sweep #2460)
