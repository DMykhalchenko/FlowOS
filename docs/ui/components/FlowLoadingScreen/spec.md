# FlowLoadingScreen — spec

| field | value |
|---|---|
| **Type** | `FlowLoadingScreen` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowLoadingScreen.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 · §9 (motion) |
| **Vocabulary** | *(shell splash)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — ⚠ **component has no callers (dead code)**; the spec describes intent, not live behaviour |

Full-page splash for **initial app load** — transient, fires once on cold start. A composition, not a primitive: it centres a splash-size `FlowWordmark` seal.

> ⚠ **Not wired up (canon-rot sweep #2460).** `FlowLoadingScreen` is referenced **nowhere** in `src/` or `tests/` — no shell, page, or layout renders it. Everything below describes the **intended** splash, not something a user can see today. Do not read this spec as documentation of live behaviour.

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

- **LIVE — the component is dead code: zero call sites in `src/` or `tests/`** (canon-rot sweep #2460). Nothing renders `FlowLoadingScreen`, so the app has **no cold-start splash** at all. Decide: wire it into the shell, or retire the component and this spec. (Kept, not deleted, because the splash is still the canon-intended cold-start surface.)
- ~~Ensure it never re-fires on SPA navigation (cold-start only). (#1883)~~ **MOOT until it has a caller** — a component nothing renders cannot fire, let alone re-fire. Re-open this check when the splash is actually mounted.
