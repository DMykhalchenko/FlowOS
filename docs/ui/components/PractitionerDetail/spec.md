# PractitionerDetail — spec

| field | value |
|---|---|
| **Type** | `PractitionerDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PractitionerDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## The hero — what this member renders (#2818)

The family spec governs how this sheet *behaves*. What it *shows* is its own, because Discover's rows are **people** and the question the sheet answers is **"who is this, and should I follow them?"** — not "what is this thing".

| element | source | rule |
|---|---|---|
| **Avatar** | `AvatarRef` (person, not role — #2681) | `FlowAvatar` with the aura/initials fallback. One face across the product. |
| **Disciplines** | `Disciplines` | the eyebrow line, unchanged |
| **Name** | `DisplayName` | the essence line, unchanged |
| **City** | `City` | the existing location-pin line, unchanged |
| **Conducted classes** | sealed attendance occurrences | **omitted entirely when zero** — see below |
| **Years of practice** | *(not yet — see Deferred)* | must be owner-stated, never derived |

### Two rules that look like polish and are not

**A zero is not a fact worth stating.** «Провів 0 занять» on a teacher who has simply not taught *through this platform yet* reads as a verdict on them, and it would be shown to nearly everyone: on staging, 9 of 554 slots are in the past. So the stat is **absent** below one, exactly as `ProfileMetaFormatter` already suppresses practice-years below one. A reputation surface may omit; it may not understate.

**The count is cross-tenant, and that is deliberate.** `GetConductedClassCountQuery` partitions strictly by trust subject, never by the studio it happened in (#1753) — a practitioner's tally belongs to the person. This is the **opposite** of the Telegram Mini App's commitments read, which is tenant-scoped on purpose (#3052), and the two are not in conflict: *"what has this person taught"* is a reputation question, *"what did you book"* is a privacy one.

### Where the data comes from — and where it must not

Everything above arrives **on the feed row**, through `PractitionerDiscoveryFeedSource`. The sheet does not fetch, and therefore has no loading state — that is the family's law, shared with `SpaceDetail` and `StudentDetail`, and it is why the classes list has no spinner either.

So a new hero field is added to the **projection**, never by calling a client from the sheet. `ProfileHeroClient` assembles a near-identical set for the *own-profile* hero and is deliberately **not** reused here: reusing it would put a fetch inside a sheet the family forbids from fetching.

## Deferred

**Years of practice.** Owner ruling (2026-07-20, #2818): it must come from an owner-editable profile field, never derived from platform history — a teacher with twenty years who registered last month is not a beginner.

Note that the derived form **already ships elsewhere**: `ProfileHeroClient` sets `PracticeYears` from `WholeYearsSince(profile.CreatedAtUtc)`, and `ProfileMetaFormatter` renders it as «практикує N років». It is suppressed below one year, so a new practitioner is not labelled "0" — but at fourteen months it states «1 рік» for someone who may have taught for twenty. So the field is not merely missing here; it is **wrong there**, and adding it to this hero means replacing that source, not adding a second one.
