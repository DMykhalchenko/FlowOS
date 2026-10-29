# SlotDetail — spec

| field | value |
|---|---|
| **Type** | `SlotDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SlotDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | `canvas/SlotPause.html`, `canvas/Detail.html`, `canvas/EventDesk.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2621); **the sheet grammar — labelled facts, one amount line, one badge row, status out of the hero — #6721 (spec + mockup first)**, see *Sheet grammar* below; **the per-session public-iCal-feed toggle key added in #5025** — «Прибрати з фіду»/«Додати у фід», a dock key like every other action on this sheet, so its states, gating and its one deliberate departure (it does not raise `OnChanged`, because that would close the sheet) are in [the family spec](../DetailSheet/spec.md)'s `SlotDetail` row; **the studio-admin unavailable badge added in #4471** — read-only status, not a dock key, so it is documented in [the family spec](../DetailSheet/spec.md)'s `SlotDetail` row rather than restated here; **body content — hero photo, teacher, hall, price — added in #5233**, aligning this sheet with `EventDetail`'s own content for the same class; see [the family spec](../DetailSheet/spec.md) → *Body content parity* for the fields, the fallback rules, and why Discipline was deliberately left out. **The price field renders through `PublicPriceDisplay.Format()`, not `Money.ToDisplay()` (#5803)** — same formatter `EventDetail`'s own price row uses, because this sheet shows the same class's price a visitor also sees on the public card and booking page (family spec → *Body content parity* → *Price*). The same PR fixed a pre-existing `.spd-`/`SpaceDetail` class-prefix collision (own row, [family spec](../DetailSheet/spec.md) → *Discrepancies*) — this sheet's classes are `.sld-*` |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## Sheet grammar (#6721)

Obeys [the sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) — stated once in the family spec; only this sheet's rows are recorded here. **Mockup:** `./mockup.html` (draft · open · past · cancelled · unavailable, light and dark, 390px).

**Hero.** `ctx` = the sheet's kind («Заняття»), title = the class title, sub = the date. **The status no longer lives in `ctx`:** `StatusLabel` (a parameter the feed resolves — «Чернетка» / «Запис відкрито» / «Скасовано») becomes the record-state badge.

| Order | Row | Label | Value | Absent when |
|---|---|---|---|---|
| 1 | fact | Час | `HH:mm–HH:mm` | never |
| 2 | fact | Викладач | instructor display name | no named instructor |
| 3 | fact | Зал | hall name | venue-less / no hall |
| 4 | fact | Місць | `Slot.Capacity` | never |
| 5 | amount line | Вартість | `PublicPriceDisplay.Format` / «Безкоштовно» | `PriceKopecks` null |
| 6 | badge row | — | see below | no badge applies |

**Badge row, in order:** *time-state* («Заняття триває» / «Заняття вже відбулося» — new on this sheet, the same two strings as `EventDetail`; it is the same fact about the same class) · *record state* (`StatusLabel`: Draft → neutral `--sumi-2`, BookingOpen → `--take-ink`, Cancelled → terminal) · *«Недоступний»* (#4471, the instructor's calendar conflict, `--ouchre-ink`). **Terminal:** a cancelled slot keeps «Скасовано» at full ink and greys the rest; an ended, not-cancelled slot keeps «Заняття вже відбулося» at full ink and greys the rest. If both hold, «Скасовано» wins — a cancelled class's end is not news.

**What changes in the markup.** The `sld-row-ic` icon column goes from the five fact rows (they take labels); `sld-hero-ctx` stops printing `StatusLabel`; the standalone `.sld-badge`/`.sld-rows` block for «Недоступний» is replaced by the single badge row. The hairlines and the reason input below are untouched. **Nothing changes on the dock.**

**Not added:** the hero photo, the fill indicator, the trial/discount badge and the viewer's standing — those are a *student's* facts about a class and belong to `EventDetail` (family spec → *Body content parity*). This sheet is the host's view.

## EventDetail layout (#6743, owner review 2026-10-01: «деталь использует старый лейаут»)

The sheet keeps its own component, its own dock and its own data — it is still the **host's** lens — but its body now uses [`EventDetail`](../EventDetail/spec.md)'s layout, replacing the hero-photo band + «ЗАНЯТТЯ» kind line + title + date + fact-row table above. **Supersedes the *Hero* paragraph and rows 1–4 of the table in *Sheet grammar*; rows 5–6 (amount line, badge row) and the badge rules are unchanged.**

1. **Teacher row** (only when the slot has a named instructor — `SlotHostDetailDto.InstructorDisplayName`): a 44px face (`FlowAvatar`: the teacher's photo from the host DTO's `TeacherAvatarRef` (`/media/{ref}`, #9115), the name's initial without one) and the name as the sheet's `<h1>`, with the caption «Викладач» under it. No studio row: this sheet is the studio's own.
2. **Place block**: an **88px thumbnail** (`HeroImageUrl` = cover ?? hall photo) beside a column of **labelled rows**, value at the right edge — **«Початок»** (date, then **the time flush right** — no weekday name), **«Тривалість»** («1,5 год (90 хв)»), **«Зал»** (only with a hall), **«Місць»** (`Slot.Capacity`; there is no fill indicator — the host DTO carries no booked count). The **class title** heads the column (unlabelled; an `<h1>` when there is no teacher row). **No image → nothing is drawn** and the column takes the full width; the grey empty tile is retired, as on `EventDetail` (#6611).
3. A hairline, then the **price group**: «Вартість» at the left, the amount right-aligned on the same line (20px); then the **badge row** (time-state · record state · «Недоступний»), right-aligned, outlined, never filled. The hairline is drawn only when the group has something to show. The time-state «Заняття вже відбулося» is **ochre** (`--ouchre-ink`), as on `EventDetail` (#6743).

Removed from the markup: `sld-hero-ctx` («Заняття»), `sld-hero-sub` (the date line), the `sld-fact` rows and the `sld-hero-photo` band. **Nothing changes on the dock or in the reason step.**

## An individual session (#6767, TRC-INDIVIDUAL-001)

The «Місць» row of the place block is a **capacity**; an `Individual` slot has one seat, so the row says nothing. When `Slot.EventType == "Individual"` it becomes **«Учасник»**, and its value is **the participant's name** when the seat is held, else **«Вільно»**. The host sheet already sees the sign-up list (it is the host's own tenant), so the name is read through `ISignUpListClient` — the same gate and the same read `EventDetail` uses, loaded **only** for an individual slot so a group class pays no extra query. A failed or refused read leaves «Вільно» **off** (an unknown is not a free seat): the value is omitted and the row shows «—». Nothing else changes — **not the dock, not the badge row.**

**Mockup:** `./mockup.html` → *Individual (host)*.

## «Скасувати» is a step of this sheet (D41-F6a, #7752)

The dock key «Скасувати» (`Role = confirm-opener`, an ordinary key — it only opens the step) replaces the body with [`FlowConfirmStep`](../FlowConfirmStep/spec.md): the question «Скасувати заняття?», the class and its time and hall, the consequences in words (active bookings are cancelled and the people booked are notified; for paid bookings it is recorded that the money is owed back — read from `CancelBookingsOnClassCancelledHandler`, `BookingParticipantCancellationNotificationHandler` and `PaymentRefundOwedOnBookingCancellationHandler`, #7752), and the reason as the required step. The dock becomes «Назад» · **«Скасувати заняття»** (Danger, unavailable until a reason is written, the hint says why). The focus enters on the reason field; «Назад» and Esc return to the body with the focus on «Скасувати»; after success the sheet closes, «Заняття скасовано» is announced, and the focus goes to the row (now «Скасовано»). This is the first place on the component; the other twelve move in their own page PRs (D44-R3).

## The dock (#8251) — three keys, nothing behind «Ще»

**Supersedes** every «nothing changes on the dock» above: those lines were true of the PR they sit in, and the dock is now this section's.

**Board:** `SlotPause`, `TabletSlot` (phone and tablet: «Назад · Пауза · Змінити»), `PauseSheet` (the pause step), `NavDesk` / `EventDesk` (desktop). The dock holds `DockContext.MaxKeys` = 3; `DockKeyLimit.Cap` and `DockMoreSheet` are gone from this sheet.

| State of the class | Dock | Where it comes from |
|---|---|---|
| open, **running** (started, not ended) | Назад · **Пауза** · Змінити | `SlotPause`, `TabletSlot` — drawn |
| **paused**, not ended | Назад · **Відновити** · Змінити | «Відновити» where «Пауза» was — **нет доски** (the boards show the row «Пауза · продовжимо о …» but no sheet of a paused class) |
| open, not started | Назад · Прибрати з фіду / Додати у фід · Скасувати | the keys the sheet already had; three, so nothing gives way — **нет доски** |
| open, ended | Назад · Прибрати з фіду / Додати у фід | as above |
| **draft** | Назад · Відкрити запис · Скасувати | the feed toggle gives way (it was the fourth); it is there from the moment the class is open — **нет доски** |
| cancelled | Назад | — |

What no longer has a key, and why that is a decision and not an omission: **«Скасувати» on a running class** — `ScheduleSlot.Cancel` refuses a started class (`schedule.slot_already_started`), so it was never offered there; **the feed toggle on a draft, a running or a paused class** — the iCal feed reads only an upcoming `BookingOpen` class, and the toggle is reachable on every class before it starts; **«Змінити» on an upcoming class** — the boards draw it only on a running one, and a fourth key would put «Ще» back. Desktop's fourth key «Відмітити всіх» (`NavDesk`) is attendance, not this sheet's: not built here.

**«Змінити»** navigates to the edit wizard (`/admin/schedule/{id}/edit`, D13-W4, `EditOverview`) exactly like `EventDetail`'s; the page refuses a move of a started class (`UpdateTimeRange`) and lets the rest of it be corrected.

### «Пауза» is a step of this sheet (PauseSheet, DEC-192 F2)

The key only OPENS the step (no nested sheet, D41-V3): the body is replaced by the title «Пауза», the lead «<клас> · <зал>. Причину вказувати не треба.», «Продовжимо о» with four chips, the time field «Інший час», and «Так це виглядатиме в розкладі» — the row with the class, «Пауза · продовжимо о 12:40 · <зал>», «пауза» and «N записані». The dock becomes **«Назад · Призупинити»**.

- **The chips** are the next four ten-minute marks of the studio's clock that are at least five minutes ahead; the **second** is checked on entry (the board's `✓ 12:40`). The board shows one sample, not a rule; this is the rule the sample fits. The options are fixed when the step opens.
- **«Інший час»** is `FlowTimeField` (no picker of our own): a time of today in the studio's clock. Choosing a chip clears it; choosing a time unchecks the chips.
- **«Призупинити»** is unavailable until the promised moment is ahead of now (the domain refuses one that is not); a refusal of the domain is said on the step and the step stays. On success `IScheduleAdminClient.PauseSlotAsync` → `PauseSlotHandler`, «Заняття призупинено» is announced and `OnChanged` closes the sheet (the row now reads «Пауза»). **«Відновити»** calls `ResumeSlotAsync` → `ResumeSlotHandler` without a step.
- **The booked count** in the preview is read through `GetAvailabilityAsync`; when it cannot be read it is left out rather than shown as nobody.
- **Not built, and the sheet does not say otherwise:** the board's lead also says «Шість записаних отримають сповіщення». `ClassPaused` has no consumer yet (DEC-182: telling the booked is not built), so that sentence is not shown — the lead promises only what happens.
