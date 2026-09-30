# ClientDetail — spec

| field | value |
|---|---|
| **Type** | `ClientDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/ClientDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## Change log (pointer only — the content lives in the family spec)

- **#6621** — «Активувати»: an Inactive client can be reactivated from the dock (the mirror of «Деактивувати», same slot, no confirmation). See the family spec's `ClientDetail` row.

- **#5245** — a fifth body quick action, «На навчання» (`OnEnrolClick` → `EnrolSheet`), joins the four #4797/#4805 established. See [the family spec](../DetailSheet/spec.md) → *Body handoffs are not dock keys* and → *Create-form members* for what it does and why it may live in the body.
