# MembershipDetail — spec

| field | value |
|---|---|
| **Type** | `MembershipDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/MembershipDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## What is specific to this sheet

**«Дійсний до» is a DATE, rendered as stored (#3066).** The membership is usable through the whole of that
day. It is not converted through a timezone the way a class time is (#3058) — a class is a moment and must
be converted; a membership boundary is a calendar label that was never in any zone, so a conversion can
only move it. The `ToLocalTime()` this replaced was a no-op on the UTC server and one day EARLIER anywhere
west of it — invisible exactly where anyone was looking.
