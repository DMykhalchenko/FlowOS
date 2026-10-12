# Заготовка ТЗ · NEW-P6 · Единый фильтр (кнопка → веер → карточка), D11/D11a/D11b (T1, новый примитив)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/A-feed-calendar-sheets.md` §5, `../registry/D-public-auth.md` §3, `../registry/C-settings-d4.md` §5, `../registry/B-forms-pickers.md` §3, `../registry/E-staff-platform.md`, `../registry/F-system-offroute.md`; артборд `docs/ui/redesign/project/FilterRail.dc.html`. Это не поверхность, а примитив с 15+ носителями; бриф описывает его как «поверхность» по шаблону. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`.

## 1. Назначение
Единая плавающая круглая кнопка 56px справа над доком (горит и несёт бейдж-число при сужении; открытая → «×»), тап → веер категорий вверх (круглые 48px, иконка, плашка-подпись слева, бейдж выбранного), контент под веером приглушается скримом, тап по категории → карточка выбора над доком; под заголовком списка — строка «сужение называет себя» + «Скинути». Поиск остаётся в хедере и доступен категорией «Пошук» → тот же `?q=`. Видят: все ракурсы, у которых есть список; **в профиле фильтра нет** (D11b). Заменяет на каждой поверхности механизмы сужения (D11a).

## 2. Данные — что поглощается и где живёт сегодня
| # | Ось (D11a) | Где сегодня | Хранение | Default | Тесты | Новый query-параметр |
|---|---|---|---|---|---|---|
| 1 | Период «Сьогодні · Тиждень · Усе» + 44px period key | `Shared/FlowFeedToolbar.razor:55-58`; `FeedPeriod.cs:7-12`; `FeedPage.razor:1732,2621-2660`; `HasTimelineAxis ~:1861` | устройство, по ячейке: `flowos-feed-period` (`wwwroot/js/feed-prefs.js:19`), cookie 1 год + localStorage, `All` не хранится | «Усе» | `FlowFeedToolbarTests`, `FlowFeedComponentsTests.cs:132–282`, `FeedPageTests.cs:334–545`, `FeedPageClassesFoldTests.cs:86–131`, `FeedHeaderSearchTests.cs:35–76` | нет |
| 2 | Под-виды `view=` (A-22, A-24, A-25, A-27, A-28, A-34, A-35) | `FlowFeedToolbar.razor:51` (`ftb-views`); `FeedGroupPolicy.cs` | только URL (`?group=…&view=…`, `replace:true`) | первый под-вид, в URL не пишется | `FlowFeedComponentsTests.cs:149–268`, `FeedHeaderSearchTests.cs:145` | нет |
| 3 | `?q=` ленты | хедер `FlowHeaderSearch` + `CrossFeedSearch` (`FeedPage.razor:1578,1603,1997–2012`) | только URL | пусто | `FeedHeaderSearchTests.cs:165–261` | нет («Пошук» → тот же `?q=`) |
| 4 | Календарь: панель «Фільтр подій» (источники, Завершені, Закриті) | `Shared/FlowCalendar.razor:418–445` | устройство `flowos-calendar-sources` (`calendar-prefs.js:6`, список скрытых); Завершені/Закриті — сессия | все показаны | `FlowCalendarTests` Sources_* `:967–1224`, `:1038`, `:1054` | нет |
| 5 | Календарь Місяць/Тиждень | `FlowCalendar.razor:30-36,609-610` | нет | Місяць | `FlowCalendarTests` Month_*/Week_* | — (это **вид**, Q10) |
| 6 | Каталог `/practitioners`: имя, город, дисциплины, `pd-clear`, toggle, summary | `Pages/Public/PractitionerDirectoryPage.razor:47-127,620-642` | только URL (`?q=`, `?locality=`, `?disciplines=`, `?feed=`) | пусто / «Усі» / `teachers` | `PractitionerDirectoryPageTests.cs` (66) | нет |
| 7 | `/s/{slug}/classes`: Викладач, Дисципліна, Зал (+Вид, период) | `Pages/Public/StudioClassesPage.razor:166-187` | только компонент (#5454) | «Усі» | `StudioClassesPageTests.cs:1181-1430` | «Пошук» → новый `?q=` |
| 8 | «Люди» в настройках (связь, состояние) | `Shared/Settings/PeopleSettingsBody.razor:31-59` | компонент | Клієнти / Усі | `PeopleSettingsBodyTests.cs:52,138,143` | нет (в `PeopleQuery` нет текста) |
| 9 | WhatsNew аудитория | `Pages/WhatsNew/WhatsNewPage.razor:31` (`?for=`) | URL | — | — | нет |
| 10 | Staff: Audit (`<select>`×2, `?action=`/`?kind=`), Conversion (`FlowSegmented :43`), поиски Users/Studios/Practitioners/Roles (`?q=` аудируется #5879) | `Pages/Platform/*` | URL | — | не искали | вопрос Q30 |
| 11 | Embed: мастер Discipline/Teacher/день | `Pages/Embed/BookingWidgetPage.razor:190-238,385-387` | компонент | — | — | вопрос |
| 12 | Гейт дисциплин ученика (#6959) → сохранённый фильтр (D10) | `StudentMeLayout.razor:37-49` | аккаунт (`StudentProfile.DisciplinePreferences`) | пусто | `StudentDisciplinesHardGateTests.cs:31–48` | нет |

## 3. Действия
Кнопка · веер · карточка выбора (сегодня прототип — `OptionPicker` Sheet-режим с поиском, `Shared/OptionPicker.razor:140`; ≤3 вариантов — inline-сегмент, ≤12 — чипы, >12 — шторка); «Скинути»; «Пошук» → `?q=` и очистка поля хедера (Q19). Модель сохранения по оси: см. таблицу (устройство/URL/аккаунт); решение «запоминается на экран» (HO) vs сегодняшнее — Q15.

## 4. Состояния
«Сужение называет себя»: уже есть `fd-period-line` (`FeedPage.razor:1895–1901`, #6382 C/#6388), `.pd-filters-sum`, `period-filtered-empty`. Новые: открытый веер, карточка, бейдж-число (смысл: счётчик выбранных категорий или значений — Q17). Пусто при сужении, пустой список категорий (ось с ≤1 значением не рисуется — инвариант `StudioClassesPageTests.cs:1181`).

## 5. Адаптив
Артборды только 390×844. Геометрия по поверхностям (рег. A §Геометрия, D §3): лента — резерв `--dock-h`/`--dock-fade-ramp`/`--dock-fade-h` (`DockBottomReserveGuardTests` требует резерв у тел с покоящимся контентом, запрещает у ленты); формы/настройки попадают под резерв (проверить); ≥880 — `FlowMasterDetail` показывает panel рядом, «над доком» не определено; публичные страницы на `LandingLayout` — **дока нет** (опора: safe-area + cookie z40 + `.lp-footer`; Q22); landscape 844×390 — веер может не поместиться по высоте (*не проверено*); календарь — день-панель в двух положениях (#7280); нижняя зона: шторки z 27/28, док 29/30, locked 31, PasskeyPrompt 38, InstallPrompt 39, CookieConsent 40 (`CookieConsent.razor.css:13`), reconnect-баннер top z 50 (`wwwroot/css/app.css:1260-1330`).

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Состав | категории выводятся из свойств ячейки: «Пошук» всегда · «Вид» если есть под-виды · «Період» если есть ось времени · «Дисципліна» только если элемент её несёт | D12-B4 |
| Режимы | Місяць / Тиждень / Список — вид, не сужение | D12-B1 |
| Календарь | «Роль» = «Джерело» + HO «Роль»; «Статус»: Майбутні · Завершені · Закриті | D12-B2 |
| Хранение | период — устройство по ячейке; дисциплины и город — аккаунт; публичные списки — URL | D12-B3 |
| Действия | «Прочитати все» — assist-строка; бейдж кольца = непрочитанное, счётчик кнопки = число сужений; «Скинути» очищает всё и закрывает поле поиска | D12-B5, B7 |
| Вид | `view=` → «Вид» (одиночный выбор); по умолчанию первый непустой | D12-B6, B12 |
| Карточка | `FlowSheet` без «назад» | D12-A2 |
| Геометрия | z-слои; опора кнопки; один плавающий элемент; ≥880 — правый нижний угол; landscape — веер влево | D12-C1…C4 |
| Не переносить | антиква в строках, тон линий к центру группы, «назад» в шапке карточки (из `FilterRail`) | D11, R10/R11 |

## 7. Конфликты и зависимости (кандидаты в R19+, формулировки «для обсуждения»)
`component-canon.md:514-523` (фильтр в плашке ленты, 44px period key, «The plate shows ONE axis at a time»); HO «Строки, фильтр, настройки» («в профиле фильтр — ключ дока», «Назад (· Фільтр в Розкладі)») — снято D11b; высота плашки как инвариант (#3332, #7218) и sticky-офсеты (`FeedPage.razor.css:15-16,49,121`); `FeedTopOccluderCssGuardTests.cs:17–81`, `FeedWideOffsetTests.cs:38–61`, `FlowSegmentedTouchTargetGuardTests`, `HoverGuardTests` (`:107`), `InkContrastGuardTests.cs:121` (`.ftb-x`), E2E `FeedBottomFadeGeometryTests.cs:38–56`, `FeedHoverLineTests`, `CalendarHoverLineTests`; «Прочитати все» (`FlowFeedToolbar.razor:62-69`, #6257) — D11a его не упоминает (Q17); `FeedPrefs` схема `flowos-feed-period` (JSON по имени ячейки). Зависит от: F-19 (док), A-10, A-02, D-03, C-18.

## 8. Новые строки локализации
Кнопка фильтра (aria), «Скинути», «Звужено: …», категории: «Пошук», «Період», «Вид», «Місто», «Дисципліни», «Дисципліна», «Викладач», «Зал», «Формат», «Час», «Роль», «Статус», «Зв'язок», «Стан»; бюджет `Detail` ≤ 40 симв.; конфликт словаря «Формат» (Q35).

## 9. Открытые вопросы (после D12)
- **Q30** — фильтр и действия на staff/platform-страницах (дока нет).
- **Q36 остаток** — артборды ≥880 и 1440.
- **HO Q1.**
Остальные (Q9–Q24, Q44) закрыты D12-A/B/C.

## 10. Что нарисовать (артборды)
**Волна 1:** M1-1…M1-9 (см. `mockup-wave-1.md`): кнопка в покое, веер, карточка «Період», сужение + «Скинути» (светлая и тёмная), календарь с «Роль», каталог с «Дисципліни», нижняя зона, landscape.
**Волна 2:** карточки «Вид», «Статус», «Формат»; публичные без дока; ≥880; сосуществование с контекстным доком.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Поверхности:** лента «Розклад» (`mock.host`), календарь (`mock.teacher`), каталог (гость; 6+ практиков), classes (`mock-prostir`).
