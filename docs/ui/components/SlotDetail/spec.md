# SlotDetail — spec

| field | value |
|---|---|
| **Type** | `SlotDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SlotDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621); **the per-session public-iCal-feed toggle key added in #5025** — «Прибрати з фіду»/«Додати у фід», a dock key like every other action on this sheet, so its states, gating and its one deliberate departure (it does not raise `OnChanged`, because that would close the sheet) are in [the family spec](../DetailSheet/spec.md)'s `SlotDetail` row; **the studio-admin unavailable badge added in #4471** — read-only status, not a dock key, so it is documented in [the family spec](../DetailSheet/spec.md)'s `SlotDetail` row rather than restated here; **body content — hero photo, teacher, hall, price — added in #5233**, aligning this sheet with `EventDetail`'s own content for the same class; see [the family spec](../DetailSheet/spec.md) → *Body content parity* for the fields, the fallback rules, and why Discipline was deliberately left out. **The price field renders through `PublicPriceDisplay.Format()`, not `Money.ToDisplay()` (#5803)** — same formatter `EventDetail`'s own price row uses, because this sheet shows the same class's price a visitor also sees on the public card and booking page (family spec → *Body content parity* → *Price*). The same PR fixed a pre-existing `.spd-`/`SpaceDetail` class-prefix collision (own row, [family spec](../DetailSheet/spec.md) → *Discrepancies*) — this sheet's classes are `.sld-*` |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.
