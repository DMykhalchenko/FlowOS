# EventDetail — spec

| field | value |
|---|---|
| **Type** | `EventDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) · TRC-CALENDAR-001 |
| **Family** | **EventDetail** · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) — one detail per feed-item kind, one grammar (§6b) |
| **Vocabulary** | FeedItem (expanded) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2004, extracted from `EventDetailPage`); price row added #2245; description block added #2247; host class-conduct roster sheet added #2278 (replaces #2276/#2277's two dock-key stopgap — see Discrepancies) |

The **expanded view of one class (slot)** — the terminal drill-in of both Стрічка (`pages/me/feed`) and the Calendar (§5, #2245). Renders inside a `FlowMasterDetail` `Detail` slot (narrow → bottom-sheet, wide → side pane) **and** as the deep-link page `/me/event/{id}`. FOCUS = the teacher's name; the class is the sub-line (#1987). Booking actions live on the **contextual nav-dock**, not an inline button row (§6b).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `SlotId` | `Guid` | — | **EditorRequired.** The slot to load. Re-loads only when it actually changes (one instance is reused across feed selections). |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Закрити» key. The page navigates away; a host clears its selection. |
| `OnBookingChanged` | `EventCallback` | no-op | Raised after a booking/waitlist/cancel mutates server state, so the host (feed drum / calendar) re-fetches availability. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState` (`Enter()` on load/state-change, `Exit()` on dispose).

## Content (loaded state)

- **Hero** — studio name (+ «Стежити» studio-follow toggle, + host «Редагувати» link when the actor hosts this tenant); **teacher's name as the title**; `class · discipline` sub-line (+ «Стежити» teacher-follow, hidden on your own class). No named teacher → the class title is the focus.
- **Rows** — date + time range (`schedule` icon); hall (`room` icon, omitted when none).
- **Price** *(#2245)* — a `payment`-icon row: `Money.FromKopecks(PriceKopecks).ToDisplay()` (e.g. «250.00 UAH») when a price is set; «Безкоштовно» when the price is `0`; **row omitted** when the slot has no price (`null`).
- **Description** *(#2247)* — a plain body-copy paragraph (`.ev-desc`, not an icon row — a longer blurb, not a line-fact) rendered below the info rows and above the capacity meter, from `ScheduleSlot.Description`. **Omitted entirely** when the slot has no description (`null`/empty). Line breaks in the source text are preserved (`white-space: pre-line`); no markdown/rich-text.
- **Capacity** — «Вільно N з M» / «Немає вільних місць» + a bucketed progress meter (CSS class, not inline `style` — CSP §602).
- **Booked banner** — «Ви записані» when the actor already holds a confirmed booking.
- **Booking step** and **Cancel step** (#2494) — **not sheets.** The pay-timing choice (з абонемента / оплатити зараз / оплатити після) and the cancel reason + notify-teacher toggle are **inputs**, so they render as a **step in this component's own body**, and the **dock confirms** («Назад» leaves without acting). They used to be nested `.ev-scrim`/`.ev-sheet` surfaces — a sheet inside a sheet — which `FlowMasterDetail`'s detail pane (`position: fixed; z-index: 1`, a new stacking context) buried **under the nav-dock**: visible, dimmed, unreachable. Raising `z-index` would not have fixed it and portaling would have preserved the violation; the law now forbids a detail sheet opening a sheet (component-canon §6b), and moving the input into the body removes the third layer by construction. **Class-conduct sheet** *(#2278)* — the host roster confirm, see States below. All three are self-owned bottom-sheets over a scrim (never a fourth top-level component — this is EventDetail's own third sheet, the same pattern as booking/cancel).

## You cannot attend the thing you are running (#2523)

The dock offers **no booking key** — neither «Записатися» nor «Долучитись» — on a class the viewer **owns**: the **host of the class's tenant**, or its **instructor**. A practitioner taking a seat in their own class is nonsense as a commitment (you do not commit to attend the thing you are running) and it corrupts the class's capacity and attendance. Queueing for your own class is the same nonsense one step removed, so the waitlist key is withheld too.

The sheet **says why** — «Ви проводите це заняття» — rather than silently omitting the action. An unexplained missing key reads as a bug, and would send a practitioner hunting for one.

**The gate is OWNERSHIP, not "is a practitioner".** A teacher attending someone *else's* class is a student of that class and books it like anyone else.

Before this, the dock added «Записатися» to **any** viewer of a non-full slot, with no ownership check at all.

## States

`Loading` (hero + 2 row + capacity skeletons, `aria-busy`; the capacity placeholder was added in #2477 — `.ev-cap` is the one content block that's unconditional in every loaded state, so its prior absence from the skeleton was the single guaranteed-present source of a height jump/jerk on resolve) · `Error` («Не вдалося завантажити подію» + «Спробувати знову» retry) · `NotFound` («Подію не знайдено») · `Loaded`. The dock always carries «Закрити» (never a dead end); the state action appears only when `Loaded` (Записатися / Долучитись when full / Скасувати when booked), disabled while a request is in flight.

**Host «Провести заняття»** *(#2278)* — one additional dock key, host-of-this-tenant only (same `_canEdit` condition as the «Редагувати» hero link), hidden on a cancelled class. Opens the **class-conduct roster sheet**:

- **Not yet opened**: «Заняття ще не розпочато» + a «Розпочати заняття» button. Starting calls `IAttendanceAdminClient.OpenOccurrenceForSlotAsync`, which now pre-populates the roster (#2278) — a hired teacher distinct from the host, and every confirmed booking whose client already has a platform identity — as `Pending` parts before returning.
- **Open**: a roster list, one row per host/teacher/student part. Host is always shown as «Ви (організатор)», already `Present` (laid at `Open()`). Each `Pending` row (teacher or student) gets two actions — «Присутній» (`RecordStudentPresentAsync`/`RecordTeacherPresentAsync`) and «Не з'явився» (`RecordPartNotFulfilledAsync`, surfaces a friendly notice instead of failing silently inside the 15-minute no-show window per `AttendanceWindowPolicy.Default`). A confirmed booking whose client has **no** platform identity is not representable as a part yet (DEC-057's surrogate subject is undelivered) — its count is surfaced as a plain, non-actionable note below the list, never silently dropped. A «Завершити заняття» button seals via `SealOccurrenceForSlotAsync` — reuses #2277's friendly-notice pattern (`Не всі учасники підтверджені` for the pending-parts guard, etc.) instead of disabling the button client-side.
- **Sealed**: the same roster, read-only, with «Заняття завершено» in place of the seal button.

This replaces #2276/#2277's two dock-key stopgap outright (not a fourth surface beside it).

## Accessibility

Hero is an `<h1>`; capacity meter is `role="progressbar"` with `aria-valuenow/max`; sheets are `role="dialog"` with `aria-label`; the booked banner and notices are `role="status"`, errors `role="alert"`. Follow toggles expose `aria-pressed`.

## Composition

- **Composes:** `FlowIcon` (row icons), the nav-dock (`ShellDockState`/`FlowDock`), self-owned booking/cancel sheets.
- **Composed by:** `pages/me/feed` (drum item-open), `/calendar` + `/practitioner/calendar` (calendar drill-in, #2245), `EventDetailPage` (`/me/event/{id}` deep link).

## Discrepancies / backlog

- §6b once said detail actions are inline assist rows; reconciled to the shipped nav-dock model (#2004, ratified across calendar by #2245).
- **The class-conduct roster sheet (#2278) is still a functional-but-plain surface, not a fully art-directed one.** It gives `OpenActOccurrenceCommand`/`SealActOccurrenceCommand`/`RecordStudentPresentCommand`/`RecordTeacherPresentCommand`/`RecordPartNotFulfilledCommand` their first production callers and closes the roster pre-population gap flagged in #2093/#2276/#2277 (`ExpectPart` now has a real caller: `OpenOccurrenceForSlotAsync`). Deliberately out of scope: (1) a "which classes need check-in today" list surface across multiple slots — this sheet is per-slot only, reached from an already-open EventDetail; (2) walk-in / unlinked-client check-in (DEC-057's surrogate `TrustSubjectRef` isn't implemented — an unlinked confirmed booking shows only as a count, never a row); (3) any editorial/visual polish pass beyond reusing the existing `.ev-sheet`/`.ev-cancel-btn` primitives. A future pass may want a dedicated entry point independent of EventDetail (e.g. a host's daily agenda) — tracked as a new issue if/when that need surfaces, not implied by this one.
- **RESOLVED (#2477).** Owner report: "the sheet/pane jerks as it opens." Root cause was scoped to EventDetail's skeleton alone, not `FlowMasterDetail` — the detail slot's own box (`.fmd-detail`) is already non-reflowing (a fixed viewport-relative band on narrow, `align-items:stretch` on wide), so the jerk was the skeleton→content swap being visibly shorter than the real content, not the outer frame resizing. `.ev-cap` fixed above. The family's other three members (`StudentDetail`/`SpaceDetail`/`PaymentDetail`) were confirmed fetch-free — all data arrives via `[Parameter]` from the already-loaded feed row, no `OnInitializedAsync`/async gate, full content on the first render — so per the loading spec's 150ms rule they correctly have **no** loading state; a skeleton there would flash-then-vanish rather than fix anything.
