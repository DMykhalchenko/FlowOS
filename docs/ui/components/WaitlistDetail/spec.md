# WaitlistDetail — spec

| field | value |
|---|---|
| **Type** | `WaitlistDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/WaitlistDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | `canvas/TakeSeat.html`, `canvas/EventQueue.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The hero is the client (ctx) and the class (title); the sub-line that held the position or status is gone.

- **The state is ONE badge** — «№N у черзі» while queued (**wait**), «Місце отримано» once promoted (**ok**), «Вже не в черзі» once removed (**term**). A status with no resource draws no badge (never the resource key; #6726).
- **Facts** are labelled rows: «Дата» and «Час» (two rows, replacing the one date-and-time row whose value was split across two columns; both omitted when the class start is unknown) and «У черзі з» (when they joined).

