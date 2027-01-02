# FlowErrorState — spec

| field | value |
|---|---|
| **Type** | `FlowErrorState` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowErrorState.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 (line-icon + message) · §6b (failure renders in the surface, not the row) · the shell `ErrorBoundary` fallback (`MainLayout` `.flow-page-empty`) it is visually consistent with |
| **Mockup** | none — crest error-icon + serif title + muted body + Retry key IS the visual |
| **Status** | spec-done (#2900 — unifies five bespoke `.xx-retry` ghost buttons into one Retry contract) |

## What it is

**The one recoverable-failure state.** A crest-tier line-icon (`warning-triangle` / `error`), a serif title + muted body (consistent with the shell's `ErrorBoundary` fallback), and — the piece the bespoke empties all lacked — a **Retry** action that re-runs the surface's own load. Distinct from [`FlowEmptyState`](../FlowEmptyState/spec.md): empty is not a failure. Where the surface can tell «identity/tenant missing» from «the query failed», it says so via the title/body it passes.

Before this, every surface hand-rolled its own retry (`.me-retry`, `.ev-retry`, `.fcal-retry`, `.sc-retry`, `.tr-link`) — five ghost text buttons, no shared contract, several surfaces with no retry at all (`/me/notifications`, calendar no-context).

## API

| parameter | type | notes |
|---|---|---|
| `Icon` | `string` | FlowIcon name for the crest lead icon (rendered at 34). Default `warning-triangle`. |
| `Title` | `string` *(required)* | The error title (serif, `--sumi`). |
| `Body` | `string?` | The explanatory body (muted `--sumi-2`). |
| `OnRetry` | `EventCallback` | When set, a Retry key renders and invokes it. When not set, no retry (an unrecoverable-in-place error — rare). |
| `RetryText` | `string?` | Retry label; defaults to the localized «Повторити» (`Common.Retry`). |

## States

The component IS the error state. Renders: crest icon → title → optional body → optional Retry (ghost/secondary key, never a hot primary — retrying is not the surface's primary action). Owns its vertical fill like `FlowEmptyState`, so an error never strands a line over a void either.

**The network is back (#14129).** In the app the shell cascades `ConnectionReturn`; a drawn error state with `OnRetry` then runs the same retry by itself. The web cascades none, so nothing changes there. `OnRetry` must therefore only read, never send.

## Discrepancies

- **Not the `ErrorBoundary` fallback itself.** The shell `ErrorBoundary` (`MainLayout`) catches an unrecoverable circuit crash — a full reload, no in-place retry — and stays as-is (`.flow-page-empty`). `FlowErrorState` is for a surface's OWN recoverable load failure, where re-running the load is meaningful. The two are visually consistent (serif title + muted body) but semantically distinct.
