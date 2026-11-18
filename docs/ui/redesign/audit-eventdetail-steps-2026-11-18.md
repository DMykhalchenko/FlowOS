# Аудит: шаги EventDetail рисуются внутри старого тела (2026-11-18)

Trace ID: TRC-UI-AUDIT-EVENTDETAIL-STEPS-001 · задача [#10770](https://github.com/DMykhalchenko/FlowOS/issues/10770) (S2, баг владельца 18.11, `Related: #10655`).

Источник: чтение `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor` (5514 строк на `main` 18.11) и видов, которые он держит (`EventOwnerView`, `EventFollowerView`, `EventStudentView`, `EventQueueView`). **Ничего не запускалось**: всё ниже — из кода, не из поведения; живая проверка на staging — в слоях с исправлением. Номера строк — на `main` 18.11 и уйдут с первым же правлением файла.

## Правило

Шаг — это своя шторка за своей доской, а не старое тело плюс вставка. Старое тело не показывается человеку, для чьей роли уже есть новый вид, ни в `Step.None`, ни в шаге (владелец, 18.11).

## Что происходит

- Цепочка видов — строки 64–182: `FollowerViewShown` (85), `OwnerViewShown` (108), `QueueViewShown` (144), `StudentViewShown` (156); каждое из четырёх свойств (1700–1721) требует `_step == Step.None`. Старое тело — последний `else` (183–1644).
- В любом шаге перестаёт рисоваться только сам вид; старое тело рисует свою шапку, карточку занятия и блок цены вокруг панели шага — для всех ролей.
- Единственное скрытие, которое уже есть, — `.ev-shell--short > :not(.ev-short) { display: none }` (`EventDetail.razor.css:934`) при `ShortSheetOpen` (`Step.TakeSeat`, `Step.Pay` при выборе способа). Блоки при этом всё равно попадают в DOM.

### Общие блоки старого тела, не зависящие от `_step`

| Блок | Строки | Заметка |
|---|---|---|
| Шапка записанного (`BookedHeadShown`) | 204–234 | в шаге всегда ложь (`BookedFactsShown` требует `None`), поэтому рисуется герой |
| Герой (строка ведущей и пространства, «Замінити») | 235–315 | без условия по шагу |
| Заміна викладача (`_substitutionOpen`) | 316–319 | не зависит от шага |
| Карточка `.ev-where`, полоса условий места, описание | 330–404 | по шагу закрыта только ссылка «Переглянути» (352) |
| Блок цены и оплаты | 419–655 | в шаге рисуется, если есть цена; `payOptions` в шаге пуст |
| Баннеры записи и конфликта календаря | 667–699 | без условия по шагу |
| Notice | 703–706 | кроме `Step.Pay` |

Одним диапазоном: 204–319 + 330–404 + 416–706, либо ветвление раньше в цепочке.

## Шаг × роль → что рисуется → доска

«G» — общие блоки из таблицы выше (рисуются вокруг панели). «Панель» — панель шага после G.

| Шаг | Кто входит | Рисуется сейчас | Доска |
|---|---|---|---|
| None, владелец / ведущая-гость | `OwnerViewShown` | `EventOwnerView` (108–143); старое тело не рисуется | EventOwner, EventOwnerLeads, EventOwnerBooked, EventTeacher, DeskEventTeacher, EventDesk |
| None, подписчик / очередь / ученик без записи | `*ViewShown` | свой вид | EventFollower; EventQueue; Detail, DeskDetail |
| None, «остальные» (записанная ученица, флаг выключен, черновик…) | — | старое тело целиком | EventStudentBooked, BookedSheet*, DeskBooked*, EventStudentUnpaid — старое тело и есть этот лист, роль «без нового вида» |
| Cancel (своя запись) | записанная ученица; владелец со своей записью | G + пустой `<div>` (712) | у шага своего тела нет (спека, строка 83); у владельца после нажатия на полосе `EventOwnerBooked` — **нет доски** |
| CancelFree | записанная с предложением ведущей | G + FlowConfirmStep (719–736) | SubstStudent; десктопа нет |
| CancelClass | владелец | G + FlowConfirmStep (739–798) | ConfirmCancel, ConfirmCancelPaid, DeskConfirmCancelPaid; **нет DeskConfirmCancel** |
| TakeSeat | ученица / очередь / подписчик с предложением | G скрыт CSS; панель 800–832 | TakeSeat; десктопа нет |
| Pay, выбор способа | записанная с долгом | G скрыт CSS; панель 833–841 | Pay, PayProviders, PayNoCash |
| Pay, оплата | то же | G + панель 842–878 | **нет доски** на тело оплаты |
| AddParticipant | владелец | G + панель 879–912 | EventOwnerAdd |
| AddByPhone | владелец; ведущая-гость через Conduct | G + панель 913–1079 | AddByPhoneDone, PayOnSite, PayQr, PayQrPaid, DeskPayQr; **нет доски** на фазы «номер» и «код» двери до занятия (EventLeaderAddPhone — ведущей, AttendAddPractitioner — практика в зале) |
| **WriteToBooked («Розсилка»)** | владелец, ведущая-гость (ключ «Розсилка») | **G + панель 1357–1367** | **Broadcast** (PR #9418); в индексе только в строках `/me/messages`, в строке EventDetail (305) и в строке `/me/event/{SlotId}` его нет; **нет DeskBroadcast** |
| FindReplacement | ведущая-гость (ссылка `LeaderCannotComeRow`) | G + панель 1102–1113 | EventTeacherFind, DeskEventTeacherFind |
| LeaderAdd | ведущая-гость | G + панель 1369–1375; единственный вход (1162) — в старом списке записавшихся, который при `_ownerRoster != null` не грузится (2818), у `EventOwnerView` параметра нет — **из кода, что я прочитал, вход недостижим** | EventLeaderAdd, EventLeaderAddPhone, DeskEventLeaderAdd |
| Reschedule | записанная ученица; владелец со своей записью (старая строка 646) | G + панель 1316–1355 | ученица: EventMoveOwn (на ратификации); владелец со своей записью — **нет доски** |
| Transfer | владелец, старая строка списка (1250), при `_ownerRoster != null` недостижим | G + панель 1377–1433 | EventMoveStudent — в индексе только на маршрутах правки, не на EventDetail |
| **Conduct («Провести / закрыть»)** | владелец, ведущая-гость | **G + панель 1435–1643** | таблица ниже |

### Conduct по состояниям

| Состояние | Доска |
|---|---|
| Открытый список, кто-то ещё не отмечен (док «Назад · Усі прийшли · Готово») | Attend, AttendDark, AttendZoom (онлайн); **нет DeskAttend** |
| Все отмечены (док «Завершити») | AttendAllCame, AttendAllCameDark; десктопа нет |
| Закрыто, окно правки, чтение | AttendSealedRead(+Dark), DeskAttendSealedRead |
| Закрыто, правка | AttendSealed(+Dark), DeskAttendSealed |
| Лист «Додати людину» | AttendAdd(+Dark), DeskAttendAdd; AttendAddPractitioner(+Dark), DeskAttendAddPractitioner |
| Закрыто за окном правки («Заняття закрито», только чтение) | **нет доски** (`AttendSealedRead` — только окно 48 часов) |
| Старый список при выключенном `AttendanceWhoCameSheet` (1523–1618) | **нет доски** (board-index, строка 158: «дошки поки в стадії „чекає схвалення власника“») |

Доски `Attend*` в индексе стоят под маршрутом `/admin/attendance` (строка 158), а не в строках EventDetail (305) и `/me/event/{SlotId}` (100).

Состояния владельца, у которых есть доска, но нет шага и (насколько нашёл `grep`) нет кода в `EventOwnerView`: EventOwnerPast, EventOwnerStarted, EventOwnerSoonOnline, EventOwnerCancelled, EventOwnerDraft, EventRentOwner (спека, строка 223: «Not built»). Список «Хто прийшов» (`_past`, доска EventOwnerPast) рисуется только в старом теле (1115–1140).

## Закрытие занятия: что говорит код (из чтения, не из поведения)

`SealFromConductAsync` (5152–5167) не присваивает `_step`; после `SealOccurrenceForSlotAsync` вызывает `LoadRosterAsync()` (4873–4896), а тот не трогает ни `_step`, ни `_ownerRoster`. Значит верен вариант **(a)**: `_step` остаётся `Conduct`, владелец остаётся в старом теле на панели «Заняття закрито» до «Назад». Вариант **(b)** кодом не подтверждается: `_ownerRoster` присваивается только в `LoadAsync` (2729, 2781, 2795) и `ReloadSignUpsAsync` (4058, `?? _ownerRoster`); клиент списка (`ClassRosterClient.GetAsync`) для владельца закрытого занятия возвращает не `null`.

После «Назад» вид владельца возвращается со списком, прочитанным **до** закрытия: `_ownerRoster`, `_occurrenceSealed`, `_mayConduct`, `_past` обновляет только `LoadAsync`.

Чего код не позволяет заключить: что видит человек в работающем приложении; перезагружает ли хост `EventDetail` после `OnBookingChanged` (`FeedPage.razor:1448` вызывает `ReloadActiveAsync`, `CalendarPage` и `EventDetailPage` обработчика не передают); включены ли флаги `CalendarFollowerDetail`, `AttendanceWhoCameSheet`, `AttendanceSealedRosterCorrection` в какой-либо среде.

## Шаги и роли без доски — для владельца (в порядке важности для бага)

1. **DeskBroadcast** — у «Розсилки» есть только фонная доска; Broadcast не стоит в строке EventDetail индекса.
2. **Conduct, закрыто за окном правки** — «Заняття закрито», только чтение, без доски.
3. **DeskAttend, DeskAttendAllCame, DeskAttendZoom** — 1440 для проведения занятия.
4. **Cancel своей записи у владельца**, **Reschedule со своей записью у владельца** — шаги после нажатия на полосе `EventOwnerBooked`.
5. **Pay, тело оплаты** (после выбора способа) и **AddByPhone, фазы «номер» и «код»** двери до занятия.
6. **DeskConfirmCancel** (без оплаченных записей), **DeskTakeSeat**, **DeskPay**, **DeskSubstStudent**.
7. Состояния владельца с доской, но без кода: **EventOwnerPast** (нужен в слое 4 этого стека), EventOwnerStarted, EventOwnerSoonOnline, EventOwnerCancelled, EventOwnerDraft.
8. Индекс: `Broadcast` и `Attend*` добавить в строки EventDetail (305) и `/me/event/{SlotId}` (100); `EventMoveStudent` — туда же.

## Тесты, которые есть

`EventDetailPageTests.cs` выбирает вид по роли (подписчик, ведущая-гость, владелец, ученица, очередь, черновик) — все проверки отсутствия `.ev-hero` и `.ev-where` стоят только в `Step.None` (строки 3950, 8351, 8571, 8607). Тесты, которые открывают шаг как владелец при активном виде владельца и проверяют, что шапки, карточки и цены нет, **не найдены**; закрытие занятия при активном виде владельца тоже не тестируется. Это закрывает регрессионный тест слоя 2.

## План стека #10770

1. Этот аудит (docs).
2. Шаг не рисует старое тело для роли с новым видом; регрессионный тест «роль × шаг → не старое тело».
3. После `Sealed` / `AlreadySealed` выйти из `Conduct` и перечитать (`LoadAsync`), чтобы вид владельца показывал закрытое занятие, а не список до закрытия.
4. `EventOwnerPast` — состояние «прошло» вида владельца («прийшли 8 з 9», «Хто прийшов», док «Розсилка · Дублювати»), по доске PR #9425.

Скриншоты 390/1440 «экран | доска» для «Розсилки» и закрытия занятия — на слоях 2–3, после деплоя на staging.
