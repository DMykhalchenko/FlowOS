# Инвентаризация легаси — слой 0 эпика #10828 (2026-11-18)

Trace ID: TRC-UI-AUDIT-LEGACY-INVENTORY-001 · задача [#10828](https://github.com/DMykhalchenko/FlowOS/issues/10828) · решения владельца 18.11: D52-E14 (один лист занятия из любого входа, `SlotDetail` складывается в `EventDetail`) и D52-D1 (на ≥1024 панель вместо модальных окон).

Легаси = всё, что рисует старое тело или страницу, когда для маршрута, компонента или состояния в `board-index.md` есть ратифицированная доска. Этот файл — слой 0: таблица «компонент / страница × роль × вход × шаг → что рисуется сейчас → доска → вердикт» до любого кода.

**Предел измерения, как он есть.** Все вердикты — статические: чтение разметки/CSS и текстов досок; пиксели не сверялись, тёмная тема досок не открывалась, живой пробег на staging в этом слое не делался. Слова «совпадает» значат «структура и тексты совпали». Флаги — по `docs/process/feature-flags.md`, который может отставать от живой конфигурации. Не просмотрено: около 130 маршрутов с досками (раздел 4).

Колонка «≥1024: панель / модальное / модальное поверх модального» (D52-D1) — раздел 5, по компонентам; списки «окно открывает окно» там же.

## Слои стека (решено заранее; каждый слой удаляет один класс легаси целиком)

| # | Слой | Что удаляется |
|---|---|---|
| 0 | Инвентаризация (этот файл) | — |
| 1 | `EventDetail`: шаги × роль и тело после запечатывания (#10770 — его слой 1, не отдельная задача) | старое тело (L183–1644) вокруг шагов и для ролей, у которых есть доска |
| 2 | `SlotDetail` складывается в `EventDetail` (`EventOwnerView`), док по `EventOwner*`; «Прибрати з фіду» → переключатель в «Змінити» (`EditOverviewFeed`) | `SlotDetail.razor` целиком |
| 3 | D52-D1: `FlowSheet` на ≥1024 — панель по умолчанию, подшаги внутри панели; `HallRules` / `HallEvening` после ратификации досок | центрированные модальные формы/детали, окна поверх окон |
| 4 | Деньги: `DebtDetail`, `OrderDetail`, `HostLeaseDetail` по доскам; для `PaymentDetail`, `CreditDetail`, `RentChargeDetail` — доски от владельца | старые тела |
| 5 | Люди: `StudentDetail`, `WaitlistDetail`, `BookingDetail` (ячейки помечены на удаление #8329), `LearningPathDetail`, остальные по доскам | старые тела |
| 6 | Маршруты: плоские формы за флагами мастеров, `/s/{slug}` `.sh-shell`, контент-страницы, `phone-claim`, `FlowCard`, `OldPhoneScreen`, старые `mockup.html` | ветки за флагами и 7 mockup рядом с досками |
| 7 | Закрытие: grep по старым компонентам и CSS-классам = 0 + контрольный grep, находящий живой компонент | — |

Редиректы-сироты остаются до 2027-01-31 (решение уже принято).

## 1. Детали занятия: `EventDetail` и `SlotDetail`

Входы в лист занятия хоста (`<EventDetail`/`<SlotDetail` в `src/Web`): `FeedPage` (ячейка «Розклад» → `SlotDetail`, остальные строки → `EventDetail`), `CalendarPage` (`EventDetail`), `/me/event/{SlotId}` (`EventDetailPage` → `EventDetail`); уведомления ведут в `EventDetail`/панель. Один и тот же класс из разных входов даёт разное тело и разный док — это и есть дефект D52-E14.

| компонент | вход | что рисуется сейчас | доска | вердикт |
|---|---|---|---|---|
| `SlotDetail` | FeedPage:1597, только «Розклад» хоста | шапка человека-ведущей «Василь Присів · Викладач», карточка «Початок / Тривалість / Кімната / Місць» (у индивидуального «Учасник»), блок «Вартість», бейджи, «Записані» (3 строки + «Ще N»), баннеры тревоги/«перенесено»; док собственный: «Прибрати з фіду», «Скасувати», в ходу «Назад · Пауза · Змінити» | SlotOwnerAdd, SlotPause, SlotPaused, SlotMovedPending, SlotAlarm, EventDesk, DeskSlotMovedPending — все с телом `EventOwner` (шапка простору «Простір · через 2 дні», название, «день · час · зал», «9 / 12 записано · 2 700 ₴ оплачено · 2 у черзі», ряд «Веде … Замінити», «Записані + Додати», строки учеників) | ОТЛИЧАЕТСЯ целиком: ни шапки человека, ни карточки, ни блока «Вартість» на досках нет; док досок: до начала «Розсилка · Змінити · Скасувати», идёт «Розсилка · Пауза · Відмітити», пауза «Розсилка · Відновити · Відмітити» (D52-E14) |
| `EventDetail` (тело None по ролям) | `/me/event/{id}`, календарь, лента | владелец/ведущая-гость, подписчик, очередь, ученик без записи — свои виды; «остальные» (записанная ученица при выключенном флаге, черновик, индивидуальное, без студии, начатое/отменённое/черновик для не-хоста) — старое тело | EventOwner*, EventTeacher, EventFollower, EventQueue, EventStudent*, BookedSheet*, EventOwnerPast/Started/Cancelled/Draft | ОТЛИЧАЕТСЯ (частично) |
| `EventDetail` (шаги) | те же | вокруг панели каждого шага рисуется старое тело (шапка, карточка, цена, баннеры) | см. `audit-eventdetail-steps-2026-11-18.md` — таблица «Шаг × роль» | ОТЛИЧАЕТСЯ (общий недостаток, #10770) |

Ряд «вход» для листа занятия — отдельная колонка, которую слой 1/2 обязан заполнить регрессионным тестом (роль × вход × шаг → не легаси): feed-строка, «Розклад», календарь, уведомления, `/me/event/{id}`.

## 2. Деньги — Money components (static, structure and uk text only, no pixels; one entry each: FeedPage selection chain; none branches on a user role)

| component | entry | branches on | board(s) | verdict | evidence |
|---|---|---|---|---|---|
| PaymentDetail | FeedPage:1561 | status (pending online / pending / refund owed / settled) | `Payments` (list only) | NO BOARD for the detail (RefundSheet is another sheet) | PaymentDetail.razor:26-236; Payments.html |
| DebtDetail | FeedPage:1475 | cancel step, partly settled | DebtDetail, DeskDebtDetail, DebtCancel, DeskDebtCancel | DIFFERS (structure only): code has method radios, status badge, other primary label; lacks avatar, «Створено» row, «Нагадування — не частіше за раз на добу» row; board primary «Прийняти» | DebtDetail.razor:46-96,163-173; DebtDetail.html |
| CreditDetail | FeedPage:1494 | none | `Payments` | NO BOARD (no «Переплата» in any canvas file) | CreditDetail.razor:24-55 |
| OrderDetail | FeedPage:1620 | cancel step, CanCancel, status | Shop, ShopIssue | DIFFERS (structure only): board has order number, «Оплата — при видачі», «Як платить» radios, «Видати»; code has total hero, status badge, no payment rows | OrderDetail.razor:44-72,129-139; ShopIssue.html |
| RentChargeDetail | FeedPage:1486 | due / waiving / status | RentLedger, RentCancel (list and another sheet) | NO BOARD for the detail | RentChargeDetail.razor:24-65 |
| HostLeaseDetail | FeedPage:1502 (landlord), :1514 (grantee) | Side, status, ending | none (RentRequest is a rent REQUEST for a hall, RentLedger the payments of rent — checked 19.11) | NO BOARD: the index row is now «нет доски» (layer 6a); the owner may draw the lease detail | HostLeaseDetail.razor:36-207 |
| MembershipDetail | FeedPage:1615 | status | MembershipSheet(+Suspended, Extend), Desk* | MATCHES (structure only); code adds a «Візитів не лишилось» badge | MembershipDetail.razor:25-62 |

Summary: 1 MATCHES, 3 DIFFERS, 3 NO BOARD. Dark theme boards not opened.

## 3. Люди — People / relations components (static, structure and uk text only, no pixels). Entry: FeedPage selection chain unless stated.

| component | entry | board(s) in index | verdict | evidence |
|---|---|---|---|---|
| ClientDetail (wraps CrmClientDetail) | FeedPage:1576 «Клієнти» cell; ClientDetailPage.razor is only a redirect | StudentCard, StudentCardMore, StudentCardNoContact, StudentCardEdit, StudentCardNoAccount; Desk: DeskStudents, DeskStudentCardMore | MATCHES (structure only) with 3 deviations: «Ще» is added for every non-erased card (StudentCardNoAccount says no «Ще» anywhere); the invite-link block is on no board; the note is edited inline on the card, the board has it in the edit sheet | ClientDetail.razor:69-71,79-100,280-300 |
| CrmClientDetail | only inside ClientDetail.razor:58 | StudentCard, StudentCardNoContact, DeskStudents | MATCHES (structure only); extra quiet status line for non-active clients (the code comment admits the board does not draw it); eyebrow position differs between phone and desk boards | CrmClientDetail.razor:17-33,55-112 |
| StudentDetail | FeedPage:1452 teacher «Нові учні» row | StudentCard, StudentCardNoContact, DeskStudents (index does not map MyStudentCard here) | DIFFERS: boards draw the studio card or MyStudentCard (Написати, Подзвонити, Відвідування, Наступне, Навчання, Записати на план, «Прибрати» inside «Ще»); this sheet draws history, «Канал», «Привітати» that no board draws. A separate TeacherStudentCardPage says it implements MyStudentCard (body not checked) | StudentDetail.razor:26-31,97-110,153-165 |
| EnrollmentDetail | FeedPage:1551 «Навчання» cell | StudentCard, DeskStudents | NO BOARD for this sheet (step list, withdraw); Learning.html is the list only | EnrollmentDetail.razor:37-96 |
| PractitionerDetail | FeedPage:1459 «Викладачі» and favourites (studio, student or teacher viewer) | TeachDiscPublic, PublicProfile, DeskPublic (the public /p page — another surface) | NO BOARD for this sheet; studio-mode collaboration actions resemble Collaboration*/LeaderSheet (UNSURE whether they cover them) | PractitionerDetail.razor:49-84,275-313,726-870 |
| SpaceDetail | FeedPage:1469 «Простори» cell, teacher facet | SpacePublic, DeskSpacePublic (the public /s page — another surface) | NO BOARD; no board has «Зайняти» / «Вільне» | SpaceDetail.razor:26-47,109 |
| WaitlistDetail | FeedPage:1569 «Черга» cell, host facet | TakeSeat, EventQueue (the student's own queue) | DIFFERS (host-side entry vs student's state); board-index rows 155/157 mark the «Бронювання» and «Черга» cells for removal (#8329) while code still renders them | WaitlistDetail.razor:23-47; board-index.md:155,157 |
| BookingDetail | FeedPage:1588 «Бронювання» cell | Booked, BookedSheet*, DeskBooked*, CancelDone (the student's booked-class sheet) | DIFFERS: client-facing admin view of a booking, none of the board blocks; the cell itself is marked for removal (#8329) | BookingDetail.razor:26-165 |
| CollaborationRequestDetail | FeedPage:1526 teacher «Запити» | SpacePropose, LeaderSheet (other surfaces); nearest: FindSpaceSentSheet (index row 126, not mapped here) | NO BOARD at the mapped rows; vs FindSpaceSentSheet the code lacks the «Напрями» row and the «Сторінка» key and adds a note line | CollaborationRequestDetail.razor:30-52 |
| SessionInterestDetail | FeedPage:1534 practitioner and student «Запити» | Demand (host's anonymised aggregate) | NO BOARD for a named request | SessionInterestDetail.razor:37-72,157-204 |
| LearningPathDetail | LearningPathsSettingsBody.razor:68 only (not FeedPage) | Learning (student's plans list); settings board LearningPlanEdit (index row 82) | DIFFERS from the board of the same click: board draws «Кроки», «+ Додати крок», dock «Готово»; sheet shows enrolled people | LearningPathDetail.razor:30-72; board-index.md:82,321 |

Summary: 2 MATCHES, 4 DIFFERS, 5 NO BOARD. For the NO BOARD and some DIFFERS rows the index maps a board of a different surface (public /p or /s page, the student's own view, an admin card), so the index mapping itself is wrong or missing for those components.

## 4. Маршруты — Routes with a ratified board where an old design or path remains (static; structure and uk text only). Not examined: ~130 other board-backed routes.

| route | page file | board(s) | old mockup | what the page draws that the board does not | verdict |
|---|---|---|---|---|---|
| /me/event/{SlotId} | Student/EventDetailPage → Shared/EventDetail.razor | EventOwner*, EventTeacher, EventQueue, EventStudent*, BookedSheet*, EventOwner Past/Started/Cancelled/Draft | none | old body is still the final `else` (L183–1644): person row, place block, «Вартість», «ПОЧАТОК/ТРИВАЛІСТЬ/ЗАПИСАНІ»; still old: booked student, individual class, studio-less class, started/cancelled/draft for a non-host, every step (see audit-eventdetail-steps-2026-11-18) | DIFFERS (partial) |
| /me/feed | Student/FeedPage.razor | Actual*, Main, Feed*, DeskActual*, ActionItem boards | none | `FlowCard` (2026-07-09 person-focus layout) for every non-class item and for classes when `Release.Feed.ClassRow` is off; not compared block by block | UNSURE |
| /settings (student «Дисципліни») | Settings/SettingsPage → *Body | Settings, SettingsPlace*, SettingsDiscLearn(+Dark) | ~~pages/me/settings/disciplines/mockup.html~~ removed (layer 6a) | flat chip cloud vs board «Обрано N з 10», search, «Обрані вами», folds; other bodies UNSURE; board-index L110 still says «ждёт доски» | DIFFERS / UNSURE |
| /calendar | CalendarPage → FlowCalendar | Calendar, CalendarMonth, DeskCal* | none | `OldPhoneScreen` and the flag deleted (layer 6d); `fcal-lines` and the calendar-text preference deleted (layer 6e) | UNSURE |
| /practitioner/schedule, /admin/schedule, /admin/payments, /me/bookings | redirect pages | Main / DeskSpace / feed rows | none | no body of their own | MATCHES (redirects) |
| /admin/clients | — | — | — | route does not exist | n/a |
| /s/{slug} | Public/StudioPublicHomePage | SpacePublic, SpaceSched, SpaceTeachers, SpacePlans, SpaceCond, SpaceHalls, DeskSpacePublic* | none (spec) | below 48rem draws new `PublicHero` AND the old `.sh-shell` (inline «Про студію», gallery, «Абонементи», «Викладачі», «Сторінки», «Умови»); same content also as sheets | DIFFERS (phone) |
| /admin/schedule/new, /{id}/edit | Scheduling/CreateSlotPage | EventForm, EventWhen, EventWhere*, EditOverview*, DeskEditOverview | none | flat `FlowCreatePanel`+`EditForm` for series, off-site, clone, or flag off | DIFFERS (partial) |
| /practitioner/events/new | Practitioner/CreateVenuelessEventPage | EventForm, EventWhen, EventWhere* | none | ALWAYS the flat form (no wizard branch) + `EventCreateModeSwitch` | DIFFERS |
| /practitioner/events/{id}/edit | Practitioner/EditVenuelessEventPage | EditOverview, EditWhen, EventDesk | none | flat `EditForm` fallback when a wizard flag is off | DIFFERS (partial) |
| /practitioner/venues/new | Practitioner/CreateHallPage | Venues, HallRules, … | none | ~~flat hall form with `returnUrl` or `Release.Spaces.PremisesWizard` off~~ — deleted (layers 6g, 6h): the wizard returns to `returnUrl` | the wizard |
| /bring-flowos | Public/ConversionFormPage | BringFlowOS, BringFlowOSError, BringFlowOSDone | none | old locale-density form is the `else` of `OwnerRequest` | DIFFERS (flag-off branch) |
| /account/phone-claim | Account/PhoneClaimPage | PhoneClaim, PhoneClaimNo, PhoneClaimDone, DeskPhoneClaim | ~~pages/account/phone-claim/mockup.html~~ removed (layer 6a) | board has a 52px «Номер \| +380 •• ••• 12 34» row; page puts the number only in the sentence | DIFFERS (one block) |
| /admin/content/new | Admin/Content/CreateContentPage | ContentNew(+Dark), DeskContentNew | ~~pages/admin/content/new/mockup.html~~ removed (layer 6a) | slug always editable; board «Посилання: …/pages/… · змінити»; extra FlowFormSummary | DIFFERS |
| /practitioner/content/new | Practitioner/ContentHub/CreatePlatformContentPage | ContentNew | ~~pages/practitioner/content/new/mockup.html~~ removed (layer 6a) | slug as on the board; ContentBlockEditor has «нет доски» | UNSURE |
| /admin/content/{Id}, /practitioner/content/{Id} | Admin/Content/EditContentPage, ContentHub/EditPlatformContentPage | ContentEdit(+Dark), DeskContentEdit | ~~pages/.../[Id]/mockup.html~~ removed (layer 6a) | board: «Стан · Чернетка · Опублікувати», «Адреса», «SEO-метадані ›», «Заархівувати»; page: live-warning note, `<details>` SEO, «Lifecycle» h2 with buttons and Так/Ні | DIFFERS |
| /me/account | Account/AccountPage | MeOwner*, MeStudent, DeskMenuPlaces*, Profile, NavProfile | none | stays on NavProfile until layers 2–3 per board-index L107 | UNSURE |
| /me/notifications | Notifications/NotificationsPage | Inbox, Reply, InboxDark, DeskEvents, InboxEmpty, WhatsNewSheet, SwipeInbox, InboxDelivery* | none | not compared | UNSURE |

### Old branches still in code behind release flags (flag state from docs/process/feature-flags.md, may be stale; each has a removal deadline 2027-01-31..2027-03-31)

| flag | old branch | where | prod |
|---|---|---|---|
| Release.Scheduling.EventWizard / EventWizardSelf | flat class form, flat venue-less form, EventCreateModeSwitch | CreateSlotPage, CreateVenuelessEventPage, EditVenuelessEventPage | on since 2026-11-08 |
| Release.Spaces.PremisesWizard | flat hall form | CreateHallPage L28 | on — flag, the 4-step `/onboarding/host` form and the flag gates deleted (layer 6g); the flat hall form deleted in layer 6h (the wizard returns to `returnUrl`) |
| Release.Calendar.PhoneBoards | OldPhoneScreen, old week header and FlowCard list | FlowCalendar L1111-1115 | on — flag and branches deleted (layer 6d) |
| Release.Calendar.FollowerDetail / StudentDetail | old per-role EventDetail branches | EventDetail L183–1644 | on |
| Release.Shell.DesktopRail / MenuBoard | old header+dock, tile-grid launcher | MainLayout, FlowDock, LauncherSheet, FlowRail | on |
| Release.Menu.OwnPages | «Плани навчання», «Мої викладачі» as settings categories | LearningPathsPage, MyTeachersPage, SettingsPage | off |
| ~~Release.Conversion.OwnerRequest~~ | ~~old form~~ | removed (layer 6b); the e-mail branch of `POST /public/conversion`, its command and handler removed (layer 6i) | — |
| Release.Attendance.WhoCameSheet | old Present/Absent rows | EventDetail ~L4945 | on — flag and the student rows' buttons deleted (layer 6f) |
| Release.Feed.ClassRow | person-focus FlowCard for classes | FlowCard L13,L37 | on |
| Release.Practitioner.DisciplinesBoard | flat chip list | SettingsPage L178 | on — flag and `TeacherDisciplinesSettingsBody` deleted (layer 6c) |

### mockup.html still present: 12 (was 19)
The 7 that sat next to a spec whose route/component HAS a board — pages/account/phone-claim, pages/admin/content/new, pages/admin/content/[Id], pages/practitioner/content/new, pages/practitioner/content/[Id], pages/me/settings/disciplines, components/FlowUpload — were deleted in layer 6a (the board wins; a mockup is not a source).
12 sit next to a spec whose index row says «нет доски» (the mockup is the only source until the owner draws): pages/account/sign-out, pages/telegram-miniapp, pages/payments/mono-terminal/return; components ContentBlockEditor, DisciplineGate, FlowAccordion, FlowAppView, FlowCheckbox, FlowDataGrid, FlowLoadingScreen, Gallery, TerminalChargeSheet. Two dangling spec references to deleted mockups: components/EventTimingFields, pages/admin/settings/billing/plans.

### board-index rows that say «нет доски» (22; for the owner)
Routes (7): /account/sign-out (L61), /telegram-miniapp/ (L69), /practitioner/profile (L136, route removed D52-P10 → /p/{slug}), /practitioner/content (L141, editor), /practitioner/overview (L160, desktop and empty state), /admin/content (L194, list «Сторінки студії» and editor), /payments/mono-terminal/return/{paymentId} (L229).
Components (15): DisciplineGate (L266), TerminalChargeSheet (L325), FlowSwitch (L341), FlowCheckbox (L344), FlowButton (L346), ContentBlockEditor (L354), FlowDataGrid (L356), FlowAppView (L371), FlowLoadingScreen (L378), FlowSkeleton (L379), FlowSpinner (L380), FlowRing (L382), FlowAccordion (L383), FlowIcon (L385), Gallery (L393).

## 5. D52-D1 — окна на ≥1024 px (статически, по разметке и CSS; поведение на 1440 не запускалось)

Ключевой факт: `FlowSheet` с 600 px — центрированное модальное окно 560 px; правой панелью он становится только при `CssClass="fsh-sheet--aside"`, а так делают 4 из ~75 мест вызова. Ничто не мешает двум `FlowSheet` быть открытыми одновременно (`FlowSheetHost` рисует все зарегистрированные).

### Строительные блоки
| Блок | Что на ≥1024 | Доказательство |
|---|---|---|
| FlowSheet + FlowSheetHost + FlowSheetHostEntry + FlowSheetPanel | МОДАЛЬНОЕ по умолчанию | FlowSheetPanel.razor.css:262-285; FlowSheetHost.razor:22; MainLayout.razor:128 |
| `.fsh-sheet--aside` (opt-in) | ПАНЕЛЬ (440 px справа) | FlowSheetPanel.razor.css:320-340; ShopProductPanel, ShopOrderPanel, SpaceFieldSheet, VisibilityChecklistSheet |
| FlowMasterDetail | ПАНЕЛЬ в странице (≥768) | FlowMasterDetail.razor.css:172-200,312-339 |
| FlowConfirmStep, ShortSheet, FlowCreatePanel | не окно (шаг/тело/форма-страница) | разрешено |
| LauncherSheet | МОДАЛЬНОЕ (меню навигации), вне D52-D1 | LauncherSheet.razor:53 |
| OptionPicker, FlowDateTimeField, FlowFilter | поповер у якоря | разрешено |
| Страничные панели | bk-sheet, vlb-sheet (≥64rem, справа), activate-sheet (колонка) — ПАНЕЛЬ; auth-sheet (SignIn) — снизу на любой ширине; bw-sheet (виджет) — центр 480; StudioSheetFrame `Centered` — центр 480 | BookingPage.razor.css:855-880 и др. |

### Форма или деталь в МОДАЛЬНОМ окне (нарушение D52-D1)
| Компонент | Доказательство | Класс |
|---|---|---|
| HallRulesSheet «Правила оренди» (VenuesPage:147, SpaceHallsView:121) | HallRulesSheet.razor:18 | МОДАЛЬНОЕ-ПОВЕРХ-МОДАЛЬНОГО (подшаги :92, :124, :176) |
| Форма зала «Venues.EditHall» | VenuesPage.razor:153 | МОДАЛЬНОЕ |
| QuickAddInstructorSheet, QuickAddHallSheet (из CreateSlotPage) | Shared/…:15, :11 | МОДАЛЬНОЕ |
| BookHallSheet; параметры в FindHallPage | BookHallSheet.razor:22; FindHallPage.razor:73 | МОДАЛЬНОЕ |
| PayLinkSheet (вне master-detail) | PayLinkSheet.razor:31 | МОДАЛЬНОЕ |
| ShopIssueSheet (панель заказа закрывается и открывается окно) | ShopIssueSheet.razor:19; ProductListPage.razor:238-239 | МОДАЛЬНОЕ |
| ClassInvitationSheet, SpaceInvitationSheet, HostingRequestSheet, SubstitutionRequestSheet, SubstitutionHostSheet, UnpaidBookingSheet, WalkInUnmarkedSheet (через ActionItemSheetHost) | …Sheet.razor:16-21 | МОДАЛЬНОЕ (граница с подтверждением — UNSURE) |
| TrustReflectionSheet; HostingRequestAuthorSheet; HelpSheet; OutboxSubscriberSheet | …:16; :21; :14; :13 | МОДАЛЬНОЕ |
| StudioRequestSheet; BookingWidgetPage bw-sheet; SignInPage auth-sheet | …:21; :47; :261 | МОДАЛЬНОЕ (последние два, возможно, вне области) |
| Настройки: Messenger, Telegram, TeachZoom, TeachInstagram, PersonalInfo, Integrations, TeacherDisciplinesBoard, AlarmSource, SecurityPhoneChange/EmailChange/Password, MyTeachers | Settings/*.razor (строки в отчёте) | МОДАЛЬНОЕ (Telegram, Integrations, MyTeachers — взаимоисключающие состояния, не стек) |
| PremisesHoursSheet, PremisesNearbySheet, PremisesOwnConditionSheet | Pages/Practitioner/Premises*.razor:8-10 | МОДАЛЬНОЕ |
| ImportSchedulePage row-fix | ImportSchedulePage.razor:428 | МОДАЛЬНОЕ |
| UNSURE: CrossFeedResultsSheet, PushHowToSheet, FlowUpload crop, AddressMapPicker | …:16; :6; FlowUpload.razor:76; AddressMapPicker.razor:31 | инструментальные/информационные окна |

Итог по счёту: ~79 мест вызова FlowSheet в 69 файлах, ~75 с центрированным модальным по умолчанию; ~28 подтверждения/короткий выбор (разрешено); ~42 форма или деталь в модальном (нарушение); ~4 UNSURE.

### Одно окно открывает второе (19 путей + 3 UNSURE)
| Родитель | Ребёнок | Доказательство | Класс |
|---|---|---|---|
| HallRulesSheet | подшаг «Година» / «Вечірній» | HallRulesSheet.razor:18→:92, :124 | модальное на модальное |
| «Вечірній» | «Вечірній тариф» | :124→:176 | 3 уровня (сообщённый дефект) |
| «Вечірній» | время «з/по» | :129,131→FlowTimeField.razor:41 | 4-й уровень |
| QuickAddInstructorSheet, QuickAddHallSheet, форма зала, PersonalInfo (аватар) | окно обрезки фото | …→FlowUpload.razor:76 | модальное на модальное (4 пути) |
| Панель «Галерея», «Логотип» | окно обрезки | SpaceGallerySheet.razor:47; StudioSettingsBody.razor:219,233 | ПАНЕЛЬ открывает МОДАЛЬНОЕ |
| Панель «Адреса», ClassPlaceDetail | окно карты | SpaceAddressSheet.razor:59; ClassPlaceDetail.razor:32 → AddressMapPicker.razor:31 | ПАНЕЛЬ открывает МОДАЛЬНОЕ |
| EventDetail (панель) | «Зберегти як», SubstitutionHostSheet, расчёт в FlowParticipants | EventDetail.razor:616; :142,319; :888 | ПАНЕЛЬ открывает МОДАЛЬНОЕ |
| SlotDetail (панель) | выбор времени | SlotDetail.razor:90→FlowTimeField.razor:41 | ПАНЕЛЬ открывает МОДАЛЬНОЕ |
| bk-sheet, vlb-sheet (панели) | SignInWaysSheet | BookingPage.razor:149→:366; VenuelessBookingPage.razor:163 | ПАНЕЛЬ открывает МОДАЛЬНОЕ |
| FlowDateTimeField (поповер) | выбор времени | FlowDateTimeField.razor:120 | ПОПОВЕР открывает МОДАЛЬНОЕ |
| UNSURE | строки «Потребує дії» поверх панели ленты; HelpSheet поверх всего; панель календаря и HostingRequestAuthorSheet | FeedPage.razor:184-231; MainLayout.razor:129; CalendarPage.razor:37,69 | отдельные флаги открытия |

Вывод: правка движка (`FlowSheet` панель по умолчанию на ≥1024 с подшагами внутри панели) закрывает большую часть строк одним слоем; дальше — перенос оставшихся окон-инструментов (обрезка, карта, выбор времени) в подшаги панели.

## 6. Плани навчання — Learning plans: legacy pages and a model that will change (owner 18.11, 19:12)

Added at the owner's request. **Verdict for the whole group: HOLD — no code behind the boards of #10437 in #10828.** After disciplines (D49) the owner reviews the plan pages whole, function and look; the model is being reworked (the plan's discipline, the form «кроки · рівні · години» DEC-246, the students in the detail), so coding to #10437 now would be rewritten twice. Order: the owner's decision, new boards (the owner draws), then ONE layer of code.

| Surface | Route / entry | What is drawn now (legacy, from the owner's screenshots) | Boards | Verdict |
|---|---|---|---|---|
| List of plans | `/settings?active=learning-paths` (`LearningPathsSettingsBody`, inside `SettingsPage`); `/admin/learning-paths` (`LearningPathsPage`); `/practitioner/learning-paths` (`TeacherLearningPathsPage`) | rows in frames; the detail of a plan at the BOTTOM of the page with the list of students | `LearningPlansCreated`, `DeskLearningPlansCreated`, `LearningNoPlans` (#10437), not applied | HOLD |
| New plan | `/admin/learning-paths/new`, `/admin/learning-paths/{id}` (`CreateLearningPathPage`); `/practitioner/learning-paths/new`, `/practitioner/learning-paths/{id}` (`PractitionerLearningPathPage`) | a separate page with templates («Привітальна серія», «Прогрес навичок: 3 кроки», … from `AdminResource.uk.resx`) and the key «+ Додати крок» (`LearningPathEditor`) | `LearningPlanEdit`, `LearningPlanStep`, `DeskLearningPlanStep` (#10437), not applied | HOLD — the form changes to «кроки · рівні · години» (DEC-246) |
| Detail with students | `LearningPathDetail` (see §3), `EnrollmentPlanRow`, `EnrolSheet`, `EnrollmentDetail` | the detail sheet shows enrolled people; the board of the same click draws «Кроки», «+ Додати крок», dock «Готово» | `LearningPlanEdit`; no board for the students in the detail | HOLD — students move into the detail |
| Student side | `/me/feed` «Навчання» cell | not examined here | `Learning`, `LearningBadges*`, `LearningError` | out of this group |

Not changed by this section: the other rows of this inventory, the layers of #10828, or any code. The boards of #10437 stay as the record of what was ratified before D49.

