# Реестр группы B — формы создания/правки и пикеры

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

Сокращения: `W` = `src/Web/FlowOS.Web/Components`; PI/CI/HO = `docs/ui/redesign/profile-inventory.md`, `canon-inventory.md`, `profile-v3.1-handoff.md`; P1–P10, D11, D11a, D11b — оси и решения из задания. Метки «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Номера строк — на коммите выше; часть строк группа сняла по чтению, главный агент выборочно перепроверил их (см. `../surfaces-inventory.md` §10). Файл — текст отчёта субагента-сборщика группы с минимальной правкой формата; сведение, архетипы, тиры и сводка — в `../surfaces-inventory.md`.

Пути от `src/Web/FlowOS.Web/Components/`. CC=docs/ui/component-canon.md. Фиксировано для всех строк, если не указано: layout `PractitionerGateLayout` (`Pages/Practitioner/_Imports.razor:2`), auth `Practitioner`/`PractitionerOrHost` (`_Imports.razor:11`), facet teacher/host, ракурс own.

## 0. Ключевые выводы
1. **P10 в коде нет.** `ClassFormat` = `InPerson=0, Online=1` (`src/BuildingBlocks/*/Online/ClassFormat.cs`); `ScheduleSlotStatus` = `Draft=0, BookingOpen=1, Cancelled=2` (`src/Modules/Scheduling/.../Entities/ScheduleSlotStatus.cs`); grep `Hybrid|Paused|укритт|shelter|PowerBackup` по `src/**.cs|razor` пусто по теме (`Paused` в Practitioner/* — про `StudioCollaboration`). Форма простора для укриття/живлення — `Shared/Settings/StudioSettingsBody.razor` (мгновенно по полю, `OnField → SaveInfoAsync :645-650` — противоречит D2/R8).
2. **Три формы выбора формата** через `FlowSegmented` из двух пунктов: `Pages/Scheduling/CreateSlotPage.razor:363-366`; `Pages/Practitioner/CreateVenuelessEventPage.razor:106-107`; в правке не рисуется (`CanChooseFormat => !IsEdit` `CreateSlotPage.razor:690`). Третий пункт = новый label-массив (`_formatLabels` ×2: `CreateSlotPage.razor:1058`, `CreateVenuelessEventPage.razor:318`) + переписать `IsOnline => _formatIndex == 1` (`CreateSlotPage.razor:691`; `CreateVenuelessEventPage.razor:245`). Сегодня «ссылка» и «адрес/зал» взаимоисключающи: `@if (IsOnline) {MeetingLink} else {Hall}` (`CreateSlotPage.razor:381-398`); Hybrid нужны оба сразу (INV-SCH-008/009/010, `docs/domain/invariants.md:365-386`).
3. **Слово «Формат» занято двумя осями:** `ClassFormat` и `SessionFormat {Individual=1, Group=2}` (`src/Modules/Relationships/.../ValueObjects/SessionFormat.cs:11-15`; метка `SessionInterest.Fact.Format` `Shared/CalendarSessionProposal.razor:49-53`). Категория фильтра «Формат» (HO, CI №8) конфликтует по словарю.
4. **Вопрос FilterRail-карточки.** Все пикеры-карточки — `FlowSheet` без «назад» в шапке (контракт `tests/Architecture/*/Web/SheetCloseContractGuardTests.cs`, CC §4d: внутри `<FlowSheet>` запрещены `FlowIcon Name="close"`, `*-close`, `Common.Close`). Артборд FilterRail с «назад» проходит только как новый вид поверхности. Для категорий ≤3 вариантов `OptionPicker` вообще не открывает шторку (inline-сегмент; ≤12 — чипы).
5. Четыре «Sheet» (`RecordPaymentSheet`, `SendNotificationSheet`, `EnrolSheet`, `JoinWaitlistSheet`) — не `FlowSheet`, а тела detail-панели `FlowMasterDetail` в слоте `<Detail>` `Pages/Student/FeedPage.razor:1533-1556`, входят в док через `Dock.Enter` (семейство `DetailSheet`, `docs/ui/components/DetailSheet/spec.md`). `QuickAddHallSheet`/`QuickAddInstructorSheet` — настоящие `FlowSheet` со своей `FlowPlate`-кнопкой, без `Dock.Enter`.
6. Два вида дока в формах: через `FlowCreatePanel` (`Shared/FlowCreatePanel.razor:144-170`: `Скасувати · [Чернетка] · <Підтвердити>`, в правке слева danger-ключ вместо «Скасувати») и свой `Dock.Enter` с `Keys` (content-hub, шторки FeedPage, FindSpace); третий — `VenuesPage` и `QuickAdd*` рисуют `FlowPlate` в теле (расхождение с CC §4a «actions on a bottom action dock»).

## 1. Реестр группы B
Обозначения P: S меняет структуру, V вид, - не затрагивает, ! конфликт.
| ID | маршрут/хост | файл:строка | тип | спека (статус) | mockup | P | архетип | тир |
|---|---|---|---|---|---|---|---|---|
| B-01 | `/practitioner/events/new` | `Pages/Practitioner/CreateVenuelessEventPage.razor:2` (auth `:3`) | форма | `docs/ui/pages/practitioner/events/new/spec.md` (live #6479…) | есть | P8 V, P10 S (формат Hybrid) | форма создания | T1 |
| B-02 | `/practitioner/events/{SlotId}/edit` | `Pages/Practitioner/EditVenuelessEventPage.razor:2` | форма правки | `…/events/[SlotId]/edit/spec.md` (new #6523) | есть | P8 V, P10 S (формат не показан в правке; место для «Пауза») | форма правки | T1 |
| B-03 | `/admin/schedule/new`, `/admin/schedule/{SlotId}/edit` | `Pages/Scheduling/CreateSlotPage.razor:3-4` | форма | `docs/ui/pages/admin/schedule/new/spec.md` (scaffolded — pending) | есть | P8 V, P10 S (формат, пауза в доке правки) | форма создания/правки | T1 |
| B-04 | `/admin/schedule/import` | `Pages/Scheduling/ImportSchedulePage.razor:2` | форма (3 шага) | `…/admin/schedule/import/spec.md` (spec-first #4338) | есть | P10 S (формата нет; `IsConfirmable` требует `HallId` `:310-311`) | форма импорта | T2 |
| B-05 | `/practitioner/venues/new` | `Pages/Practitioner/CreateHallPage.razor:2` | форма | `docs/ui/pages/practitioner/venues/spec.md` (scaffolded) | есть (venues) | P8 V (укриття/живлення — Tenant, не Hall) | форма создания | T2 |
| B-06 | `/practitioner/instructors/new` | `Pages/Practitioner/CreateStudioInstructorPage.razor:2` | форма | `…/instructors/spec.md` | есть | P8 V | форма создания | T3 |
| B-07 | `/practitioner/students/invite` | `Pages/Practitioner/InviteStudentPage.razor:2` | форма + результат-шаг | `…/students/invite/spec.md` (scaffolded #6652) | есть | P8 V | форма создания | T2 |
| B-08 | `/practitioner/host-leases/new` | `Pages/Practitioner/ProposeHostLeasePage.razor:2` | форма | `…/host-leases/new/spec.md` (built #4646, #6843) | есть | P8 V | форма создания | T2 |
| B-09 | `/practitioner/content/new` | `Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor:2` (`[Authorize]` `:3`) | форма | `…/content/new/spec.md` (scaffolded) | есть | P8 V | форма создания | T3 |
| B-10 | `/practitioner/content/{Id}` | `Pages/Practitioner/ContentHub/EditPlatformContentPage.razor:2` | форма правки + жизн. цикл | `…/content/[Id]/spec.md` (scaffolded) | есть | P8 V | форма правки | T3 |
| B-11 | `/practitioner/learning-paths/new`, `/{Id}` | `Pages/Practitioner/LearningPaths/PractitionerLearningPathPage.razor:2-3`; тело `Shared/LearningPathEditor.razor:42` (auth `:8`) | форма | `docs/ui/pages/admin/learning-paths/spec.md` («Two owners, one form») | есть | P8 V | форма | T3 |
| B-12 | Календар (шаг предложения) | `Shared/CalendarSessionProposal.razor:1-60` | форма в day-panel | `docs/ui/components/FlowCalendar/spec.md` | *не проверено* | P10 ! (метка «Формат» = Individual/Group) | форма | T2 |
| B-13 | FeedPage detail-pane (Record payment) | `Shared/RecordPaymentSheet.razor` | шторка-форма (тело детали) | `docs/ui/components/DetailSheet/spec.md` (spec-done #2621) | есть | P1 ! (R5: не FlowSheet, док) | detail-шторка-форма | T1 (путь оплаты) |
| B-14 | FeedPage (Send notification) | `Shared/SendNotificationSheet.razor` | шторка-форма | DetailSheet spec | есть | P1 ! | detail-шторка-форма | T2 |
| B-15 | FeedPage (Enrol) | `Shared/EnrolSheet.razor` | шторка-форма | DetailSheet spec | есть | P1 ! | detail-шторка-форма | T3 |
| B-16 | FeedPage (Join waitlist) | `Shared/JoinWaitlistSheet.razor` | шторка-форма | DetailSheet spec; CC §6b | есть | P1 ! | detail-шторка-форма | T2 |
| B-17 | CreateSlotPage «Додати простір» | `Shared/QuickAddHallSheet.razor:12-37` | FlowSheet-форма | CC §4a-event (#7170) | нет | P1 V (своя FlowPlate) | шторка создания | T3 |
| B-18 | CreateSlotPage «Додати викладача» | `Shared/QuickAddInstructorSheet.razor:14-43` | FlowSheet-форма | CC §4a-event | нет | P1 V | шторка создания | T3 |
| B-19 | VenuesPage (правка/удаление зала) | `Pages/Practitioner/VenuesPage.razor:101-217` | шторка-форма + confirm | `…/venues/spec.md` | есть | P1 V, P3 S (D4: «Приміщення» → профиль) | шторка правки | T2 |
| B-20 | InstructorsPage (3 confirm) | `Pages/Practitioner/InstructorsPage.razor:191-257` | confirmation-шторки | `…/instructors/spec.md` | есть | P1 V | confirmation | T3 |
| B-21 | `/practitioner/instructors` | `Pages/Practitioner/InstructorsPage.razor:2` | список | `…/instructors/spec.md` | есть | P5 V? (person-focus), P6 - | список | T3 |
| B-22 | `/practitioner/venues` | `Pages/Practitioner/VenuesPage.razor:2` | список залов | venues spec | есть | P5 V (строка зала без человека), P3 S (D4) | список | T2 |
| B-23 | `/practitioner/collaborations` | `Pages/Practitioner/CollaborationsPage.razor:2` | список + inline-confirm | `…/collaborations/spec.md` | есть | P6 - | список | T3 |
| B-24 | `/practitioner/find-space` | `Pages/Practitioner/FindSpacePage.razor:2` (auth `:3`) | плитки + контекстный док (`Dock.Enter :312`) | `…/find-space/spec.md` (scaffolded) | есть | P6 - (поиск по дисциплинам профиля `:180`) | выбор-плитки | T2 |
| B-25 | `/practitioner/schedule` | `Pages/Practitioner/SchedulePage.razor:2` (auth `:3`) | FlowCalendar Week | `…/schedule/spec.md` | есть | P5 V, P10 S (Paused строка) | календарь | T2 |
| B-26 | `/practitioner/rent-charges` | `Pages/Practitioner/RentChargesPage.razor:2` | список read-only | `…/rent-charges/spec.md` | есть | - | список | T3 |
| B-27 | 10 редиректов (§1а) | — | редирект | — | — | - | редирект | T3 |
| B-28 | пикеры (§3) | — | пикер | `docs/ui/components/*` | есть | см. §3 | пикер-шторка | см. §3 |
### 1а. Редиректы `Practitioner/*`
`/practitioner/settings/disciplines` (`DisciplinesSettingsPage.razor:2,12`) → `/settings?active=teach-disciplines` · `/practitioner/calendar` (`HostCalendarPage.razor:2,13`) → `/calendar` · `/practitioner/host-leases` (`HostLeasesPage.razor:2,34-35`) → `/me/feed?group=…&view=leases` · `/practitioner/collaborations/new` (`InviteCollaborationPage.razor:2,21-22`) → `/me/feed?group=practitioners` · `/practitioner/media-library` (`MediaLibraryPage.razor:2,13`) → `/practitioner/profile/edit?active=gallery` · `/practitioner/payments` (`PaymentsPage.razor:2,10`) → `/me/feed?group=payments` · `/practitioner/spaces` (`SpacesPage.razor:2,13-14`) → `/me/feed?group=spaces` · `/practitioner/trust` (`TrustLedgerPage.razor:2,13`) → `SettingsDeepLinks.TrustCellRoute` · `/practitioner/content` (`ContentHub/PractitionerContentHubPage.razor:2,18-19`) → `/settings?active=<SettingsTree.Pages>` · `/practitioner/profile/edit` (`EditProfilePage.razor:2,44-52`) — рендерит только галерею (`?active=gallery`, `SettingsShell` + `ProfileGalleryEditBody`), иначе → `/settings?active=profile` (CI §2.4 «устарело»; по D5/R18 уходит в режим правки профиля).

## 2. Формы: поля × контроль × валидация × док × коммит
Общее: ключи дока `FlowCreatePanel`: create `Скасувати · [Чернетка] · Створити/Зберегти` (`Shared/FlowCreatePanel.razor:144-166`), edit `DeleteLabel (danger) · Зберегти`; `Dock.Enter` внутри (`:167`). Ключ активен до Save (#3650, #7208), ошибки одним списком (`CreateVenuelessEventPage.razor:661-693`). Коммит — батч при Save, кроме отмеченного.
### B-01 `CreateVenuelessEventPage` (`:40-195`)
Організатор `EventCreateModeSwitch` (`:65`, навигация) · Тип `OptionPicker<string>` Required, 2 варианта → inline-сегмент (`:73-79`; Individual фиксирует capacity=1 `:222-231`) · Дисципліна `OptionPicker<string>` (`:81-88`; ручная DisciplineRequired `:675`; >12 → Sheet) · Назва — заголовок панели `TitleEditable` (`:40-45`; Required/MaxLength 120 `:791-793`) · Дата/Початок `EventTimingFields` → `FlowDateTimeField` DateOnly (поповер) + `FlowTimeField` (FlowSheet), `TryParseWallClock` (`:664-668`), Min=Today · Тривалість — inline чипы 30/45/60/75/90/120 (`EventTimingFields`) · **Формат** `FlowSegmented Filled` 2 пункта (`:106`), Online `LockedIndex` без Pro (`:107`), подсказка + `/pricing` (`:108-114`) [P10] · Посилання `FlowLineField type=url Required` (`:118-122`), только Online (`:671-672`) [P10] · Адреса `FlowLineField` + `AddressMapPicker IconOnly` в `<Trailing>` (`:133-140`) + JS geo-suggest; Required при офлайне (`:673-674`); при онлайне скрыта (`:124-131`) · Учень read-only `FlowLineField Disabled` (`:171-174`, `?student=`) · Місткість/Ціна `FlowLineField number` ×2 в `FlowFieldRow` (`:178-186`; int>0, цена≥0 `:677-687`) · Опис `FlowTextarea` (`:189-192`). Док: `FlowCreatePanel`; Save → `CreateVenuelessSlotAsync` (`:706`), затем бронь студента (`:727-740`) и привязка интереса (`:744-757`) — **три последовательных вызова, не транзакция**, ретрай доделывает (`:704-706`). Confirmation-шторок нет; ошибка Pro → inline-ссылка `/pricing` (`:55-58`); после успеха `/calendar` (`:759`).
### B-02 `EditVenuelessEventPage` (`:37-122`)
Дисципліна `OptionPicker`; Дата/Початок/Тривалість `EventTimingFields`; Адреса disabled `FlowLineField` только если сохранена (`:96-103`); Місткість/Ціна; Опис. Нет Тип, нет Формат. Док: `OnDelete = Скасувати подію` (danger) + `Зберегти` (`:46-47`). Подтверждение отмены — **inline `.flow-confirm` alertdialog, не шторка** (`:67-76`). Валидация: по одному сообщению, стоп на первом (`:256-297`) — расходится с create (всё сразу) и CC §4a-event «all-at-once». Ссылка на бронь + копирование (`:58-62`). Отмена с причиной `practitioner.cancelled` (`:232`).
### B-03 `CreateSlotPage` (`:40-601`)
Організатор `EventCreateModeSwitch` Hidden в правке (`:103`) · Викладач `OptionPicker` Required, `OnAddNew` → `QuickAddInstructorSheet` (`:105-114`) · Тип `OptionPicker` (Host only), disabled для Series в правке (`:224-231`) · Дисципліна `OptionPicker` · Назва — заголовок панели · Дата/Початок `FlowDateTimeField` ×2 (дублирует `EventTimingFields`, inline `:232-290`) · Тривалість чипы inline (`:~260-282`) · Серія `FlowSegmented Filled` ×2 + `FlowLineField` count/date (`:327-340`) · **Формат** `FlowSegmented` 2 пункта, только создание (`:363-366`) [P10] · Посилання `FlowLineField url` (`:381-386`) ⟷ Зал `OptionPicker` + `OnAddNew` → `QuickAddHallSheet` (`:388-398`) · Місткість степпер ± (`cs-stepper`, `:~422-437`) офлайн / `FlowLineField` онлайн (`:~418`) · Ціна `FlowLineField` (merged warning по blur) · Учасники `FlowAccordion` + `FlowParticipants` + `FlowClientPicker` (`:~460-477`), только создание · Опис + Обкладинка `FlowAccordion` → `FlowTextarea` + `FlowUpload CropShape.Wide` (`:~520-560`). Док: `Скасувати · Чернетка · Створити` / `Скасувати подію · Зберегти` (`:44-56`). Confirm отмены — inline `.flow-confirm` (`:163-172`). Валидация all-at-once. Коммит: батч; создаёт слот, затем бронирует участников (частичные сбои → сводка, слот не откатывается). Forbidden/`_requiresSpaceOnboarding` — state-panel с одной ссылкой (`:119-145`).
### B-04 `ImportSchedulePage` (`:44-…`)
Шаги `Paste → Review → Result` (`ImportStep :248`). `FlowTextarea` (`:78`), `FlowUpload` CSV без кропа (`:90`), `OptionPicker` «зал/викладач за замовчуванням» (`:106-118`), по два `OptionPicker` на строку (`:203-213`). Док: один ключ, лейбл «Розпізнати / Створити N / Готово» (`:292-297`), `CanSave=!_isBusy`; Back — ссылка в теле. Коммит пакетный. P10: формата нет, зал обязателен → онлайн/hybrid импортом не создать (чтение).
### B-05 `CreateHallPage` (`:23-77`)
Назва (`FlowLineField` Required, MaxLength 120), Місткість (number, Required), Обладнання, Фото (`FlowUpload CropShape.Wide`). Валидация `EditContext.Validate()` в `SaveFromDock` (`:126-130`) + capacity>0 (`:135`). Док `Скасувати · Створити зал`. Коммит: фото → `CreateHallAsync` (`:148-156`). `returnUrl` (`:92-93`) — в форму занятия. Те же поля, что `QuickAddHallSheet`.
### B-06 `CreateStudioInstructorPage` (`:25-80`)
Імʼя `FlowLineField`, заметка «не привʼязано» (`:57-60`), Аватар `FlowUpload CropShape.Square`. Док `Скасувати · Створити`. Правки нет (нет update-команды `:21-22`).
### B-07 `InviteStudentPage` (`:23-91`)
Імʼя (MaxLength 80), Контакт `FlowLineField` (autocomplete off). Per-field `<p role=alert>` (`:115-118`). Док один ключ `OnSave = InviteAsync → DoneAsync` (лейбл меняется `:26`). Результат: ссылка + `FlowQrCode` (`:31-40`), ожидающие с «Скасувати» (`:68-84`) — мгновенные действия вне дока.
### B-08 `ProposeHostLeasePage` (`:33-125`)
Кому `OptionPicker` Required; Зал `OptionPicker` (пусто = «вся студія» `:77-83`); Період `FlowCalendar RangeMode` inline (`:98-107`); Ставка `FlowLineField number` (0 = безкоштовно). `ValidationMessage` (`:89`), `FixFields` (`:212-223`), окно ≤6 мес. Док `Скасувати · Запропонувати`.
### B-09/B-10 Content Hub (practitioner)
Create (`:1-150`): Назва `FlowLineField` + `DeriveSlug`, Slug за «змінити» (#6501 `:48-77`), блоки `ContentBlockEditor`; свой `Dock.Enter :188` `Закрити · Guide (disabled) · Створити`. Edit (`:1-380`): Назва, Slug (+подтверждение смены `FlowCheckbox` `:56-61`), блоки, SEO в `<details>`: MetaTitle/Description/OgImageUrl, `OgImagePicker`, `SeoPreviewCard` (`:94-113`); `Dock.Enter :316` `Закрити · Guide (disabled) · Зберегти / Опублікувати`; Unpublish/Archive `FlowButton` в теле + inline confirm Так/Ні (`:130-165`). Обе не на `FlowCreatePanel`, своя верхняя панель «‹ + eyebrow» (`ch-back` `:36-42`). Коммит батч; публикация save→publish последовательно (`SaveThenPublishAsync`). Админская пара `Pages/Admin/Content/CreateContentPage.razor:2`/`EditContentPage.razor:2` — на `FlowCreatePanel` (`:15`, `:21`): две реализации одной формы.
### B-11 `LearningPathEditor` (`Shared/LearningPathEditor.razor:42-170`)
Назва, Slug, шаги: Назва шага — сырой `<input>` (`:140-145`), Урок `OptionPicker<Guid?> Clearable` (`:146-152`), Обов'язковий `FlowCheckbox`, ↑/↓/× `FlowButton`, «Додати крок». Док статусный (Draft → Publish; Published → Archive Danger `:351-361`) — мгновенные вызовы, шаги копятся до Save; `Dock.Enter :365`, без `OnSave` у FlowCreatePanel.
### B-13…B-16 шторки FeedPage
| Шторка | Поля/контроль | Валидация | Док | Коммит |
|---|---|---|---|---|
| RecordPayment (`:~45-135`) | режим плательщика `FlowSegmented` (CRM/Подія); `FlowClientPicker` либо `FlowSlotPicker`+`FlowEntityPicker`; Опис; Сума `FlowLineField` 1-99999; способ — radiogroup (`rps-opt`) | `CanRecord`, ключ disabled | `Dock.Enter :314`: `Назад · Записати` (+ фаза терминала) | `RecordOffline…` / терминал-чардж с поллингом |
| SendNotification | канал, шаблон (`OptionPicker`×2), получатель (`FlowClientPicker`/locked), ключ-корреляции `FlowLineField` | `CanSend` (`:~110`) | `:123` `Назад · Надіслати` | `RequestAsync` |
| Enrol | клиент locked; radiogroup путей (`es-opt`) | `CanEnrol` | `:137` | `EnrolAsync` |
| JoinWaitlist | `FlowClientPicker`, `FlowSlotPicker` | `CanJoin` | `:78` | `JoinAsync` |
«Назад» = `DockKey.Exit`; ключ подтверждения disabled до готовности (create-формы держат активным — расхождение с #3650). Заголовок Cormorant? *не проверено* (`.rps-hero-title`).
### B-17/B-18 `QuickAdd*`
Hall: Назва, Місткість, Обладнання `FlowLineField` ×3, Фото `FlowUpload Wide`. Instructor: Назва, Фото `FlowUpload Square`. Подтверждение — своя `FlowPlate` в теле (`qa-dock`, `:32-37`/`33-37`), `disabled` пока не valid; не `Dock.Enter`. Закрытие свайп/скрим. Создание и немедленный выбор в форме-хосте.
### B-19 `VenuesPage` шторка зала (`:101-191`)
Фото `FlowUpload Wide` + `OnUpload` (`:123-127`); Назва — **сырой `<input>`** (`:134-137`); Місткість — **сырой `<input type=range 1..500>`** (`:140-149`); Обладнання — теги (сырой `<input>` + «+», `:151-175`). Док — внутренняя `FlowPlate` `Зберегти` (`:177-185`); удаление — отдельный `FlowSheet` с danger-кнопкой в `FlowPlate` (`:197-216`). Коммит «Зберегти» батч по залу. Самая не-канонная форма группы.
### B-20 confirm-шторки `InstructorsPage`
(1) Видалення (`:191-203`); (2) Завершення співпраці (`:212-234`) с `OptionPicker` причины, кнопка disabled без причины; (3) Порука (`:243-257`) — необратима (append-only реестр доверия `:237-241`). `FlowSheet` + кнопка в теле (`.ins-confirm-acts`), без дока.

## 3. Пикеры
| Пикер | Файл | Режимы | Шторка? | Детали | Использование |
|---|---|---|---|---|---|
| OptionPicker<T> | `Shared/OptionPicker.razor:1-336` | Static (≤1) · Inline (2…InlineLimit=12) · Sheet (>12) | только Sheet (`:~136-175`) = `FlowSheet CssClass=op-sheet`, `type=search` в теле, без ×/назад; пункт «+ Додати» | Inline ≤3 = сегмент `opt-seg` (`SegmentLimit=3` `:~235`), ≥4 — чипы с «Усі» (`opt-more`); `Clearable ?? !Required` | CreateSlot/Venueless/ProposeLease/Import/SendNotification/LPE/Instructors/CalendarSessionProposal |
| FlowTimeField | `Shared/FlowTimeField.razor:1-100` | line+chevron | да: `FlowSheet CssClass=ftf-sheet` (`:41-100`), сетка часов → минут, `MinuteStep`; bottom sheet <640, диалог ≥640 (`:15-17`) | 24ч; нативный `<input type=time>` запрещён (#3301) | через `FlowDateTimeField TimeOnlyMode` |
| FlowDateTimeField | `Shared/FlowDateTimeField.razor:~45-120` | trigger → `.dtf-pop` role=dialog + backdrop | нет (поповер, свой backdrop) | нативный `datetime-local` на моб.? *не проверено* | формы занятий |
| AddressMapPicker | `Shared/AddressMapPicker.razor:25-48` | иконка → | да: `FlowSheet CssClass=amp-sheet` + Leaflet; «Підтвердити» в теле (`amp-confirm :44`) | без `Dock.Enter`; swipe = отмена (`CancelAsync`) | CreateVenuelessEvent (`:138`), StudioSettingsBody (`:159`) |
| FlowUpload (кроп) | `Shared/FlowUpload.razor:~38-110` | label → | да при `CropShape`: `FlowSheet` со сценой, зум, «Застосувати» в теле (`fu-crop-acts :~92-96`) | `CropShape {Free, Square, Wide}` (`Shared/CropShape.cs:6-17`), портретного нет (HO «Порт. кроп для hero»); без `CropShape` — `OnUpload` | CreateHall(Wide)/Instructor(Square)/Venues(Wide)/CreateSlot(Wide)/Import CSV/QuickAdd*/Gallery |
| DisciplineMultiSelect | `Shared/DisciplineMultiSelect.razor:~35-130` | Dropdown / Inline / Cloud (`DisciplineMultiSelectMode`) | нет: Dropdown = `.dms-panel` поповер + `.dms-catch`; Inline/Cloud — открытое тело | Cloud (#7150) теги, `MaxSelected`; Dropdown только `/practitioners` (`PractitionerDirectoryPage.razor:116`) → D11a | Teacher/Student settings (Cloud), Admin disciplines/Onboarding (Inline), directory (Dropdown) |
| FlowClientPicker / FlowSlotPicker / FlowEntityPicker | `Shared/Flow{Client,Slot,Entity}Picker.razor` | — | *не проверено* | | тела шторок B-13…B-16, CreateSlot «Учасники» |
| FlowSegmented | `Shared/FlowSegmented.razor` | inline, `Filled` | нет | `LockedIndex`+`LockedHint` (Pro) | форматы, частота, payer-mode, `EventCreateModeSwitch` |
| FlowCalendar RangeMode | `Shared/FlowCalendar.razor` | inline | нет | период аренды | `ProposeHostLeasePage.razor:98-107` |
Выводы (без решения): (а) «карточка выбора OptionPicker-подобная» (R12) = Sheet-режим с поиском = FlowSheet без «назад»; (б) категории ≤12 вариантов в OptionPicker не шторка, а inline; (в) `DisciplineMultiSelect` и `FlowDateTimeField` — поповеры, не FlowSheet: «карточка выбора» для дисциплин и периода потребует свести три механизма.

## 4. Тесты
Архитектурные: `SheetCloseContractGuardTests`, `DetailSheetExitKeyGuardTests`, `DockLifetimeGuardTests`, `DockKeyIconGuardTests`, `DockKeyLocalizationGuardTests`, `DockBottomReserveGuardTests`, `FlowSegmentedTouchTargetGuardTests`, `UploadControlGuardTests`, `WashiFormLayoutGuardTests`. Component (bUnit): `CreateSlotPageTests`, `CreateSlotPageCssGuardTests`, `CreateVenuelessEventPageTests`, `EditVenuelessEventPageTests`, `ImportSchedulePageTests`, `CreateHallPageTests`, `CreateStudioInstructorPageTests`, `ProposeHostLeasePageTests`, `VenuesPageTests`, `InstructorsPageTests`, `FindSpacePageTests`, `Create/EditPlatformContentPageTests`, `Enrol/JoinWaitlist/SendNotificationSheetTests`, `FlowCreatePanelTests`, `OptionPickerTests`, `FlowTimeFieldTests`, `FlowDateTimeFieldTests`, `EventTimingFieldsTests`, `FlowUploadCropTests`, `FlowUploadCssGuardTests`, `DisciplineMultiSelectTests`, `FlowSheetTests`, `FlowSegmentedTests`, `CalendarSessionProposalTests`. P10-формат: `CreateSlotPageTests`, `CreateVenuelessEventPageTests`, `FlowSegmentedTests`, `tests/Unit/FlowOS.Tests.Unit.Scheduling.Domain` (INV-SCH-008…011), `FeedSlotMapper`-тесты (CI §5 №12).

## 5. P10
| Аспект | Есть в коде | Затронуто |
|---|---|---|
| Выбор формата | 2 пункта `FlowSegmented` в B-01, B-03; в правке не рисуется; `defaults.Format == Online → _formatIndex = 1` (`CreateSlotPage.razor:1331-1332`, `CreateVenuelessEventPage.razor:502-503`, из `IClassDefaultsClient`); Pro-замок на индекс 1 (`OnlineFormatIndex :689`; `LockedIndex :366`) | третий пункт; какой онлайн-вариант за Pro (Hybrid содержит онлайн — вопрос); маппинг `defaults.Format` 0/1/2; `IsOnline` → два предиката (нужна ссылка / нужен адрес) |
| Ссылка INV-SCH-008/009 | `MeetingLink` только при Online, Required (`:118-122`; `:381-386`); пустая — `CreateSlotPage.razor:1767`, `CreateVenuelessEventPage.razor:671-672`; https-проверка в домене | Hybrid ⇒ ссылка **и** адрес/зал; сегодня INV-SCH-010 «Online не имеет зала/адреса» (`docs/domain/invariants.md:379-384`), `CreateVenuelessSlotAsync(..., format:, meetingLink:)` передаёт `IsOnline ? null : _geoLocation` (`:720-721`) — для Hybrid не обнулять адрес |
| INV-SCH-011 | в правке формат не показывается/не меняется | Hybrid остаётся «фиксирован при создании»; в правке нужна read-only строка (по HO не решено) |
| Вместимость | офлайн — степпер от зала (`SelectedHallCapacity`), онлайн — свободное поле (`:~418`) | Hybrid: какой режим — вопрос |
| Пауза слота | нет в enum/мутаторе/ключе | места по архитектуре: док правки B-03 (рядом с `Скасувати подію`, `:54-55 OnDelete`) и B-02; строка списка «Пауза · продовжимо о…» — P5. Нужен ввод `resumeAt` (`FlowTimeField`/`FlowDateTimeField`), confirm (inline vs шторка — вопрос), без причины (HO R17). Сегодня только `Cancel` с причиной `practitioner.cancelled` (`EditVenuelessEventPage.razor:232`) |
| Укриття/живлення | нет ни в `Tenant`, ни в формах | форма простора = `StudioSettingsBody` (мгновенно по полю `:645-650`, `AddressMapPicker :159`); поля HO: укриття — тип (в будівлі/поруч) + хв пішки; живлення — генератор, резервний інтернет → подходящие контролы: `OptionPicker` (2 варианта → inline-сегмент), `FlowLineField number`, `FlowCheckbox`; в `CreateHallPage`/`VenuesPage` не должны появляться (свойство Tenant, CI §5 №11) |
| Словарь | «Формат» = `SessionFormat` в `CalendarSessionProposal` | конфликт с категорией «Формат» (§0.3) |
Спеки `docs/ui/pages/practitioner/events/new/spec.md` и `…/admin/schedule/new/spec.md` фиксируют format как 2-значный (INV-SCH-011, DEC-163 slice 5: `docs/domain/decision-log.md:8309` «Hybrid classes are out of scope»); D9 это отменяет — нужна запись в decision-log.

## 6. Расхождения с каноном (фиксировать, не править)
1. `VenuesPage` (`:101-191`): сырые `<input>`/`type=range` вместо `FlowLineField`; своя `FlowPlate` вместо дока (CC §4a). 2. `Create/EditPlatformContentPage` не на `FlowCreatePanel`; в доке заглушка «Guide» (disabled). 3. `EditVenuelessEventPage` стопорится на первой ошибке, create — all-at-once (CC §4a-event). 4. `CreateSlotPage` содержит inline-копию таймингов при вынесенном `EventTimingFields` (`EventTimingFields.razor:7-10`) — дубль. 5. Confirm отмены — inline `.flow-confirm`, а не `FlowSheet` (CC §4a «confirmation bottom-sheet»); у `InstructorsPage` — `FlowSheet`: два вида. 6. Шторки FeedPage: ключ disabled до готовности, create-формы держат активным (#3650). 7. Заголовок `FlowCreatePanel` «serif ~23–24px» по канону; Cormorant (D1) меняет токен `--serif` без правки Razor (*не проверено*). 8. `AddressMapPicker` и `FlowUpload` — подтверждение внутри FlowSheet, не на доке (допустимо §4d, но противоречит R5/HO «действия на доке»).

## 7. Вопросы (не решаю)
Q-B1 FilterRail-карточка с «назад» — FlowSheet или новая поверхность. Q-B2 Hybrid: замок Pro на «онлайн+офлайн»; вместимость; дефолт `ClassFormat` в `TeacherClassDefaults`. Q-B3 пауза: место в форме правки (док vs деталь), контрол `resumeAt`, confirm inline vs шторка. Q-B4 D4: `StudioSettingsBody` коммитит мгновенно, в правке профиля нужен батч (R8/R18) — затрагивает B-19 (VenuesPage → «Зали»), CreateHall. Q-B5 словарь «Формат». Q-B6 адаптив ≥880 для FlowSheet-пикеров — артборды только 390×844; канон: bottom sheet <640, диалог ≥640; *не проверено* для карточки фильтра.

## 8. Публичные формы бронирования (перечень, группа D)
`Pages/Public/BookingPage.razor:2` `/s/{Slug}/book/{SlotId}`; `Pages/Public/VenuelessBookingPage.razor:2` `/events/{SlotId}/book`; `Pages/Embed/BookingWidgetPage.razor:9` `/embed/s/{Slug}`; `Pages/Public/MembershipPurchasePage.razor:2` `/s/{Slug}/buy/{PlanId}`; примыкающие `ConversionFormPage.razor:2`, `FeedbackPage.razor:2`, `StudioShopPage.razor:2`. Все бронирования читают `ClassFormat` (метка формата, «ссылка за 30 мин», `MeetingLinkUnlockLead`, CI §5 №12) — Hybrid затрагивает публичные карточки; публичного пикера формата нет.

## 9. Самопроверка
28 строк (B-01…B-28; B-27 = 10 редиректов, B-28 = пикеры). `@page` из `Practitioner/*` (26 маршрутов): формы 9 файлов/10 маршрутов; списки/страницы 6 (Instructors, Venues, Collaborations, FindSpace, Schedule, RentCharges); редиректы 10 (DisciplinesSettings, HostCalendar, HostLeases, InviteCollaboration, MediaLibrary, Payments, Spaces, TrustLedger, PractitionerContentHub, EditProfile). 25 файлов, 26 маршрутов, не включено: ни одного. Вне `Practitioner/*` включены: CreateSlotPage, ImportSchedulePage, QuickAdd*, RecordPayment/SendNotification/Enrol/JoinWaitlist, LearningPathEditor, CalendarSessionProposal, пикеры; намеренно не включены (группа E): `Pages/Admin/Content/Create|EditContentPage`, `Admin/Memberships/Create*`, `Admin/Shop/Create*`, `Admin/Crm/CreateClientPage`, `Admin/Bookings/CreateBookingPage`, `Admin/Payments/CheckoutPage`, `Admin/LearningPaths/CreateLearningPathPage`. Не установлено: содержимое `FlowClientPicker`/`FlowSlotPicker`/`FlowEntityPicker`; `FlowSheet.razor` не читали (контракт из `SheetCloseContractGuardTests` и CC §4d); нативный `datetime-local` в `FlowDateTimeField`; `HostOnboardingPage`, `StudioSettingsBody` (только окружение полей), `Gallery`, `Profile`, `EventDetail` (док правки слота) — не группа B; строки с `~` в `CreateSlotPage` приблизительны; `Dock.Enter` в `CollaborationsPage`/`RentChargesPage`/`SchedulePage` не найден (grep пуст); Cormorant в заголовках шторок (D1) не проверен.

## Маршрут после пакета I (D12-I1…I11)

Колонка «маршрут после I» — ссылкой на `../route-map.md` §2 (№ строки в таблице 140 директив); судьба и новый маршрут там, здесь не дублируются.

| `@page` группы | route-map §2 № | решение |
|---|---|---|
| `/practitioner/calendar` | №102 | I3, I9 |
| `/practitioner/collaborations` | №103 | I8 |
| `/practitioner/collaborations/new` | №104 | I9 |
| `/practitioner/content` | №105 | I9 |
| `/practitioner/content/new` | №106 | I6 |
| `/practitioner/content/{Id:guid}` | №107 | I6 |
| `/practitioner/events/new` | №108 | I4 |
| `/practitioner/events/{SlotId:guid}/edit` | №109 | I4 |
| `/practitioner/find-space` | №110 | I8 |
| `/practitioner/host-leases` | №111 | I9 |
| `/practitioner/host-leases/new` | №112 | I8 |
| `/practitioner/instructors` | №113 | I5 |
| `/practitioner/instructors/new` | №114 | I5 |
| `/practitioner/learning-paths/new` | №115 | I6 |
| `/practitioner/learning-paths/{Id:guid}` | №116 | I6 |
| `/practitioner/media-library` | №117 | I2, I9 |
| `/practitioner/payments` | №118 | I9 |
| `/practitioner/profile/edit` | №120 | I2 |
| `/practitioner/rent-charges` | №121 | I8 |
| `/practitioner/schedule` | №122 | I3 |
| `/practitioner/settings/disciplines` | №124 | I9 |
| `/practitioner/spaces` | №125 | I9 |
| `/practitioner/students/invite` | №126 | I8 |
| `/practitioner/trust` | №127 | I9 |
| `/practitioner/venues` | №128 | I5 |
| `/practitioner/venues/new` | №129 | I5 |
