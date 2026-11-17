# Реестр группы A — ленты, календарь, шторки, студенческие страницы

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

Сокращения: `W` = `src/Web/FlowOS.Web/Components`; PI/CI/HO = `docs/ui/redesign/profile-inventory.md`, `canon-inventory.md`, `profile-v3.1-handoff.md`; P1–P10, D11, D11a, D11b — оси и решения из задания. Метки «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Номера строк — на коммите выше; часть строк группа сняла по чтению, главный агент выборочно перепроверил их (см. `../surfaces-inventory.md` §10). Файл — текст отчёта субагента-сборщика группы с минимальной правкой формата; сведение, архетипы, тиры и сводка — в `../surfaces-inventory.md`.


## 0. Главное
1. Dock.Enter: 39 вызовов в 35 файлах (grep даёт 41 строку, 2 комментария: `StudentDetail.razor:188`, `SpaceDetail.razor:83`). CI §3.6 перечисляет 39 имён, пишет «38». Четыре имени из CI сами Dock.Enter не вызывают: `FeedPage`, `CalendarPage` (только `ExitOwnedFamily`: `CalendarPage.razor:114`, `FeedPage.razor:3165`), `CreateSlotPage`, `ImportSchedulePage` (через `FlowCreatePanel.razor:195`; `OnSave="SaveFromDock"` `CreateSlotPage.razor:89`). Новых файлов относительно CI нет. Многократные: `EventDetail` ×3, `HostLeaseDetail` ×2, `StudentDetail` ×2.
2. FlowSheet: 20 файлов-потребителей, 23 тега `<FlowSheet`. «24» и CI «21» = слово `FlowSheet` в 29 файлах, включая инфраструктуру (`FlowSheet`, `FlowSheetPanel`, `FlowSheetHost`, `SheetHostState.cs`, `FlowDock`, `MainLayout`) и комментарии (`FlowCalendar:933`, `SignInPage:518`).
3. Detail-шторки ленты/календаря НЕ на FlowSheet: `FlowMasterDetail Sheet="true"` (`FeedPage.razor:87`, слот `<Detail>` `:1368–1554`; `CalendarPage.razor:34`). R5 их не покрывает (Q-A1). То же `LauncherSheet` (в `FlowDock`), лист `SignInPage.razor:518`.
4. Календарь несёт больше осей, чем в CI/HO: панель «Фільтр подій» — источники Викладачі/Студії, «Завершені», «Закриті» (`FlowCalendar.razor:418–445`, #6962/#7180/#7192; `D/pages/calendar/spec.md:43`). CI §4a.1 «поиска нет» и этой панели не упоминает; HO-категории «Роль/Статус» с ней не совпадают (Q-A4).
5. `?date=` в CI — не календарная ось: CI §4a.1 приписывает (`component-canon.md:558`), в коде это параметр формы создания (`FlowCalendar.razor:1028`, `{CreateHref}?date=`); у `CalendarPage` нет `SupplyParameterFromQuery`, URL-состояния нет (чтение).
6. CI §4a.1 расходится с кодом по под-видам: «Клієнти» — «Активні · Усі» (`FeedGroupPolicy.cs:414–418`, #6596); «Бронювання» — «Записи · Черга · (Запити на заняття у Teacher)» (`:385–393`, resx `Feed.ViewBookings*`); «Простори» (`Feed.GroupStudioRelations`) — «Оренда приміщень · Запити»; «Абонементи» без под-вида (resx `Feed.ViewMembershipsIssued` без дескриптора); «Обране» — «Підписки · Запити на заняття».

## 1. Реестр
Ячейки A-20…A-37: layout `StudentMeLayout` (`W/Pages/Student/_Imports.razor:2`), хост A-10, auth `[Authorize]`, тип «лента-ячейка», спека `D/pages/me/feed/spec.md` («spec — feed-IA model #2061, code follows»), mockup есть (`D/pages/me/feed/mockup.html`), PI/CI §4a.1/§4a.2, P6 S, P8 V, P5 ! (по FlowCard), архетип «лента-ячейка», T1.
### 1.1 Страницы
| ID | Маршрут | файл:строка | layout | auth/ракурс | тип/архетип | спека (статус) | mockup | P | Тир |
|---|---|---|---|---|---|---|---|---|---|
| A-01 | `/` | `W/Pages/Home.razor:2` | `LandingLayout` (:3) | AllowAnonymous (:4); авторизованного → `FacetRoutes.Feed` (:273–276); guest | страница, витрина | `D/pages/index/spec.md` (shipped #3976) | есть | P8 V | T3 (маркетинг) |
| A-02 | `/calendar` | `W/Pages/CalendarPage.razor:2` | `MainLayout` (дефолт) | `[Authorize]`; Creator/Consumer по hat; own | страница, календарь | `D/pages/calendar/spec.md` (scaffolded) | есть | P6 S/! (§5.5), P5 !, P1 ! (detail через FlowMasterDetail), P8 V | T1 |
| A-03 | `/discover` | `W/Pages/DiscoverPage.razor:2` | `MainLayout`, не рисуется | `[Authorize]`; → `/me/feed?group=discover` | редирект | `D/pages/discover/spec.md` (retired #1986) | есть (устар.) | - | T3 |
| A-04 | `/me/notifications` | `W/Pages/Notifications/NotificationsPage.razor:2` | `MainLayout` | `[Authorize]`, любая facet; own | список без человека | `D/pages/me/notifications/spec.md` (scaffolded, ретро) | есть | P5 ! (Q-A6), P6 - («Прочитати все» `:23–28`), P8 V | T2 |
| A-05 | `/me/whats-new` | `W/Pages/WhatsNew/WhatsNewPage.razor:2` | `MainLayout` | `[Authorize]` | личный список | `D/pages/me/whats-new/spec.md` (built #6974) | есть | P6 S (сегмент аудитории `:31`, `?for=`) | T2 |
| A-06 | `/admin/schedule/new`, `/admin/schedule/{SlotId}/edit` | `W/Pages/Scheduling/CreateSlotPage.razor:3-4` | `AdminDisciplineGateLayout` (`Scheduling/_Imports.razor:2`, PractitionerOrHost) | Teacher/Host | форма создания; хостит `FlowCreatePanel:84`, `OptionPicker`, `FlowParticipants`, `FlowUpload`, `QuickAdd*` (`:595`,`:600`) | `D/pages/admin/schedule/new/spec.md` (scaffolded) | есть | P3 ! (док через `FlowCreatePanel:195`, Q-A7), P1 ! (вложенные FlowSheet), P6 - (`FlowSegmented Filled :327–365` поля формы) | T1 |
| A-07 | `/admin/schedule/import` | `W/Pages/Scheduling/ImportSchedulePage.razor:2` | то же | то же | форма (импорт) | `D/pages/admin/schedule/import/spec.md` (spec-first #4338) | есть | как A-06 | T3 |
| A-08 | `/payments/mono-terminal/return/{PaymentId}` | `W/Pages/Payments/TerminalChargeReturnPage.razor:2` | `MainLayout` | `[Authorize]` в файле не найден (строка не установлена) | системная | `D/pages/payments/mono-terminal/return/spec.md` (canon #6424) | не найден | - | T3 |
| A-09 | `/me/feedback` | `W/Pages/Feedback/MeFeedbackPage.razor:2` | `MainLayout` | `[Authorize]` (:3) | форма; `Dock.Enter :135` | `D/pages/me/feedback/spec.md` (new #5404) | есть | P3 ! (Q-A7) | T3 |
| A-10 | `/me/feed` | `W/Pages/Student/FeedPage.razor:2` (3446 строк) | `StudentMeLayout` | `[Authorize]`; гейт дисциплин для чистого ученика | лента; хост A-20…A-37, A-41…A-63 | `D/pages/me/feed/spec.md` | есть (+3) | P6 S, P5 !, P1 ! | T1 |
| A-11 | `/me/profile` | `W/Pages/Student/StudentProfilePage.razor:2` | `StudentMeLayout` | `[Authorize]`; own | профиль (общий `<Profile>` :62; AssistRow :88–113) | `D/pages/me/profile/spec.md` (scaffolded) | есть | P2/P3/P7 — группа профиля | T1 |
| A-12 | `/me/close/{OccurrenceId}` | `W/Pages/Student/TrustReflectionPage.razor:2` | `StudentMeLayout` | `[Authorize]` | форма; `Dock.Enter :178` | `D/pages/me/close/[OccurrenceId]/spec.md` (shipped) | есть | P3 ! (Q-A7), P8 V | T2 |
| A-13 | `/me/event/{SlotId}` | `W/Pages/Student/EventDetailPage.razor:5` | `StudentMeLayout` | `[Authorize]`; обёртка `<EventDetail>` | detail как страница | `D/pages/me/event/[SlotId]/spec.md` (scaffolded) | есть | P1 ! | T1 |
| A-14 | `/me/settings/disciplines` | `W/Pages/Student/DisciplinesSettingsPage.razor:2` | `MainLayout` (:3) | `[Authorize]`; → `/settings?active=disciplines` | редирект | `D/pages/me/settings/disciplines/spec.md` | есть | P9 | T3 |
| A-15 | `/me/settings/profile` | `W/Pages/Student/NewAccountProfilePage.razor:2` | `MainLayout` | `[Authorize]`; → `/settings?…active=profile` | редирект | `D/pages/me/settings/profile/spec.md` | есть | P9 | T3 |
| A-16 | `/me/reflection/{OccurrenceId}` | `W/Pages/Student/ReflectionRedirectPage.razor:2` | `StudentMeLayout` | `[Authorize]`; → `/me/close/{id}` | редирект | `D/pages/me/reflection/README.md` | нет | - | T3 |
| A-17 | `/me/bookings` | `W/Pages/Student/MyBookingsPage.razor:2` | `StudentMeLayout` | `[Authorize]`; → `/me/feed` | редирект | `D/pages/me/bookings/spec.md` (folded #2903) | есть (устар.) | - | T3 |
| A-18 | `/me/history` | `W/Pages/Student/MyHistoryPage.razor:2` | `StudentMeLayout` | `[Authorize]`; → `/me/feed` | редирект | `D/pages/me/history/spec.md` (folded) | есть (устар.) | - | T3 |
| A-19 | `/me/membership` | `W/Pages/Student/MyMembershipPage.razor:2` | `StudentMeLayout` | `[Authorize]`; → `/me/profile` | редирект | `D/pages/me/membership/spec.md` (folded) | есть (устар.) | - | T3 |
### 1.2 Ячейки ленты (`view=` из `W/../Feed/FeedGroupPolicy.cs`)
| ID | Ячейка (`id`) | facet | `view=` | Элемент → detail | Заметка |
|---|---|---|---|---|---|
| A-20 | Актуальне (`actual`) | Student/Teacher/Host | нет | FlowCard → EventDetail | якорь |
| A-21 | Досліджуйте (`discover`) | чистый Student | нет | FlowCard person → PractitionerDetail | Timeless, период (#6198); дисциплины жёсткий фильтр (`DefaultActiveFeedStore.cs:471-487`) |
| A-22 | Обране (`favorites`) | Student/Teacher/Host | `follows`(default) · `interest` (`:235–236`) | FlowCard → PractitionerDetail/SessionInterestDetail | период (#6198) |
| A-23 | Навчання (`enrollments`) | чистый Student | нет | FlowCard → EnrollmentDetail | |
| A-24 | Розклад (`schedule`) | Teacher | `open` · `spaces` · `all` (`:186–191`) | FlowCard, AssistRow «Додати подію» → SlotDetail/SpaceDetail | AllowsCreate; `all` только с tenant |
| A-25 | Розклад (`studio`) | Host | `open` · `drafts` · `all` (`:168–172`) | FlowCard, AssistRow → SlotDetail | |
| A-26 | Учні (`new-students`) | Teacher | нет | FlowCard → StudentDetail | Timeless |
| A-27 | Простори (`studio-relations`) | Teacher | `leases` · `sent` (`:294–295`) | FlowCard → HostLeaseDetail/CollaborationRequestDetail | |
| A-28 | Довіра (`trust`) | Teacher | `summary` · `history` (`:308–309`) | FlowCard (Trust*) | `trust-cell.mockup.html`; «Підсумок» без периода |
| A-29 | Оплати (`payments`) | Teacher, Host | нет | FlowCard → PaymentDetail/DebtDetail/CreditDetail/RentChargeDetail | backward |
| A-30 | Повідомлення (`notifications`) | Host | нет | FlowCard → SendNotificationSheet | не A-04 |
| A-31 | Замовлення (`orders`) | Host (Pro) | нет | FlowCard → OrderDetail | |
| A-32 | Абонементи (`memberships`) | Host | нет | FlowCard → MembershipDetail | |
| A-33 | Викладачі (`practitioners`) | Host | нет | FlowCard person → PractitionerDetail | |
| A-34 | Бронювання (`bookings`) | Teacher, Host | `all`(«Записи») · `queue` · `interest` (Teacher) (`:385–393`) | FlowCard → BookingDetail/WaitlistDetail/SessionInterestDetail | |
| A-35 | Клієнти (`clients`) | Host | `active` · `all` (`:417–418`) | FlowCard → ClientDetail(+CrmClientDetail) | в CI под-видов нет |
| A-36 | Оренда (`host-leases`) | Host | нет | FlowCard → HostLeaseDetail | |
| A-37 | Досягнення (`achievements`) | скрыта #6945 | нет | FlowCard | дескриптор не эмитится |
Виды элементов (CI §4a.2): `FlowCard` (`W/Shared/FlowCard.razor`), `AssistRow` (20 файлов), `CalendarDayRow` (A-38), `ProfileEventRow` (вне группы).
### 1.3 Календарь, detail-шторки, действия-шторки
A-41…A-63: хост `FeedPage.razor:1368–1554` (FlowMasterDetail Sheet); тип «шторка», архетип «detail-шторка» (`D/components/DetailSheet/spec.md`, CI §4a.2); mockup `D/pages/me/feed/item-open.mockup.html`; P1 ! (не FlowSheet, Q-A1), P3 ! (Dock в режиме Keys, не «Скасувати·Зберегти», R18), P8 V; T1. Индивидуальные спеки `*Detail` не проверялись.
| ID | Поверхность | файл:строка (хост) | Dock.Enter | Примечание |
|---|---|---|---|---|
| A-38 | `CalendarDayRow` (день месяца) | `W/Shared/CalendarDayRow.razor`; `FlowCalendar.razor:209–227` | нет | аватар 36 + имя: person-focus (P5 !) |
| A-39 | Календарь, неделя | `FlowCalendar.razor:297` (`FlowCard`) | нет | вид, не сужение (Q-A3) |
| A-40 | `CalendarSessionProposal` (Consumer) | `W/Shared/CalendarSessionProposal.razor`; `CalendarPage.razor` | `:141` | |
| A-41 | `EventDetail` | `FeedPage.razor:1371`, `CalendarPage.razor`, `EventDetailPage.razor:18` | `:1735`, `:1770`, `:1929` | три хоста |
| A-42 | `StudentDetail` | `FeedPage.razor:1375` | `:249`, `:265` | |
| A-43 | `SpaceDetail` (свободное занятие) | `FeedPage.razor:1392` | `:111` | |
| A-44 | `PractitionerDetail` (1290 строк) | `FeedPage.razor:1382` | `:833` | |
| A-45 | `DebtDetail` | `FeedPage.razor:1398` | `:129` | |
| A-46 | `RentChargeDetail` | `FeedPage.razor:1406` | `:151` | |
| A-47 | `CreditDetail` | `FeedPage.razor:1414` | `:95` | |
| A-48 | `HostLeaseDetail` | `FeedPage.razor:1422, 1434` | `:453`, `:486` | хосты A-36 и A-27 |
| A-49 | `CollaborationRequestDetail` | `FeedPage.razor:1446` | `:114` | |
| A-50 | `SessionInterestDetail` | `FeedPage.razor:1454` | `:208` | |
| A-51 | `EnrollmentDetail` | `FeedPage.razor:1471` | `:249` | |
| A-52 | `PaymentDetail` | `FeedPage.razor:1477` | `:458` | |
| A-53 | `WaitlistDetail` | `FeedPage.razor:1485` | `:121` | |
| A-54 | `ClientDetail` (+вложен `CrmClientDetail`, своего Dock.Enter нет) | `FeedPage.razor:1492` | `:199` | |
| A-55 | `BookingDetail` | `FeedPage.razor:1504` | `:332` | |
| A-56 | `SlotDetail` | `FeedPage.razor:1513` | `:333` | |
| A-57 | `MembershipDetail` | `FeedPage.razor:1519` | `:139` | |
| A-58 | `OrderDetail` | `FeedPage.razor:1524` | `:101` | |
| A-59 | `LearningPathDetail` | хост `Shared/Settings/LearningPathsSettingsBody.razor` | `:145` | из ленты ушёл (#6954) |
| A-60 | `RecordPaymentSheet` | `FeedPage.razor:1536` | `:314` | действие-шторка |
| A-61 | `SendNotificationSheet` | `FeedPage.razor:1541` | `:123` | |
| A-62 | `EnrolSheet` | `FeedPage.razor:1549` | `:137` | |
| A-63 | `JoinWaitlistSheet` | `FeedPage.razor:1554` | `:78` | |

## 2. Dock.Enter (39 вызовов, 35 файлов). K=Keys, T=триада Close·[Guide]·Save. Пути от `W/`. Контекст `W/DockContext.cs:11`, `W/ShellDockState.cs:10`.
`Shared/LearningPathDetail.razor:145` K · `Shared/BookingDetail.razor:332` K · `Shared/LearningPathEditor.razor:365` K · `Shared/RentChargeDetail.razor:151` K · `Shared/JoinWaitlistSheet.razor:78` K · `Shared/WaitlistDetail.razor:121` K · `Shared/SpaceDetail.razor:111` K · `Shared/SessionInterestDetail.razor:208` K · `Shared/MembershipDetail.razor:139` K · `Shared/Settings/NewAccountGateBody.razor:60` T(Next) · `Shared/CalendarSessionProposal.razor:141` K · `Shared/EnrolSheet.razor:137` K · `Shared/SlotDetail.razor:333` K · `Shared/EnrollmentDetail.razor:249` K · `Shared/StudentDetail.razor:249` K(stepKeys) · `Shared/StudentDetail.razor:265` K · `Shared/RecordPaymentSheet.razor:314` K · `Shared/ClientDetail.razor:199` K · `Shared/CreditDetail.razor:95` K · `Shared/EventDetail.razor:1735,1770,1929` K · `Shared/OrderDetail.razor:101` K · `Shared/Settings/ProfileGalleryEditBody.razor:96` T(Done/Close) · `Shared/PaymentDetail.razor:458` K · `Shared/HostLeaseDetail.razor:453,486` K · `Shared/FlowCreatePanel.razor:195` K(Save/Cancel; A-06, A-07 + ещё 15 форм) · `Pages/Practitioner/ContentHub/EditPlatformContentPage.razor:316` K · `Shared/CollaborationRequestDetail.razor:114` K · `Shared/PractitionerDetail.razor:833` K · `Shared/Settings/AdminDisciplinesSettingsBody.razor:115` T(+Guide) · `Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor:188` K · `Pages/Admin/Content/EditContentPage.razor:312` K · `Pages/Practitioner/FindSpacePage.razor:312` K · `Shared/DebtDetail.razor:129` K · `Shared/SendNotificationSheet.razor:123` K · `Pages/Student/TrustReflectionPage.razor:178` T(Save/Later) · `Pages/Feedback/MeFeedbackPage.razor:135` T(Submit/Close). Все 35 файлов названы в CI §3.6, новых нет. В CI названы, прямого вызова нет: `ImportSchedulePage`, `CreateSlotPage` (через `FlowCreatePanel`), `CalendarPage`, `FeedPage` (только `ExitOwnedFamily`).

## 3. Потребители FlowSheet (20 файлов, 23 тега). Рендер `FlowSheetHost` (`W/Layout/MainLayout.razor:110`). Для всех: шторка/пикер/confirmation, P1 S, P8 V, P6 - (кроме A-71).
| ID | потребитель:строка | хосты | примечание |
|---|---|---|---|
| A-70 | `Shared/AddressMapPicker.razor:31` | `CreateVenuelessEventPage`, `StudioSettingsBody` | пикер |
| A-71 | `Shared/OptionPicker.razor:140` | 15 файлов: `AccountControlSheet`, `CreateVenuelessEventPage`, `EditVenuelessEventPage`, `InstructorsPage`, `ProposeHostLeasePage`, `PractitionerDirectoryPage`, A-06, A-07, A-40, `ContentBlockEditor`, `LearningPathEditor`, A-44, A-61, `SpaceBookingSettingsBody`, `SubscriptionSettingsBody` | прототип «карточки выбора» D11 (R12); P6 !: у FilterRail «назад» в шапке vs R5 (Q-A2) |
| A-72 | `Shared/QuickAddInstructorSheet.razor:15` | `CreateSlotPage.razor:595` (A-06) | |
| A-73 | `Shared/QuickAddHallSheet.razor:11` | `CreateSlotPage.razor:600` (A-06) | |
| A-74 | `Shared/FlowPresentationOverlay.razor:11` (`Full`) | retired with `Admin/Payments/CheckoutPage` (#10670) | |
| A-75 | `Shared/Settings/TelegramSettingsBody.razor:169` | `SettingsPage` | confirm |
| A-76 | `Shared/FlowTimeField.razor:41` | `FlowDateTimeField`, `NotificationsSettingsBody`, `TenantNotificationDefaultsBody` | пикер |
| A-77 | `Pages/Platform/Roles/PlatformRolesPage.razor:154` | сам | platform |
| A-78 | `Pages/Platform/Outbox/OutboxSubscriberSheet.razor:12` | platform | |
| A-79 | `Pages/Practitioner/InstructorsPage.razor:193,212,243` | сам, 3 confirm | confirmation |
| A-80 | `Pages/Platform/Users/MergeAccountsSheet.razor:10` | platform | |
| A-81 | `Pages/Platform/Practitioners/CatalogueHideSheet.razor:10` | platform | |
| A-82 | `Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor:12` | platform | |
| A-83 | `Pages/Platform/Billing/SubscriptionActionSheet.razor:10` | platform | |
| A-84 | `Pages/Platform/Users/AccountControlSheet.razor:17` | platform | |
| A-85 | `Pages/Practitioner/VenuesPage.razor:103,197` | сам: форма + confirm | |
| A-86 | `Pages/Platform/Studios/StudioStatusSheet.razor:12` | platform | |
| A-87 | `Pages/Platform/Users/TelegramBindingRevokeSheet.razor:10` | platform | |
| A-88 | `Shared/FlowParticipants.razor:60` | A-06, A-41 | |
| A-89 | `Shared/FlowUpload.razor:66` (кроп) | 14 хостов (A-06, A-07, `QuickAdd*`, `Profile.razor`, `Gallery`, `StudioSettingsBody`…) | |
Тиры: A-71, A-72, A-73, A-88, A-89 T1 (путь создания занятия); остальные T2/T3. Мимо FlowSheet со своей шторкой: `LauncherSheet` (в `FlowDock`), лист `SignInPage.razor:518`, `FlowMasterDetail Sheet`.

## 4. P5 (R10)
| Поверхность | Строка | Законно? |
|---|---|---|
| Календарь день (A-38) | `CalendarDayRow`: аватар 36 + имя + зал·дисциплина + время справа (`CalendarDayRow.razor:10–30`, #6495, owner-confirmed «lighter sibling») | место законно (Календар), строка person-focus — R10 такие оставляет: внутреннее противоречие, решает владелец (Q-A5) |
| Календарь неделя (A-39) | `FlowCard` person-focus (`FlowCalendar.razor:297`) | то же |
| Розклад ленты (A-24/A-25) | `FlowCard`: студия eyebrow · имя препода · время справа | неясно, входит ли «Розклад» ленты в R10 (Q-A5) |
| Прочие ячейки (A-29…A-36) | `FlowCard` Trust/Payment/…FeedItem | «без человека» формально, но не момент времени (Q-A5) |
| Notifications (A-04) | inline `.mn-card` (`NotificationsPage.razor:58–110`) | список без человека, но смысл «прочитано/доставка» (Q-A6) |
| WhatsNew (A-05) | inline `.wn-row` | времени нет, P5 неприменим |
| Профиль ученика (A-11) | `AssistRow` (`StudentProfilePage.razor:88–113`) | не момент |
R11 уже так в `CalendarDayRow` (hairline bottom border). Состояние Paused в Web не искали (*не проверено*).

## 5. P6 по осям (D11a)
Плашка `FlowFeedToolbar` (`W/Shared/FlowFeedToolbar.razor:1-86`), высота 44px (`FlowFeedToolbar.razor.css:16`, #7218, раньше 48; #3332), при любом актёре (`FeedPage.razor:75`, `ShowPlate :1763`).
### 5.1 Период (FeedPeriod)
Код `FeedPeriod.cs:7-12` Today/Week/All; сегмент (`FlowFeedToolbar.razor:55-58`) на ячейке с осью «зараз» (`HasTimelineAxis`, `FeedPage.razor:~1861`: роль в `FeedDayMarkerRule` либо Discover/Favorites, #6198); при `?q=` не применяется (`:1868`). Хранение: устройство, по ячейке, JSON `{cellId:"Today"|"Week"}` под `flowos-feed-period` (`wwwroot/js/feed-prefs.js:19`, #6840, owner 2026-10-02 вариант A); cookie 1 год + зеркало localStorage, читается `localStorage ?? cookie`; `All` не хранится; по имени (`FeedPeriod.cs:3-5`); чтение один раз за цепь (`FeedPage.razor:2621-2643`), до него placeholder (`_periodReady :1740`, #6600); запись `:2648-2660`; на аккаунт/URL не пишется. Default «Усе» (`FeedPage.razor:1732`). «Сужение называет себя» уже есть: `fd-period-line` (`FeedPage.razor:1895–1901`, #6382 C/#6388) с кнопкой «Усе»; `period-filtered-empty` (resx `Feed.PeriodFilteredEmpty`); 15 `fd-empty-action` → `OnPeriodChanged(All)` (`:316…1310`). Тесты: `T/Component/FlowOS.Tests.Component/FlowFeedToolbarTests.cs` (3), `FlowFeedComponentsTests.cs:132–282`, `FeedPageTests.cs:334–545` (PeriodScope_*, PersistedPeriod_*, PeriodPersistedForAnotherCell_*), `FeedPageClassesFoldTests.cs:86–131`, `FeedHeaderSearchTests.cs:35–76` (`InPeriod_*`), E2E `T/UI/FlowOS.UI.E2E.Tests/Scenarios/FeedBottomFadeGeometryTests.cs:38–56` (`.ftb-period .seg-item`). Вопросы Q-A8 (устройство/аккаунт), Q-A9 (в HO категории ленты заданы только для Розклад/Календар).
### 5.2 44px period key, «ONE axis»
Канон `component-canon.md:514` (плашка), `:517` («ONE axis»), §6a-subview #6267, #6382. Код: `.ftb-axis` + `.ftb-period-key` 44×44 (`FlowFeedToolbar.razor.css:88-94`), глиф `filter`, лампа `is-narrowed` + метка (`:116-125`); открытие меняет центр на период, выбор возвращает под-вид (`FlowFeedToolbar.razor:30-59`). На плашку опираются: `.fgb-dots top:38`, `.ftb top:51` (`FeedPage.razor.css:15-16`, `:49`, `:121`); тесты `FeedWideOffsetTests.cs:38–61`, `FeedTopOccluderCssGuardTests.cs:17–81` (без mask, opaque gradient), `FeedPageTests.cs:140–198` (`.ftb` вне `.fmd`, есть при 1 элементе), `FlowFeedComponentsTests.cs:114–149` («пустая плашка той же высоты»), `FlowSegmentedTouchTargetGuardTests` (44px), `HoverGuardTests` (`.ftb-period-key:hover :107`), `InkContrastGuardTests.cs:121` (allowlist `.ftb-x`, селектор в разметке не найден, *не проверено*). При исчезновении плашки сломается: перечисленные тесты; sticky-офсеты ленты; «Прочитати все» (`FlowFeedToolbar.razor:62-69`, #6257) — D11a его не упоминает (Q-A10); E2E геометрии; принцип «одна ось» (ключ+сегменты вместе 456px против 314px) — [отчёт оборван здесь].

---


## 5.2 (конец)
Принцип «одна ось» (`component-canon.md:517`) держится на том, что ключ периода и сегменты под-видов не помещаются вместе (456px против 314px при «Прочитати все»). D11 заменяет его схемой «одна кнопка → категории → карточка», формулировку надо переписать (R1 открыт). Если плашка пропадает целиком: падают тесты из §5.2, пересчитываются sticky-офсеты (`.fgb-dots top:38`, `.ftb top:51`: `FeedPage.razor.css:15-16`), теряется «Прочитати все» (`FlowFeedToolbar.razor:62-69`).
## 5.3 Под-виды `view=`
Поглощается сегмент под-видов на плашке (`FlowFeedToolbar.razor:51`, Class `ftb-views`). Ячейки ≥2 видов: A-22, A-24, A-25, A-27, A-28, A-34, A-35. Код: `?group=<cell>&view=<sub>` (`FeedPage.razor:1582`, `:2096`, `:2203–2205`, `replace:true`); смена ячейки сбрасывает q/view/item (`:2186`); алиасы удалённых ячеек вечны (`FeedGroupPolicy.cs:103-124`). Хранение — только URL. Default — первый под-вид, в URL не пишется; неизвестный `view` → default. Период следует активному под-виду; timeless («Підсумок») без периода (`component-canon.md ~520`). Новый query-параметр не нужен. Тесты: `FlowFeedComponentsTests.cs:149–268`, `FeedPageClassesFoldTests.cs`, `FeedHeaderSearchTests.cs:145`.
## 5.4 `?q=` и FlowHeaderSearch
Хедер `W/Shared/FlowHeaderSearch.razor` + `CrossFeedSearch` (TopPerCell=3), «усі ›» → `/me/feed?group=…&q=…`. В ленте `SupplyParameterFromQuery "q"` (`FeedPage.razor:1578`), клиентский `FeedFilter.MatchesText` по Title/Studio/Instructor; принимается при смонтированной странице (`_honouredRequest :1603`, `:1997–2012`). Поиск в ленте собственного поля не имеет (#6172); при `q` период не применяется (`:1868`), под-вид применяется. Хранение — только URL. Тесты: `FeedHeaderSearchTests.cs:165–261` (`HeaderSearch_IsCollapsedToAnIcon…`, `Enter_SearchesEveryCell…`, `OnAFilteredFeed_TheFieldHoldsTheFilter_AndClearingItDropsIt`, `ElsewhereThanTheFeed_AQueryParameterDoesNotOpenTheSearch`). D11: «Пошук» → тот же `?q=`, нового параметра не нужно; открыто: «Скинути» должен стирать q и поле в хедере (Q-A13).
## 5.5 Календарь (A-02)
| Ось | Код | Хранение | Default | Тесты |
|---|---|---|---|---|
| Тиждень/Місяць | `FlowSegmented`, `FlowCalendar.razor:30-36`, `:609-610`; `Mode=Month` в `CalendarPage.razor:39` | нет | Місяць | `FlowCalendarTests` Month_*/Week_* (`:18–834`) |
| Источники Викладачі/Студії | чипы `fcal-chip--teacher/--studio`, только Consumer и при чужих событиях в окне (`:410`, `:428`) | устройство, ключ `flowos-calendar-sources` (`wwwroot/js/calendar-prefs.js:6`), список СКРЫТЫХ, cookie 1 год + localStorage | все показаны | `FlowCalendarTests` Sources_* (`:967–1224`) |
| Завершені | чип `fcal-chip--past`, `_hidePast` (`:454`) | сессия | показаны | `:1038` |
| Закриті | чип `--closed`, только Creator (`ShowClosedChip :457`) | сессия | показаны | `:1054` |
| Текст в ячейке месяца (#7228) | `_showText` (`:396`), включается в «Вигляд» | устройство, `flowos-calendar-text` (`calendar-prefs.js:35`) | выкл | `AppearanceSettingsBodyTests`, `FlowCalendarTests` |
Панель «Фільтр подій» = fieldset с чипами (`FlowCalendar.razor:418–445`; `D/pages/calendar/spec.md:43`); D11a её не называет, но она под «все механизмы сужения». Месяц/неделя — вид (Q-A3). URL-состояния нет; `?date=` — форма создания (`FlowCalendar.razor:1028`). «Скасовані» из HO в фильтре календаря не найдено (`Visible :478–490`).
## 5.6 Гейт #6959 и категории
Гейт: `StudentMeLayout.razor:37-49` (чистый ученик без `IsOnboardingComplete` → `/settings?active=disciplines`, replace); дубль в `SettingsPage.razor:~323-326`; док блокируется `ShellGate.HardGateActive` (`MainLayout.razor:111`). Тесты: `StudentDisciplinesHardGateTests.cs:31–48`, `StudentProfileOnboardingTests`. При замене на сохранённый фильтр (CI §4a.3): `/me/*` откроются без дисциплин; «Досліджуйте» при пустом списке (поведение не проверено); Teacher/Host-гейты (`PractitionerGateLayout`, `AdminDisciplineGateLayout`, последний ещё в `Scheduling/_Imports.razor:2` → A-06/A-07) другого смысла и остаются; спека `settings/spec.md:26,326`. Хранение дисциплин — аккаунт (`StudentProfile.DisciplinePreferences`), читают аура, Discover, сид-сценарии: для D10 хранилище уже есть.
Категории по поверхностям (HO без строки профиля + код): Лента (ячейки) — Пошук, Період (где есть ось «зараз»), под-вид, Дисципліна (нужен предикат/поле в `IEventFeedItem`, не проверено), Формат/Зал/Час (в HO только для Розклад студии). Календар — Пошук, Роль, Статус, Формат, Дисципліна (HO) + существующие Источник/Завершені/Закриті. WhatsNew — аудитория (`?for=`, `FlowSegmented :31`, A-05), хранения нет.
## Геометрия P6
Резерв дока: единый источник `--dock-h`, `--dock-fade-ramp`, `--dock-fade-h`; `DockBottomReserveGuardTests` требует резерв `--dock-fade-h` у тел с покоящимся контентом и запрещает у ленты (лента уходит под фейд). Кнопка 56px справа над доком: лента по резерву не попадает, формы/настройки попадают (проверить). Контекстный док: `Dock.Enter` в Keys у detail-шторок (§2) — кнопка и веер должны сосуществовать с док-ключами. `FlowMasterDetail Sheet` на ≥880 даёт панель рядом (`FlowMasterDetail.razor:1-30`), не шторку — позиция «над доком» не определена. Landscape 844×390 и ≥880: макет только 390×844 (*не проверено*). Календарь: день-панель в двух положениях (#7280 raised) и фейд — конфликт с кнопкой справа не проверен.
## 6. Тесты
Component (`T/Component/FlowOS.Tests.Component`): `FlowFeedToolbarTests`, `FlowFeedComponentsTests`, `FeedPageTests`, `FeedPageClassesFoldTests`, `FeedHeaderSearchTests`, `FeedWideOffsetTests`, `FeedTopOccluderCssGuardTests`, `FeedFlatDividerCssGuardTests`, `FeedDayMarkerTests`, `FeedPagePaymentsTests`, `FlowCalendarTests`, `CalendarPageTests`, `CalendarDayRowTests`, `CalendarStickyHeaderCssGuardTests`, `DepthLadderAaFloorCssGuardTests`, `AppearanceSettingsBodyTests`, `StudentDisciplinesHardGateTests`. Architecture (`T/Architecture/FlowOS.Tests.Architecture/Web`): `FlowSegmentedTouchTargetGuardTests`, `HoverGuardTests`, `DockBottomReserveGuardTests`, `SheetCloseContractGuardTests`, `DetailSheetExitKeyGuardTests`, `InkContrastGuardTests` (`:121`, `.ftb-x`). E2E (`T/UI/…/Scenarios`): `FeedBottomFadeGeometryTests`, `CalendarHoverLineTests`, `FeedHoverLineTests`. По CI: `FlowCardSizingGuardTests`, `NavDockThreeKeysGuardTests`.
## 7. Вопросы
Q-A1 detail-шторки на `FlowMasterDetail Sheet`, не FlowSheet: применять ли R5/P1 или отдельный вид поверхности. Q-A2 карточка выбора D11: на `OptionPicker`/`FlowSheet` (`OptionPicker.razor:140`) или новый вид; у FilterRail «назад» в шапке, R5 запрещает. Q-A3 Тиждень/Місяць календаря — вид или категория. Q-A4 категории календаря: Источник/Завершені/Закриті vs HO Роль/Статус; где «скасовані», которых в коде нет. Q-A5 R10: входят ли ячейки «Розклад» ленты и `CalendarDayRow`/неделя (person-focus) в строку-момент. Q-A6 Notifications (A-04): время вторично — переводить ли. Q-A7 формы A-06/A-07/A-09/A-12 с доком Save/Close — входят ли в P3/R18. Q-A8 хранение: период по ячейке на устройстве (сейчас) или аккаунт; календарные источники на устройстве; нужен ли query-параметр у календаря. Q-A9 категории ячеек ленты кроме Розклад/Календар (в HO только они). Q-A10 куда девается «Прочитати все» (`FlowFeedToolbar.razor:62-69`, #6257). Q-A11 `view=`: категория со своей карточкой или остаётся сегментом; нужна ли строка «сужение называет себя». Q-A12 бейдж ячейки в кольце (сумма по под-видам, #6257) и счётчик кнопки фильтра — один смысл или разный. Q-A13 «Скинути» и поле поиска хедера: сброс очищает `?q=` и закрывает поле. Q-A14 WhatsNew `?for=` — переносить ли на D11.
## 8. Самопроверка
Строк: 19 страниц + 18 ячеек + 2 календарных вида + 24 шторки/действия (A-40…A-63) + 20 FlowSheet-потребителей (A-70…A-89) = 83 (A-64…A-69 свободны). `@page`-файлов группы без включения нет (Scheduling = 2 страницы + `_Imports`). Не установлено: точная строка `HasTimelineAxis` (~`FeedPage.razor:1861`) и Creator/Consumer в `CalendarPage` (~135); `[Authorize]` и mockup у `TerminalChargeReturnPage`; индивидуальные спеки `*Detail` (только общий `DetailSheet/spec.md`); «скасовані» в календаре; поведение «Досліджуйте» при пустых дисциплинах; `claims.js passDisciplinesGate` (в tests/ не найден); статус `ScheduleSlotStatus.Paused` в Web; мёртвость `.ftb-x`; геометрия кнопки 56px при открытой шторке, ландшафте, ≥880.

## Маршрут после пакета I (D12-I1…I11)

Колонка «маршрут после I» — ссылкой на `../route-map.md` §2 (№ строки в таблице 140 директив); судьба и новый маршрут там, здесь не дублируются.

| `@page` группы | route-map §2 № | решение |
|---|---|---|
| `/` | №1 | — |
| `/admin/schedule/import` | №39 | I4 |
| `/admin/schedule/new` | №40 | I4 |
| `/admin/schedule/{SlotId:guid}/edit` | №41 | I4 |
| `/calendar` | №54 | — |
| `/discover` | №57 | I9 |
| `/me/bookings` | №64 | I9 |
| `/me/close/{OccurrenceId:guid}` | №65 | — |
| `/me/event/{SlotId:guid}` | №66 | I4 |
| `/me/feed` | №67 | — |
| `/me/feedback` | №68 | I7 |
| `/me/history` | №69 | I9 |
| `/me/membership` | №70 | I9 |
| `/me/notifications` | №71 | — |
| `/me/profile` | №72 | I2 |
| `/me/reflection/{OccurrenceId:guid}` | №73 | I9 |
| `/me/settings/disciplines` | №75 | I9 |
| `/me/settings/profile` | №76 | I9 |
| `/me/whats-new` | №77 | — |
| `/payments/mono-terminal/return/{PaymentId:guid}` | №83 | — |
