# FlowLoadingScreen — spec

| field | value |
|---|---|
| **Type** | `FlowLoadingScreen` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowLoadingScreen.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 · §9 (motion) |
| **Vocabulary** | *(shell splash)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Full-page splash for **initial app load** — transient, fires once on cold start. A composition, not a primitive: it centres a splash-size `FlowWordmark` seal.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Visible` | `bool` | `true` | Renders the splash while true; caller hides on ready. |

## Motion

Seal fade-in 400ms; wordmark follows at 200ms delay (§9). `prefers-reduced-motion` → static, no animation. `role="status"`.

## Composition

- **Composes:** `FlowWordmark` (`Splash` size).
- **Composed by:** the app shell on cold start only (never a per-page loader — use `FlowSkeleton`/`FlowSpinner` for in-app waits).

## Discrepancies / backlog

- Ensure it never re-fires on SPA navigation (cold-start only). (#1883)
