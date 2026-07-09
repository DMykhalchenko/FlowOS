# EventDetail — spec

| field | value |
|---|---|
| **Type** | `EventDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) · §6 (feed-item row law) · TRC-CALENDAR-001 |
| **Vocabulary** | FeedItem (expanded) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2004, extracted from `EventDetailPage`); price row added #2245; description block added #2247; host «Почати заняття» / «Завершити заняття» dock keys added #2276/#2277 (minimal stopgap — see Discrepancies) |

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
- **Booking sheet** — pay-timing choice (з абонемента / оплатити зараз / оплатити після); **Cancel sheet** — reason + notify-teacher toggle. Both are bottom-sheets over a scrim.

## States

`Loading` (hero + 2 row skeletons, `aria-busy`) · `Error` («Не вдалося завантажити подію» + «Спробувати знову» retry) · `NotFound` («Подію не знайдено») · `Loaded`. The dock always carries «Закрити» (never a dead end); the state action appears only when `Loaded` (Записатися / Долучитись when full / Скасувати when booked), disabled while a request is in flight.

**Host «Почати заняття» / «Завершити заняття»** *(#2276/#2277)* — two additional dock keys, host-of-this-tenant only (same `_canEdit` condition as the «Редагувати» hero link), hidden on a cancelled class, shown **together** regardless of occurrence state (EventDetail doesn't track it). «Почати заняття» opens the class's `ActOccurrence` (Attendance module) via `IAttendanceAdminClient.OpenOccurrenceForSlotAsync`; idempotent — tapping it again (or a race between two hosts) surfaces «Заняття вже розпочато», not an error. «Завершити заняття» seals it via `SealOccurrenceForSlotAsync` — «Заняття завершено» on success, and a friendly (never thrown) notice for every other case: «Заняття вже завершено», «Заняття ще не розпочато» (sealing before opening), «Не всі учасники підтверджені» (DEC-059's pending-parts guard). This is a **minimal stopgap**, not the final design — see Discrepancies.

## Accessibility

Hero is an `<h1>`; capacity meter is `role="progressbar"` with `aria-valuenow/max`; sheets are `role="dialog"` with `aria-label`; the booked banner and notices are `role="status"`, errors `role="alert"`. Follow toggles expose `aria-pressed`.

## Composition

- **Composes:** `FlowIcon` (row icons), the nav-dock (`ShellDockState`/`FlowDock`), self-owned booking/cancel sheets.
- **Composed by:** `pages/me/feed` (drum item-open), `/calendar` + `/practitioner/calendar` (calendar drill-in, #2245), `EventDetailPage` (`/me/event/{id}` deep link).

## Discrepancies / backlog

- §6b once said detail actions are inline assist rows; reconciled to the shipped nav-dock model (#2004, ratified across calendar by #2245).
- **«Почати заняття» / «Завершити заняття» (#2276/#2277) are a stopgap, not a designed surface.** They give `OpenActOccurrenceCommand`/`SealActOccurrenceCommand` their first production callers (previously none existed anywhere — #2093/#2276 finding), and the `OccurrenceTimeoutService` 24h fallback (DEC-059) is now built — but the real host-facing check-in/class-conduct UX (a day-of-class review, roster confirm with per-participant present/not-fulfilled, not just a blind seal) is un-designed and tracked separately as #2278; that work should replace these two dock keys, not add beside them. Roster pre-population (`ActOccurrence.ExpectPart`, populating one `Pending` part per booked student at Open time) also has no production caller yet — also #2278's job.
