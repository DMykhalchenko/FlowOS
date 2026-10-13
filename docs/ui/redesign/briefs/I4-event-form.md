# Заготовка ТЗ · I4 · Единая форма занятия `/events/*` (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `task/task-docs-record-d12-decisions-route-map-7287` @ `main` `f4eb5405d`
Основание: D12-I4 (DEC-186), F1, F2, F3 (DEC-192, DEC-196), Q45 (DEC-195), A3 (DEC-187); `../route-map.md` §2, §4.2, §5, §8 (фаза R4). Заменяет `B-01-event-forms.md`. Тир T1: путь «создание занятия» + P10. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`.

## 1. Назначение
Одна форма вместо `CreateSlotPage` (`Pages/Scheduling/CreateSlotPage.razor:3-4`, студия) и `CreateVenuelessEventPage` (`Pages/Practitioner/CreateVenuelessEventPage.razor:2`, «я сам»); маршруты `/events/new`, `/events/{id}`, `/events/{id}/edit`, `/events/import`. Организатор («студия» / «я сам») выбирает команду и политику; сегодня переключатель — `EventCreateModeSwitch` (`Shared/EventCreateModeSwitch.razor`, показывается при tenant claim **И** роли Teacher). Публичный `/events/{id}/book` уже на этом префиксе и не меняется. Входы: AssistRow «Додати подію» (`Feed/EventCreateRoute.cs:9-15`), календарь (`?date=`), `ForSessionInterest` (`:32+`), уведомления (`Notifications/NotificationTarget.cs:86,87`).

## 2. Данные
Сравнение двух форм — `../route-map.md` §5 (без дизайна). Поля сводно:
| Поле | Студия | «Я сам» | Единая форма |
|---|---|---|---|
| Организатор | `OptionPicker` (было залитый сегмент) | то же | `OptionPicker`, без `Filled` (Q45); показывается, когда есть выбор |
| Викладач | `OptionPicker` + `QuickAddInstructorSheet` | нет | по организатору «студия» |
| Тип | `OptionPicker` (Host), серия — `FlowSegmented` | Заняття / Індивідуальне | «Тип» = Заняття / Серія / Майстер-клас / Індивідуальне (F3); серия и майстер-клас скрыты для организатора «я сам» (DEC-172 п.4) |
| Дисципліна, Назва, Дата/Початок/Тривалість, Ціна, Опис | да (`EventTimingFields`; в студии дубль inline) | да | общий блок |
| **Формат** | 2 пункта, только создание | 2 пункта, только создание | **3 значения**: Офлайн · Онлайн · Онлайн + офлайн (F3); по умолчанию «Офлайн»; Hybrid за Pro, т.к. содержит онлайн (F1); в правке не рисуется (INV-SCH-011) |
| Посилання | при Online | при Online | для Online **и** Hybrid |
| Зал / Адреса | `OptionPicker` + `QuickAddHallSheet` | `FlowLineField` + `AddressMapPicker` | для Офлайн и Hybrid; сегодня `@if (IsOnline) {MeetingLink} else {Hall}` (`CreateSlotPage.razor:381-398`) |
| Місткість | степпер от зала | число | по местам зала; онлайн не ограничен (F1) |
| Учасники, Обкладинка | да | нет | по организатору «студия» |
| Учень (read-only) | нет | `?student=` | по организатору «я сам» |

## 3. Действия
Док `FlowCreatePanel`: создание «Скасувати · Створити», правка «Скасувати · Зберегти» (A3). Действие создания везде «Створити заняття», заголовок «Нове заняття» (F3). **Пауза** — ключ «Пауза» в detail-шторке слота (не в форме правки); время продолжения через `FlowTimeField`, подтверждение в `FlowSheet`, причина не нужна (F2). Окно отмены везде «Скасування — не пізніше ніж за, год» (F3). Модель: батч при Save; сегодня «я сам» пишет тремя нетранзакционными вызовами (`CreateVenuelessEventPage.razor:706,731,748`) — единая форма должна выбрать одну модель (риск, `route-map.md` §5).

## 4. Состояния
Forbidden / `_requiresSpaceOnboarding` (`CreateSlotPage.razor:119-145`); ошибка Pro — ссылка на `/pricing` (`CreateVenuelessEventPage.razor:55-58`); валидация all-at-once (DEC-172 п.6; `EditVenuelessEventPage.razor:256-297` останавливается на первой — расхождение); Hybrid и пауза — новые доменные состояния (P10, в домене нет: `ClassFormat` = `InPerson=0, Online=1`, `ScheduleSlotStatus` = Draft/BookingOpen/Cancelled).

## 5. Адаптив
390×844 — канон; ≥640 пикеры диалогом (`FlowTimeField.razor:15-17`); 844×390, 1440 — не покрыты.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Маршрут | `/admin/schedule/*`, `/practitioner/events/*`, `/me/event/{id}` → `/events/*` | D12-I4 (DEC-186) |
| P10 | формат 2 → 3; Hybrid за Pro, вместимость по залу, дефолт «Офлайн» | D12-F1 (DEC-196) |
| P10 | пауза — ключ дока detail-шторки, `FlowTimeField` для продолжения, без причины | D12-F2 (DEC-192) |
| Словарь | «Формат»/«Тип»; «Створити заняття»/«Нове заняття»; окно отмены; «Подія» уходит | D12-F3 |
| Док | create/edit словарь выровнен | D12-A3 |
| Контроли | «Організатор» — `OptionPicker`; без залитых сегментов | D12-Q45 (DEC-195; поправка к DEC-172 п.1) |
| Пикеры | `FlowSheet` без «назад», как у остальных | D12-A1 |

## 7. Конфликты и зависимости
Права на `/events/*`: `route-map.md` §4.2 (организатор × facet; скоуп чтения tenant vs actor). `student` в query — разные идентификаторы (CRM-клиент / студент-актор, `CreateSlotPage.razor:1349-1353` vs `CreateVenuelessEventPage.razor:635-639`). Домен: `ClassFormat.Hybrid = 2` (~32 файла, CHECK-констрейнты `schedule_slots`, Telegram, iCal, `DiscoveryFeedSource`), INV-SCH-008…011, DEC-163 п.1 (вывод — DEC-196). Тесты: `route-map.md` §7 (R4): `CreateSlotPageTests`, `CreateVenuelessEventPageTests`, `EditVenuelessEventPageTests`, `ImportSchedulePageTests`, `FlowCreatePanelTests`, `FlowSegmentedTests`, `OptionPickerTests`, `FlowTimeFieldTests`, `SheetCloseContractGuardTests`, `WashiFormLayoutGuardTests`, домен `INV-SCH-008…011`, `FeedSlotMapper`; E2E — 40 файлов тестов и 30 скриптов проверки с литералами I4. Зависит от R0 и (удобнее) до HO шага 3a.

## 8. Новые строки локализации
Кандидаты: «Нове заняття», «Створити заняття», пункт «Онлайн + офлайн», «Пауза», «Продовжимо о …», «Скасування — не пізніше ніж за, год»; бюджет `Detail` ≤ 40 симв.

## 9. Открытые вопросы (после D12)
- Политика `/events/{id}/edit` по организатору слота и скоуп чтения (tenant vs actor).
- Один смысл параметра `student` в query.
- Какая транзакционная модель у единой формы (одна операция vs «слот, затем брони»).
- Переносить ли `/events/import` для организатора «я сам» (сегодня аналога нет).
- Hybrid: точная переформулировка INV-SCH-008/009/010 — в доменном слайсе (HO шаг 3a).

## 10. Что нарисовать (артборды)
**Волна 1:** M5-1 `/events/new` Онлайн · M5-2 Онлайн + офлайн (условно, домена нет) · M5-3 правка с ключом «Пауза» (условно; ключ в detail-шторке) · M5-4 выбор времени продолжения (условно).
**Волна 2:** офлайн; серия; «я сам» vs «студия» (организатор `OptionPicker`); ошибка all-at-once; `/events/import`; тёмная.

## 11. Данные для макета
Профиль сида `mockups` (`mockup-wave-1.md` §«Сид»): аккаунт `mock.host` (организатор «студия», 2 зала, 3 викладача) и `mock.teacher` (организатор «я сам»; в студии — как инструктор); для M5-2…M5-4 состояния рисуются условно (Hybrid и пауза в сид не входят).

## Дельта D13 (2026-10-12, #7304)

DEC-204: «одна форма» (DEC-186 I4) становится «одним визардом» из 5 шагов (создание и правка); три колонки с 1024 (DEC-207 A7); док шагов — W3/W4. Источник: `decisions-D13-canvas-wave1.md`.

## Дельта D21 (2026-10-13, #7416)

DEC-249: «Організатор» — строка и шторка, чужая студия — запрос; DEC-250: условия оплаты и «Перше заняття» (Безкоштовно · −50% · Повна · Своя), фиксация после первой записи; DEC-254: строка «Веде» и шторка «Хто веде»; DEC-251: импорт в черновики.
