# NeedsActionBlock — spec

| field | value |
|---|---|
| **Type** | `NeedsActionBlock` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/NeedsActionBlock.razor` (the web: which rows, what a press does); `NeedsActionList` and `NeedsActionRow` in `src/Web/FlowOS.Web.UI/Components/Shared/` (the frame and one row, drawn by the web and the app); `NeedsActionRows` in `src/Web/FlowOS.Web/Notifications/ActionItems/` (the words of a row) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) — *D14 (DEC-208) the action row* · [`../../page-canon.md`](../../page-canon.md) §5 — «Актуальне» (DEC-209) |
| **Decisions** | D13-N2 · D14-G1…G4 · D14-H1, H4, H5, H6, H10, H11 (DEC-203, DEC-208, DEC-209) |
| **Mockup** | the canvas boards, not a parallel file: `../../redesign/canvas/Actual.html` (W2-01), `ActualDone.html` (W2-05), `ActualOnline.html` (W5-01) |
| **Status** | spec-done (slice 1 of #7311) |

«Потребує дії · N» — the block at the top of «Актуальне», above the feed of all roles. It is not a ring cell of its own.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Rows` | `IReadOnlyList<ActionItemRow>` | the open items visible now, each with the name of its class; the order is the query's (deadline, then the start of the class, then creation — no special case for any type) |
| `OnOpen` | `EventCallback<ActionItemRow>` | a row was pressed; the page decides where the action opens |
| `ProfileRows` | `IReadOnlyList<ProfileReminder>` | the roles whose profile is not complete and whose reminder the person has not hidden (D52-P11); empty by default |
| `Quiet` | `bool` | with nothing open the block is not drawn at all: another section has the top of the screen («Наступне заняття», board `ActualNext`, D52-X108); with a row to show it draws as usual; false by default |

`FeedPage` reads the rows through `IActionItemsClient` (a fresh DI scope per call, ADR-0014) and re-reads on the `InboxChanged` / `ConversationMessage` live signals; the block is not rendered until the first read answers, so the empty row never flashes before the rows arrive.

## Row (D14-G1, G2)

**One row is one action.** A 36px outlined type disc · the time · the class name · a tinted pill with the short verb on the right. **No second line.**

- The disc is terracotta (`--ouchre-ink`) when the item has a deadline within a day, green (`--take-ink`) for an offer (`TakeSeat`), neutral otherwise (D14-G1).
- The time is the start of the class, otherwise the deadline; today is the bare time (`08:00`), another day carries its weekday (`пт 10:00`).
- The pill is `--take-lo` + a 1px `--take` border (D13-L6). The verb follows the type and who holds it: `MarkAttendance` «Відмітити», `RefundOwed` «Повернути», `TakeSeat` «Взяти місце», `PaymentAwaiting` «Оплата», `HallRentalRequest` «Підтвердити», `JoinOnline` «Приєднатися» (the student) / «Відкрити» (a space's holder, D17-O2), `ClassPlace` «Вказати адресу» (below).
- A `RefundOwed` row opens the payments cell's refund sheet (board `RefundSheet`, «Повернути кошти?») from the row itself, on «Актуальне» and «Події» alike — the item names a payment, not a class, and a refund owed after a cancelled class must not open that class (#10301). Once the payment no longer owes a refund the sheet draws nothing and the row is taken off.
- An `OverSettled` row (#10937 H6, board `ActualHostOverpaid`) is an order the studio settled twice: the ₴ disc in terracotta, the time and name of the class (or what the order was for when it is not a class), the caption «Ім'я · переплата 300 ₴», the pill «Записати», and no deadline — the money waits. It opens `CreditDetail` («Записати повернення») as a sheet over the page; the item is addressed to the space, opened by the settlement that tips the order below zero (once per order, like the `payment.host_over_settled` notification) and closed by the refund that brings the order's balance back to zero — a refund of only part of the excess leaves it open. An order that no longer holds an excess when the row is read keeps its verb and shows no caption.
- Money of a practitioner payee (a class of their own in a rented hall, #11704, D52-X47, board `ActualTeacherMoney`): the `PaymentAwaiting`, `RefundOwed`, `OverSettled` and `MergeDoublePaid` rows are the practitioner's, with the same rows, keys and sheets as a host's; the space gets none of them (INV-PAY-040). The letters go to the practitioner too, and a sweep removes the space's rows opened before that, open and closed. «Нагадати», «Прийняти оплату» and «Прибрати» of the unpaid row act as the payee: the reminder is refused to anyone else, and «Прийняти оплату» opens the class sheet at that booking's pay step whether or not the release flag draws the class as the owner's own, and the step names the payer. From «Події» the same key goes there through `/me/feed?event={slot}&pay={booking}`, for a host too.
- A `MergeDoublePaid` row (#7486 layer 8d, boards `MergeDoublePay` / `DeskMergeDoublePay`) is a booking a client merge left paid twice: the ₴ disc in terracotta, the class, the caption «Ім'я · оплачено двічі 350 ₴», the default pill «Відкрити». It opens `CreditDetail` in its merge variant (the two payments, «Повернути одну» / «Залишити як переплату») as a sheet; the item is addressed to the space, raised by the move of a payment onto the kept booking's order, closed by either key, or by the refund that brings the order's balance back to zero. «Повернути одну» closes it at once, and the one `RefundOwed` row that follows carries the caption **«з дубля · після об'єднання»** (the quiet second line of the row, from `ActionItemRow.Note`) — two open rows about the same money are never shown.
- A `TeacherSeekRequest` row (#12156, #12375, board `SpaceSeekTeacherSheet`) is a space looking for a teacher: an amber ring with a magnifier, the discipline in the place of the time and «Простір <назва> шукає» in the place of the name, on the phone too, the pill «Переглянути». A long discipline is cut at 60 % of the text column (not drawn on the board). The ring and glyph are this block's only; «Події» keeps the shared presentation.
- A row whose subject is a class is a `<button>`; its hit height is 56px. A row with no class to open is the same layout as a static `<div>` (no hover, no press, no button role) until slice 2 gives it a sheet — it states the action without offering a control that does nothing.

## States

| State | Shape |
|---|---|
| rows | the title «Потребує дії» with the count N right-aligned (12, muted; board `ActualStudent`, #10117) over the rows |
| nothing open | **one row** «✓ Усі важливі справи зроблено» (D14-H4); the feed stays below |
| loading | nothing renders (no skeleton, no empty row) until the first read answers |
| read failed | the block is left out and the failure is logged; the feed is not affected |

## Rules it carries

- **No counter on the dock key «Актуальне» (D14-H10).** The number is in this title; the unread counter is on «Вхідні».
- **«Відмітити» is not visible before the class ends (D14-H11) and needs no case here:** the item is created at `ActOccurrenceOpened` with `VisibleFrom = ExpectedEndAt` and the query returns only `VisibleFrom ≤ now`. Marking from the slot sheet earlier closes it first; the next read no longer returns it.
- The spaces read are every space the person owns or administers, taken from the account (`ISpaceAuthority.GetSpacesOfAsync`), not from the claim of the role they are acting in. The class names are read in one batch per module (Scheduling for the slot, Attendance for the occurrence's slot) and never one per row.
- A student with one role sees the same block (D14-H5); the role caption in the feed rows below is a separate piece (slice 2).

## The student's own unpaid booking (#8215 — owner 2026-10-21, registry item 13)

A student's own booking that still awaits payment is a row of the block — «₴ · вт 10:00 · Mat Pilates» with the **sum in the pill** («350 ₴», board `ActualStudent`; the pill of every other row is its short verb) — and the block says «Потребує дії · N» for it instead of «✓ Усі важливі справи зроблено» while the class below asks to be paid. The student has **no stored action item** for it (the payment item is the space's, D24-Q9a: a reminder to the student is a notification): the row is a **projection of the booking the feed already read** (`ActionItemRow.Pill`), there while the booking is unpaid and a class still to come, gone the moment it is paid — nothing to close. It opens the class (the pay step), as any row with a class does. Only while `Release.Feed.ClassRow` is on, like the line under the class.

## Opening a row (D14-G3, H6)

A row whose subject leads to a class opens that class's detail in the existing sheet — from 768px that is the master-detail panel on the right, with the list left visible. What leads to a class: a `Slot` (the class itself), an `Occurrence`, a `Booking` («Оплата очікується»), and a `Payment` whose order was paid for a booking («Повернути» — the order's current subject, the booking it covers now). **A row whose subject leads to no class** has no class name. A refund owed on such a payment (a membership, a gift, a shop order) says **who is owed and how much** on one line — «Леся К.  350 ₴», board `ActualTeacherMoney` (#11758): the payer when the studio knows one, otherwise what the money was for, and the figure the payments cell shows; a long name is cut, the figure never is. It opens the refund sheet like any refund row. **A rental request** names a hall, not a class: the hall's name is its title and the row is not a control until it gets its own sheet.

The names are read in one batch per module, never one per row (Scheduling: slot titles and hall names; Attendance: an occurrence's slot; Booking: a booking's slot; Payments: an order's current subject; Leasing: a request's hall). Each is a narrow cross-tenant read of ids that come from the person's own action items.

## Accessibility

`<section aria-labelledby>`, the title (or the empty row) is the label; every openable row is a native button with a visible `:focus-visible` ring; the hover state is inside `@media (hover: hover)` and the touch press is `:active` (component-canon §1a). The disc is decorative (`aria-hidden`); the verb is text, so a status is never colour alone.

## Composition

**Composes:** `NeedsActionList`, `NeedsActionRow`, `FlowIcon`. **Composed by:** `FeedPage`, on the «Актуальне» cell only.

## In the app (net11 3.9f, #13856 — boards `ActualStudent`, `ActualDone`, `ActualNext`)

`UpcomingBookings` draws the same frame and rows above the classes, from `GET /api/me/actions`: the same rows, order and words, composed by the server in the language of the app.

- **The rows of a device stay on the web.** «Сповіщення на цьому пристрої» and «Розклад без інтернету» are about a browser, so the API never answers them.
- **Where a press leads.** A class the person comes to (their unpaid booking, a kept place, a match of their request, a changed leader) opens in the app, and so does «Як пройшло?» (#13864). Every other row opens its page of the web: a class they lead or join online its own page, a row with a sheet «Актуальне», which has it. The list is read again on the return, and the actions alone every time the app comes to the front.
- **«✓ Усі важливі справи зроблено»** stands over classes only (`ActualDone`). It is not said beside «Наступне заняття», nor with no classes at all, where the phrase of `ActualEmpty` says it; a row that waits takes the place of that phrase.
- **A failed read** of the actions leaves the classes in place and the block as the last read left it, or out.

## A teacher's request to hold a class (#7431 S6d — board `HostingRequest`, D21-K1, DEC-373)

The studio's «Потребує дії» carries a row «<час> <назва заняття> · Підтвердити» for each Pending request addressed to it (the item of type `SlotHostingRequest`). Unlike a hall-rental row it **is a control**: it opens the sheet **«<ім'я викладача> хоче провести заняття у вас»** — when, the class, the seats, the hall the studio would give with its state («вільний» / «зайнятий»; an online class has none) and «Розрахунок · за правилами студії» — with the dock **«Назад · Відхилити · Підтвердити»**. The hall is the studio's to assign (owner 2026-10-20): the first hall that fits the seats and is free is offered; with none free «Підтвердити» waits, with none that fits the sheet says so. Answering takes the row off the list at once (the item closes through the outbox a moment later and the live signal reads the list again). A request already answered, withdrawn or expired reads «цей запит уже не доступний» with «Назад» only. Only the account that owns or administers the studio can open or answer it.

**нет доски:** the choice of a hall when several fit (the board draws one hall), a reason on «Відхилити» (the board has none; the domain keeps «declined»), and the panel on the right from 768 (D14-H6) — the sheet is used at every width for now.

## «Додайте адресу заняття» (#8950, INV-SCH-020 — boards `ActualClassPlace`, `ActionClassPlace`, `DeskActionClassPlace`, ratified in PR #8976)

An in-person class with no studio that predates the rule has no place, and its owner holds a row «<час> <назва заняття> · Вказати адресу» (the item of type `ClassPlace`, addressed to the practitioner). The disc is the **place mark** (`location-pin`, a sixth circle of the D17-L2 dictionary — the owner's decision, PR #8976) and is drawn **urgent** (terracotta) whatever the deadline, as the board draws it. The row **is a control**: it opens the detail [`ClassPlaceDetail`](../ClassPlaceDetail/spec.md), not the class. The item exists only while `Release.Scheduling.ClassPlaceItem` is on; it lapses at the end of the class and closes when the place is set or the class is cancelled.

## The offline snapshot offer — a row of THIS device (#11319, ADR-0031, D52-X19, board `ActualOfferSnapshot`)

Like the push row above the list, one more row that belongs to the device, not to the account: «Розклад без інтернету · Увімкнути» — a take-toned disc with the download glyph, one line, the pill «Увімкнути». It is drawn only for an INSTALLED PWA (`display-mode: standalone`; a browser tab never sees it), only behind `Release.Pwa.OfflineSnapshot`, only while the person never turned the snapshot on and for 30 days from the first time it was drawn, then gone for good on this device. It counts in the title's number. There is no «Не зараз»: a feed row has one action. The tap switches «Зберігати розклад на цьому пристрої» on for that person (the schedule is written on its next live load) and the row goes; the same switch lives in «Безпека → На цьому пристрої». The component takes `ActorId` (null: no offer) and asks `IOfflineSnapshotStore.OfferShownAsync`.

## The profile reminder — one row per role (D52-P11, #10630, board `ActualProfileTodo`)

«Профіль · 3 з 5 · Заповнити»: a neutral disc with the profile glyph, «Профіль» bold, the count after it in the row's own size (on a phone too), the pill «Заповнити». One row per role the person holds whose profile is not complete: the student's (the five required items of `ProfileChecklistStudent`; the optional favourites never keep it), the teacher's and the space's (their «Видимість у пошуку» checklists); a teacher's and a space's row put the role after the count — «4 з 6 · Викладання», «3 з 8 · <назва простору>» — so a narrow row ends the role in «…» and never loses the number; «Профіль» itself is never cut (`ActualProfileTodo` draws only the student's row, so the role suffix follows its order). The teacher's row needs the teacher role and the space's the space in the session, the same tests the role cards of «Меню» use. The rows count in the title's number and sit after the action items.

The row is a link to the checklist the role card opens, with `from=actual`: `/settings?place=learn&open=profile&from=actual`, `/settings?place=teach&open=visibility&from=actual`, `/settings?place=space&active=space-profile&open=visibility&from=actual`. Only a sheet opened with `from=actual` offers «Більше не нагадувати»; pressing it keeps the role's reminder hidden for good on every device of the person (`PlatformHiddenBanner`, kinds `ProfileReminderStudent|Teacher|Space`, kept against the actor or, for a space, the tenant; never dropped by the 14-day retention of the class banners). The checklist stays reachable from the role card in «Меню». `FeedPage` reads the rows through `IProfileReminderClient` once after the first render; a failed read is no row.


## The online-payment limit row (D52-X66c, #12216, board `ActualProLimit80`) — behind `Release.Platform.ProLimits`

«80% · 16 з 20 · онлайн-оплат · Тариф»: an amber ring with the share of the month's limit (never above 100), the count in the row's own bold size, «онлайн-оплат», and the pill «Тариф». At the limit the row reads «Вичерпано · 20 з 20» with the same action; past the limit the ring stays at 100 % and the text carries the real number («22 з 20») — the board draws neither, so this is the reading of it, not a drawn state. The row is shown to a space's owner or administrator (the Host facet) and to an independent teacher (the Teacher facet), one row per payee, only from 80 % and only while the payee has a limit — Pro, a trial and the flag off all read «no limit» and draw nothing. It counts in the title's number and in the empty-state test. It is read, not stored: `OnlinePaymentLimitReminderClient` asks `IPaymentProviderConnectionsClient.GetOnlinePaymentQuotaAsync` once after the first render, so the row goes with the new month (the count restarts on the 1st) and with Pro by itself, and there is no «Більше не нагадувати». The press opens the payee's «Тариф» (`/admin/settings/billing/plans` for a space, `/practitioner/settings/billing/plans` for a teacher); the pill is the whole row's action. Colour: the ring and its text use `--ouchre-ink`, never `--ouchre` for text (`InkContrastGuardTests`).

## The door to «Як пройшло?» (D20-T1, #12046, board `ActualReflect`) — behind `Release.Feed.ReflectionRow`

«вчора 19:00 · Вечірня віньяса · як пройшло? · Відповісти»: an olive disc with ✓ (the class is done, only the answer is asked), the time the class started (today the bare time, yesterday «вчора HH:mm», otherwise the weekday), the title with «як пройшло?», and the pill «Відповісти». There is one row per class whose reflection window is still open (48 h, D20-T5). The rows count in the title's number. The press opens the sheet `Reflect` over the feed. «Ні» stores nothing, so the row stays until the window closes. While the flag is off, the door is the card in the stream («Чи змінило заняття вашу довіру?»), as before.

## «Картки для Pro немає» (#12093, DEC-429, board `ActualProNoCard`)

«Картки для Pro немає / додати до 14 січня · Тариф»: an amber ring with the card glyph, the title (15px, 600, never cut), the day under it, and the pill «Тариф», which opens the space's subscription (`/admin/settings?active=subscription`, board `TariffNoCard`). Shown to a space's owner and administrators (the Host facet) while the card on record can no longer be charged and Pro has not ended yet (`Subscription.EndsForLackOfCardAt`). It is read, not stored (`ProCardMissingRowClient`, once after the first render), counts in the title's number, and goes by itself when a new card is added or Pro ends. A subscription that never had a card (a trial before buying, a grant), a scheduled cancellation and a full comp draw nothing.


## Pay-by of an unpaid booking (#13513)

Board `ActualHostUnpaidLater`: a pay-by on another studio day names the weekday before the time.
