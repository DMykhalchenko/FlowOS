# Заготовка ТЗ · B-01 · B-02 · B-03 (+A-06) · Формы создания и правки занятия/события (T1) — **ЗАМЕЩЁН `I4-event-form.md`**

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/B-forms-pickers.md` (§0, §2, §5, §6), `../registry/A-feed-calendar-sheets.md` (A-06, A-71…A-73, A-88, A-89). Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`. Тир T1: путь «создание занятия» + P10 меняет структуру формы.

## 1. Назначение
Создание и правка занятия: B-01 `/practitioner/events/new` (`Pages/Practitioner/CreateVenuelessEventPage.razor:2`, Practitioner, venue-less), B-02 `/practitioner/events/{SlotId}/edit` (`EditVenuelessEventPage.razor:2`), B-03/A-06 `/admin/schedule/new`, `/admin/schedule/{SlotId}/edit` (`Pages/Scheduling/CreateSlotPage.razor:3-4`, `AdminDisciplineGateLayout`, PractitionerOrHost). Видят: Teacher / Host, own. Входы: AssistRow «Додати подію» (A-24/A-25), кнопки календаря (`{CreateHref}?date=`, `FlowCalendar.razor:1028`), `EventCreateModeSwitch` между формами, редиректы (`/admin/schedule` → лента).

## 2. Данные
| Поле | Показ (контроль) | Источник | Агрегат.поле | Правка |
|---|---|---|---|---|
| Тип (Заняття/Індивідуальне) | `OptionPicker` → inline-сегмент (B-01 `:73-79`) | форма | ScheduleEventType | только создание; `Series` disabled в правке (`CreateSlotPage.razor:224-231`) |
| Дисципліна | `OptionPicker` (`:81-88`), >12 → Sheet | профиль/таксономия | слот.Discipline | форма |
| Назва | заголовок панели `TitleEditable` | форма | слот.Title (MaxLength 120 `:791-793`) | форма |
| Дата/Початок/Тривалість | `FlowDateTimeField` + `FlowTimeField` (FlowSheet), чипы 30/45/60/75/90/120 (`EventTimingFields`) | форма | слот.StartUtc/Duration | форма (B-03 дублирует блок inline `:232-290`) |
| **Формат** | `FlowSegmented Filled` 2 пункта (`CreateSlotPage.razor:363-366`, `CreateVenuelessEventPage.razor:106-107`), Online за Pro (`LockedIndex`) | форма / `IClassDefaultsClient` | `ClassFormat` (`InPerson=0, Online=1`) | **только создание**, в правке не рисуется (`CanChooseFormat => !IsEdit :690`) |
| Посилання на зустріч | `FlowLineField url` Required при Online (`:118-122`, `:381-386`) | форма | слот.MeetingLink | форма |
| Адреса / Зал | `FlowLineField`+`AddressMapPicker` (`:133-140`) ⟷ `OptionPicker`+`QuickAddHallSheet` (B-03 `:388-398`) | форма | слот.Hall / geo | форма; взаимоисключающе с Online |
| Місткість / Ціна | `FlowLineField number`; степпер от зала (B-03 `:~422-437`) | форма | слот.Capacity/Price | форма |
| Учасники | `FlowParticipants`+`FlowClientPicker` (B-03, только создание) | CRM | брони | форма (бронирует после создания) |
| Опис / Обкладинка | `FlowTextarea`, `FlowUpload CropShape.Wide` | форма | слот.Description/Cover | форма |
Двойной редактор/без редактора: нет новых; импорт (B-04) не имеет формата и требует `HallId` (`ImportSchedulePage.razor:310-311`).

## 3. Действия
Primary: «Створити»/«Зберегти» (док `FlowCreatePanel`: `Скасувати · [Чернетка] · Створити`; в правке — `Скасувати подію` (danger) · `Зберегти`, `Shared/FlowCreatePanel.razor:144-170`). Подтверждение отмены — inline `.flow-confirm` (`CreateSlotPage.razor:163-172`, `EditVenuelessEventPage.razor:67-76`). Модель: **батч при Save**. B-01 пишет в три вызова не транзакционно: слот (`:706`) → бронь студента (`:727-740`) → интерес (`:744-757`), ретрай доделывает (`:704-706`). Валидация: create — все ошибки сразу; B-02 — первая (расхождение CC §4a-event).

## 4. Состояния
Forbidden / `_requiresSpaceOnboarding` — state-panel с одной ссылкой (B-03 `:119-145`); ошибка Pro — inline-ссылка `/pricing` (B-01 `:55-58`); пауза: **нет** (`ScheduleSlotStatus` = Draft/BookingOpen/Cancelled); Hybrid: **нет**; «сужение называет себя» — не применимо.

## 5. Адаптив
390×844 — канон (`docs/ui/pages/practitioner/events/new/spec.md`, `docs/ui/pages/admin/schedule/new/spec.md`); ≥640 — FlowSheet-пикеры диалогом; 844×390 и 1440 — не покрыто макетом.

## 6. Что меняет v3.1 (по решениям D12)
> **Замещён брифом `I4-event-form.md`** (D12-I4: одна форма вместо `CreateSlotPage` и `CreateVenuelessEventPage`). Ниже — фиксация сравнения; решения — в I4.

| Код | Было → станет | Решение |
|---|---|---|
| Маршрут | `/admin/schedule/new`, `/practitioner/events/new` → `/events/new`, `/events/{id}/edit`, `/events/import` | D12-I4 (DEC-186) |
| P10 | формат 2 → 3 значения; Hybrid за Pro, вместимость по залу, дефолт «Офлайн»; пауза — ключ «Пауза» | D12-F1, F2 (DEC-192, DEC-196) |
| Словарь | «Формат»/«Тип»; «Створити заняття», «Нове заняття»; «Скасування — не пізніше ніж за, год» | D12-F3 |
| P3 | док `FlowCreatePanel` сохраняется: создание «Скасувати · Створити», правка «Скасувати · Зберегти» | D12-A3 |
| Контроли | «Організатор» — `OptionPicker`, без залитых сегментов | D12-Q45 (DEC-195) |

## 7. Конфликты и зависимости
Словарь: «Формат» = `ClassFormat` и `SessionFormat {Individual=1, Group=2}` (`src/Modules/Relationships/.../SessionFormat.cs:11-15`, метка в `CalendarSessionProposal.razor:49-53`) — Q35. Дубли: B-03 копирует `EventTimingFields` (`EventTimingFields.razor:7-10`). Тесты: `CreateSlotPageTests`, `CreateSlotPageCssGuardTests`, `CreateVenuelessEventPageTests`, `EditVenuelessEventPageTests`, `FlowCreatePanelTests`, `FlowSegmentedTests`, `OptionPickerTests`, `FlowTimeFieldTests`, `FlowDateTimeFieldTests`, `EventTimingFieldsTests`, `SheetCloseContractGuardTests`, `WashiFormLayoutGuardTests`, `tests/Unit/FlowOS.Tests.Unit.Scheduling.Domain` (INV-SCH-008…011), `FeedSlotMapper`-тесты (CI §5 №12). Домен: ~32 файла (HO «Домен и данные»), CHECK-констрейнты `schedule_slots`, Telegram-анонсы, iCal, `DiscoveryFeedSource`. Зависит от HO шагов 3a/3b.

## 8. Новые строки локализации
Кандидаты: пункт формата «Онлайн + офлайн» (`CreateSlot.Format…`, сегодня `_formatLabels` ×2 `CreateSlotPage.razor:1058`, `CreateVenuelessEventPage.razor:318`); «Пауза», «Продовжимо о …», подпись `resumeAt`; бюджет `Detail` ≤ 40 симв.; Pro-подсказка `CreateSlot.ProBadge`.

## 9. Открытые вопросы (после D12)
См. `I4-event-form.md` §9. Файл оставлен ради сравнения «до»; **замещён** I4.

## 10. Что нарисовать (артборды)
Перенесено в `I4-event-form.md` §10 (M5-1…M5-4). Здесь артбордов нет.

## 11. Данные для макета
См. `I4-event-form.md` §11.

## Дельта D13 (2026-10-12, #7304)

DEC-204 W1–W5: форма → визард из 5 шагов, «Чернетка» на каждом шаге, правка — тот же визард; словарь контролов без пилюль; «Організатор» — подчёркнутый сегмент. Зависимости домена: черновик слота (`CreateDraft`), Hybrid (DEC-196), пауза (DEC-192), «перше безкоштовне» и условия отмены — владелец не определён. Источник: `decisions-D13-canvas-wave1.md`.

## Дельта D16 (2026-10-12, #7325)

DEC-226: «Складники практики» вместо одной дисциплины (D16-W1); место «У просторі · Інше місце» с картой (D16-W2); «Розрахунок із простором» первой строкой шага 4 (D16-W3). Формат по умолчанию — из контекста (DEC-220 M5).

## Дельта D17 (2026-10-12, #7365)

DEC-231 Q2–Q4: на шаге «Де» индикатор «Ліміт» (только когда формат включает онлайн), панель недель, «Активувати Pro» вместо «Далі»; DEC-232 O1: любая ссылка, платформа под полем («Google Meet ✓»); квота — 1 онлайн в неделю, гибрид считается.
