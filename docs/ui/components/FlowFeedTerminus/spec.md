# FlowFeedTerminus — spec

| field | value |
|---|---|
| **Type** | `FlowFeedTerminus` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedTerminus.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a · TRC-IA-NAV-001 |
| **Vocabulary** | *(feed cap)* |
| **Board** | `canvas/Actual.html`, `canvas/ActualDone.html`, `canvas/DeskActual.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

The «в календар» feed cap — the feed's **always-last element**: a downward jump to the calendar where history continues, **never infinite scroll**. Nothing renders below it. A **forward destination**, not a «← Back» (TRC-IA-NAV-001).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Label` | `string` | — | Cap label («в календар»). |
| `SubLabel` | `string?` | `null` | Optional secondary. |
| `Href` | `string` | — | Destination (the calendar). |

## Behaviour

- Renders as the last row of `FlowFeed`; downward glyph + label. Quiet tone (`--sumi-3`); it is a terminus, not a focus.

## Composition

- **Composed by:** `FlowFeed` (always last).

## Discrepancies / backlog

- ~~Confirm nothing (assist/skeleton) ever renders below the terminus. (#1886)~~ **VERIFIED — closed** — the terminus is the last node of the drum in `Components/Pages/Student/FeedPage.razor:249-254`, rendered only when `!Searching && count >= threshold`; nothing (assist or skeleton) is emitted after it (canon-rot sweep #2460).
