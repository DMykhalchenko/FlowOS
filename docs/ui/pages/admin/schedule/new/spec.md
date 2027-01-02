# Create schedule slot (`/admin/schedule/new`) — page spec

> **#14115 (boards `EventQuick`, `EventCreated`, `DeskEventQuick`, `DeskEventCreated`, owner 2027-01-02):** a teacher with **no studio** creates a class on ONE screen (`EventQuickForm`) over the same `EventWizardModel` as the five steps: name, discipline (the first of her profile is filled in), day (this week's strip or «Інша дата»), start, length, format, address or the ways of an online link, seats typed as a number (10 to begin with), price. What is not asked keeps the wizard's default; every error shows at once and the focus goes to the first. «Усі налаштування» opens step 1 with everything typed, and «Назад» from step 1 returns while the screen can still show the whole class (`EventWizardModel.FitsOneScreen`: own class, one day, one part, not individual, online or at an address). A reopened draft, a copy, an answered request and a class opened for a rented hall go to the steps, as before; a calendar or demand prefill opens the one screen.
>
> **After «Створити»** a single class of hers shows `EventCreated` before the calendar: the message for the students with the booking link (`/events/{id}/book`, or `/s/{slug}/book/{id}` of the studio whose hall is rented; mark `link`) and, while her profile is public, her page (mark `instagram`) — a sheet on a phone with «Готово · Копіювати · Поділитися», the page with the live card from 1024 px with «Готово · Копіювати». Links are shown bare and handed over marked (DEC-341). The message never names the audience, that the class is confidential, or the meeting link. A series and a class with somebody already in it go straight to the calendar. 
>
> **«Картинка для сторіс» (boards `EventStory`, `EventStoryText`, `EventStoryStyle`, `EventStoryPhoto`, `DeskEventStory`):** a row under the message with the ready picture. Pressing it copies the booking link with the mark `story` and opens `EventStory`: the 9:16 picture with her name, the class, the day and time, the place, the price and the BARE address of her page (of the site, when she has no public page). The text is dragged on the picture; «Текст» changes the heading, adds a line of hers and hides the date, the place or the price; «Вигляд» is the face, the colour and the position; «Фон» goes round three ready backgrounds and «Фото» frames a photo 9:16. «Поділитися» hands the file to the phone's share sheet; where a file cannot be shared, it is saved. From 1024 px everything is in one column beside the picture, with «Готово · Зберегти».
>
> The picture is drawn in the browser (`wwwroot/js/story-card.js`, 1080×1920 JPEG): the same painter makes the preview and the file, nothing is stored, and her photo is not sent to the server. Under the text the background is veiled until the contrast is at least 3:1 on a ready background and 4.5:1 on a photo. The picture never names the audience, that the class is confidential, or the meeting link. What she changed is kept while the created screen is open.
>
> **Seats are typed, too:** the stepper of step 4 takes a number (`FlowStepper.OnTyped`); below one or above the chosen hall's capacity is refused at once under the field (D45).

> **#10828 layer 7f-2, D52-X80 (owner 2026-12-11):** the flat form is gone. Every create, edit and copy opens in the wizard. The page has three panels besides it: «немає доступу», «потрібен простір» and «Заняття не знайдено». A teacher's own class held at an address copies to «Інше місце» with its address (#12640, board EventWhereOut); until #12640 it had a fourth panel, «Це заняття поки не скопіювати». The flat-form sections below are history: their CSS (`CreateSlotPage.razor.css`) and its guard `CreateSlotPageCssGuardTests` were deleted with the form.

> **#10828 layer 7f-3b (board `EventWhoRequest` / `DeskEventWhoRequest`, owner 2026-12-11):** «Створити заняття» on a session request opens this wizard as the teacher's own class: `?date&time&format=individual|group&discipline&interest=<request>` and, for an individual session, `&student=<actor>` (`EventCreateRoute.ForSessionInterest`). The student is shown in step 4 as the fixed row «Для кого · <ім'я> · з запиту» only when the request is this teacher's and names them (`FindStudentOfOwnRequestAsync`); otherwise nobody is named or booked. On «Опублікувати» the individual class is created by invitation, the student is booked (`IVenuelessBookingClient`) and the class is linked to the request (`LinkSessionAsync`). A failure keeps the class and the wizard, with the reason, and the next press finishes that class instead of creating a second one. A group request is linked and books nobody. **A teacher with a studio (#13334, boards `EventWhoRequestStudio` / `DeskEventWhoRequestStudio`)** opens the wizard with the ordinary organiser, not as a personal class: the class is the studio's own, placed in a hall of that studio on step 3, step 4 keeps «Розрахунок із простором» and «Веде» and shows the same fixed «Для кого» row in place of «Місць у залі». The student is booked and the class linked to the request as above; only a teacher with no studio is a personal class. `/practitioner/events/new` is deleted.

> **D26 (DEC-274, owner 2026-10-13):** step 1 has the collapsed block «Додатково» with the optional field «Що взяти з собою».

> **D21 (DEC-249, DEC-250, DEC-254, owner 2026-10-13):** the organiser is a row with the sheet «Хто організовує»; a foreign studio is a request; payment terms are «Передоплата / На місці» and «Перше заняття»; the leader row is «Веде».

> **D52-B1 (#10300, boards `EventPayTermsMinBookings`, `EventReviewMinBookings`, behind `Release.Scheduling.MinBookingsCancel`):** step 4 carries «Скасувати, якщо мало записів» (switch, minimum 1…seats, hours 1·2·3·6·12·24, the sentence of what will happen) and step 5 the line «Скасується, якщо менше N записів за H год до початку». A new class opens with the space's default from «Заняття й політики» (`space-bookings`), the minimum held to the hall's seats and rising again if a larger hall arrives; a class being edited keeps its own.

> **D52-X104 (#13155, boards `EventPayTermsMinBookings`, `EventPayTermsMinBookingsRemind`, `EventPayTermsMinBookingsNothing`, `EventReviewMinBookingsRemind`):** the switch of D52-B1 is a choice of three, «Якщо записів мало»: «Нічого» (default; no further row), «Нагадати» (minimum stepper and the sentence that the leader is reminded at the space's hours; nothing is cancelled) or «Скасувати» (as D52-B1). A class has one of them, never two; step 5 says «Нагадаємо, якщо менше N записів за H год до початку» for the reminder and has no third line for «Нічого».

| field | value |
|---|---|
| **Route** | `/admin/schedule/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Scheduling/CreateSlotPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Board** | `canvas/EventQuick.html`, `canvas/EventCreated.html`, `canvas/DeskEventQuick.html`, `canvas/DeskEventCreated.html`, `canvas/EventForm.html`, `canvas/EventWhen.html`, `canvas/EventWhere.html`, `canvas/EventWho.html`, `canvas/EventReview.html`, `canvas/DeskWizard.html`, `canvas/EventOrg.html`, `canvas/EventTeach.html`, `canvas/EventPayTerms.html`, `canvas/EventOrgReq.html`, `canvas/ImportSched.html`, `canvas/DeskWizPay.html`, `canvas/DeskWizReq.html`, `canvas/EditOverview.html`, `canvas/EditWhen.html`, `canvas/EventPayLocked.html`, `canvas/Subst.html`, `canvas/SubstReq.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | wizard design ratified (DEC-204), spec + mockup updated for #7317 — wizard not yet built; the sections below *Wizard* describe the shipped flat form |

## Wizard — the target design (D13-W1…W5 = DEC-204; #7317)

> **Status of this section: RATIFIED design, NOT YET BUILT.** The owner ratified the five-step wizard on 2026-10-12 (DEC-204), the later decisions listed below refined it, and **the owner answered the nine open questions of #7910 on 2026-10-17** (the owner's message to the team chat of 16:04 Kyiv, section 2 — recorded in *Owner's answers* below, because an answer that lives only in the chat does not count). The two readings I raised (CR-1, CR-2) were **answered by the owner on 2026-10-17, 20:10 (team chat §2)** — see *Owner's second answers* below; nothing is open.
>
> **One route, one wizard for create AND edit** (DEC-204 item 4; DEC-249 item 2 — one wizard replaces the two pages). The organiser choice is a row inside it (step 1, W9-01), so `/practitioner/events/new` and `/practitioner/events/{SlotId}/edit` fold into this wizard. **One route for every organiser (owner, Q8):** the canonical route is the one in `PageSpecRoute` and the sitemap; any other route that exists today answers a **permanent redirect** to it. There are no separate routes for a studio and for «особисто».

**Header and progress (D13-W2).** «Нове заняття · крок N з 5», then a five-segment progress (`role="progressbar"`; a tap on a segment jumps to that step), then the step title in Cormorant 24. Create only.

### The five steps

| # | Step | Rows, in order | Control (D13-W5) |
|---|---|---|---|
| 1 | **Що за заняття** | **Організатор** — «Простір Дихання · мій простір» (D21-O1, DEC-249) | pick row → sheet «Хто організовує» (the person · the studio's own space · foreign studios «за запитом») |
| 4 | **Хто й скільки** | **«Веде» — Board: `canvas/EventTeach.html` (#7431 S4, aligned to the board 2026-10-21):** a row «<mark> Марія Бондар ›» (no role on the row) that opens the sheet **«Хто веде»** — a «викладач» (has an account) as a filled circle, an «інструктор» (no account, DEC-031) as a **dashed** circle, the role on the right in lower case, a ✓ on the current one, teachers before instructors; «+ Додати інструктора» at the foot opens the existing quick-add sheet and the instructor it creates becomes the leader; the dock is «Назад · Обрати» (a tap marks, «Обрати» decides). Where the generic single-choice template `SelectPhone` closes at once, the board of THIS screen carries the confirm key and is the one followed | `EventWizardLeaderRow`, `EventWizardChoiceSheet` |
| | | **«Для кого» — Board: `canvas/EventWho.html`, `EventWhoAudience.html`, `DeskWizAudience.html` (#7671, D52-X78):** a row under «Веде» that names the class's audiences or says «не вказано»; chips of the neutral audiences in a sheet with «Готово» (from 1024 px a panel under the row). A leader's own class marked «Вагітні» becomes confidential and the sheet says so. A request to a studio has no such row. | multi-choice |
| | | **Payment terms for «особисто» — Board: `canvas/EventPayTerms.html` (#7431 slice 3, D21-P1/P2):** below the price, three blocks drawn only for a personal class — «Оплата» (underlined segment «Передоплата \| На місці», default «На місці» = the slot default), «Перше заняття» (segment «Безкоштовно \| −50% \| Повна \| Своя» — Free, 50 %, no offer, a typed percent; default «Повна») and, only for «Своя», the row «Знижка на перше заняття» with the number and «%» (1–99, else «Знижка — від 1 до 99 %.», which blocks the step). The choices become the slot's `PaymentTerms` (timing + trial offer) on the draft, the class, the series (every occurrence copies them) and the rented-hall draft; a studio's class carries none — its own policy governs, and the studio's trial fact line is not drawn for a personal class. Not built here: the board's «Черга, коли повно» switch (the waiting list is another domain), the lock after the first booking (`EventPayLocked`, its own slice), editing the terms of an existing class |
| | | **Payment terms follow-up — owner 2026-10-21, DEC-374:** the «Веде» row of a personal class is a fact line «Веде · <ім'я>» (no arrow, no sheet — nobody to choose); «Передоплата» is dimmed and captioned «Підключіть оплату ›» while the person has no payment rail that can charge, and cannot be selected; the «Перше заняття» block is not drawn for a class with no price (the domain refuses an offer on a free class). The «Черга, коли повно» switch of the board's step 4 is the queue setting of the class, not a payment term: its own slice (S4c), not part of this block. | |
| | | **Request to a foreign studio — Boards: `canvas/EventOrg.html` (the «за запитом» rows), `canvas/EventOrgReq.html` (the review) (#7431 S6b, D21-O3, DEC-373):** the organiser sheet lists, after the person and the own space, the studios she may ASK (an Active collaboration and a roster entry linked to her there), role «за запитом». Choosing one makes the class a REQUEST: one class in one window (no repeat), «Де» names no hall (the studio assigns it when it confirms, owner 2026-10-21), «Веде» is the fact «Веде · <ім'я>», the payment terms are the person's own. The review leads with «Організатор · потрібне підтвердження → <студія> · запит», «Де → <студія> · зал призначить студія», the note «Студія побачить запит у «Потребує дії»…», and the dock is «Назад · Чернетка · Надіслати студії» (the draft is the teacher's alone, DEC-373; sending files the request). **нет доски:** step 3 «Де» of a request (the board draws only the review) — the format alone is asked; the review rows are laid label-beside-value as the other review screens do, the board stacks the label above the value (the review step's audit item, not this slice). | |
| | | **Organiser row — Board: `canvas/EventOrg.html` (#7431 S1, aligned to the board 2026-10-21):** a row «<mark> Простір Дихання · мій простір ›» that opens the sheet **«Хто організовує»** — the person first («особисто», a filled circle), then the studio's own space («мій простір», a rounded square), a ✓ on the current one, the dock «Назад · Обрати»; shown only to a person with a studio AND the Teacher role, hidden in edit. «Особисто» + «Обрати» STAYS in the wizard (#7431 slice 1): the row then shows the person (mark, name, «особисто»), and the class is saved without a studio — a draft as a tenant-less draft owned by the teacher, a class or a series through the venue-less create (the address travels with every occurrence), then to «Календар», as the flat form does. In that mode the studio's hall, the studio instructor and the studio's seat ceiling do not exist: step 3 holds only the format and an address of her own until the rented halls (board `EventWherePersonal`, its own slice), and step 4 asks no teacher (she leads it herself; whether the «Веде» row is shown is `нет доски`) A foreign studio «за запитом» is a request and is listed when it can be acted on (its slice). **A teacher with NO studio (#11693):** no organiser row (there is no choice) and the wizard starts «особисто» — the disciplines, the rentals, «Google Meet», «Zoom» and the person's own payment rail are read as for any personal class, and «Скасувати» and «Чернетка» lead to «Календар». | `EventWizardOrganiserRow`, `EventWizardChoiceSheet` |
| | | **Тип** — «Заняття · Майстер-клас · Індивідуальне» (owner, Q5: the format of the class is chosen here; **Серія** is «Повтор» in step 2). With «Індивідуальне» the seats are 1 and the «Місць» field in step 4 is hidden | **underlined segment** (D13-W5; owner, 20:10: «чипами» was loose wording, Q5 corrected) |
| | | **Складники практики** · «разом 110 хв» — one row per part (practice · who · minutes) and «+ Додати частину · звук, чай, медитація…» (D16-W1, DEC-226) | rows |
| | | **Назва** | line-field |
| | | **Опис** — optional, collapsed (owner, Q7) | collapsed field |
| | | **Що взяти з собою** — «килимок, вода, теплі шкарпетки», optional, **under the description** (owner, Q1; W1-M5-01). Not in a collapsed «Додатково» block — that reading of DEC-274 is superseded | line-field |
| | | **Обкладинка** — «Додати фото», «інакше — лого» | upload |
| 2 | **Коли** | **Дата** — a strip пн…нд of the week and «Інша дата» | underlined strip |
| | | **Початок** — «19:00 · як у вівторок» | pick row (opens the time grid) |
| | | **Тривалість** — «45 хв \| 60 хв \| 75 хв \| 90 хв», with the computed range «19:00 – 20:15» beside it | underlined segment |
| | | **Дні** (D52-G1, boards `canvas/EventWhenDays.html`, `canvas/DeskEventWhenDays.html`, + `Dark`) — weekday pills «пн…нд», «До» «Один раз · 4 тижні · 6 тижнів · 3 місяці · Дата…», a calendar (two months from 1024, one with arrows below) where a tap adds or takes off one day, the count line «N занять · дні, час · перша – остання дата · знято/додано» and «Початок і тривалість» in one row; it replaces «Повтор / Кожен / Закінчується / Останнє заняття» and the native date field | pills and chips (D52-G1 — the owner's board, not the D13-W5 segment) |
| 3 | **Де** | **Формат** — «Офлайн \| Онлайн \| Онлайн + офлайн» (DEC-196); the **«Ліміт»** indicator sits right of the label and shows only when the format includes online (D17-Q2). **No «Pro» badge** beside it (owner, Q4). The expanded limit (W5-06) says how much is taken and what Pro gives and **has no button of its own**; the one «Активувати Pro» is the **dock key** below (D17-Q4, owner 20:10) | underlined segment |
| | | **«Де» for «особисто» — Board: `canvas/EventWherePersonal.html`, `canvas/EventWherePersonalEmpty.html` (#7431 slice 2, D21-O4):** the place segment reads «Орендований зал \| Інше місце» and starts on the first. A rented hall lists the teacher's live rentals of a NAMED hall as radio rows («<зал> · <простір>», the rental's window, «оренда підтверджена»): the one that covers the whole class is chosen, one that does not is held at half strength with «не покриває <час заняття>» and cannot be chosen; «Знайти зал на цей час ›» goes to the hall search. With no rental at all the step shows «На <час заняття> оренди немає», «Забронюйте зал у просторі або оберіть «Інше місце».» and «Знайти зал» (the board's text reads «у простору» — a slip, written correctly here). A personal SERIES has no rental to sit in (one class, one window), so it is held «Інше місце» and the segment is not offered. A lease for «every hall» has no hall to choose and is not listed. The board's last line («Тут лише ваші підтверджені оренди…») is read as the board's own caption, not interface — `нет доски`-style question to the owner. Saved as the teacher's own tenant-less draft, placed in the studio's hall (`PlaceDraftInLeasedHall`, which checks the rental covers the whole class) and opened through HER OWN door (`OpenSlotForBooking` with her id and no tenant — the owner is checked; never the studio's door, which a tenant id alone authorises): the owner stays the person, the venue becomes the studio (DEC-362 B-5/B-6). If the placement or the opening refuses, the draft that attempt made is removed (`DiscardOwnDraft`: her own, never opened) and the refusal shows, so a retry starts clean. A draft saved from this step places nothing; it remembers the chosen rented hall, and «Відкрити запис» puts the class into that hall after asking the rental again (#11695; an address given instead forgets it) |
| | | **Місце** (offline formats) — «У просторі \| Інше місце» (D16-W2). «У просторі»: pick row **Зал** («Світлий зал · 14 місць») with the space's address beneath. «Інше місце»: «Обрати на мапі» and the field «Адреса або орієнтир» | segment · pick row · field |
| | | **Посилання на зустріч** (online formats) — any link is accepted; the platform is recognised and named under the field («Google Meet ✓», D17-O1) | line-field |
| | | Hybrid hint: «У залі — 14 місць. Онлайн — без ліміту місць.» | text |
| | | **Quota panel** (D17-Q3): «Без Pro · 1 онлайн на тиждень», the week strip, «Pro — без ліміту. Офлайн — завжди без ліміту.» | panel |
| 4 | **Хто й скільки** | for a **space** as organiser: **Розрахунок із простором** — «Безкоштовно · погоджено» (D16-W3) | read-out row |
| | | **Веде** (not «Викладач», D21-N2) — «Марія Бондар» | pick row → sheet «Хто веде» (teachers with avatar; instructors with a dashed circle; «+ Додати інструктора») |
| | | **Місць у залі** (owner, Q3) — a **number with a stepper**, default **the capacity of the chosen hall**, and **never above it**: the error sits under the field (D45), «у залі N місць». With no hall (online, off-site) it is a free number from 1. Hidden for «Індивідуальне» (seats = 1). The hall-derived cap and its «Змінити» override of the shipped form are superseded by this | number + stepper |
| | | **Учасники** — who may book and how many seats (owner, Q7) | field |
| | | **Ціна, ₴** | field |
| | | **Абонементи** (owner, Q2; D13-W1) — in the payment block: which of the space's memberships are accepted. **Only when the organiser is a space**; for «особисто» there is no such block | rows |
| | | **Перше заняття безкоштовне** — «для нових учнів простору» | a **fact line, not a switch** (owner 2026-10-20): «Перше заняття безкоштовне · діє політика простору», drawn only while the studio's policy is on, the class has a price **and it is an ordinary class**, one-off or recurring (not an individual or a masterclass — owner 2026-11-22, #11190, #11235; a series included since owner 2026-12-02, #11986, #12055); no policy — no line. See *Domain not yet built* |
| | | **Черга, коли повно** — «звільнене місце — першому в черзі» | switch |
| | | for a **person as organiser** (D21-P1/P2, DEC-250): **Оплата** «Передоплата \| На місці», **Перше заняття** «Безкоштовно \| −50% \| Повна \| Своя» («Своя» opens «Знижка на перше заняття · %»), «Черга, коли повно» | segments · switch |
| | | once the class has a booking (D21-P3): the payment segments are inert with the line «Умови оплати зафіксовано · 3 записи» | read-out |
| 5 | **Перевірка** | the cover preview and the class title, then five rows each with «Змінити»: **Що** · **Коли** · **Де** · **Хто** · **Місця й ціна**; the footnote ««Чернетка» є на кожному кроці й зберігає без публікації. «Створити заняття» — одразу в розкладі.» | rows |
| | | for a **foreign studio** as organiser (D21-O3): the row «Організатор · потрібне підтвердження» and the note «Студія побачить запит у «Потребує дії». Заняття зʼявиться в її розкладі після підтвердження.» | note |

### Step 2 «Коли» — built (#7317, slice 3a)

The state is `EventWizardModel` (the host keeps no field of its own) and so are the rules that stop the step from being left; the body is `EventWizardWhenStep`.

- **Дата** — the strip is the **week of the studio's today, Monday to Sunday**, the seven days sharing the width (≥ 44 px each at 390 px) with **«Інша дата» wrapping onto a second line** — the mockup's scrolling strip cut it off at the right edge on a phone (measured live); days before today are disabled (the domain refuses a class that has already started, `schedule.slot_start_in_past`). **«Інша дата»** opens the washi calendar of `FlowDateTimeField` in `DateOnlyMode` (D47-P2, #12776 — no native date input; board `DatePhone`) with `min` = today and reads as selected whenever the date lies outside the week. The calendar draws a dot on a day the chosen hall already has a class (the class being edited left out), one read per month shown; a class with no hall draws none. Moving the date keeps the time of day and the duration (#7170).
- **Початок** — the shared `FlowTimeField` (a pick row that opens the 15-minute chips as a sheet, or from 1024 px a popover you can type in, 5-minute step); the default is the **next full hour in the studio** (#3750). **What the hall has taken (D47-P3, #10828 layer 3d-3):** when the class has a hall of this studio, the host asks `IHallBusyClient` for each chosen day (a day already answered is not asked again; more days than the read takes are not asked) and the field strikes the taken chips through, tones those the chosen length would run into and says into what; a chip is struck if it is taken on ANY of the series' days, and pressing it says on how many days and which («Зайнято 2 з 6 днів: пт 16.10 — Вечірня віньяса; …»), a single day names the class; **Вечір** begins at the host's «Вечір з» (`IHallBusyClient.EveningFromMinutesAsync`, D18-EV; 17:00 when the studio has none; D52-X42); a class being edited is left out of its own stretches (`ExcludeSlotId`). The marks are advice — a failed read draws none, and the save still refuses a busy hall (`schedule.hall_busy`). Board `EventWhen` draws none of this; the marks are the picker's (`TimePhone`).
- **Тривалість** — the underlined segment 45 / 60 / 75 / 90 and the computed range beside the label; a class that runs past midnight says «(наступного дня)».
- **Дні (D52-G1, #9684; replaces «Повтор»)** — the days are picked, not derived from a rule: the weekday pills and «До» draw a first set, a tap on a calendar day adds or takes off ONE day over it, and the list that is left is what the create and draft commands receive (`ExplicitStartsUtc`, one time of day for the whole series, at most `CreateSlotSeriesHandler.MaxOccurrences`, a day at most once). The default is the single class on the day the form opened on; the first tap replaces it. «Дата…» waits for one tap, which is the last day. **A weekday pill is lit when at least one class day falls on that weekday (D52-G1a, owner 22.11), except for the single day the form opened on, which is only a default and lights nothing until something is touched** (the first tap replaces it; a pill tapped while it is lit would otherwise take the very day away that the person meant to repeat weekly): a tap on a calendar day lights or unlights the pill of its weekday; a tap on a lit pill takes that weekday off whole (the days its rule drew and the days added by hand), a tap on an unlit one adds it and draws its days over the chosen «До» (so a pill lit by one hand-added Saturday removes that one Saturday when tapped, while an unlit one adds every Saturday of the span); the count line and the live card name the lit weekdays. A class being edited, a request to a studio and the new time of a moved class keep the strip of the week — none of them repeats and no board redraws them. The live card reads «Коли: пн і ср · 19:00–20:00» and «Скільки: 12 занять · 7 лист. – 16 груд.». The weekly online-class quota reads every picked week (D17-Q5).
- **Not built, and why:** the hint «як у вівторок» under «Початок» — nothing in the model says what the class «was like on Tuesday»; it returns when a source exists.
- **Validation (D45):** per step. «Далі» and a tap on a later progress segment ask the model; what it refuses is shown **under its own field** (past start, count outside 1–52, an until-date before the first class) and the key stays where it is; the message goes as soon as the value is fixed. Going back is always free, and a jump forward stops at the first step that refuses — a tap on segment 5 is not the way round step 2.

### Control vocabulary (D13-W5)

Three control types, **no pills**: a single choice among **2–4 short options** is an **underlined segment** (format, duration, repeat, payment, place); a value out of a **long list** is a **pick row** «label · value · ›» (organiser, type, start, leader, hall); on/off is a **switch**. Pill chips exist only for *multiple* choice inside filter cards. **A segment label wraps to a second line, it is never truncated** — measured on the mockup at 390 px: three segments leave about 120 px each, and «Онлайн + офлайн» was cut to «Онлайн + о…» with an ellipsis. The review step's «Змінити» is drawn as a 13 px text link in the mockup; its **hit area is ≥ 44 px** in the build (touch-target rule), the glyph stays small. The «Організатор» control is therefore **a pick row** (D21-O1 — DEC-195's two-segment `FlowSegmented` and the `OptionPicker` names are both superseded; the D13 note in `component-canon.md` §4a-event, which calls it a segment, is superseded on this point by D21-O1).

### Docks (D13-W3, D13-W4)

The wizard uses `FlowDock`'s *contextual, morphed keys* mode (Mode 3 of [`FlowDock`](../../../../components/FlowDock/spec.md)) — one key set per step, nothing new in the component.

| Mode | Step | Keys |
|---|---|---|
| create | 1 | «Скасувати · Чернетка · Далі» |
| create | 2, 3, 4 | «Назад · Чернетка · Далі» |
| create | 3 when the week's online quota is taken (D17-Q4) | «Назад · Чернетка · Активувати Pro» — the **only** «Активувати Pro» on the screen |
| create | 5 (owner, Q6) | «Назад · Чернетка · Створити заняття» |
| create | 5, foreign studio as organiser (D21-O3) | «Назад · Чернетка · Надіслати студії» |
| edit | overview (opens here) | «Скасувати · Зберегти» |
| edit | one step, opened by «Змінити» | «Назад · Зберегти» |

**«Чернетка» is on every create step** and saves without publishing (an incomplete draft needs `ScheduleSlot.CreateDraft`, #7306, shipped). **A «особисто» draft at «Інше місце» keeps the address typed there (INV-SCH-020, #8950):** the draft command has no field for it, so the page gives it to the draft — and to every occurrence of a drafted series — through `SetSlotPlace` right after the draft exists; without it the draft could not later be opened for booking (a class with no studio needs a place). A blank address saves a draft with no place, as before; a rented hall is placed on publish (`PlaceDraftInLeasedHall`). **Edit** is the same wizard opened on the overview (step 5, titled with the class title): no progress, no «Чернетка», no «крок N з 5». An existing class is headed **«Зміна заняття»** (board W1-M5-06 `EditOverview`, and `EditWhen` W1-M5-07 for a step: «Зміна заняття · <class title>»), and its overview carries the board's note in place of the create note: **«Зміна часу, місця чи ціни сповістить записаних. «Скасувати» — без змін.»** — a fixed line, drawn whether or not anything was changed (#7317 E2). The format is fixed at creation (INV-SCH-011) and the payment terms lock after the first booking. **Editing a class that belongs to a series (owner, Q9):** before saving the wizard asks «Лише це заняття · Це й наступні», default **«Лише це»**. **«Активувати Pro» is the dock key of step 3 when the week's online quota is taken** (D17-Q4) and nowhere else; the expanded online limit (W5-06) only explains.

**Edit, first slice (#7317 E0/E1) — what the wizard carries and what it leaves alone.** It opens a class of the studio — a single one, or **a class of a series (E3, DEC-372)**; «Дублювати» and an off-site class stay on the flat form, so the flag never takes away a path that works. For a class of a series «Зберегти» first asks **«Змінити це й наступні заняття?»** — «Лише це» (the default) · «Це й наступні ({N})» — when later classes follow; the last one saves straight away. The «Тип» is shown as a fact («Серія занять»), not offered: a series cannot be retyped. The following classes take the shared fields and the **studio-clock** time shift; the ones that cannot follow are named (**«Не всі заняття змінено: {M} з {N} конфліктують ({причина}). Решту змінено — перевірте їх у календарі.»**), the rest are changed. The edit read hands the wizard the class's **format** (`SlotEditDto.Format`), shown **read-only** — it is fixed at creation (INV-SCH-011), so the Online/Offline/Hybrid segment is not offered, and the update command only *checks* it. The **meeting link is not read into the wizard at all** (DEC-163: it never travels in a shared DTO, and a record prints its members): the save sends none, and the update command reads *no link* as «keep the current one». **Repairing the link (#7980, boards `EditWhereOnline`, `EditWhereOnlineSeries`, `DeskEditWhereOnline`):** «Де» of an online class draws «Посилання на зустріч» **empty**, with «https://» and «Поточне посилання тут не показуємо. Залиште поле порожнім, щоб його не змінювати.»; an empty field changes nothing. A typed link goes to `SetSlotMeetingLinkCommand` on «Зберегти», **before** the class update, so a refused link leaves the whole class as it was. For a class of a series the step adds «Посилання зміниться лише в цьому занятті серії.» and only this class changes, whatever the series question answers. The **cover image** is carried through unchanged — the wizard has no cover field yet, and a save that sent none would clear it. The dock is «Скасувати · Зберегти» on the overview and «Назад · Зберегти» on a step; «Зберегти» returns to `/admin/schedule` like the flat form's save.

**Wide screens (D13-A7):** from 1024 px three columns — the steps list · the fields · a live card preview.

### Domain not yet built — the wizard shows a read-out, it does not invent a field

- **Hybrid** («Онлайн + офлайн», #7308): the third segment and its hint are drawn; the link/venue rules need the domain slice (DEC-196 item 3).
- **«Перше заняття безкоштовне»** is today a **tenant policy** (Payments `TenantTrialPolicy`, Booking `TrialClassClaimed`), not a per-class field. For a space it is a **read-out of that policy** — a fact line on step 4 (and «· перше безкоштовне» after the price on the overview, board EditOverview), both only for an ordinary class, one-off or recurring — an individual and a masterclass show the price alone (#11235; a series gets the line since #11986 / #12055) — until the per-class `PaymentTerms` + `TrialOffer` of DEC-250 are built; Booking does not yet charge the discount (DEC-250 item 3). The UI implements no domain that is not there.
- **Cancellation terms:** no per-class terms exist (the window lives on the owner — `Tenant.CancellationWindowHours` / `PractitionerProfile.CancellationWindowHours`, D26-K5) and no canvas draws a control for them, so the wizard shows none.
- **«Пауза» (#7309)** is not part of the wizard: it is a dock key of the slot's detail sheet (D12-F2).
- **Parts of a practice** (DEC-226 W1), the **D17 online quota**, **instructors** (DEC-254) and `SlotHostingRequest` (DEC-249 K1) may land after the wizard shell; each step draws its rows only when its domain exists.
  - **Interim, until the parts domain (DEC-229 item 3, task #7345) is built (owner, 2026-10-19):** «Складники практики» is drawn as a **single part** — one discipline pick (the practice), from the taxonomy; its *who* and *minutes* are the class's own «Веде» (step 4) and duration (step 2), not re-entered. **«+ Додати частину» is not drawn** until #7345. This is not the old single «Дисципліна» field — it is a one-part practice, and the create command takes that part's `Discipline`. When #7345 lands, the command takes an ordered list and the single part stays the special case. This is what makes **«Створити заняття» (publish) reachable** — the create path's `Discipline` requirement (`EnsureCompleteToOpen`) is now met from step 1.
- **Step 5 «Перевірка» ships as a read-out of the four steps plus «Чернетка» and «Створити заняття» (#7317 S5, then the publish slice)**, and names only what the model holds: the **cover preview** waits for the обкладинка field (a later step-1 slice), and the trial/queue read-outs wait for their switches. **«Створити заняття» (publish)** wires to the create path once step 1 collects the single-part discipline above (the create path requires a non-empty `Discipline`, `EnsureCompleteToOpen`); the final pass refuses publish with no discipline and stays on step 1, while a **draft** needs none of it — born via `CreateScheduleSlotDraft` with an empty discipline, a Hybrid format collapsed to Online (#7308 unbuilt), and no off-site address (venue-less is a separate surface). The draft is always a single **Class**: the **repeat** step 5 reads back, the **type** («Майстер-клас»/«Індивідуальне») and «що взяти» are **not** carried into it (`CreateDraft` forces `Class`, no series, no `BringWhat` field) — they are chosen when the draft is opened and completed.

### What the wizard supersedes in the sections below

| In the shipped-form text below | Becomes |
|---|---|
| *Component inventory*: one `EditForm`, `FlowForm` with `FlowField`s | five steps inside the wizard shell |
| *Drift note* order Дисципліна · Назва · Початок/Кінець · Простір · Викладач · Місткість/Ціна, then Опис, Обкладинка | the step table above. **Викладач → «Веде» moves to step 4**; **Дисципліна → «Складники практики»** (D16-W1); **Опис** is a collapsed optional field of step 1 (owner, Q7) |
| *Organiser choice (#6615 → #7208)*: two-segment `FlowSegmented`, `EventCreateModeSwitch` navigating between two pages | a **pick row** with the sheet «Хто організовує»; one wizard (DEC-249) |
| *The event TYPE … `FlowSelect`* offering Заняття · Серія · Майстер-клас | a 3-option «Тип» (Заняття · Майстер-клас · Індивідуальне, owner Q5; an underlined segment, CR-1); **Серія** is now «Повтор» in step 2 |
| *#3659* `cs-save-as-draft` link, create-only | «Чернетка» key on every create step |
| *#5606* item 1 (header-edited name) and the `FlowAccordion`s Учасники / Оформлення (#5844) | the header-edited name is not in the wizard; **Учасники** is a step-4 field and the cover is step 1 (owner, Q7) |
| *Behaviour*: Тривалість `FlowSelect` 30…120 with «змінити вручну»; Початок as `TimeOnlyMode` | underlined segment 45/60/75/90 + range; pick row «Початок» |
| Формат: two segments with a Pro-locked «Онлайн» + «Pro» badge | three segments + the «Ліміт» indicator **without** a badge (owner, Q4); the dock key «Активувати Pro» (D17-Q4) when the quota is taken |
| Space picker as `OptionPicker` chips with an add sheet | pick row «Зал» |

**Kept as they are:** *Event ownership* (DEC-094; it governs step 4's settlement row), *Behaviour on studio-zone time*, the past-start `Min` (#3351), *Clone* (`?from=`), *Required states*, and the URL-prefill block. **Validation** moves from "all at once on Save" (#7208) to **per step with a final pass on «Створити»** (D45); the all-missing-fields-in-one-status-line rule of #7208 holds for the final pass.

### Owner's answers of 2026-10-17 (the team chat, 16:04 Kyiv, section 2) — the nine questions of #7910

| Q | Answer | Where it is now |
|---|---|---|
| Q1 «Що взяти з собою» | Step 1, an optional field **under the description** (W1-M5-01) | step table, step 1 |
| Q2 абонементи | Step 4, in the payment block: which of the space's memberships are accepted. Only for a space as organiser; none for «особисто» | step table, step 4 |
| Q3 «Місць у залі» | A number with a stepper, default = the chosen hall's capacity, **never above it**; error under the field per D45, «у залі N місць». No hall (online, off-site): a free number from 1 | step table, step 4 |
| Q4 «Pro» badge by «Ліміт» | **Not shown.** The indicator has no badge. *(Corrected by the owner at 20:10: the answer was about the badge only — see below.)* | step table, step 3 |
| Q5 Майстер-клас, Індивідуальне | Step 1: a choice «Заняття · Майстер-клас · Індивідуальне». «Індивідуальне»: seats = 1, the «Місць» field hidden | step table, step 1 |
| Q6 the create key | **«Створити заняття»**; for a foreign studio «Надіслати студії» (W9-07) | docks |
| Q7 «Опис», «Учасники» | «Опис» — step 1, a collapsed optional field. «Учасники» (who may book, seats) — step 4 | step table |
| Q8 the route | **One route** for every organiser; the organiser is chosen in step 1 (W9-01). Canonical = the one in `PageSpecRoute` and the sitemap, the rest answer a permanent redirect | the note under the status banner |
| Q9 editing a series | Before saving: «Лише це заняття · Це й наступні», default «Лише це» — **built in #7317 E3** as a `FlowSheet` with the owner's texts (DEC-372) | docks |
| Q10 | (decided by reading, not asked) `FlowDock`'s *contextual, morphed keys* mode is what the per-step keys use; no new mode | docks |

**With these, steps 3–5 are unblocked** except for what the two canon-requests below touch.

### Owner's second answers (2026-10-17, 20:10, team chat §2) — the two canon-requests of #7917

- **CR-1 (Q5) — the type choice is an underlined segment (D13-W5).** «Чипами» in the first answer was imprecise; Q5 is corrected. It is an exception to nothing: a single choice among 2–4 short options is a segment.
- **CR-2 (Q4) — the dock key «Активувати Pro» of D17-Q4 stays, and it is the only one.** The first answer to Q4 was only about the **badge** beside «Ліміт». The expanded limit (W5-06) explains how much is taken and what Pro gives and has **no button of its own**. So a step 3 with the week's quota taken has exactly one «Активувати Pro», on the dock in place of «Далі».

## Purpose

Create a new class slot: title, an optional description, an optional cover image, a start/end time range, and capacity. Returns to `/admin/schedule` on success.

## Event ownership (DEC-094 rule 2, #4553) — SHIPPED (#4626), still no picker on this form

**DEC-094 rule 1: the owner of the event takes the payment, not the venue. Rule 2: an event may be
created by a host, or by a teacher holding a TEMPORARY host role.** This section used to say rule 2
"does not exist yet" — that stopped being true at #4626. The temporary host role is the **host lease**
(`docs/ui/pages/practitioner/host-leases/spec.md`): a studio proposes one to a practitioner over a hall
(or the whole studio, `HallId: null`) for a date window and a per-occurrence rate; once **Active**, the
grantee owns every slot they create in that hall for as long as the lease is live —
`HostLeaseOwnership.ResolveAsync` (`FlowOS.Modules.Scheduling.Application.Commands`) is the decision,
consulted from `CreateScheduleSlotCommand` **and** `CreateSlotSeriesCommand` against Scheduling's own
projection of the grant (`LeasedHostGrant`, kept current from Leasing's `HostLeaseActivated`/
`HostLeaseEnded`, DEC-098 — no synchronous cross-module read). A studio host with no live lease is
unaffected: the resolution falls through to `SlotOwner.Studio(tenantId)`, exactly as before #4626.

**Still true, and still this form's own gap: there is no on-whose-behalf CONTROL.** The resolution above
is entirely server-side and silent to whoever is filling this form — the studio host creating a class in
a hall they have leased out sees no indication that the resulting slot will be practitioner-owned, and
neither does the practitioner filling the same form themselves. `CreateScheduleSlotCommand` threads
`CreatedByActorId` (#5357) purely so the handler CAN resolve ownership; the form does not read the
resolution back, so it cannot show it. Naming an actor is not itself a claim of ownership — every
caller has one — so this is harmless for the common case (no live lease) and simply mute for the case
DEC-094 rule 2 exists for. **The one place this form DOES act on the resolved owner today is the
free-class prepay note below (#5571)** — narrower than a picker, and read-only.

### The free-class prepay note now asks the RIGHT owner (#5571)

`ShowFreeClassPrepayNote` (`BookingPaymentFlowResolver.Describe(...).OwnerShouldBeTold`) tells the host
when a priced class's online-prepay step will not appear for a reason worth explaining — #2981 shipped
this for a free class with everything else configured correctly; #5571 widens `OwnerShouldBeTold` itself
to the SAME blind spot when the class is priced and the reason is `NoProvider` (nobody explains it, so a
practitioner filling this form with no rail of their own reads exactly like a broken feature).

That widened check is worthless here unless the connection it asks about is the right one. Before #5571
this page asked `PaymentsSubject.Studio(tenantId)` **unconditionally** — correct for every slot before
#4626 (every owner WAS the studio), and silently wrong for one created in a hall the current actor holds
a live lease over: the resolved owner is the **practitioner**, DEC-094 rule 2's own case, and the
studio's own rail says nothing about whether THAT owner has one. `LoadPaymentContextAsync` (extracted
from what used to be inline in `OnAfterRenderAsync`) predicts the same resolution
`HostLeaseOwnership.ResolveAsync` makes at submit time — a live lease (`IHostLeaseClient.GetForGranteeAsync`,
matched via `HostLeaseDto.AuthorisesAt` — Active, its window covering now with the SAME exclusive
`EffectiveToUtc` boundary the domain's own `HostLease.AuthorisesAt` uses, its `HallId` null or matching
`_selectedHallId`) for the signed-in actor over this tenant — and asks the practitioner's own connections
when one exists, the studio's otherwise.

**Scoped to the SUBMITTER, deliberately, because that is who `ResolveOwnerAsync` asks too.**
`CreateScheduleSlotHandler.ResolveOwnerAsync` calls `HostLeaseOwnership.ResolveAsync(_grants, tenantId,
hall.Id, command.CreatedByActorId, …)` — the SAME `CreatedByActorId` this page threads from
`GetActorIdAsync()` (#5357). There is no path today where a studio host creates a class in a hall leased
to a DIFFERENT practitioner and has it resolve to that practitioner: ownership transfer requires the
lessee themselves to be the one submitting the create. So this note's "ask the signed-in actor's own
leases" is not a narrowing of the real rule — it is the real rule, restated for the UI's own read. A
form that let a studio host pick "create as" a different practitioner would need its OWN resolution path
before this note could follow it there; none exists yet.

**Read-only and advisory, not authoritative** for two reasons that stay true independent of the scoping
above: a lease's grant is scoped to a hall (or the whole studio), so `OnHallChanged` re-runs the same
prediction whenever the host changes halls, not only once after first render — the note that answers for
Hall A must not survive unchanged onto Hall B. What stays genuinely one-shot is `_payPolicy` and the
trial-policy read alongside it, re-read together with the lease check on every hall change rather than
split out, since both are cheap reads and the alternative (tracking which of three answers is stale) is
not simpler. The actual ownership decision at submit time is unaffected either way and remains
`HostLeaseOwnership.ResolveAsync`'s alone to make — against Scheduling's own async projection of the
grant (DEC-098), not this direct read of Leasing's aggregate, so a lease that just activated or ended can
disagree with this note for the length of that projection lag, same as any eventually-consistent read.

**A failed read is UNKNOWN, not "confirmed no rail" (review finding, flowos-devops).** The first version
of this fix let a thrown exception fall through to `StateHasChanged()` with `_payProviderConnected` still
at its unset default (`false`) — which `PayFlowDescription` cannot tell apart from a verified "nothing
connected", so an unavailable payments read would have painted the SAME "no rail" claim a verified
absence does. `_payContextFailed` is the third, honest answer, and both notes below check it before
either fires — an unreadable context says nothing, exactly as it did before this note existed at all.

**Which provider counts as "online" is a THIRD copy of the same predicate, tracked rather than fixed
here (review finding, flowos-devops; #5581).** This note used to check `PaymentProvider.LiqPay`
specifically, with a comment claiming it mirrored `BookingPage.razor` — that stopped being true at #5014,
which moved `BookingPage` to `IsOnline()` (any connected online rail). `EventDetailClient` carried its
own LiqPay-only copy of the same read until #5569 corrected it the same way. This note now reads
`IsOnline()` too, so the three surfaces agree again — but they are still three separate copies of one
predicate, which is exactly how the drift happened the first time; #5581 is the follow-up to give it one
home.

When that grant exists for a lease covering the WHOLE studio rather than one hall, and no owner picker
exists on this form at all (the gap the section above still names), the booking page (seller/PRRO, see
its own spec) and the entitlement gate (`docs/ui/pages/practitioner/settings/spec.md`, #4545/DEC-095)
both read whatever `HostLeaseOwnership` resolved, same as before this note existed.

## Component inventory

`FlowCreatePanel` (title + breadcrumb back to `Nav.Schedule` / `/admin/schedule`) · `EditForm` + `DataAnnotationsValidator` · `FlowForm` · `FlowField` + `FlowInput` (title; start/end as paired `datetime-local` inputs in a `flow-field-range-group`; capacity as a number input) · `FlowIcon` (chevron between the start/end pair) · `FlowButton` (submit).

> **#5844** adds `FlowAccordion` (Учасники, Оформлення — `../../../components/FlowAccordion/spec.md`) and `FlowDateTimeField`'s new `DateOnlyMode` (Дата, paired with the existing `TimeOnlyMode` now used for Початок unconditionally rather than only under calendar-prefill) — see the dated section below for the full field-layout change.

> **Drift note**: this spec predates #2154/#2171/#2173, which added Дисципліна (`FlowSelect`), Зал (`FlowSelect`), Ціна, series recurrence, and Учасники to the live form — not reconciled here (out of scope for this pass). #2247 adds one more field to the same live form: an optional **Опис** (`FlowTextarea`, `name="slot-description"`) — since **#2825** placed **below** the required cluster, not under the title (required-before-optional) — surfaced later in `EventDetail` (see `../../../components/EventDetail/spec.md`). #2095 adds **Обкладинка заняття** (cover image) directly under Опис: a `FlowUpload` (`CropShape="Wide"`, matching the class cover's 16:9 render into the event-detail hero) behind a `flow-btn-link`-styled trigger "Add image"/"Replace image", with a data-URI preview (`cs-cover-preview`) or an icon placeholder (`cs-cover-placeholder`) when none is picked yet — the exact upload-then-preview shape as the Hall/Venues photo control (`../../practitioner/venues/spec.md`), reusing the same `FlowOS.Media.MediaUploadService` pipeline via `IScheduleAdminClient.UploadSlotCoverImageAsync`. **#4766 — migrated off the raw `InputFile` this paragraph originally described**, onto `FlowUpload`'s crop step (`OnCropped`, not `OnUpload` — `CropShape` is set): a host can now frame the photo instead of it being used exactly as picked. The cropped bytes upload on save (not on pick), and the resulting media URL is carried into `CreateSlotAsync`/`UpdateSlotAsync`/`CreateSlotSeriesAsync` as `coverImageUrl`; the 5 MB size guard now runs on the CROPPED output (`FlowUpload`'s own `OnTooLarge`), not the picked file, matching the Venues control. Rendered back in the event-detail hero image band per page-canon §8a (see `../../me/event/[SlotId]/spec.md`).
>
> **#3261 — Викладач (required).** A `FlowSelect` (`name="slot-instructor"`) over the tenant's studio-instructor roster, placed in the required cluster **directly after Простір**: the cluster now reads Дисципліна · Назва · Початок/Кінець · Простір · **Викладач** · Місткість/Ціна — what, when, where, **who**, how many. It sits after the space rather than beside Дисципліна because the pair «where · who» is the concrete assignment of one class, while Дисципліна is what the class *is*; splitting the practice from its own title would break the §4a reading order the form already has.
>
> Required in the **Web layer only**, exactly as Дисципліна (#2154) and Простір (#2534): `CreateAsync` returns a validation message until an instructor is chosen. `ScheduleSlot.InstructorId` stays **nullable** at the domain — no invariant change, no migration — so slots created before this field simply load unselected on edit, and the requirement is a policy the studio surface enforces rather than a rule the aggregate asserts.
>
> **#3650 — the dock's confirm key no longer goes inert for this (or any) required field.** It used to (`CanSave` gated on Дисципліна/Простір/Викладач all being chosen), which meant pressing «Створити слот» with one of the three unset did nothing and said nothing — the exact opposite of Назва/Час/Місткість on this same form, which were always pressable and reported what was missing via `DataAnnotationsValidator`/the custom checks below. `CanSave` now gates only on `!_isLoading`; every required field (Дисципліна · Назва · Початок/Кінець · Простір · Викладач · Місткість) is marked with a trailing `*` in its label (`CreateSlot.*` resource keys), and a press with any of them unmet always reaches a validation message — never a silently disabled key.
>
> **Empty roster is not a dead end.** A tenant with zero instructors gets an inline `flow-btn-link` to `/practitioner/instructors/new?returnUrl=…` under the select, in the `.cs-mismatch` note idiom — the same reasoning as the space-less Teacher (#2763), but inline rather than a whole-panel swap: a missing space blocks every field (there is nowhere to put the class at all), whereas a missing instructor blocks only this one, so the rest of the form the host already filled in must survive the trip. It carries its own trailing space (`.cs-add-instructor`) rather than inheriting `.cs-mismatch`'s zero bottom margin: this note holds a link, not plain text, and at full width the next field's label rode up into it — the affordance must sit inside the form's field rhythm, not crowd the field below it. The roster loads in `OnParametersSetAsync` alongside halls and disciplines, **not** after first render like the payment context (#2981): those are needed to *draw* the form, and this one is too — a required select that arrives late would let the form render in a state its own rule forbids.
>
> `./mockup.html` is **deliberately not updated** for this field. It predates #2154/#2171/#2173 and shows neither Дисципліна nor Простір (see the drift note above), so drawing Викладач into it would produce an artifact that is accurate about one field and wrong about the two it sits between — worse than a mockup openly known to be stale, because it would look reconciled. Reconciling the whole mockup to the live form is its own pass; flagged here rather than half-done.

> **#3304 — a composed default name, and the hall's photo standing in for a missing cover.**
>
> **Назва auto-composes as «\<дисципліна\> з \<викладач\>»** («Хатха з Тестова Практикиня») from the two required fields above it, recomposing whenever either changes — *while the title is still the form's suggestion*. The moment the host types their own, the field is theirs and no later dropdown change overwrites it. **Emptying the field hands it back**: a blank required field with the composed name one keystroke away helps nobody, so the suggestion returns rather than stranding the host on a validation error they did not ask for. Never composed **in edit mode** — a saved title is a decision already made, and re-deriving it on load would silently rename every class whose host had named it themselves. Discipline alone yields a usable name («Хатха»); an instructor alone does not (a person's name is not a class), so the discipline gates composition and the teacher is appended when known.
>
> **Обкладинка gains a third state — inherited.** With no cover picked, the tile shows the **selected hall's own photo** (`HallDto.PhotoUrl`, already loaded for the Простір select — no extra read) under a `.cs-cover-inherited-note` remark in the `.cs-mismatch` idiom (page-canon §6c C: a fact, not a warning). It is shown at **full strength, not dimmed**: it is a real preview of what students will see in the event-detail hero, and muting it would misreport the result. The icon placeholder now means what it says — no cover **and** no hall photo. The inherited URL lives in its own computed property and is **never** written into `_coverImagePreview`, because that field is what `ResolveCoverImageUrlAsync` saves; seeding it would persist the room's photo onto the slot as though the host had chosen it. See `../../../components/EventDetail/spec.md` for the matching read-time fold.
>
> **The event TYPE is chosen here, at the top of the form** (owner ruling 2026-07-28). A `FlowSelect` (`name="slot-type"`) above Дисципліна, offering Заняття · Серія занять · Майстер-клас, bound to the same `_type` that `?type=` resolves — so an entry point carrying `?type=series` **preselects** the dropdown instead of deciding for the form. The selected type **drives the controls**: a series reveals its recurrence block. The three labels are the `Feed.EventType*` **PublicResource** strings the feed's create-menu used to render, resolved rather than copied — two spellings of «Майстер-клас» is precisely the drift this fold removes. The retired outside-the-form menu is recorded in `../../../components/CreateMenu/spec.md`.
>
> **Organiser choice (#6615 → #7208, DEC-172).** The choice a person with BOTH a studio tenant and the Teacher role makes inside the form is the **organiser**, not a place: the first row of the create form body — inside `FlowCreatePanel` — is the **«Організатор»** control, a two-segment `FlowSegmented` whose segments are the studio's name and the person's own name (full spec: [`EventCreateModeSwitch`](../../../../components/EventCreateModeSwitch/spec.md)). The studio name is selected here; choosing the person's own name navigates (`replace`) to `/practitioner/events/new`, carrying `?date=` only. It renders only on a CREATE, for a caller with a tenant claim AND the Teacher role; a Host-only person sees none. It is **never locked**: while Серія або Майстер-клас is selected, choosing the personal organiser lands on the practitioner form, which offers only Заняття and Індивідуальне — the types it cannot do are not offered, instead of a locked segment with a hint. **«Викладач» sits directly under it**, because on this form the organiser and the teacher are two answers.
>
> **Host only, in both create and edit — #3330 landed.**
>
> *Now renders in edit mode too, prefilled from the stored value.* `ScheduleSlot.EventType` (persisted as a string — `Class` | `Series` | `Masterclass`, not by ordinal; see `SchedulingDbContext`) is now a real property, carried by `SlotEditDto`/`GetSlotForEditQuery` on load and by `CreateScheduleSlotCommand`/`UpdateScheduleSlotCommand` on save. Loading an existing slot seeds `_type` from it, so the control shows what the class actually is rather than defaulting to «Заняття» for a saved master-class — the exact lie the pre-#3330 create-only restriction existed to avoid.
>
> *Series stays shown, never offered.* The control is **disabled** whenever the loaded type is Series: a single occurrence cannot be retyped into or out of a recurrence group after the fact (that would mean generating or deleting sibling slots, which this form does not do). Class ↔ Masterclass remains a free relabelling either way — both are single-occurrence, and only the panel header + stored label differ. `ScheduleSlot.SetEventType` enforces the same rule server-side (`schedule.event_type_series_requires_recurrence` / `schedule.event_type_series_locked`), so the aggregate refuses cleanly even if the disabled attribute is bypassed.
>
> *Host only:* a Teacher may create a single one-off class (#2763/#2778), so for them there is exactly one option, and a select offering one choice is not a choice. The restriction is enforced by **reading** — an `EffectiveType` property — so the hidden control is an affordance decision and never the enforcement; a Teacher who hand-types `?type=series` still gets a one-off class.
>
> **#3337 — the facet lands after this page reads it, and that was silently downgrading every series.** `ActiveFacetState` is restored **asynchronously** by MainLayout (#2583), so `OnParametersSetAsync` routinely runs while `Active` is still null: `FacetRoles.IsActiveAsync` answers **false for a genuine host**, and this page had no `FacetRoles.Changed` subscription to re-ask. Two consequences, one of them shipped: the type control above was invisible for real hosts, and — on `main` today — `?type=series` rendered a plain one-off class, because the old code did not merely read the wrong answer but **acted on it destructively** (`if (!_isHost) _type = "class"`), overwriting the request before the facet could arrive. Measured live at 1s / 2.5s / 5s / 9s after load; it never recovered. The page now derives instead of overwriting and **subscribes**, per the rule written on `ActiveFacetRoles` itself and the #3129 idiom that `EventDetail`, `CalendarPage` and `PractitionerProfilePage` already follow. Guarded by `Should_Recover_The_Requested_Type_When_The_Facet_Resolves_Late`, which renders with the facet **unset** — every other test on this page sets it first, which is precisely why the suite could not see this.

> **#2825 (Smith QA, 2026-07-15)** — four create-form corrections: (1) **required before optional** — the optional Опис + Обкладинка move from under the title to **below** the required cluster (Дисципліна · Назва · Початок/Кінець · Зал · Місткість, plus series config), matching the §4a order; (2) *(superseded by #5871, below)*; (3) changing **Початок** snaps **Кінець** to a +1h window (`@bind-Value:after`), on real input only; (4) the studio's **default space** (first hall) is preselected in create mode so the required Зал starts satisfied (never in edit mode).
>
> **#5871 (owner ruling, 2026-09-18) — Дисципліна follows Викладач, not the acting user.** #2825's original scoping read "the host's own profile disciplines" as whichever actor was filling out the form — correct only when the host and the teacher are the same person. On prod (Syntez Studio) a staff/admin routinely schedules classes for a roster of instructors, so the field was showing the *staff member's own* (often empty or irrelevant) discipline set instead of the class's actual teacher's. `CreateSlotPage.LoadDisciplinesAsync` now reads the **selected Викладач's** own practitioner profile (`StudioInstructorDto.LinkedActorId` → `IPractitionerClient.GetOwnProfileAsync`), re-run on every instructor change and again once the slot's saved instructor is known on edit-load. Falls back to the full taxonomy — never blocked — when no instructor is chosen yet (a fresh create, before Викладач below it is picked), the selected roster row has no linked practitioner account, or that account has no disciplines set. Дисципліна still renders **above** Викладач in field order (unchanged, #5844): the required-cluster ordering is a separate decision from which actor's disciplines populate the list, and reordering fields to put Викладач first was out of scope for this fix. Changing instructor after a discipline was already chosen clears it if the new instructor's list no longer offers that value, the same "a changed dependency drops a now-invalid selection" rule Зал/Простір-mismatch already documents elsewhere on this page (§6c C) — it is a note-free clear here (no mismatch banner), since an unselected required field already reports itself via the normal DisciplineRequired validation on save.

> **#4795 — Тип/Дисципліна and Простір/Викладач now group in a `.select-row`.** Following
> component-canon.md §2 "Select width & row grouping", each pair of `FlowSelect`s that used to render
> as separate full-width lines at every viewport now sits in a shared `.select-row` (flex, `--select-w`
> per select, wraps below `sm`): Тип події + Дисципліна on one row, Простір + Викладач on the next. No
> field moved position in the reading order; only the row grouping and desktop width changed.
>
> **#6313 — the create form opens with no info notes.** #6272 moved two feed-row hints here as
> always-on `.cs-mismatch` notes («Тип, час, дні — учні зможуть бронювати.» / «Ви — викладач цього
> заняття»); both restated the form's own fields (Тип, Початок/Кінець, recurrence, Викладач), so they are
> deleted along with their resx keys. `.cs-mismatch` is reserved for the **conditional** mismatch notes
> (space mismatch, free-class prepay, trial-no-price) and never renders on a fresh form.

## Behaviour

- Start defaults to the next full hour **in the studio's zone** (`StudioTime.ToDisplay(UtcNow)`), End defaults to Start + 1h — prefilled, not blank. It was the next full hour *in UTC* until #3750, which meant the form proposed a time three hours in the past every evening.
- **#2732** — arriving via a calendar day-click (`?date=`) already fixed the date; both `FlowDateTimeField`s render `TimeOnlyMode="_prefilled"` in that case, dropping the date picker (mobile: native `<input type="time">`; desktop: the popup shows only the time control) so the person isn't asked to re-confirm a day they already picked. Arriving without `?date=` (from the feed's `CreateMenu`, which carries no day context) keeps the full date+time picker on both fields.
- **Every value in a `datetime-local` field on this page is studio wall-clock, at both ends (#3058 → #3750).** Entering the field: `StudioTime.ToDisplay(...)` — this applies to the edit prefill and to the defaults, not only to things that look like "rendering". Leaving it: `StudioTime.TryParseWallClock(...)`. Both ends or neither; that is the whole rule, and the two halves disagreeing is the entire content of #3750.
  - #3058 fixed the parse half and every place that *displays* a time. It missed the **edit prefill**, which wrote the stored UTC instant into the field raw — so opening a class and saving it unchanged moved it back by the zone offset, cumulatively, once per save.
  - The trap is that a form field does not look like a display site; it looks like loading data. It is a display site, and it is the only one that also feeds a write.
- Client-side guard rejects an end time at or before start, and a non-positive capacity, before calling the API.
- **#3351 (owner ruling 2026-07-28)** — Початок carries a `Min` of **the studio's** today 00:00 in **create** mode only (`StudioTime.Today`; it was UTC's today until #3750, which for three hours every evening is yesterday) (day granularity, not minute): a past-started class is unbookable everywhere in the domain, so the domain now refuses one on create too (`schedule.slot_start_in_past`). The `Min` is the picker-level courtesy; the domain guard is what actually enforces it if bypassed. **Edit mode carries no `Min`** — moving/backdating an existing slot is the separate, already-guarded `UpdateTimeRange` rule (freezes only an actual move once the class has started; an unchanged resubmission is a no-op). Supersedes #2836, which had removed the `Min` so a host could backdate a class for attendance/history recording — that need turned out to be the demo seed only (`DemoTeacherRegularCycleScenario`), which now goes through a seed-only `CreateHistoricalScheduleSlotHandler` that bypasses the guard; no user-facing backdating path remains.
- **#2981 — the free-class prepay note.** When the studio has an online provider connected AND a payment-timing policy other than Off, a class left without a price says so under the Ціна field: *this class is free, so online prepay will not be offered*. It is a **note in the `.cs-mismatch` idiom already on this page**, not an error — it never disables save, never pre-fills a price, and never appears on a student surface (from a student's side a free class is simply free). Shown **only** for `BookingPaymentFlowResult.OwnerShouldBeTold`, i.e. only when everything the owner configured is correct and the price is the one thing stopping the charge; a studio with no provider, or one that deliberately chose policy Off, is told nothing, because nothing is wrong. Same reasoning as the space-mismatch hint above it (page-canon §6c C): the system surfaces the mismatch and the human decides.
  - The payment context (policy + connected providers) loads **after** first render and never gates the form — the form stays synchronous-ready per the state table below. Until it arrives, and whenever it fails, the note is simply absent: a create form must not break because a payments query did.
- **#5010 — the trial-no-price note.** A trial is a discount on a *priced* class, never a price-setter for a free one (`TrialEligibilityLookup.ResolveAsync` returns `TrialEligibility.None` whenever the slot itself is unpriced) — so a host who enabled the tenant's trial policy but left this class free gets no trial discount and, without this note, no explanation why. When the tenant's trial policy is enabled AND the typed price is empty/zero, a second note appears under the Ціна field, below the free-class prepay note when both apply: *your trial policy is enabled, but this class has no price, so the trial discount won't apply*. Same `.cs-mismatch` idiom, same rules — a note, not an error: never disables save, never pre-fills a price, never appears on a student surface. Loads on the same after-first-render read as the prepay note above (one `GetTrialClassPolicyAsync` call alongside the existing payment-timing/connections reads) and is absent, not broken, while that load is pending or fails.
- **#3659 (owner ruling, variant 3, 2026-08-07) — creation opens for booking immediately by default.** Before this, every create saved a hidden Draft — nothing published it until the host separately pressed «Відкрити запис» (`Slot.OpenForBooking`) on its card in `/admin/schedule`, and the form gave no signal of this (Zenbook's live-run finding while preparing a two-actor rehearsal: filled every field, pressed create, believed the class was published — the storefront stayed empty). A first fix (an inline hint stating the consequence, same idiom as the free-class prepay note above) was **superseded before merge**: it would have needed a *conditional* default to stay true, reintroducing "I filled it in and it's still a draft, for a reason I have to remember" in a new shape. The actual fix changes the domain default instead — `CreateScheduleSlotCommand`/`CreateSlotSeriesCommand`'s `OpenForBooking` defaults to `true`, so the dock's normal Save opens the class for booking unconditionally. Staying a Draft is the one deliberate exception: an explicit `cs-save-as-draft` `flow-btn-link` action, **create-mode only** (never on edit, which already has a status of its own), right after the cover-image field, ahead of the (dock-rendered) confirm key — never the accidental outcome of the primary Save.
  - The draft key carries its own `display:inline-block; padding:12px 0` in this page's scoped sheet, so it measures **324×36** at 390px rather than the shared `.flow-btn-link` idiom's 324×12 (`display:inline; padding:0`). That idiom is right for a link inside a sentence — «додати викладача» above — and too thin for a save. `inline-block` is the load-bearing half: under `display:inline` the padding paints while the layout box, and so the hit target, stays at the line box. Live-verified 2026-08-07 in both themes at 390px and 1440px, topmost at its own centre.
- On success, navigates back to `/admin/schedule` (no inline confirmation — the list is the confirmation).

## Reopening a draft of a request — `/admin/schedule/new?draft=<SlotId>` (#8266 c)

Boards: `canvas/MyRequestsCalendar.html` (the tap), `canvas/EventOrgReq.html` (the review it lands on). the row in «Календар» is a link only while it is on.

- **What opens.** The teacher's own draft of a request (DEC-373), read through `IHostingRequestClient.GetRequestDraftAsync` — owner-checked, so an unknown, foreign or already-sent draft reads as missing and the page shows «Цю чернетку запиту не знайдено.» over the ordinary blank wizard. The wizard opens in **create** (keys «Назад · Чернетка · Надіслати студії»), never in edit, on «Перевірка» when the draft is complete. An incomplete draft opens on the first step that lacks what a request cannot be sent without — the discipline (1), the time (2), the seats (4) — so a default nobody chose is never sent as if she had.
- **«Чернетка»** saves INTO the draft (`ReviseRequestDraftAsync`); a second save is not a second draft. **«Надіслати студії»** sends THAT draft (`SendExistingRequestDraftAsync`): the studio is the one the stored draft names, the current screen is saved into it first, and a refused send leaves the draft with that content instead of removing it.
- **When it is no longer the same request** — another studio picked in «Організатор», or the format changed (a draft can change neither, DEC-373 / INV-SCH-011) — the save makes a new object and the draft it replaces is removed once that succeeded; a save that failed removes nothing.
- **Not drawn:** a way to delete the draft. `EventOrgReq` has no such key (the calendar's board note mentions it; see pages/calendar/spec.md). Needs a board.

## Seats below the booked count in «Змінити» (#9039, board `EventSeatsBelowBooked`)

A class cannot be saved with fewer seats than people already booked: the edit handler refuses it with `scheduling.capacity_below_booked` (the domain decides, `ScheduleSlot.EnsureCapacityCoversBooked`; the count comes through `ISlotBookedCountReader`, so a series edit judges every following class by its own bookings). Equal is allowed, and only a **change** of the seats is judged, so a class already over its seats can still take a new title.

On the step «Хто й скільки» the refusal is drawn by D45, not as a disabled key: «Місць у залі» takes the error tone (2 px terracotta line, light tint, `aria-invalid`), and under both fields one full-width line with the «!» mark reads «Записано вже 3 — місткість не може бути меншою» (the number is the booked count; no names). The line appears when the field is left with a value below the booked count or when «Зберегти» is pressed, focus goes to the field, it goes away as soon as the value is fixed (D45-V1, V2), and what was typed is never cleared (D45-V6). «Зберегти» stays active (D45-V3); the handler's refusal is the same text, so a value that got past the field is still refused with it at the same place (D45-V7, V8: key → field `Capacity` → text).

## The feed switch inside «Змінити» (#8251, board `EditOverviewFeed`)

Editing an existing class shows «Показувати в стрічці простору / учні побачать заняття у стрічці й на сторінці простору» and its switch (`EventFeedRow`) after «Місця й ціна» and before «Дублювати заняття»: on the wizard's overview (`EventWizardReviewStep`, bound to `EventWizardModel.IncludeInPublicFeed`) and on the studio form. It replaces the «Додати до стрічки / Прибрати зі стрічки» key of the class's dock. The switch changes nothing by itself: «Зберегти» sends `SetSlotIncludeInPublicFeedAsync` for THIS class when the value differs from what the class had (`SlotEditDto.IncludeInPublicFeed`) — a series' edit «for this and the following» does not carry it. Switched off, the class leaves the space's feed and its page and stays for those already booked. The practitioner's form for a class without a venue has no switch: the command is tenant-scoped.

## Clone — `/admin/schedule/new?from=<SlotId>` (#6608)

A **create** page that opens prefilled from an existing slot of the same tenant. The entry point is «Дублювати» on
«Дублювати заняття» inside «Змінити» (#8251, board `EditOverviewClone`: the wizard's overview and the studio form, `EventDuplicateRow`) and, for a class that has begun, `EventDetail`'s dock ([spec](../../../../components/EventDetail/spec.md), *Clone*), never a control on this form. It is a mode
of this page and not a new page: the edit prefill (`LoadForEditAsync`) already reads everything a clone needs, so the clone reuses
that read and differs from edit in exactly two ways — it saves through the **create** path, and it never keeps the original's date.

- **Nothing exists until Save.** Opening the link performs a read only. Abandoning the form leaves no slot, no booking, no draft.
- **Carries over:** Дисципліна, Назва, Опис, Місткість (the saved value, as an override), Ціна, Зал, Викладач, the event type
  (`Class` | `Masterclass`) and the duration (End − Start). The date and the time of day do not — see *Date* below.
- **Never carries over:** bookings and participants (the Учасники block opens empty), the sign-up list and waitlist, the cover
  image (the form opens with no image, as any create does), and recurrence — a slot that belongs to a **series** is cloned as a
  single «Заняття», because its recurrence is the series' own and a clone is one class.
- **Date: BLANK and required (owner ruling, 2026-09-30).** The date is the one thing a clone exists to change, so the form does not
  propose one — Дата and Початок open empty, and saving without choosing a date is refused by the field's own required-validation
  (nothing is created). Тривалість is kept from the original, so End follows as soon as a date and time are chosen. *Rejected
  alternative:* proposing "the next date on the original's weekday" — measured against the demo stand, that landed on the class's own
  next weekly occurrence and the hall-already-booked rule refused the save, so for any weekly class the proposal was never right.
- **Tenant guard:** `from` is resolved through the same tenant-scoped read as edit, so another tenant's slot id yields the
  existing not-found message and an **empty** create form — never a foreign slot's data.
- **Page chrome:** the create title, subtitle and dock («Створити») stay; the type switch (`EventCreateModeSwitch`) is shown as on
  any create. The source class is named in the panel's existing `ContextBadge` («копія · <назва>» — the idiom `?date=` already uses
  for «з календаря»), so the person knows why the form is filled. The title is treated as the host's own, so the #3304/#5606
  default-title composition never overwrites it.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Swaps the whole panel body for a `flow-state-panel[role=alert]` if tenant resolution fails. **#4796** — a Teacher with no studio (no tenant, no collaboration) used to meet a raw context sentence here with no next step, and the dock's Save key stayed live over an empty form, so pressing it anyway reached a downstream tenant-scoped call and surfaced as an unexplained 403. The panel now names the cause and offers **one** CTA (page-canon §"Empty state" caps a state panel at one action) to `/practitioner/collaborations` — the decision surface #4715 already built to distinguish joining a collaboration, accepting a host lease, or hosting your own studio — and the dock's Save key is disabled for the duration, so there is no path from this state into a create call the domain would refuse anyway. |
| validation failure | `DataAnnotationsValidator` + per-field `ValidationMessage` (required/max-length on title; required on start/end/capacity) plus three custom checks in code (invalid start, invalid/earlier end, invalid capacity) surfaced via the shared inline-message slot, not field-level. |
| mutation pending | Submit button swaps label to "Creating…" and disables; no other field lock (a double-submit of *different* values while pending isn't prevented, just the button itself). Since #4796 it is no longer the **only** state that disables the Save key — `forbidden` (above) does too, for a different reason (there is nothing to submit, not that a submit is in flight). |
| mutation failure | Domain errors localized via `DomainErrorLocalizer`; unexpected errors fall back to a generic message. |

## #5606 — seven ergonomics changes from the owner's 2026-09-13 staging walkthrough

Design pass by `flowos-ux-designer`, decisions confirmed by the owner where the change touched a
shared component's own API surface (items 1, 2, 4) or reopened a previously-settled rule (item 3).

1. **Назва is retired as a separate line-field; the panel header shows the composed/typed name.**
   `FlowCreatePanel` gains `TitleEditable`/`OnTitleChanged` (see `../../../components/FlowCreatePanel/spec.md`):
   the header's `<h1>` grows a trailing pencil (`FlowIcon "edit"`) that swaps it for an inline text
   input on click; Enter/blur commits, Escape reverts with no emission. `PanelTitle` is now
   `_model.Title` itself (the same #3304 composition — «\<дисципліна\> · \<викладач\>» while it is
   still the form's suggestion, frozen the moment the host types their own) instead of a static
   "Новий слот"/"Нова серія"/"Новий майстер-клас" string. **The archetype label moves to the
   subtitle** (owner ruling) — `PanelSubtitle` now carries what used to be `PanelTitle`'s content, so
   the header still answers "what kind of thing am I creating", just from the smaller line. **The single-class label reads «Нова подія» / "New event", no longer «Новий слот» (#6650)** — «слот» is internal vocabulary; the venue-less form's subtitle says the same, so the two forms name the same thing the same way. (The series and masterclass labels are unchanged.) In edit
   mode the header shows the slot's actual (loaded, editable) title; the subtitle keeps its existing
   booked-count/"Editing" content, unchanged. `OnPanelTitleChanged` routes an edit straight through the
   existing `OnTitleInput` ownership rule — nothing about #3304's behaviour changed, only where it is
   entered.
2. **The desktop time popup's minute list is stepped to 5-minute increments** (`MinuteStep="5"` on
   both `FlowDateTimeField`s for Початок/Кінець — see `../../../components/FlowDateTimeField/spec.md`),
   cutting the native minute `<select>`'s open listbox from 60 rows to 12. A native `<select>`'s open
   listbox cannot be height-capped by CSS in any engine, so this is the implementable fix rather than
   a popup-height rule; a stored off-grid minute (`:37`, etc.) still displays and round-trips
   unchanged. This steps BOTH minute controls this page can render: the inline pair inside the full
   calendar+time popup (the common path, arriving with no `?date=`) and, when arriving with `?date=`
   (`TimeOnlyMode`), the internal `FlowTimeField`'s own pair.
3. **Місткість is no longer typed; it is read from the selected Зал, with a narrow capped override
   (owner ruling — a slot may still hold fewer people than its hall, never more).** `CreateSlotModel`
   drops `Capacity` entirely. `EffectiveCapacity` = an optional override (`_capacityOverride`, shown via
   a small "Змінити"/"Change" link that reveals a bounded `<input type="number" max="{hall's capacity}">`)
   clamped to, or defaulting to, `SelectedHallCapacity`. **Rendered as ONE compact line** ("Місткість: 20
   Змінити"), not a field-shaped label/value/link stack — the first pass still read as "a big field"
   for a derived default (owner review, 2026-09-14), which the DoD's own "no longer show it as a large
   field" premise had already named. Still sits in the two-up row `FlowFieldRow` gives Ціна, carrying
   `.flow-field` only so it participates in that row's divider/flex rule (which only recognises
   `.flow-field`/`.lf`/`.dtf` — dropping it collided the block into Ціна's label, live-verified
   2026-09-14). Validation order changed: Зал is now checked **before** capacity is derived (capacity
   has nothing to derive from without a hall), so the Hall-required check moved ahead of the
   (now-removed) capacity-required check. Server-side commands are unaffected — the Web layer still
   **#5741 — the row's two halves still had mismatched type scale at 390px.** `.cs-capacity`'s
   compact line sits at 11-13px throughout; `FlowLineField`'s (Ціна's) RESTING/unfocused label is its
   largest state (15px, `var(--text-md)`) — the pairing read as a small line beside an oversized
   placeholder on a brand-new form, which is exactly where staging verification of #5606 found it.
   Fixed page-locally, no shared component touched: `.cs-capacity`'s `padding-top` raised 18px→24px to
   match `.lf-label`'s own resting `top: 24px`, and `::deep .flow-field-two:has(.cs-capacity) .lf-label
   { font-size: var(--text-xs, 11px) }` shrinks only Ціна's resting label — its floated (filled/focused)
   state was already 11px via a more-specific selector in `FlowLineField.razor.css` and is unaffected.
   `:has()` matters here because a first attempt wrapped `<FlowLineField>` in a new `.cs-price` div to
   hang the override on, which silently broke the row's 50/50 flex split: FlowFieldRow's own
   `.flow-field-two ::deep .lf:last-child` rule matched the INNER `.lf` (still last-child of ITS OWN
   parent), not the new wrapper, so the wrapper — the actual flex item — got no `flex:1` and the row
   fell back to content-based sizing (measured live at 132px/218px instead of ~175/175). `:has()` needs
   no new element, so the two-up DOM shape `FlowFieldRow` depends on is untouched.
   **#5792 — leftover after #5741: the label ignored the row's own left padding.** `.lf-label` is
   `position: absolute; left: 0`, and per the CSS spec an absolutely-positioned child's offset is
   measured against its containing block's padding EDGE — i.e. `.lf`'s own border, before any
   padding-left — so it never picked up the `padding-left: 16px` that `.flow-field-two ::deep
   .lf:last-child` (FlowFieldRow.razor.css) applies to Ціна as the row's last field. `.lf-input`, a
   normal-flow child, does respect that padding, so the label sat 16px left of the input's underline
   and flush against the divider on Місткість's side (live-measured at 390px: label x=192, input
   underline x=208). Fixed by adding `left: 16px` to the same page-local `::deep .flow-field-two:has(.cs-capacity)
   .lf-label` rule #5741 already scoped to this row — no new selector, no shared component touched.
   resolves and passes a plain `int capacity`, only how it derives that number changed (per the issue's
   own `Cmd Scope` note: no new command expected).
4. **"+ Add teacher" folds into the Викладач select itself, on desktop, via `FlowSelect`'s new
   `TrailingAction`** (see `../../../components/FlowSelect/spec.md`) — a pinned row at the foot of the
   listbox, always present (not gated on an empty roster: a host adding a *second* teacher mid-form is
   as real a case as an empty one). It is an act, not a choice — no ✓, take-ink text, closes the popup
   and navigates to `/practitioner/instructors/new?returnUrl=…` on click, same as the retired link's own
   target (**navigating away is the whole mechanism for v1** — owner ruling; no round-trip
   pre-selection of the newly-created teacher). The existing inline `.cs-mismatch.cs-add-instructor`
   note (shown only when the roster is genuinely empty) stays as the **mobile fallback only** — a
   native `<select>` cannot carry a non-`<option>` row — hidden on desktop via a `min-width: 768px` CSS
   rule matching `FlowSelect`'s own native/custom breakpoint.
5. **The draft action moves from an inline `flow-btn-link` in the form body into the dock**, as a
   third, secondary key ("Чернетка", ghost weight — `FlowCreatePanel`'s new `OnSaveAsDraft`/
   `SaveAsDraftLabel`, create-mode only) rendered between Скасувати and Створити. The page-local
   `.cs-save-as-draft` CSS (the `inline-block; padding:12px 0` hit-target fix, #3659) and the element
   it styled are retired — the dock key already meets the touch-target law by construction, and
   `SaveAsDraftAsync`'s own logic (create-only, `openForBooking: false`) is unchanged.
6. **Учасники moves up to directly follow Місткість/Ціна (+ its notes)**, matching
   `component-canon.md` §4a's own per-form field-set enumeration, which had always placed Учасники
   right after the numeric pair — the live page had drifted to render it at the very end (after
   Опис/Обкладинка/series-config, outside the `EditForm`) as a side effect of #2247/#2095 inserting
   later optional fields without reconciling that order. No new ruling: the canon already said where
   it goes. Series and Учасники stay mutually exclusive (`!IsSeries`/`IsSeries`), so nothing collides.
   **Опис + Обкладинка pair into one compact row** (`.cs-desc-cover-row`, page-local CSS), **filling
   the row EQUALLY** (`flex: 1 1 0` on both halves, owner review 2026-09-14 — the first pass gave the
   cover a fixed 160px and let the textarea flex, which favoured the textarea's width over the photo's);
   Опис shrinks to 2 rows (`FlowTextarea Rows="2"`), stacking below the `sm` (640px) breakpoint
   `.select-row` already collapses at. **A same-scope selector cannot reach Опис's own root** — Опис
   renders as `FlowTextarea`'s scoped `.lfa` div, a CHILD COMPONENT's root rather than plain markup in
   this page's file, so `.cs-desc-cover-row > :first-child` silently never matched it (flex-grow stayed
   0, live-verified 2026-09-14 as a 169px/455px split instead of 50/50) — the fix is `::deep .lfa`,
   the same `::deep` pattern `FlowFieldRow.razor.css` already uses for `.lf`/`.dtf`, and
   `CreateSlotPageCssGuardTests` now guards the same-scope shape from returning. **Not promoted to a
   component-canon primitive** — no precedent existed for pairing dissimilar control types (upload +
   textarea) in one row, and generalising it to every photo+description pairing in the
   product (Venues' hall photo, etc.) is a separate, not-yet-made call.

## #5844 — mobile-first block redesign + progressive disclosure

Design pass from the owner's continued 2026-09-13 walkthrough thread (same parent epic #5589 as
#5606/#5741/#5792). Two decisions below needed an explicit owner call before implementation because
they directly overlapped #5606's own owner ruling; both were resolved in this same session rather than
deferred.

**Breakpoint — reconciled to the EXISTING 640px `sm` token, not a new 720px one.** The originating
request named 720px for the new two-up groupings; the owner's own answer during scoping was "do it
consistently with the rest of the form" — so every new two-up row in this pass collapses at the same
`min-width: 640px` `.select-row`/`FlowFieldRow` already use, rather than introducing a second
breakpoint value on one page.

**Місткість — resolved as the hybrid, not a reopened typed field.** #5606 (owner ruling, six weeks
prior) deliberately removed Місткість as an always-typed field; #5844's own request asked for exactly
that field back. The owner's resolution: **keep #5606's derive-from-hall + capped-override model
unchanged**, and apply #5844's *visual* ask — a real 48px-tall input, same weight as Ціна — to the
override control itself, once revealed via "Змінити". `EffectiveCapacity`, `SelectedHallCapacity`, and
the hall-clamp rule are untouched; only `.cs-capacity-input`'s markup/CSS changed (`inputmode="numeric"`
added, sized and styled to match `FlowLineField`'s height instead of a 60px inline text run).

**Block layout.** Mobile-first, single column; the new two-up rows below activate at 640px (per the
breakpoint decision above):

1. **Дата** — its own full-width control (`FlowDateTimeField DateOnlyMode="true"` bound to `_model.Start`,
   see `../../../components/FlowDateTimeField/spec.md`), replacing the combined date+time picker this
   field used to share with the time.
2. **Початок | Тривалість** — two-up. Початок is `FlowDateTimeField TimeOnlyMode="true"` bound to the
   SAME `_model.Start` (the calendar-prefill split, #3943, generalized from a `?date=`-only exception
   into this page's default field shape — see the FlowDateTimeField spec update). Тривалість is a new
   `FlowSelect` of common durations (30/45/60/75/90/120 minutes); its selection recomputes `_model.End`
   as Start + duration whenever `_manualEndOverride` is off. A computed **«до HH:MM»** hint (studio wall
   clock, `StudioTime.ToDisplay`) sits beside the select. A **«змінити вручну»** `flow-btn-link` reveals
   the pre-existing raw Кінець `FlowDateTimeField` (unchanged, full datetime — correct even across a
   duration that crosses midnight, which a time-only override could not represent); turning the override
   back off recomputes End from the duration again, discarding whatever the manual field held.
3. **Викладач | Простір** — reordered (teacher first). See `component-canon.md` §4a's #5844 entry for
   the restated rationale — this reverses #3261's original "де · хто" order, deliberately, not silently.
4. **Місткість | Ціна** — unchanged pairing, hybrid capacity control (above).
5. **Warnings merge.** `ShowFreeClassPrepayNote` / `ShowNoProviderPrepayNote` / `ShowTrialNoPriceNote`
   (#2981/#5010/#5571) render as **one** `<p class="cs-mismatch">`, concatenating whichever apply into a
   single sentence instead of up to two stacked paragraphs, and only once the Ціна field has been
   touched (`_priceTouched`, set on its first `onblur`) — not unconditionally on every render, which is
   what made the two-paragraph stack feel heavier than an advisory note should. The underlying resolver
   conditions (`BookingPaymentFlowResolver.Describe`, `TrialEligibilityLookup`) are unchanged; only the
   rendering merges.
6. **Учасники and Оформлення move into `FlowAccordion` sections** (`../../../components/FlowAccordion/spec.md`),
   collapsed by default in create mode.
   - **Учасники's accordion has no edit-mode default-open case.** This section is scoped `!IsSeries &&
     !IsEdit` — it has never rendered in edit mode at all (editing changes the event, not its roster,
     per this page's own `EditForm` comment) — so #5844's open question 5 ("default open when attendee
     count > 0 in edit mode") does not apply here; there is no edit-mode render of this section to
     default open. Recorded as a finding from implementation, not assumed at planning time.
   - **Оформлення defaults open in edit mode when a cover already exists** (`_coverImagePreview is not
     null`, i.e. an uploaded cover, or `InheritedHallPhoto is not null`, i.e. the hall's own photo is
     standing in) — resolving open question 5 for the one section it actually applies to. Create mode
     always starts collapsed.
   - **Обкладинка's preview shrinks to a 96×64 thumbnail + Add/Replace button row**, from the existing
     16:9 tile. The "hero 312×175" premise named in the originating request does not describe anything
     on THIS form (open question 3) — nothing here ever rendered at that size; it may describe
     `pages/me/event/[SlotId]/spec.md`'s own hero, a different surface downstream of this cover. This
     spec states the size change as "shrinks the existing tile", not "from 312×175", to avoid asserting
     a premise this page never had.

## Online format — «Формат: Офлайн | Онлайн» (#6978, DEC-163)

A class whose venue is a link. The create form answers «де» one of two ways, so the choice sits
directly above the «Викладач | Простір» pair it re-answers.

- **Control.** A two-segment `FlowSegmented` (`Filled`), label «Формат», segments «Офлайн | Онлайн», «Офлайн»
  selected. It renders only when the form is a **create** (`CanChooseFormat`), for a **class, master class, series or
  Individual session** (DEC-171): never in edit (INV-SCH-011 fixes the format at creation — a host cancels and
  recreates). An online Individual keeps its capacity stepper locked at one; the host-typed online capacity
  field is for the other types. A **series** carries the format too (DEC-163 slice 5): one
  link for every occurrence, no hall, the Pro gate asked once for the whole series.
- **Online swaps the room for a link.** Простір (and its mismatch hint) is replaced by one required
  `FlowLineField` «Посилання на кімнату» (`name="slot-meeting-link"`, `type="url"`) in the same
  `op-row` slot. The link is validated by the aggregate (https, public DNS host — INV-SCH-008/009), so
  the form only checks it is present; a refused link comes back as the localised `schedule.meeting_link_*`
  message in the status line. No hall photo stands in for the cover while online (`InheritedHallPhoto`
  needs a hall).
- **Capacity is typed.** With no hall there is no hall ceiling (DEC-163 rule 7): Місткість becomes a
  number `FlowLineField` (`name="slot-capacity-online"`, default 10) instead of the hall-bound stepper.
- **Open without Pro, limited by the week (#12412, DEC-222).** The «Онлайн» segment is never locked. While it is chosen, the indicator «Ліміт» (`EventWizardQuotaIndicator`,
  board `EventWhereQuota`) sits on the line of the caption «Формат». The week is the studio's, for the week of the chosen start; a series is asked about as its anchor and
  shape and shows its first taken week. It is read again on a change of format, type, start or series shape. A taken week turns the dock's main key into «Активувати Pro»,
  which leads to `/admin/settings/billing/plans`; «Чернетка» stays, and the server refuses it by the same count. A failed read, or a series whose end is not filled in,
  shows nothing and blocks nothing.
- **Refusal.** `platform.quota_exceeded.online_classes` (and `platform.pro_required`) show their localised sentence plus a «Перейти на Pro» link in the status line —
  `/admin/settings/billing/plans` for a studio, `/practitioner/settings/billing/plans` without a tenant (#11976).
- **Pre-fill from the studio's default (#6957, DEC-165).** On a **create** the form reads the studio's default format and room link once (`IClassDefaultsClient.GetForStudioAsync`; a failed read leaves the form as it was). An Online default selects «Онлайн» and fills «Посилання на кімнату»; a saved link under an in-person default fills the field but leaves «Офлайн» selected, so choosing Онлайн shows it already there. The values are ordinary form state — the host edits either freely and nothing is written back. Never on edit, never on a clone (a clone already carries its source), never for an Individual session. Only the studio's default is read here; a teacher's venue-less class is created on another page.
- **Not here.** Repairing a dead link on an existing class (for a series, one occurrence at a time until a
  series-wide repair exists) are separate slices (the recurring *template* aggregate was retired, DEC-168 — the «Серія занять» block here is the way to make a recurring online class); the segment is not drawn in `./mockup.html`, which
  is already known stale (see the drift note above).

## Individual session — «Індивідуальне» (#6766)

Second slice of #6763. The existing **Тип події** `OptionPicker` gains a fourth option, **«Індивідуальне»** (`PublicResource` `Feed.EventTypeIndividual`, the same vocabulary as the other three), value `individual`, mapped to `ScheduleEventType.Individual` (#6765). No new component.

- **One seat.** Choosing it fixes **Місткість at 1**: the stepper reads «1» and both its keys are disabled (`EffectiveCapacity` returns 1 whatever the hall's number is — INV-SCH-006 is the domain's rule, this is the form agreeing with it).
- **At most one participant.** Учасники stays in the form (create mode) but `FlowParticipants` takes a new `MaxCount` parameter (an existing component, one nullable parameter): at 1 the add-row disappears once a person is added. A group form is unaffected (`MaxCount` null).
- **Named or open (owner decision 1).** Saving **with** a participant creates the slot **by invitation** (`ByInvitation: true`, INV-SCH-007 — absent from every public listing) and books that client through the existing `BookParticipantsAsync`. Saving **without** one creates an open one-seat slot, listed and bookable like any other. A group type never sets `ByInvitation`.
- **Host only, like the other non-class types.** A Teacher-facet caller does not see the picker and is coerced to «Заняття» (`EffectiveType`); a teacher without a studio uses `/practitioner/events/new`.
- **Series excluded.** Individual is never part of a recurrence group; the recurrence block is shown only for «Серія занять».

### URL prefill — date, time, student

`?date=YYYY-MM-DD` (existing), **`?time=HH:mm`** (new, moves Початок's time of day and keeps the form's duration) and **`?student=<ClientId>`** (new — the CRM client's id, owner ruling 2026-10-01; the resolution from a platform actor to a CRM client is the caller's, #6769). `?type=individual` preselects the type. The student is read tenant-scoped through `ICrmAdminClient.GetClientAsync`: an unknown or foreign id adds nobody and leaves the ordinary form. A successful prefill adds the client as the participant, expands Учасники, highlights Початок (`Prefilled`) and shows the panel badge «із запиту · <ім'я>» (the `ContextBadge` slot, same as «з календаря»). Nothing exists until Save.

## Discrepancies / backlog

- ~~**Time-zone reasoning may diverge from the list page**~~ — **CONFIRMED and fixed** (#3058, then #3750). It was a real defect, and this line is worth keeping as a record of how it went: the discrepancy was written down here, correctly, complete with the observation that the form's own "studio time" copy contradicted the code — and then carried for two releases as "not confirmed from this spec pass alone", because nobody ran the one measurement that would have settled it. Opening a class and pressing save was all it took. **A spec that names a suspicion and stops is only as good as whoever measures it**; if a line like this appears again, the next step is a measurement, not another pass.
- No skeleton/loading state needed here (the form is synchronous-ready on load) — consistent with page-canon, not a gap.


## #7170 — group order, add-from-picker, time kept on date change

Canon: `component-canon.md` §4a-event. On this form:

- Controls follow the shared order, **without group captions since #7208** (the captions «Що» / «Коли» / «Де та з ким» / «Умови» / «Оформлення» are removed): Організатор · Викладач (raised from the old «Де та з ким» group) → Тип, Дисципліна → Дата · Початок | Тривалість, series → Формат, Простір / Посилання → Місткість, Ціна, Учасники → Опис, Обкладинка. Before, Тип/Дисципліна sat above the `EditForm` while the rest was inside it, and Формат floated between the time block and Викладач.
- Online Формат is not locked: see «Online format» above (#12412 replaced the Pro lock of #7170 / #7208 on this form; #12409 on the venue-less one).
- **Викладач** and **Простір** pickers both carry the add action. It opened a sheet (`QuickAddInstructorSheet`, `QuickAddHallSheet` — the latter deleted with the flat form in #10828 layer 7f-2) instead of navigating — the paragraph above that says the form «survives the trip» is superseded: nothing is left, there is no trip. The new entry is selected on success.
- The add action in inline mode is its own row under a hairline, in the accent ink with a plus (not a small text link at the chips' edge).
- Changing Дата never changes the time already set. A time chosen BEFORE any date is held (`FlowDateTimeField.PendingTime`) and applied when the date is picked, instead of the 09:00 default.

## «Обрати новий час» — the date-and-time mode of the edit form (#7347, DEC-385)

A class moved after an alarm waits for its host to choose the new time (`ScheduleSlotStatus.MovedPending`). By the owner's ruling of 2026-10-28 there is **no second surface for it: this form, in a date-and-time mode** — `?newTime=1` on this route, opened by the key «Обрати новий час» of the class sheet, of `EventDetail` and of the «Потребує дії» item. Boards: `EditWhenMoved` (the hall is free), `EditWhenMovedBusy` (it is not).

- It is the step «Коли» and nothing else (`MovedClassNewTimeForm` over `EventWizardWhenStep` in its `NewTimeOnly` mode): the date strip, the start, and the length as a read-only row — a moved class keeps its length (`schedule.moved_class_length_changed`) — and **no repeat**.
- The date opens filled **a week on, the same time** (`SuggestNewTimeQuery`: the time the class had plus 7 days, stepped on a week at a time until it is ahead) with the line «Через тиждень, той самий час: зал вільний.» when its hall and instructor are free then; when they are not, **no date is chosen** and the line says «Зал зайнятий через тиждень. Оберіть іншу дату.»
- The dock is «Назад · Обрати». «Обрати» is disabled until there is a date, in the disabled look of D41 (dashed, no `opacity`) with its reason in words one line above the dock: «Оберіть дату».
- Saving calls `ChooseNewTime`, which holds the new time to the same hall and instructor check as any edit of a class's time; the class returns to booking at that time, the calendar is told (`ScheduleUpdated`), the booked are told (`booking.class_new_time`) and the host's item closes.
- A class with no studio opens the same form on the practitioner's route (`/practitioner/events/{SlotId}/edit?newTime=1`), addressed by the owning actor, with no tenant.
