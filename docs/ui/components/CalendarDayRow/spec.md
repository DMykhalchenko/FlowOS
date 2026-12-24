# CalendarDayRow — spec

| field | value |
|---|---|
| **Type** | `CalendarDayRow` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CalendarDayRow.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 — the **light interactive sibling** of `FlowFeedItem` (`FlowCard`), alongside `ProfileEventRow` |
| **Vocabulary** | FeedItem (calendar day-panel variant) |
| **Board** | `canvas/Calendar.html`, `canvas/CalendarMonth.html`, `canvas/DeskCalWeek.html`, `canvas/DeskCalMonth.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | owner report (team chat, 2026-09-28, screenshot of `/calendar`'s day-detail panel) |
| **Status** | spec-done (owner-ratified via #6495's clarifying questions, 2026-09-29) |

The **Month-mode calendar day-panel's own row** — a deliberately trimmed relative of [`FlowFeedItem`](../FlowFeedItem/spec.md) (`FlowCard`), scoped to `FlowCalendar`'s Month-mode day-panel (`docs/ui/pages/calendar/spec.md`). Owner ask (team chat, 2026-09-28): "для такого контейнера лучше показывати тільки Фото + Ім'я викладача, другорядно зал і дисципліна і час у форматі 00:00" — trim the row to photo + teacher name primary, hall + discipline secondary, plain `HH:mm` time.

**Why a separate component, not a `FlowCard` variant** (same reasoning `ProfileEventRow/spec.md` already recorded, 2026-07-07): forcing this trimmed weight into `FlowCard` forks its one-`--accent` tuning-fork sizing law with conditional branches. `CalendarDayRow` shares the row-law primitives (`FlowAvatar`, washi tokens, hairline-bottom composition) but is its own thin, purpose-built row.

**Why not `ProfileEventRow`:** that component is deliberately *static* — "a record, not a next-move." This row is the calendar's entire drill-in mechanism: selecting it is what opens `EventDetail`. It needs an `OnOpen` callback, not `ProfileEventRow`'s `Href` navigation.

**Why not Week-mode too (#6495, owner-confirmed):** Week-mode's list (`.fcal-week-item`) is architecturally a mini feed drum — multi-day, scroll-driven depth ladder (`fcal-depth`, component-canon §6a-floor), its own «зараз» marker (`data-fcal-week-now`) — doing the Стрічка feed's job at calendar scope. This row targets the Month day-panel's single-day, bounded list only; Week-mode keeps `FlowCard` unchanged. See `pages/calendar/spec.md` → *Parity* for the scope note.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Element` | `string?` | — | Discipline element driving `FlowAvatar`'s aura tint. Absent/unrecognized → a stable hash of `Title`+`Detail` picks one of the five elements, mirroring `FlowCard.DeriveElement` — every real `IEventFeedItem` the calendar renders (`BookingFeedItem`, `SlotFeedItem`, `ScheduleSlotFeedItem`) carries no `AccentElement`, so an "absent → neutral" default (`ProfileEventRow`'s rule) would grey out every production row |
| `HasDiscipline` | `bool` | `true` | `false` for an entry that is not about a discipline (#6598): no stand-in element is derived, so the avatar carries no aura. Fed from `IEventFeedItem.HasDiscipline`; same rule as `FlowCard`. |
| `Initial` | `string` | `"?"` | Avatar glyph fallback |
| `AvatarRef` | `string?` | — | Instructor photo; else `Initial` |
| `Eyebrow` | `string?` | `null` | Studio name, shown only when the caller decides the day's rows are NOT all the same studio (`FeedEyebrowPolicy.IsConstant`, mirroring `FlowCard`'s `HideEyebrow` #5948 — decided by the host over the day's loaded set, never per row) |
| `Title` | `string` | — *(EditorRequired)* | Essence — instructor name (falls back to the class title when no instructor is named, matching `FlowCard`'s own rule) |
| `Detail` | `string?` | — | `hall · discipline` — replaces `FlowCard`'s practice-name detail line for this row only (owner-confirmed #6495: the class/practice name is dropped) |
| `Time` | `string` | — | Plain `HH:mm`, always shown when the item has a time |
| `TypeLabel` | `string?` | `null` | **#6767.** The session's type word, set to «Індивідуальне» for an `IEventFeedItem.IsIndividual` row and `null` otherwise. Drawn under the time (`cdr-type`, 11px, `--sumi`) — a plain word, the row's only type mark. A group class carries none: the absence of the word is the default, as on `FlowCard` |
| `Source` | `CalendarEventSource` | `Own` | **#6962 / #7226.** Which source the event belongs to; picks the chip's word and tint («Викладач» on `--sakura`, «Студія» on `--wave`). `Own` draws no chip. **22m:** the chip is ONE dashed chip «стежу» (`--sumi-2` text on a 1px dashed outline) for a followed teacher and a followed space alike; a row whose item carries `CalendarRole.Following` always draws it, `ShowSource` or not. |
| `ShowSource` | `bool` | `false` | **#6962 / #7226.** Draw the source chip (`CalendarSourceMark`) as the FIRST item of `cdr-side` — the row's top-right corner, above the time. Set only by a host that runs a source filter (the student's calendar); a creator's calendar passes `false`, so it never has a chip. |
| `OnOpen` | `EventCallback` | — | Selecting the row — same contract as `FlowCard.OnOpen`; the host still opens `EventDetail` via `FlowMasterDetail`, unchanged |

Owner-confirmed exclusions (2026-09-29, via #6495's clarifying questions — none of these render on this row):

- **No relative-day label** (`fc-rwhen`) — the day is already named once, in the day-panel's own header (`.fcal-panel-date`); a per-row relative-day label is pure repetition.
- **No «Заброньовано» label** (`fc-booked-label`, #5943) — still dropped from this row; the booked-vs-followed distinction is carried by the **source chip** instead («Викладач» / «Студія» on a followed row, none on an own row — #6962, reshaped by #7226), and `EventDetail`'s booking-state block stays the authority.
- **No capacity dots**, **no past-mark**, **no payment mark**, **no lifecycle/occurrence-status indicator** — the owner's follow-up ask for a lifecycle indicator (открыто/происходит/ждет закрытия/закрито, built on `Attendance.OccurrenceStatus`) needs new cross-cutting data plumbing `IEventFeedItem` does not carry today (no `TenantId`/`SlotId` on the 29-implementer shared feed-item contract) and is **split out as a follow-up** rather than silently expanded into this task (per #6495's own "split out if implementation shows it doesn't fit here" note).

## Composition & law

- Composes `FlowAvatar` at **36px** (`ProfileEventRow`'s weight), circular, discipline-tinted aura.
- **No** `fcal-depth` scroll-timeline ladder, **no** «зараз» focus, **no** capacity dots — dropping the ladder sidesteps §6a-ink's "inside a ladder, neutral text is `--sumi` only" constraint entirely, which the new secondary line does not need. The day-panel lists one day's classes (bounded, short) — the same shape `ProfileEventRow`'s retrospective lists are, not the continuous multi-day barrel Week-mode is.
- **The row owns its side gutter: `padding: 12px var(--space-4)` (16px), the same inset as the panel header (`.fcal-panel-hdr`) and the assist row (`AssistRow`, 14px 16px) it sits between (#6605).** It was `12px 4px`, copied from the mockup, whose `.shell` supplied the other 12px — the live day-panel has no such wrapper, so on a phone the avatar and the time sat 4px from the sheet edge while the title above them sat 16px in. The mockup now takes the gutter from the row, not from its frame, so it can no longer hide the difference.
- Row law: avatar · body (`Eyebrow` when shown · `Title` essence · `Detail` secondary) · trailing (`Time`), hairline bottom border only — no card fill/frame/shadow, matching `ProfileEventRow`'s composition.
- Colour is never the only signal (§9).
- **Every text line is one line (#7226).** The eyebrow (studio name), the title and the detail each truncate with an ellipsis (`white-space: nowrap; overflow: hidden; text-overflow: ellipsis`). The eyebrow alone lacked it, so a long studio name wrapped and broke the row height (owner report, 2026-10-09).

## The D13 class row (spec-first #8120, built by #8121)

The calendar's day list carries the same **class row** as the feed (`FlowFeedItem` → *The class row — D13*): one line `time · title · teacher short · format mark · state`, up to two marks, one state, an alert line only when an action is needed. `CalendarDayRow` becomes a thin host of that row, and what is below describes the shipped row, which stays while `Release.Feed.ClassRow` is off. **What the calendar keeps of its own** — two decisions, neither on a board: **Decision: the source chip («Викладач» / «Студія», #6962/#7226) stays in the row's top-right corner, above the state** — source: #6962/#7226, the chip is the calendar's only way to tell a followed class from its own, and D13 does not remove the source filter; **Decision: «Індивідуальне» (#6767) is drawn as a plain word after the teacher short** — source: #6767 (the type is a word, not a meter), the state slot belongs to the one state of D13-R3. The studio eyebrow is dropped with the avatar (the day-panel header names the day, the sheet names the studio) — an open point for a calendar that mixes studios (see FlowFeedItem → *Open points*). Week mode keeps `FlowCard` until the week grid takes the row (S-later); nothing here changes that.

**Built (#8135, S1c).** `CalendarDayRow` takes the item (`Item`) and, when the item is a timed class, draws `FlowClassRow` instead of its own markup: `FlowClassRow` gained a `Chip` (the source chip, in a column above the state; the row's accessible name carries the chip's word, since a button's children are not read) and a `TypeWord` («Індивідуальне», a plain word after the teacher). The studio follows the teacher only when the host passes an eyebrow, i.e. on a day that mixes studios. An item that is not a timed class, or a row built without an item, keeps the shipped markup. What the calendar's own items can say today is what they carry: the state slot is empty for them until the calendar's projections fill capacity, status and format the way the feed's do (#8134). The alert lines are the feed's (action items) and are not read here.

**The phone list by the boards (#8258).** Below 768 px, the by-day list of the month's picked day and of the week is the one-line class row of the boards `Calendar` / `CalendarMonth` — `time (17/600) · name (15/600) · state (14/600)`, a 52 px time column, a 12 px gap, 6 px above and below, no avatar, no chevron, no rule under it (owner 22.10: rows are separated by spacing alone). `FlowCalendar` passes `PhoneBoard` for those two lists, and a timed class is then drawn by `FlowClassRow` whatever `Release.Feed.ClassRow` says: the boards draw no other row. Everything else — the desktop day panel, an item that is not a timed class — keeps the rule above. The week list on the phone is therefore no longer `FlowCard`; from 768 the week is the time grid and is unchanged.

## States

`default` only. The day-panel owns loading (`FlowCalendar`'s skeleton). An empty day renders no row and no note — `Calendar.DayEmpty` is deleted (#7226).

## Discrepancies / backlog

- **Lifecycle status indicator (owner follow-up, 2026-09-28) is split out, not silently dropped.** The owner asked for a 4-label indicator (відкрито/відбувається/очікує закриття/закрито) built on `Attendance.OccurrenceStatus` + the slot's pre-occurrence clock state (mirroring `EventDetail`'s own time-state line). This needs: (a) a `TenantId`/`SlotId` reachable from the calendar's `IEventFeedItem` items (not present on the shared 29-implementer feed-item contract today), (b) a batched-per-tenant call to `IAttendanceAdminClient.GetOccurrenceStatusesForSlotsAsync`, and (c) an owner ruling on where `OccurrenceStatus.Abandoned` maps in a 4-label set. File as a separate task against this component once the data plumbing is scoped.

## Related

- [`FlowFeedItem`](../FlowFeedItem/spec.md) (`FlowCard`) — the live-feed sibling this row is deliberately lighter than; Week-mode's calendar list still uses it.
- `ProfileEventRow` (deleted, D52-E14) — the other §6 light sibling; this row differs from it by needing `OnOpen` instead of `Href` (it is the calendar's drill-in, not a static record).
- Pages: `pages/calendar`.

**The mixed week (#10655, board `CalendarWeekMixed`, behind `Release.Calendar.QuietRequest`).** In the student's phone week the row tells the person's role by a dot before the time (teaching green, own space dark, attending hollow, none — an empty slot) and a followed teacher or space by ♡ after the title, instead of the chip; «поруч» stays a grey word. The month's day list keeps the chip (boards `CalendarMonthFollow`, `DeskCalMonthFollow`). A booked class of a followed teacher carries no ♡: the item does not say it is followed.
