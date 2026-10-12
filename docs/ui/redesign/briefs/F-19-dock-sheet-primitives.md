# Заготовка ТЗ · F-19 · F-20 · F-21 · Док, лаунчер, FlowSheet (примитивы оболочки) (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/F-system-offroute.md` (F-19…F-21, §6), `../registry/A-feed-calendar-sheets.md` §2, §3. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`. Тир T1: P1/P3 меняют структуру; примитивы нужны всем остальным брифам.

## 1. Назначение
`FlowDock` (`Shared/FlowDock.razor:30-110`, потребитель `MainLayout.razor:111`) — нижний док; `LauncherSheet` («Меню», `Shared/LauncherSheet.razor:23-80`); `FlowSheet`/`FlowSheetHost`/`FlowSheetPanel` (`Shared/FlowSheet.razor:1-56`, `FlowSheetHost.razor:1-30`, рендер `MainLayout.razor:110`). Ракурс own, auth.

## 2. Данные
Режимы дока: (1) три ключа Актуальне · Меню · Календар; (2) контекст с `Keys`; (3) «Закрити · Довідка · Зберегти»; (4) Locked (`HardGateActive`, `FlowDock.razor:28`). Контекст подменяется `Dock.Enter`; `MainLayout.OnLocationChanged` сбрасывает чужой (`Dock.ExitIfForeign()`, `MainLayout.razor:248`). Точки входа: 39 вызовов в 35 файлах (рег. A §2). `FlowSheet` заголовка не рисует (`FlowSheet.razor:1-6`) — «no × and no dock key» (`:4`), заголовок в теле у вызывающего (`Label`/`LabelledBy`).

## 3. Действия
Док — единственное место действий (CC §4a); пикеры внутри FlowSheet нарушают это допустимо по §4d, но противоречат HO «действия на доке» (рег. B §6 п.8). Сохранение — по контексту.

## 4. Состояния
Locked при гейтах (F-30…F-32); `LauncherSheet` — свой scrim `:23` и ручка `:25`, z 27/28 (`LauncherSheet.razor.css:15,32`) — **не `FlowSheet`**.

## 5. Адаптив
Док под окном на ≥880 (`page-canon.md:26`); FlowSheet <640 bottom sheet, ≥640 диалог (`FlowTimeField.razor:15-17`); 844×390 не проверено.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P1 | R5 распространяется на все нижние поверхности: `FlowSheet`, detail `FlowMasterDetail Sheet`, `LauncherSheet`, email-шторка входа | D12-A1 (DEC-187) |
| P1 | карточка выбора фильтра — `FlowSheet` без «назад»; свайп вниз → к вееру | D12-A2 |
| P3 | «Скасувати · Зберегти» — только профиль; формы `FlowCreatePanel`: создание «Скасувати · Створити», правка «Скасувати · Зберегти» | D12-A3 |
| Подтверждение | два вида: Danger-ключ дока (detail) и `FlowSheet` (остальное); inline `alertdialog` → `FlowSheet` | D12-A5 |
| Нижняя зона | таблица z-слоёв; один плавающий элемент сверх дока | D12-C1, C3 (DEC-189) |

## 7. Конфликты и зависимости
`LauncherSheet` не на FlowSheet — Q27. Detail-шторки на `FlowMasterDetail Sheet` — Q8. Тесты: `DockLifetimeGuardTests`, `DockKeyIconGuardTests`, `DockKeyLocalizationGuardTests`, `DockBottomReserveGuardTests`, `NavDockThreeKeysGuardTests`, `SheetCloseContractGuardTests`, `DetailSheetExitKeyGuardTests`, `FlowSheetTests`; спека `components/FlowDock/spec.md`. Состояние «Назад (· Фільтр в Розкладі)» HO снято решением D11b; HO-таблица «Состояния дока» требует правки (Q14).

## 8. Новые строки локализации
Кандидаты: подписи ключей «Скасувати», «Зберегти», «Назад», «Готово» (существуют; `DockKeyLocalizationGuardTests`).

## 9. Открытые вопросы (после D12)
- **R22** — ключ «Назад» на доке detail.
- Как `LauncherSheet` (свои scrim/ручка, z 27/28) переводится на `FlowSheet` — реализационный вопрос.

## 10. Что нарисовать (артборды)
**Волна 1:** M2-1 `FlowSheet`-эталон, M2-2 то же, тёмная, M2-4 шторка + кнопка фильтра, M2-5 подтверждение на `FlowSheet`, M1-8 нижняя зона.
**Волна 2:** док в 4 режимах; карточка фильтра как `FlowSheet`; тёмная.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Аккаунт:** `mock.host` (шторки с данными: оплата, подтверждение отмены занятия).

## Дельта D13 (2026-10-12, #7304)

DEC-202 L1/L4/L5: док над шторкой, слои — стекло, шторка — градиент; DEC-203 N1: док Актуальне · Календар · Меню · Профіль; DEC-207 A2/A3: панель справа и рейка с 768. Источник: `decisions-D13-canvas-wave1.md`.
