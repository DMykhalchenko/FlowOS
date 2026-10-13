# Инвентаризация поверхностей FlowOS под редизайн v3.1 — для макетов и ТЗ

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

**Расшифровка имён.** `W` = `src/Web/FlowOS.Web/Components`. PI = `docs/ui/redesign/profile-inventory.md`, CI = `docs/ui/redesign/canon-inventory.md`, HO = `docs/ui/redesign/profile-v3.1-handoff.md` (решения D1–D10, правки R2–R18, вопросы Q1–Q7). «Рег. A…F» = `registry/A-feed-calendar-sheets.md`, `B-forms-pickers.md`, `C-settings-d4.md`, `D-public-auth.md`, `E-staff-platform.md`, `F-system-offroute.md` (отчёты шести групп-сборщиков, лежат рядом). «Бриф» = `briefs/<id>.md`. P1–P10, D11/D11a/D11b — оси и решения из задания. Метки: «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Все факты — со ссылкой `файл:строка` в реестрах и брифах; здесь они не дублируются, если есть в реестре.

**Границы.** Читалось; из кода, канона, спек, `mockup.html`, `sitemap.md`, тестов ничего не менялось. Документы — в `docs/ui/redesign/`: этот файл, `registry/*`, `briefs/*`, `route-map.md`, `canon-changes.md`, `mockup-wave-1.md`. Локальные артефакты **не в git**: `shot-surfaces.js` (временная копия `shot-all.js`) и `screens/**` (PNG: по правилу `CLAUDE.md` → UI Development снимки идут в PR через `flowos pr attach`, а не коммитятся). Файл обновлён 2026-10-12 по решениям `decisions-draft-D12.md` (DEC-175…DEC-199): статусы Q8–Q45, тиры, колонка «маршрут после I» (ссылкой на `route-map.md`), наблюдения владельца в §8.

## 0. Что важно знать сразу

1. **Реестр сходится с кодом.** 140 директив `@page` в 129 файлах (`grep -rhE '^\s*@page\s' src/Web/FlowOS.Web/Components --include=*.razor | wc -l` = 140; 53 Admin+Platform · 33 Public/Embed/Onboarding/Account · 26 Practitioner · 20 лента/календарь/студенческие · 5 Settings/Profile · 3 Errors = 140). Множество маршрутов код ↔ `docs/ui/sitemap.md` совпадает; расхождение — только в заголовке sitemap («138 routes in 129 page files», `sitemap.md:~35`) против 140.
2. **Три счёта из CI устарели или неточны:** `Dock.Enter` — 39 вызовов в 35 файлах (CI §3.6 пишет «38», перечисляя 39 имён; 4 имени из CI сами `Dock.Enter` не вызывают); `FlowSheet` — 20 файлов, 23 тега (CI «21»/«24» = слово в 28–29 файлах, включая инфраструктуру и комментарии); `?date=` — не календарная ось, а параметр формы создания.
3. **Detail-шторки ленты и календаря — не `FlowSheet`.** Это `FlowMasterDetail Sheet="true"` (`FeedPage.razor:87,1368–1554`; `CalendarPage.razor:34`); R5 их не покрывает. Это блокирует макет «шторка раздела» (Q8).
4. **Фильтр (D11a) поглощает 12 разнородных механизмов**, из них у четырёх сегодня нет равного значения «хранения» (устройство / URL / компонент / аккаунт). Плашка ленты как носитель исчезает вместе с инвариантом высоты 44px (#3332/#7218), `FeedTopOccluderCssGuardTests`, «The plate shows ONE axis at a time» (`component-canon.md:517`) и «Прочитати все» (#6257), которого D11a не упоминает (Q17).
5. **Календарь несёт ось, которой нет ни в CI, ни в HO:** панель «Фільтр подій» (источники Викладачі/Студії на устройстве, Завершені, Закриті). HO-категории «Роль/Статус» с ней не совпадают, «скасовані» в коде календаря не найдено (Q11).
6. **P10 в коде нет вообще:** `ClassFormat` = `InPerson=0, Online=1`; `ScheduleSlotStatus` = `Draft, BookingOpen, Cancelled`; `Hybrid`, `Paused`, «укриття», «живлення» — ноль совпадений в `src`. Форма выбора формата — три места с `FlowSegmented` из двух пунктов, а «ссылка» и «адрес/зал» взаимоисключающи (`CreateSlotPage.razor:381-398`).
7. **Cormorant Garamond и Golos Text в репозитории нет** (ни `.woff2`, ни `@font-face`, ни лицензий); сегодня 41 `@font-face` пяти семейств, `--serif` используется 181 раз. Смена одного токена меняет всё сразу, а D1 ограничивает Cormorant «именами в hero и заголовками шторок» (Q29). OG-карточка — растровая антиква.
8. **Публичные страницы идут на `LandingLayout`, дока нет.** Foot action (P4) сегодня — четыре независимых реализации (`.pub-cta`, `.cf-dock`, `.fb-dock`, `.auth-dock`), два ключа с колокольчиком нигде не реализованы; для фильтра «над доком» опоры нет (Q22, Q25).
9. **D4 (разрез `StudioSettingsBody`)** даёт 9 «видят другие» → профиль, 3 «поведение» → остаются, одно поле без редактора (название студии) и одно без ключа в PI (Google Business URL); у ученика теряет место `SocialMediaLink`; HO не называет 8 существующих категорий (§7, Q38).
10. **Контракта «профиль в режиме правки с открытым разделом» в коде нет** (нет `?edit=`/`?section=`) — HO:138 требует нового URL-контракта (Q37).

## 1. Метод

Шесть групп-сборщиков (Explore, только чтение): (A) ленты/календарь/шторки/студенческие, (B) формы и пикеры, (C) настройки и разрез D4, (D) публичные/бронирование/embed/auth/онбординг, (E) staff/platform/admin, (F) поверхности без маршрута и системные. Сведение — главный агент. **Выборочная перепроверка** — §10. Группа B и группа F были прерваны лимитом сессии и возобновлены; отчёт A пришёл в три приёма (резюме, основная часть, остаток) и сведён целиком.

## 2. Шаг 0 — реестр поверхностей

### 2.1 Итоговые числа

| Что | Число | Основание |
|---|---|---|
| Директивы `@page` / файлов | **140 / 129** | `grep` выше; = Σ групп (рег. A..F) |
| Строк реестра по группам | A 83 (19 страниц · 18 ячеек · 2 вида календаря · 24 шторки/действия · 20 FlowSheet-потребителей; A-64…A-69 свободны) · B 28 · C 38 · D 31 · E 13 · F 36 = **229** | рег. A §8, B §9, C §9, D §7, E, F §8 |
| Из них дубли одной поверхности в двух группах | ~25–30 (оценка: A-60…A-63 = B-13…B-16; A-06/A-07 = B-03/B-04; A-40 = B-12; A-72/A-73 = B-18/B-17; A-79 = B-20; A-77…A-87 ⊂ F-22/F-23; A-14/A-15 ⊂ C-5; C-5 ⊃ E-2 Admin-стабы; A-70/A-71/A-76/A-88/A-89 ⊂ B-28; B-11 ≈ E-6; EditProfile B-27 = C-4) | сверено по ID |
| Уникальных поверхностей | **~200** (оценка) | 229 − дубли |
| Потребители `FlowSheet` | 20 файлов, 23 тега (+1 вхождение в doc-комментарии `FlowSheet.razor:3`) | пересчитано главным агентом |
| Точки `Dock.Enter` | 39 вызовов, 35 файлов (+2 комментария: `StudentDetail.razor:188`, `SpaceDetail.razor:83`) | пересчитано; рег. A §2 |
| Detail-панелей / действий-шторок | 18 + 4 (`FeedPage.razor:1368–1554`) | рег. A §1.3 |
| Категорий настроек (`SettingsTree.cs:101-139`) | 33 в 4 секциях | пересчитано (33 `new(`) |
| Форм (страницы+шторки) | B: 11 страниц-форм (B-01…B-11) + 9 шторок-форм; E: 14 маршрутов `FlowCreatePanel` в 10 файлах; D: 7 auth-форм + 3 публичные формы (feedback, bring-flowos, data-deletion); A: A-06, A-07, A-09, A-12 | рег. B, E, D, A |
| Гейтов | 6 (F-30…F-35; 5 — онбординг, 1 — бизнес-окно записи) | рег. F §3 |
| Писем | 1 оболочка `EmailLetterRenderer` + digest; 40 ключей карты, 6 настроений (Key, Settled, Movement, Window, Queue, Refusal) | рег. F §4 |
| Редирект-стабы | 20 Admin (E-1…E-3) + 3 Legacy settings (C-2) + 8 `Student` (A-14…A-19, C-5) + 10 `Practitioner` (B-27) ≈ 40 маршрутов | рег. E, C, A, B |

### 2.2 Сверка с `docs/ui/sitemap.md`

| Находка | Деталь |
|---|---|
| Маршрут есть в коде, нет в sitemap | **нет** (после нормализации имён параметров) |
| Маршрут есть в sitemap, нет `@page` | `/me`, `/p`, `/s`, `/pages` (префиксы), `/s/.../book/...`, `/s/.../classes` (сокращения), `/sitemap.xml` (не Blazor) — не маршруты-страницы |
| Расхождение имён параметров | `/me/close/{id}` vs код `{OccurrenceId}`; `/me/reflection/{id}` vs `{OccurrenceId}`; `/payments/mono-terminal/return/{id}` vs `{PaymentId}` |
| Расхождение заголовка | sitemap: «138 routes in 129 page files» (пересчёт 2026-10-03, #6927); код: 140 в 129 |
| Расхождение «слепых» страниц | `TerminalChargeReturnPage.razor:2` — `[Authorize]` в файле не найден (рег. A A-08); `/admin` — спеки не найдено (рег. E E-3) |
Метод: `src/Web` `@page` → нормализация (`{x:guid}` → `{x}`, нижний регистр) → `comm` с множеством бэктик-маршрутов из `sitemap.md`.

### 2.3 Поверхности без маршрута (где они в реестре)
Потребители `FlowSheet` → рег. A §3 (A-70…A-89); точки `Dock.Enter` → рег. A §2; detail-шторки ленты → рег. A §1.3 (A-41…A-63); гейты → рег. F §3 (F-30…F-35); `LauncherSheet`, `FlowAccountMenu`, `FlowRoleBadge`, `FlowHeaderSearch`, хедер, док → рег. F (F-15…F-21); confirmation-шторки → рег. F §2 (F-22…F-25); пикеры → рег. B §3 (B-28); системные состояния (404/500/403, Router, ErrorBoundary, `FlowErrorState`, reconnect, cookie, install, passkey, offline, публичная 404, лендинг экспорта) → рег. F (F-01…F-14); embed → рег. D (D-17); письма → рег. F §4 (F-26); OG → F-28; PWA → F-12, F-27; Telegram Mini App → F-29; шрифты → F-36.

## 3. Шаг 1 — архетипы

Базис: `page-canon.md` §8, `docs/ui/archetypes.md` + реальные типы. Добавленные архетипы: «оболочка», «редирект-стаб», «инфраструктура».

| № | Архетип | Эталон | Члены (ID) | Скелет сверху вниз | P (S = структура) | Чем члены отличаются |
|---|---|---|---|---|---|---|
| 1 | Профиль | артборд `ProfileV31` (HO) | A-11, C-3, C-4, D-01, D-02 (PI/HO уже разбирали) | фото/аура → хедер → правая колонка кнопок → идентичность → низ (док / foot action) | P1–P4, P7, P8 | своё/публичное, ученик/препод/студия |
| 2 | Лента-ячейка | A-24/A-25 «Розклад» | A-20…A-37 (хост A-10) | хедер → `FlowRing` ячеек → плашка 44px (под-вид · период · «Прочитати все») → day-divider + `FlowCard`/`AssistRow` → фейд → док | P6 S, P8 V, P5 !, P10 V | под-виды, `Timeless` (A-26, A-28), `AllowsCreate` (A-24/25), backward (A-29) |
| 3 | Календарь | A-02 | A-38, A-39, A-40, B-25 | сетка месяц/неделя → панель дня (2 положения) → панель «Фільтр подій» | P6 S, P5 !, P8 V | Creator/Consumer, вид Місяць/Тиждень |
| 4 | Detail-шторка | A-41 `EventDetail` | A-42…A-58, A-13 | `FlowMasterDetail Sheet` → тело блоков → док в режиме Keys | P1 !, P3 !, P8 V | три хоста у `EventDetail`; Danger-ключ (F-25); вложенный `CrmClientDetail` |
| 5 | Действие-шторка | A-60 `RecordPaymentSheet` | A-61, A-62, A-63, B-13…B-16 | тело детали → поля/radiogroup → док `Назад · <действие>` | P1 !, P3 ! | терминал с поллингом (A-60) |
| 6 | Форма создания/правки (§4a) | B-03 `CreateSlotPage` | B-01, B-02, B-04…B-11, A-06, A-07, A-09, A-12, E-4…E-6 | `FlowCreatePanel` → поля линиями → док `Скасувати · [Чернетка] · Створити` | P3 !, P10 S (B-01…B-03), P8 V | своя панель у Content Hub (B-09/B-10), статусный док (B-11) |
| 7 | Категория настроек | C-32 / «Заняття й політики» | C-10…C-42 | `SettingsShell` (кольцо → тело; ≥880 `FlowMasterDetail`) | P9 S, P3 S (переезжающие), P6 ! («Люди») | гейт-режим (C-10, C-14, C-17, C-28), поведенческие, каталоги (правило C) |
| 8 | Публичная витрина | D-01 | D-02, D-09, D-10, D-11, D-12, D-13, D-16 | `LandingLayout` → hero → плашка/секции → футер; `/p` — фиксированная `.pub-cta` | P4 S, P7 S, P8 V | `/s` без foot action; контент/legal — без hero |
| 9 | Публичный список/каталог | D-03 | D-04, D-08 | `LandingLayout` → шапка → фильтр → окно с карточками | P6 S, P5 ?, P8 V | каталог person-focus; classes — карточки без человека; shop без фильтра |
| 10 | Бронирование | D-05 | D-06, D-07, D-17 (embed) | карточка слота → форма гостя → ключ в потоке | P4 !, P1 ! (embed), P10 V | embed — шторка в iframe |
| 11 | Auth-воронка | D-18 | D-19…D-26, D-27…D-29, D-31 | `AccountLayout` → поле/форма → ключ в потоке или `AuthDock` | P8 V, P1 !, P4 ! | две модели ключа; мастер (D-31) 4 шага |
| 12 | Гейт | F-32 | F-30, F-31, F-33, F-34, F-35 | перекрывает приложение → тело настроек → док Locked | P6 S (F-32), P9/D4 !, P3 ! | бизнес-гейт F-35 вне онбординга |
| 13 | Пикер-шторка | A-71 `OptionPicker` | A-70, A-76, A-89, A-88, A-72/A-73 | `FlowSheet` → поиск → список → «+ Додати» | P1 S, P6 ! (прототип карточки D11) | режимы Static/Inline/Sheet; поповеры вне FlowSheet (`FlowDateTimeField`, `DisciplineMultiSelect`) |
| 14 | Confirmation-шторка | F-22 (A-79) | F-23, F-24 (inline), F-25 (док) | `FlowSheet` + кнопка в теле | P1 V/!, P3 ! | четыре вида: FlowSheet, FlowSheet+причина, inline `alertdialog`, Danger-ключ дока |
| 15 | Системная страница/состояние | F-06 `FlowErrorState` | F-01…F-14 | центр: код/заголовок/действие | P8 V | англ. хардкод (F-04), статика (F-12, F-14) |
| 16 | Письмо | F-26 | — (40 ключей карты) | `<table>`: wordmark → eyebrow → `<h1>` → проза → факты → кнопка → footer | P8 V ! | 6 настроений |
| 17 | Staff/platform | E-8 | E-9…E-13, E-4 (admin-формы) | `<section>` + `<header>` h1 + строки + Denied/Loading/Unknown/Empty | P6 ?, P5 ?, P8 V | без дока; действия инлайн `.xx-key` |
| 18 | Оболочка | F-15 хедер | F-16…F-21 | хедер · док · лаунчер · поиск | P7 S, P3 S, P1 S | `LauncherSheet` не на `FlowSheet` |
| 19 | Редирект-стаб | E-1 | E-2, E-3, C-2, C-5, A-03, A-14…A-19, B-27, D-20, D-30 | `OnInitialized → NavigateTo(replace)` | — (цели несут `view=`, `?active=`) | цели меняются при D4/D11a |
| 20 | Инфраструктура | F-36 шрифты | F-27 PWA, F-28 OG | токены, `@font-face`, лицензии, guard | P8 S | — |

## 4. Шаг 2 — матрица «примитив × поверхность»

Матрица составлена по **кластерам** (члены кластера делят значения; исключения в колонке «Примечание»). Покрытие: каждый ID реестра попадает ровно в один кластер (диапазоны ниже). Значения: **S** меняет структуру · **V** меняет вид · **-** не затрагивает · **!** конфликт (ссылка). «?» — вопрос владельцу, не решение. Детали по строкам — в колонках P реестров групп.

| Кластер (ID) | P1 | P2 | P3 | P4 | P5 | P6 | P7 | P8 | P9 | P10 | Примечание/ссылка на конфликт |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Лента A-10, A-20…A-37 | ! | - | - | - | ! | **S** | - | V | - | V | P1: `FlowMasterDetail Sheet` (Q8); P5: `FlowCard` person-focus (Q12); P6: `component-canon.md:514-523` |
| Календарь A-02, A-38…A-40, B-25 | ! | - | - | - | ! | **S**/! | - | V | - | V | P5: `CalendarDayRow` person-focus (`CalendarDayRow.razor:10–30`, #6495) vs R10 (Q12); P6: панель «Фільтр подій» (Q11) |
| Detail-шторки A-41…A-58, A-13 | ! | - | ! | - | - | - | - | V | - | V | P1: R5; P3: док Keys vs R18 (Q8, Q14) |
| Действия-шторки A-60…A-63, B-13…B-16 | ! | - | ! | - | - | - | - | V | - | - | то же |
| Формы события B-01, B-02, B-03, A-06 | ! | - | ! | - | - | - | - | V | - | **S** | P10: Hybrid (два поля сразу), пауза (Q33, Q34) |
| Прочие формы B-04…B-11, A-07, A-09, A-12, E-4…E-6 | ! | - | ! | - | - | - | - | V | - | ! | B-04: импорт без формата (`ImportSchedulePage.razor:310-311`); Q14 |
| Шторки-формы B-17…B-20, A-72/A-73, A-79 | V | - | - | - | - | - | - | V | - | - | `QuickAdd*` и `VenuesPage` рисуют `FlowPlate` в теле, не док |
| Страницы-списки B-21…B-26 | - | - | S? | - | V (B-22) | - | - | V | - | S (B-25) | B-22 (`VenuesPage`): описательное → профиль (D4) |
| Хост настроек C-1 | - | - | - | - | - | ! | - | V | **S** | - | кольцо (`SettingsShell.razor:10-11`) |
| Переезжающие категории C-10, C-14, C-17, C-27…C-30 | - | - | **S** | - | - | - | - | V | **S** | **S** (C-27) | D2/D4; гейты (Q32); укриття/живлення |
| Поведенческие C-11…C-13, C-15, C-19…C-26, C-33…C-42 | - | - | - | - | - | - | - | V | **S** | S (C-20, C-32) | C-20/C-32: Hybrid по умолчанию |
| «Люди» C-16, C-18, C-31 | - | - | - | - | - | **S**/? | - | V | ! | - | Q21: нужен ли фильтр в настройках |
| Публичная витрина D-01, D-02 | - | - | - | **S** | - | - (D11b) | **S** | V | - | V | `LandingLayout` без механизма `:has()` |
| Публичные списки D-03, D-04 | - | - | - | - | ? | **S** | - | V | - | V | дока нет (Q22) |
| Бронирование D-05…D-07 | - | - | - | ! | - | - | - | V | - | V | ключ в потоке, не foot action (Q25) |
| Embed D-17 | ! | - | - | ! | - | ? | - | V | - | V | своя шторка, свой foot (Q27) |
| Auth D-18…D-29, D-31 | ! (D-19) | - | - | ! | - | - | - | V | - | - | две модели ключа; `AuthDock` ≤3 ключа |
| Контент/legal/витрины D-08…D-16 | - | - | - | ! (D-14, D-15) | - | - | ! (D-09, D-10: OG) | V | - | - | `.fb-dock`, `.cf-dock` |
| Staff Admin E-1…E-7 | - | - | ! (E-4…E-6) | - | - | - | - | V | ? (E-7) | - | E-1…E-3 — редиректы с `view=` в цели |
| Staff Platform E-8…E-13 | ! (9 шторок без дока) | - | - | - | ? (E-10 Audit) | ? | - | V | - | - | Q30 |
| Оболочка F-15…F-21 | **S**/! | - | **S** | - | - | S/! (F-18) | **S** (F-15) | V | - | - | `LauncherSheet` не FlowSheet (Q27) |
| Системные F-01…F-14 | - | - | - | - | - | ! (F-09…F-11 нижняя зона) | - | V | - | - | F-04 англ. хардкод |
| Confirmation F-22…F-25 | V/! | - | ! (F-25) | - | - | - | - | V | - | - | Q31 |
| Гейты F-30…F-35 | - | - | ! | - | - | **S** (F-32) | - | V | ! (F-31) | - | Q32 |
| Письмо/OG/PWA F-26…F-29 | - | - | - | - | - | - | ! (F-28) | **V**/! | - | - | растровая антиква; письма не грузят шрифт |
| Шрифты F-36 | - | - | - | - | - | - | - | **S** | - | - | Q29 |
| Пикеры A-70, A-71, A-76, A-88, A-89, B-28 | **S** | - | - | - | - | ! (A-71) | - | V | - | - | Q9 |
| Редирект-стабы | - | - | - | - | - | - | - | - | ! (цели) | - | E-1: `view=ViewQueue`, `view=ViewAll` (`WaitlistPage.razor:30`, `ScheduleListPage.razor:31`) |

### 4.1 P6 — сводно (по D11/D11a/D11b)
Полная таблица осей, хранения, default, тестов — `briefs/NEW-P6-filter.md` §2. По поверхностям:

| Поверхность | Что занимает место сегодня / что поглощается | Категории (HO + CI §4a.5 + поглощённые) | Новый query-параметр | Хранение выбора | Геометрия |
|---|---|---|---|---|---|
| Лента A-20…A-37 | плашка 44px: сегмент под-видов, период + 44px key, «Прочитати все»; `?q=` | Пошук · Період (где ось «зараз») · Вид (под-вид) · Дисципліна (нужен предикат в `IEventFeedItem`, *не проверено*) · Формат/Зал/Час (HO — только Розклад студії) | нет | период: устройство по ячейке; `view=`/`q`: URL | `--dock-h`/`--dock-fade-*`; лента без резерва; ≥880 panel рядом |
| Календарь A-02 | панель «Фільтр подій» + Місяць/Тиждень | Пошук · Роль · Статус · Формат · Дисципліна + Источник/Завершені/Закриті | нет (URL-состояния нет) | устройство (источники), сессия (Завершені/Закриті) | день-панель 2 положения (#7280) |
| Каталог D-04 | бар имя/город/дисциплины + toggle + summary | Пошук (имя) · Місто · Дисципліни | нет (`?q`, `?locality`, `?disciplines`, `?feed` есть) | только URL | дока нет (Q22) |
| Classes D-03 | `.cls-filter-panel` ×3 + Вид + период | Викладач · Дисципліна · Зал (+Формат/Час/Пошук по Q24) | `?q=` новый | только компонент (#5454) | дока нет; `z 60/61` |
| «Люди» C-16/C-18/C-31 | сегмент «связь» + ключ «стан» | Зв'язок · Стан | нет (в `PeopleQuery` нет текста) | компонент | Q21 |
| WhatsNew A-05 | сегмент аудитории `?for=` | Аудиторія | нет | URL | редкий путь (Q20) |
| Staff E-9, E-10 | поиск в теле, `<select>`, `FlowSegmented` | вопрос Q30 | вопрос | URL (`?q` аудируется #5879) | дока нет |
| Embed D-17 | мастер Discipline/Teacher/день | вопрос | — | компонент | iframe |
| Профиль, шторки разделов | — | **фильтра нет (D11b)** | — | — | — |
Остальные поверхности со списками (B-21…B-26, A-04) — фильтра сегодня нет (вопрос, нужен ли).

### 4.2 P5 — строки
| Поверхность | Текущая строка | Законно по R10? |
|---|---|---|
| Календарь, день A-38 | `CalendarDayRow`: аватар 36 + имя + зал·дисциплина + время (`CalendarDayRow.razor:10–30`, #6495) | место законно («Календар»), строка person-focus, R10 такие оставляет — противоречие (Q12) |
| Календарь, неделя A-39 | `FlowCard` person-focus (`FlowCalendar.razor:297`) | то же |
| «Розклад» ленты A-24/A-25 | `FlowCard`: студия eyebrow · имя препода · время справа | неясно (Q12) |
| Ячейки A-29…A-36 | `FlowCard` *FeedItem | «без человека» формально, но не момент времени (Q12) |
| Notifications A-04 | inline `.mn-card` (`NotificationsPage.razor:58–110`) | не момент (Q13) |
| WhatsNew A-05 | `.wn-row` | P5 неприменим |
| Каталоги настроек, Rooms/Instructors | `AssistRow`, `.rm-card`/`.in-card` | не момент |
| B-22 зал | строка зала | да (без человека), но времени нет |
| Audit E-10 | `.au-en-at` (`AuditLogPage.razor:495`) | вопрос (Q30) |
| D-03 карточки | `PublicClassCard`/`AgendaCard` | вопрос (Q12) |

## 5. Шаг 3 — тиринг

| Тир | Критерий (одной строкой) | Поверхности |
|---|---|---|
| **T1** | примитив меняет структуру/поведение **и** поверхность на ключевом пути | A-02, A-10 (+A-20…A-37), A-41…A-63 + B-13…B-16, B-01…B-03 (+A-06), C-1, C-10/C-14/C-17/C-27…C-30, C-16/C-18/C-31, C-32/C-20, D-01, D-02, D-03, D-04, D-05, D-07, D-31, F-15…F-19, F-21, F-25, F-30…F-32, F-36, A-71…A-73/A-88/A-89, **NEW-P6** (новый примитив), профили (PI/HO — не разбираются) |
| **T2** | меняется только вид (P5, P8, токены) либо вариант эталона T1 | A-04, A-05, A-12, B-04, B-05, B-07, B-08, B-17…B-26, C-11…C-13, C-15, C-20…C-23, C-25, C-26, C-33…C-42, D-06, D-08, D-14, D-15, D-17, **D-18, D-19** (дверь входа и шторка email: меняется только шрифт, P1/P4 — вопросы вне T1), D-21, D-26, E-4…E-6 (admin-формы), F-06, F-09, F-11, F-16, F-17, F-20, F-22, F-24, F-26, F-28, F-33, F-34 |
| **T3** | только шрифты, staff/platform, редкий путь | A-01, A-03, A-07, A-08, A-09, A-14…A-19, B-06, B-09…B-11 (формы Content Hub/LP), C-2, C-5, C-19, C-24, C-37…C-39, D-09…D-13, D-16, D-20, D-22…D-25, D-27…D-30, E-1…E-3, E-7…E-13, F-01…F-05, F-07, F-08, F-10, F-12…F-14, F-23, F-27, F-29, F-35 |
Спорные назначения (T1/T2 по критерию без рулинга): D-08, D-09, D-10, A-09, E-7. Профили A-11, C-3, C-4, D-01 публичная часть — PI/HO (T1, «сослаться»).

## 6. Шаг 4 — карточки T1 (заготовки ТЗ)

| Бриф | Покрывает | Тир |
|---|---|---|
| [`briefs/A-10-feed.md`](briefs/A-10-feed.md) | лента `/me/feed` + ячейки A-20…A-37 | T1 |
| [`briefs/A-02-calendar.md`](briefs/A-02-calendar.md) | календарь `/calendar`, A-38…A-40 | T1 |
| [`briefs/A-41-detail-sheets.md`](briefs/A-41-detail-sheets.md) | detail-шторки A-41…A-63, B-13…B-16, A-13 | T1 |
| [`briefs/B-01-event-forms.md`](briefs/B-01-event-forms.md) | формы события B-01, B-02, B-03, A-06 — **замещён `I4-event-form.md`** | T1 |
| [`briefs/I4-event-form.md`](briefs/I4-event-form.md) | единая форма занятия `/events/*` (D12-I4) | T1 |
| [`briefs/I2-profile-route.md`](briefs/I2-profile-route.md) | единый `/profile`, режим правки, вход по аватару (D12-I2, I11) | T1 |
| [`briefs/C-01-settings-host.md`](briefs/C-01-settings-host.md) | хост `/settings` C-1 | T1 |
| [`briefs/C-10-settings-moving-fields.md`](briefs/C-10-settings-moving-fields.md) | категории, чьи поля переезжают в профиль | T1 |
| [`briefs/C-18-people.md`](briefs/C-18-people.md) | «Люди/Контакти/Викладачі» | T1 |
| [`briefs/C-32-space-bookings-policies.md`](briefs/C-32-space-bookings-policies.md) | «Заняття й політики» C-20, C-32 | T1 |
| [`briefs/D-01-public-showcase.md`](briefs/D-01-public-showcase.md) | `/p`, `/s` + foot action | T1 |
| [`briefs/D-03-public-lists.md`](briefs/D-03-public-lists.md) | `/practitioners`, `/s/{slug}/classes` | T1 |
| [`briefs/D-05-booking.md`](briefs/D-05-booking.md) | бронирование/покупка/embed | T1 |
| [`briefs/D-18-auth-door.md`](briefs/D-18-auth-door.md) | дверь входа и добор (**T2, дельта**: перенесена из T1 в части 3 D12) | T2 |
| [`briefs/D-31-host-onboarding.md`](briefs/D-31-host-onboarding.md) | онбординг хоста | T1 |
| [`briefs/F-15-shell-header-search.md`](briefs/F-15-shell-header-search.md) | хедер, бейдж, меню, поиск | T1 |
| [`briefs/F-19-dock-sheet-primitives.md`](briefs/F-19-dock-sheet-primitives.md) | док, лаунчер, FlowSheet | T1 |
| [`briefs/F-32-gates.md`](briefs/F-32-gates.md) | гейты | T1 |
| [`briefs/F-36-fonts.md`](briefs/F-36-fonts.md) | шрифты D1 (сквозное) | T1 |
| [`briefs/NEW-P6-filter.md`](briefs/NEW-P6-filter.md) | новый примитив: фильтр | T1 |
Каждый бриф — 10 разделов шаблона (назначение · данные · действия · состояния · адаптив · что меняет v3.1 · конфликты · строки · вопросы · артборды). Профили (PI, HO) в `briefs/` не дублируются. Для T2 «краткое ТЗ-дельта» отдельные файлы не заведены: дельта = колонки P в реестре и строка в §8.

## 7. Шаг 5 — формы

Полные таблицы «форма × поля × контрол × валидация × док × коммит» — рег. B §2; пикеры — рег. B §3; P10 — рег. B §5; admin-формы — рег. E (E-4…E-6); auth-формы — рег. D §4.1, §4.2; разрез тел настроек — рег. C §3. Сводно:

| Форма | Контролы | Валидация | Док | Коммит | P10 |
|---|---|---|---|---|---|
| B-01 `CreateVenuelessEventPage` | `OptionPicker`, `FlowDateTimeField`+`FlowTimeField`, `FlowSegmented` (формат), `FlowLineField url`, `AddressMapPicker` | all-at-once, ключ активен (#3650, #7208) | `FlowCreatePanel` | батч; три вызова не транзакционно | формат, ссылка |
| B-02 `EditVenuelessEventPage` | то же без Тип/Формат | первая ошибка (расходится) | `Скасувати подію` + `Зберегти`; confirm inline | батч | место «Пауза» |
| B-03/A-06 `CreateSlotPage` | + `FlowSegmented` серия, степпер, `FlowParticipants`, `FlowUpload Wide`, `QuickAdd*` | all-at-once | `FlowCreatePanel` | батч; брони после слота | формат, пауза |
| B-04 `ImportSchedulePage` | `FlowTextarea`, `FlowUpload` CSV, `OptionPicker` | `IsConfirmable` требует `HallId` | один ключ с меняющимся лейблом | пакетный | формата нет |
| B-05 `CreateHallPage`, B-17 `QuickAddHallSheet` | `FlowLineField`, `FlowUpload Wide` | `EditContext` + capacity>0 | `FlowCreatePanel` / своя `FlowPlate` | create | укриття/живлення — Tenant, не Hall |
| B-06, B-18 инструктор | `FlowLineField`, `FlowUpload Square` | — | панель / `FlowPlate` | create, правки нет | — |
| B-07 `InviteStudentPage` | `FlowLineField` ×2 | per-field | один ключ | invite → done | — |
| B-08 `ProposeHostLeasePage` | `OptionPicker`×2, `FlowCalendar RangeMode`, `FlowLineField number` | `ValidationMessage`, окно ≤6 мес | `Скасувати · Запропонувати` | create | — |
| B-09/B-10 Content Hub | `FlowLineField`, `ContentBlockEditor`, `OgImagePicker`, `SeoPreviewCard` | на Save | свой `Dock.Enter` (мёртвый «Guide») | батч; save→publish | — |
| B-11 `LearningPathEditor` | `FlowLineField`, `OptionPicker`, сырой `<input>` | — | статусный док | мгновенные статус-вызовы + Save | — |
| B-13…B-16 действия | `FlowSegmented`, `FlowClientPicker`/`FlowSlotPicker`, radiogroup | ключ disabled до готовности | `Назад · <действие>` | одно действие | — |
| B-19 `VenuesPage` шторка | сырые `<input>`, `type=range`, теги | — | `FlowPlate` в теле | «Зберегти» по залу | — |
| E-4…E-6 Admin | `FlowCreatePanel`; `FlowSegmented` — поля формы | на Save | «Скасувати · Підтвердити» | батч | — |
| D-18/D-21…D-26 auth | `FlowLineField` (tel/code/email/password) | серверная | в потоке `AuthSubmit` или `AuthDock` | POST | — |
| D-31 онбординг | сырые `<input>`, `DisciplineMultiSelect Inline` | — | `AuthDock` 2–3 ключа | POST на шаге 4 | — |
| D-14/D-15/D-16 публичные | `FlowLineField`, `.fb-dock`/`.cf-dock` | — | свой foot | POST | — |
| A-09 `MeFeedbackPage`, A-12 `TrustReflectionPage` | поля + док Submit/Close, Save/Later | — | `Dock.Enter :135`, `:178` | действие | — |

**Разрез `StudioSettingsBody` и смешанных тел** (рег. C §3.1–3.5): 14 строк по `StudioSettingsBody` (9 «видят» → профиль; 3 «поведение» → остаются; название без редактора `:146-149` с `Disabled="true"`; GBP `:280-284` без ключа в PI), 8 строк по `PersonalInfoSettingsBody` (в т.ч. `SocialMediaLink` ученика — осиротеет; «Практикую з» — нужен редактор), 3 по дисциплинам (три хранилища, три гейта), 6 по залам/инструкторам, 8 по поведенческим телам (`SpaceBookingSettingsBody`: единственное ручное «Зберегти», `:88-93`). Дубли/без редактора: PI §2.1–2.2 + **добавить** название студии и `GoogleBusinessProfileUrl`.

## 8. Шаг 6 — скриншоты

**Как сняты.** Приложение собрано из этой же ветки (`dotnet build`, 0 ошибок) и запущено локально (`ASPNETCORE_ENVIRONMENT=Development`, `FLOWOS_SEED_PROFILE=demo`, `127.0.0.1:5000`, локальная dev-БД). Съёмка — **временная копия** `docs/ui/redesign/shot-surfaces.js` (оригинал `.claude/skills/verify/scripts/shot-all.js` не менялся), raw CDP, `chromedp/headless-shell` на порту 9224, DPR 1. Манифест: **36 маршрутов × 2 вьюпорта (390×844, 1440×900) × 2 темы (light, dark) = 144 PNG** (`docs/ui/redesign/screens/surfaces/`, 8,6 МБ) + `index.json` (фактический URL после навигации, признак гейта, фактическая тема). Cookie-баннер погашен записью `flowos-consent` в localStorage до загрузки документа (`consent.js:29`, `v:2`). Тема выставлялась `setTheme` и **проверялась на каждом снимке**: `documentElement[data-theme]` совпал с запрошенной для 144/144. Аккаунты демо-сида: Student `s2.student`, Teacher `s6.teacher`, Host+Teacher `s7.host`, Host без профиля практика `s5.host`, гость.

**Проверки качества набора.** Редиректов (фактический URL ≠ запрошенный) — 0; снимков на дисциплинарном гейте — 0; ошибок входа — 0 (`index.json`: `finalUrl == route`, `onGate == false`, `loginNote == ""`). Самый маленький снимок — `/account/sign-in` (14 КБ), пустых кадров нет.

| Аккаунт | Маршрут | Поверхность (ID) | Файлы `screens/surfaces/…` (4 шт.: `m390`/`d1440` × `light`/`dark`) |
|---|---|---|---|
| гость | `/` | D/A-01 landing | `public-root-{m390,d1440}-{light,dark}.png` |
| гость | `/practitioners` | D-04 каталог (фильтр-бар) | `public-practitioners-{m390,d1440}-{light,dark}.png` |
| гость | `/p/anhelina-myklashevska` | D-01 публичный практик (foot action) | `public-p-anhelina-myklashevska-{m390,d1440}-{light,dark}.png` |
| гость | `/s/demo-s7` | D-02 публичная студия | `public-s-demo-s7-{m390,d1440}-{light,dark}.png` |
| гость | `/s/demo-s7/classes` | D-03 публичное расписание (cls-filter-panel) | `public-s-demo-s7-classes-{m390,d1440}-{light,dark}.png` |
| гость | `/account/sign-in` | D-18 дверь входа | `public-account-sign-in-{m390,d1440}-{light,dark}.png` |
| гость | `/pricing` | D-12 pricing | `public-pricing-{m390,d1440}-{light,dark}.png` |
| гость | `/feedback` | D-14 feedback (.fb-dock) | `public-feedback-{m390,d1440}-{light,dark}.png` |
| гость | `/error/404` | F-01 404 | `public-error-404-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/feed` | A-20 Актуальне | `student-me-feed-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/feed?group=discover` | A-21 Досліджуйте (период, дисциплины) | `student-me-feed-group-discover-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/feed?group=favorites` | A-22 Обране (под-виды) | `student-me-feed-group-favorites-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/calendar` | A-02 календарь (Consumer) | `student-calendar-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/profile` | A-11 профиль ученика | `student-me-profile-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/settings?active=disciplines` | C-14 дисциплины ученика (гейт #6959) | `student-settings-active-disciplines-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/settings?active=student-people` | C-16 Викладачі | `student-settings-active-student-people-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/notifications` | A-04 сповіщення | `student-me-notifications-{m390,d1440}-{light,dark}.png` |
| Student `s2.student` | `/me/whats-new` | A-05 whats-new (?for=) | `student-me-whats-new-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/me/feed` | A-20 Актуальне (teacher) | `teacher-me-feed-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/me/feed?group=schedule` | A-24 Розклад (teacher, под-виды) | `teacher-me-feed-group-schedule-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/me/feed?group=bookings` | A-34 Бронювання (teacher) | `teacher-me-feed-group-bookings-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/calendar` | A-02 календарь (Creator) | `teacher-calendar-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/practitioner/events/new` | B-01 создание события | `teacher-practitioner-events-new-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/settings?active=teacher-people` | C-18 Контакти («Люди») | `teacher-settings-active-teacher-people-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/settings?active=teacher-bookings` | C-20 Заняття (teacher) | `teacher-settings-active-teacher-bookings-{m390,d1440}-{light,dark}.png` |
| Teacher `s6.teacher` | `/practitioner/schedule` | B-25 расписание | `teacher-practitioner-schedule-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/me/feed?group=studio` | A-25 Розклад студії | `hostteacher-me-feed-group-studio-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/me/feed?group=clients` | A-35 Клієнти (под-виды) | `hostteacher-me-feed-group-clients-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/admin/schedule/new` | B-03 создание занятия | `hostteacher-admin-schedule-new-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/settings?active=space-profile` | C-27 StudioSettingsBody | `hostteacher-settings-active-space-profile-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/settings?active=space-people` | C-31 Люди (#7154) | `hostteacher-settings-active-space-people-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/settings?active=space-bookings` | C-32 Заняття и политики | `hostteacher-settings-active-space-bookings-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/settings?active=rooms` | C-29 Приміщення | `hostteacher-settings-active-rooms-{m390,d1440}-{light,dark}.png` |
| Host+Teacher `s7.host` | `/practitioner/venues` | B-22 зали | `hostteacher-practitioner-venues-{m390,d1440}-{light,dark}.png` |
| Host без профиля практика `s5.host` | `/practitioner/profile` | C-3 профиль (host без PractitionerProfile) | `hostnp-practitioner-profile-{m390,d1440}-{light,dark}.png` |
| Host без профиля практика `s5.host` | `/settings?active=profile` | C-10 Профіль | `hostnp-settings-active-profile-{m390,d1440}-{light,dark}.png` |

**Просмотрено глазами (7 из 144; утверждения ниже — только по ним).**
1. `student-me-feed-m390-light` — кольцо ячеек «Обране · Актуальне · Навчання», точки-пейджер, плашка с сегментом «Сьогодні · Тиждень · Усе» (активно «Усе»), две `AssistRow` («Знайти практиків і простори», «Змінити дисципліни →»), событий нет; док «Актуальне · Меню · Календар».
2. `student-calendar-m390-dark` — над сеткой «Тиждень · Місяць» (активно «Місяць»), под сеткой панель «ФІЛЬТР ПОДІЙ» с единственным чипом «Завершені»; событий в ячейках нет; сегодняшний день (12) выделен; тёмная тема применена.
3. `public-s-demo-s7-classes-m390-light` — «Найближчих занять не заплановано.», **ни одного фильтра не отрисовано** (по правилу ≤1 значения — ряд не рисуется); `LandingLayout`: хедер с «Викладачі», EN|UA, переключатель темы, вход; без дока и foot action.
4. `public-p-anhelina-myklashevska-m390-light` — hero: туманность и инициалы «АМ» антиквой (фото нет), имя, роль, ряд соцсетей; в первом экране **плашки «Записатись» не видно** (в демо у практика, судя по кадру, нет ближайших сессий — *не подтверждено данными*).
5. `public-practitioners-m390-light` — кольцо «Викладачі · Де навчають», бар свёрнут в «Фільтри ⌄», список с аватарами и чипами дисциплин, окно со скроллбаром; «Створити профіль».
6. `teacher-settings-active-teacher-people-m390-light` — **кольцо настроек присутствует** («Дисципліни · Контакти · Google Календар»); `.ppl-filter`: иконка-воронка слева + сегмент «Клієнти 0 · Учні 2 · Підписники 0»; пусто «Поки що немає клієнтів».
7. `hostteacher-admin-schedule-new-m390-light` — форма «Нове заняття»: «Організатор», «Викладач» (чипы), «Тип події», «Дисципліна», «Дата»; док `Скасувати · Чернетка · Створити`.

**Наблюдения владельца по скриншотам (просмотрено владельцем; приведены со слов владельца, мной по этим снимкам не подтверждены).** Статус — по решениям D12 от 2026-10-12.

| № | Наблюдение | Статус |
|---|---|---|
| 1 | Аватар-буква в хедере читается как «3» или «?» | решено: Q40 (D12-Q40, DEC-195) |
| 2 | Время без даты в строке клиента | решено: Q41 (D12-D3, DEC-190) |
| 3 | PasskeyPrompt в нижней зоне | решено: D12-C3 (DEC-189) — при открытом веере скрыт; F-11 |
| 4 | `/practitioner/schedule` — третий календарь | решено: Q42 (D12-I3, DEC-186) |
| 5 | Разные подписи одного действия | решено: Q43 (D12-F3, DEC-192) |
| 6 | Залитые «Організатор» и «Формат» | решено: Q45 (DEC-195) |
| 7 | Вид по умолчанию на пустом сегменте «Контакти» | решено: Q44 (D12-B12, DEC-188) |
| 8 | Двойная прокрутка каталога на 1440 | **открыто**; в реестре D §3.1: `.pd-window` — fixed-height scroller (#6824), `PublicListFixedWindowCssGuardTests.cs:13` |
| 9 | Placeholder «Маргарита» выглядит как значение | **открыто** (поле не установлено; решения D12 не касаются) |
| 10 | 404 для гостя ведёт «До стрічки» | **открыто**; F-01 `NotFoundPage.razor`, `ForbiddenPage.razor:12-20` различает ветки «До календаря»/«Увійти» |
| 11 | «Посилання на кімнату» видна при «Офлайн» | **открыто**; в форме занятия (B-01/B-03) поле показывается только при `IsOnline` (`CreateSlotPage.razor:381-398`); на снимках профиля `mockups` ссылка найдена в настройках «Заняття» (`SpaceBookingSettingsBody`), а не в форме — где именно видел владелец, *не проверено*; связь с Hybrid (D12-F1) |
| 12 | Карточки залов в двух видах | решено: D12-I5 (DEC-186) — оба вида (`RoomsSettingsBody`, `VenuesPage`) уходят в раздел «Зали» профиля студии |
| 13 | Пилюли «Клієнт» и «Не прив'язано до акаунта» | **открыто** (решения D12 не касаются) |

**Не просмотрены (137 снимков):** получены тем же прогоном; ничего о них не утверждается.

**Что не удалось снять и почему.**
- **Detail-шторки ленты/календаря** (A-41…A-63): открываются по `?item=` с id слота/платежа; id в демо-БД не подбирались.
- **Бронирование** D-05/D-06/D-07 и **embed** D-17: нужны `SlotId`/`PlanId`; embed — за флагом `ReleaseFlags.BookingEmbedWidget`.
- **Онбординг** D-31, `ActivateFacet` D-27, `verify-email`/`sign-out`/`tenant-unavailable`, шаги кода/Telegram-ожидание: требуют специального состояния аккаунта (не вошедшего или без `StudioStaff`).
- **Гейты** F-30…F-34: у демо-аккаунтов дисциплины и телефон заданы, гейт не показывается.
- **Staff/platform** E-8…E-13 и Admin-формы E-4…E-6 (кроме B-03): требуют `PlatformAdmin`/id; в манифест не входили (T3).
- **Состояния «ошибка», «пусто при сужении», «пауза», «Hybrid», «режим правки профиля»**: в текущем билде нет (P10) либо не воспроизводятся на демо-данных.
- **Письма, OG-карточка, offline.html, reconnect-баннер, cookie-баннер, Telegram Mini App** — не страницы Blazor/вне манифеста.
- **По одному представителю каждого архетипа T2**: охвачены лента, календарь, форма, настройки, публичная витрина/список, auth-дверь, системная 404; **не охвачены** confirmation-шторка, пикер-шторка, письмо, staff, бронирование, онбординг (см. выше).
- Тёмная тема на публичных страницах: переключалась через cookie/localStorage; фактическая тема подтверждена (`themeEffective`), но визуально просмотрен тёмный только календарь ученика.


## 9. Шаг 7 — сводка для макетов и ТЗ

### 9.1 План макетов (порядок согласован с «Порядком работ» HO)

| № | Архетип → эталонный артборд | Варианты | Приоритет / шаг HO, который макет опережает | Блокируют вопросы |
|---|---|---|---|---|
| M1 | **Фильтр**: расширить `FilterRail` (артборд есть) | лента-ячейка (под-виды/без периода), календарь, каталог, classes, «Люди»; карточки Період/Вид/Дисципліни/Статус/Роль/Формат; «×»/бейдж/«Скинути»; публичные без дока; landscape; ≥880 | 1 → шаг 10 | Q9, Q10, Q11, Q15–Q19, Q21–Q24 |
| M2 | **Шторка раздела / пикер** (`FlowSheet`: ручка, заголовок в теле, док) | пикеры (A-71…A-89), confirmation (F-22…F-25), `LauncherSheet`, embed | 2 → шаг 5 | Q8, Q9, Q14, Q27, Q31 |
| M3 | **Профиль v3.1** (`ProfileV31`, есть) | дополнить: «Про простір» с укриття/живлення, частичная ошибка, ученик без ссылки, гейт-приземление | 3 → шаги 4, 7, 8 | Q32, Q37 |
| M4 | **Detail-шторка** (A-41) | действия-шторки, Danger-ключ, Hybrid/Paused | 4 → шаг 5 | Q8, Q14, Q33, Q34 |
| M5 | **Форма события** (B-03/B-01) | офлайн/онлайн/гибрид; пауза (`resumeAt`); ошибка all-at-once | 5 → шаги 3a/3b | Q33, Q34, Q35 |
| M6 | **Настройки** (`SettingsV3`, есть) | «Заняття й політики», «Оренда залів», «Люди» (после Q21), гейты | 6 → шаг 9 | Q21, Q37, Q38, Q39 |
| M7 | **Публичная витрина** с foot action (`/p`, `/s`) | гость/подписан, без сессий, без фото (аура), landscape | 7 → шаг 6 | Q25, Q26, Q28 |
| M8 | **Строка-момент** (`ScheduleRows`, есть) | Календар, «Розклад» ленты, пауза/перенос; без антиквы и без тона линий (R10/R11) | 8 → шаг 11 | Q12, Q13 |
| M9 | **Hero + прозрачный хедер** (оболочка) | сплошной при шторке/правке; без фото | 9 → шаг 12 | Q28 |
| M10 | **Auth/онбординг/системные** | только шрифты «до/после» (T2/T3) | 10 → шаг 3c | Q27, Q29 |
| M11 | **Шрифты** | «до/после» без макета | 11 → шаг 3c | Q29 |

### 9.2 Список ТЗ
T1 — 17 брифов + 1 (D-18) как T2-дельта (§6). T2 — дельты в колонках P реестров и в §4 (A-04, A-05, A-12, B-04, B-05, B-07, B-08, B-17…B-26, C-11…C-13, C-15, C-20…C-23, C-25, C-26, C-33…C-42, D-06, D-08, D-14, D-15, D-17, D-18, D-19, D-21, D-26, E-4…E-6, F-06, F-09, F-11, F-16, F-17, F-20, F-22, F-24, F-26, F-28, F-33, F-34). T3 — без макета; «до/после» шрифтов.

### 9.2a Дельта ТЗ по D13 (2026-10-12, #7304)

`decisions-D13-canvas-wave1.md` (DEC-200…207) меняет ТЗ так: **удалено** — переключатель роли и поиск в шапке, аватар в шапке, форма «Нове заняття», табы ученика «Обране · Актуальне · Навчання» как режим, EN|UA/тема/вход в шапке `/p`. **Заменено** — фильтр (FAB → веер → карточка, DEC-200), строка ленты (DEC-201), слои и стекло (DEC-202), навигация (DEC-203), визард (DEC-204), `/p` (DEC-206), адаптив и календарь (DEC-207). Затронутые брифы получили раздел «Дельта D13»: A-02, A-10, A-41, B-01, D-01, F-15, F-19, I4, NEW-P6. Макеты M1, M2, M4, M5, M7, M9 надо пересмотреть по канвасу «v4 хвиля 1» (спека-первым).

### 9.2b Дельта ТЗ по D14 (хвост) и D15 (2026-10-12, #7324)

`decisions-D14-canvas-wave2.md` и `decisions-D15-canvas-wave3.md` (DEC-208…217) добавляют в ТЗ: строку-действие (DEC-208), экран «Актуальне» с «Потребує дії» и правилом видимости (DEC-209), «Вхідні» как историю (DEC-210), шторку «Хто прийшов» (DEC-211), шторку оплаты (DEC-212), короткие шторки (DEC-213), свайпы по ролям (DEC-214), вкладки пространства «Оплати · Розклад · Абонементи» (DEC-215), разделы «Учні», «Магазин» и личные «Досягнення» (DEC-216), токены `tint`/`tintBd` (DEC-217). **Заменено:** список «Люди / Контакти» пространства → «Учні» (DEC-188 B9, DEC-193 G3 в части списка клиентов); порядок вкладок D13-N8 → D15-S1.

### 9.2c Дельта ТЗ по D16 (2026-10-12, #7325)

`decisions-D16-premises-hoteling.md` v2.1 (DEC-220…229) добавляет в ТЗ: модель помещения и режимы (DEC-220), квоты тарифа вместо процента и онлайн по квоте (DEC-221, DEC-222), вход по телефону, первый запуск и «Стати викладачем» (DEC-223), визард помещения (DEC-224), «Зали», «Запити на оренду», «Знайти зал» (DEC-225), части практики и место в визарде занятия (DEC-226), условия и тревогу (DEC-227). **Заменено:** «Відкрити студію» → «Додати своє приміщення»; Pro-гейт онлайна → квота.

### 9.2d Дельта ТЗ по D17 (2026-10-12, #7365)

`decisions-D17-online-sheets.md` (DEC-230…234) добавляет в ТЗ: правило короткой шторки K1–K4 и ленту ученика без знаков оплаты (DEC-230), квоту онлайна 1 в неделю с индикатором «Ліміт» и «Активувати Pro» (DEC-231), онлайн-занятие — любая ссылка, платформа, «Приєднатися» как действие, экран хоста (DEC-232), присутствие по входу и формат участия в гибриде (DEC-233), личный порог отсчёта (DEC-234). Поверхности: A-10, A-41, B-01, A-02 (экран «Іде зараз» в календаре).

### 9.2e Дельта ТЗ по D18 (2026-10-12, #7382)

`decisions-D18-rent-operations.md` (DEC-235…237) добавляет в ТЗ: запрос на аренду как действие хоста и шторку запроса, «День зала», переключатель «Від учнів · Оренда» во вкладке «Оплати» и строки истории (DEC-235); отмену аренды с последствиями и выбор «Скасувати заняття · Перенести онлайн», `MoveOnline`, повод отмены «перенесено онлайн» (DEC-236); расчёт на окно, правило бесплатной отмены на `HallRentalCancelled`, признак поздней отмены, «вечір з» (DEC-237). Поверхности: A-02, A-10, A-41; спеки `admin/payments`, `admin/schedule`.

### 9.2f Дельта ТЗ по D20 (2026-10-12, #7390)

`decisions-D20-after-class.md` (DEC-245…248) добавляет в ТЗ: шторку «Як пройшло?» вместо `/me/close` и экран «Зараховано» (DEC-245), форму прогресса плана и авто-«Зараховано» (DEC-246), «Навчання» вместо «Досягнень» без рейтинга (DEC-247), правила наград владельца «за що → що» и `RewardOwner` (DEC-248). Поверхности: A-10, A-41; спеки `me/close`, `me/feed`, `admin/gamification`, `FlowFeedItem`.

### 9.2g Дельта ТЗ по D19 (2026-10-13, #7403)

`decisions-D19-public-space.md` (DEC-238…243) добавляет в ТЗ: публичную страницу пространства `/s` (основа /p, плитки по режиму, строка условий, расписание с арендаторами), шторки разделов, шторку гостевой записи с выбором оплаты и строкой согласий, `PlanScope`, термин «В обране» без счётчика и уведомлений, правила связей и приватности (INV-PRIV-003). Поверхности: D-01, D-03, D-05, D-18; спеки `s/[Slug]`, `p/[slug]`.

### 9.2h Дельта ТЗ по D21 (2026-10-13, #7416)

`decisions-D21-wizard-plus.md` (DEC-249…255) добавляет в ТЗ: строку «Організатор» и шторку «Хто організовує», запрос в чужую студию, условия оплаты занятия, импорт расписания в черновики по одной строке, форму плана с границами, блок «Додати в календар», інструкторів (строка «Веде»), замену ведущего. Поверхности: визард занятия (I4), «Потребує дії» и лента (A-10), шторки занятия (A-41); спеки `admin/schedule/new`, `practitioner/events/new`, `admin/schedule/import`, `admin/memberships/new`, `practitioner/instructors`.

### 9.2i Дельта ТЗ по D23 (2026-10-13, #7417)

`decisions-D23-settings.md` (DEC-256…261) добавляет в ТЗ: дерево настроек «Простір» из 12 строк, «Доступи», список «Ведучі» с шторкой и архивом инструкторов, страницу простора с акцентом и проверкой контраста, оплату по группам и «Куди повертаємо», интеграции, тариф с недельными лимитами, «Що нового» по ролям. Поверхности: настройки (C-01, C-10, C-18); спеки `settings`, `practitioner/instructors`, `admin/settings/studio`, `admin/payments`, `me/whats-new`.

### 9.2j Дельта ТЗ по D22 + D24 (2026-10-13, #7418)

`decisions-D22-live-and-push.md` и `decisions-D24-inbox-conversations.md` (DEC-262…267, ADR-0025, ADR-0026) добавляют в ТЗ: «Вхідні» с двумя вкладками, разговор с карточкой занятия и шаблонами как черновиками, «Написати записаним», разрешение на push после действия, тихий баннер тревоги, «Профіль → Сповіщення» с исключениями тихих часов. Поверхности: A-10 (лента, «Актуальне»), A-41 (шторки), C-01 (настройки); спеки `me/notifications`, `me/settings`, `me/feed`, `admin/notifications`.

### 9.2k Дельта ТЗ по D25 (2026-10-13, #7419)

`decisions-D25-host-sees.md` (DEC-268…272) добавляет в ТЗ: «Огляд» простора и викладача, «Попит» агрегатами от 3, картку учня с нотаткой и действиями, правку словаря («борг»). Поверхности: «Мої простори», Меню → Викладання, «Учні»; спеки `admin/analytics`, `admin/crm`, `practitioner/**`.

### 9.2l Дельта ТЗ по D26 (2026-10-13, #7471)

`decisions-D26-before-class.md` (DEC-273…275) добавляет в ТЗ: полосу отсчёта в «Актуальне» с ✕ «Сховати», шторку записанного занятия («Де», «Що взяти», «У календар · У Wallet», «Скасувати без повернення»), поле «Що взяти з собою» в шаге 1 («Додатково»), пропуск в Wallet (направление). Поверхности: A-10, A-41, I4; спеки `me/feed`, `me/event/[SlotId]`, `admin/schedule/new`, `practitioner/events/new`.

### 9.2m Дельта ТЗ по D27 (2026-10-13, #7472)

`decisions-D27-people-lists.md` (DEC-276…280) добавляет в ТЗ: карту W13-01 «кто в каком списке», тег «Звідки» и сегменты по посещаемости в «Учні» простора, импорт клиентов, «Мої учні» викладача, экран «Доступи», раскладку ≥1024. Поверхности: C-18 (люди), C-01 (настройки); спеки `admin/crm`, `settings`.

### 9.2n Дельта ТЗ по D28 (2026-10-13, #7491)

`decisions-D28-consents-limits.md` (DEC-281…284) добавляет в ТЗ: форму гостя с переключателем аккаунта и согласием «Новини простору», шторку «Место заняли» с очередью, код SMS (3 попытки, повтор 60 с, без кода), «Мої викладачі» с раскрытием по ребру и необратимым закрытием, квоту залов на шаге 5, вечерний тариф «від–до». Поверхности: D-05, C-18, C-32; спеки `s/[Slug]/book/[SlotId]`, `PeopleSettingsBody`, `TeacherContactConsent`, `practitioner/venues`.

### 9.2o Дельта ТЗ по D29 (2026-10-13, #7492)

`decisions-D29-connection-empty.md` (DEC-285, 286) добавляет в ТЗ: полосу связи вместо карточки переподключения, автоперезагрузку с черновиком, порожні стани «Мої учні», «Повідомлення», «Огляд», «Мої викладачі» и правило нулевого счётчика. Поверхности: A-10; спеки `me/feed`, `FlowEmptyState`.

### 9.2p Дельта ТЗ по D30 (2026-10-13, #7511)

`decisions-D30-shop-widget.md` (DEC-287, 288) добавляет в ТЗ: состояние оплаты и «Отримати і видати» в «Нові замовлення», виджет с расписанием по дням, акцентом простора и формой /s без переключателя аккаунта. Поверхности: A-10 («Замовлення»), D-05; спеки `me/feed`, `embed/s/[Slug]`.

### 9.2q Дельта ТЗ по D31 (2026-10-13, #7512)

`decisions-D31-accessibility.md` (DEC-289) добавляет в ТЗ: токен `take` светлой темы `#58733a` и наведение `#4f6a33`, тёмные буквы на зелёном аватаре, доступные имена у переключателей и цветовых радио, правило «axe A/AA = 0 до передачи». Поверхности: все (токены); CookieConsent, StudioSettingsBody, AppearanceSettingsBody.

### 9.2r Дельта ТЗ по D32 (2026-10-13, #7523)

`decisions-D32-doors-errors.md` (DEC-290…293) добавляет в ТЗ: одни двери (SMS основной, Telegram запасной, «Інші способи»), экран приглашения, правило страниц ошибок и «Посилання застаріло», техработы на периметре, cookie-баннер с двумя равными кнопками, страницу документа с версией и «Що змінилося». Поверхности: D-18 (двери); спеки `account/*`, `error/*`, `privacy`.

### 9.2s Дельта ТЗ по D33 (2026-10-13, #7535)

`decisions-D33-links-pwa-icons.md` (DEC-294…300) добавляет в ТЗ: ожидание Telegram с таймером, два запроса e-mail в одних дверях, «Перевірте пошту», новый пароль с видимыми правилами; способы входа и выход на других устройствах; взгляд владельца на приостановленный простор; личную ссылку на запись без аккаунта; формы гостя для события викладача и покупки абонемента; PWA (offline, шторка после первой записи), иконку приложения и карточки ссылок; линию иконок 1,1 px, модификатор `State` и меню на FlowIcon.

### 9.2t Дельта ТЗ по D34 (2026-10-13, #7550)

`decisions-D34-platform-landing.md` (DEC-301…306) добавляет в ТЗ: единый каркас `/platform`, агрегаты и маски, причину у каждого действия, список и карточку просторов, запросы приватности шагами, документы с анонсом за 14 дней, доставку по получателям и аудит «було → стало».

### 9.2u Дельта ТЗ по D35 (2026-10-13, #7561)

`decisions-D35-landing.md` (DEC-307…309) добавляет в ТЗ: первый экран лендинга как og-default, три экрана ролей «як зараз → як з FlowOS», сетку 18 инструментов с метками готовности, блок «Україна і Довіра», телефонную версию и `/pricing` без недельных лимитов.

### 9.2v Дельта ТЗ по D36 (2026-10-13, #7568)

`decisions-D36-public-rest.md` (DEC-310…314) добавляет в ТЗ: `/s` и вход на десктопе, общий каталог викладачів і просторів с карточкой-головой, заявку владельца на `/bring-flowos`, витрину магазина простора (заказ — после #5950) и шаблон контентной страницы.

### 9.2w Дельта ТЗ по D37 (2026-10-13, #7577)

`decisions-D37-platform-rest.md` (DEC-315…323) добавляет в ТЗ оставшиеся разделы оператора: метрики по городам с порогом, состояния страницы викладача, поиск и ремонт аккаунтов, право «Юрист», відстрочку, платформенный флаг входа, отзывы с типом и TraceId, шаги лидов.

### 9.2x Дельта ТЗ по D38 (2026-10-13, #7590)

`decisions-D38-legal-data-feedback.md` (DEC-324…328) добавляет в ТЗ: единый шаблон правового документа, `/data-deletion` как действие вошедшего, статус и отмену запроса для человека, `/contacts` из одного источника и `/feedback` с типом, каналом и автоконтекстом.

### 9.2y Дельта ТЗ по D39 (2026-10-13, #7597)

`decisions-D39-swipes.md` (DEC-329…330) добавляет в ТЗ правила свайпа строки (только касание и < 768 px, кнопка «Дії», без свайпа строк на публичных), места и их готовность, жесты вне строк и арбитраж с лентой.

### 9.2z Дельта ТЗ по D40 (2026-10-13, #7604)

`decisions-D40-analytics-tags.md` (DEC-331…332) добавляет в ТЗ: GA и GTM только на маркетинговых маршрутах, баннер cookie по маршруту, исключение `/embed/*`, события приложения вне GTM, план событий и политику.

### 9.2aa Дельта ТЗ по D41 (2026-10-13, #7609)

`decisions-D41-states-focus-a11y.md` (DEC-333…335) добавляет в ТЗ шесть состояний, единое кольцо фокуса, управление фокусом шторок и панели, остальные правила доступности и системные курсоры, три кривые движения и шторку за пальцем.

### 9.2ab Дельта ТЗ по D42 (2026-10-13, #7610)

`decisions-D42-messages.md` (DEC-336…339) добавляет в ТЗ матрицу каналов, оболочку письма с таблицей деталей, кнопки Telegram с подтверждением, правила текста и тона и недостающие сообщения.

### 9.2ac Дельта ТЗ по D43 (2026-10-13, #7630)

`decisions-D43-entry-points.md` (DEC-340…343) добавляет в ТЗ раздел «Поділитися й вбудувати», QR и плакат A5, метку точки входа в UTM, параметры кнопки на сайте, ссылку для карт и решение по мессенджерам.

### 9.2ad Дельта ТЗ по D44 и D45 (2026-10-13, #7639)

`decisions-D44-delivery-process.md` (DEC-344…347) и `decisions-D45-validation.md` (DEC-348) добавляют в ТЗ порядок перевода редизайна в код, правила замены страниц и тестов, проверки и валидацию форм: всегда активная кнопка отправки, ошибка под полем, словарь ключ → поле → текст.

### 9.3 Вопросы (HO Q1–Q7 не переопределяются; Q8–Q39 — вопросы групп, Q40–Q45 — из `decisions-draft-D12.md`; статусы — по решениям владельца 2026-10-12)

| Q | Вопрос | Статус | Блокирует | Источник |
|---|---|---|---|---|
| Q8 | Detail-шторки ленты/календаря на `FlowMasterDetail Sheet`: R5/P1 к ним применять или это отдельный вид поверхности? | решено: D12-A1 (DEC-187) | M2, M4 | A Q-A1 |
| Q9 | Карточка выбора D11: `FlowSheet`/`OptionPicker` (без «назад», `SheetCloseContractGuardTests`) или новый вид с «назад» в шапке (как FilterRail)? | решено: D12-A2 (DEC-187) | M1, M2 | A Q-A2, B Q-B1 |
| Q10 | Месяц/Неделя календаря и «Вид» Тиждень/Місяць/Список на `/classes` — вид или категория фильтра? (D11a формально поглощает «FlowSegmented режимов») | решено: D12-B1 (DEC-188) | M1 | A Q-A3, D |
| Q11 | Категории календаря: существующие Источник/Завершені/Закриті vs HO Роль/Статус; «скасовані» в коде нет | решено: D12-B2 (DEC-188) | M1 | A Q-A4 |
| Q12 | R10: входят ли ячейки «Розклад» ленты, `CalendarDayRow`/неделя (person-focus), `PublicClassCard` в строку-момент; ячейки без человека | решено: D12-D1 ⚑ (DEC-190, DEC-197) | M8 | A Q-A5 |
| Q13 | Notifications (A-04): список без человека, но время вторично — переводить ли на строку-момент | решено: D12-D2 (DEC-190) | M8 | A Q-A6 |
| Q14 | Формы с доком Save/Close (A-06, A-07, A-09, A-12), шторки с Danger-ключом (F-25), `Назад · <действие>`: входят ли в P3/R18 «один контекст дока на цепь» и «Скасувати · Зберегти» | решено: D12-A3 (DEC-187); остаток — ключ «Назад» в detail-шторке (R22): **открыт** | M2, M4, M5 | A Q-A7, B Q-B4, F |
| Q15 | Хранение: период по ячейке — устройство (сейчас) или аккаунт; календарные источники; публичный `/classes` — запоминать ли гостю | решено: D12-B3 (DEC-188) | M1 | A Q-A8, D |
| Q16 | Категории ячеек ленты кроме Розклад/Календар (в HO только они); `Дисципліна` как предикат `IEventFeedItem` | решено: D12-B4 (DEC-188) | M1 | A Q-A9 |
| Q17 | Куда девается «Прочитати все» (#6257); бейдж ячейки в кольце (сумма по под-видам) vs счётчик на кнопке — один смысл? | решено: D12-B5 (DEC-188) | M1 | A Q-A10, Q-A12 |
| Q18 | `view=`: категория со своей карточкой или остаётся сегментом; нужна ли строка «сужение называет себя» | решено: D12-B6 (DEC-188) | M1 | A Q-A11 |
| Q19 | «Скинути» и поле поиска хедера (`FlowHeaderSearch.razor:8-10` держит фильтр): кто владеет очисткой `?q=` | решено: D12-B7 (DEC-188) | M1 | A Q-A13, F |
| Q20 | WhatsNew `?for=` (A-05): переносить ли на D11 | решено: D12-B8 (DEC-188) | M1 (T2) | A Q-A14 |
| Q21 | Нужен ли фильтр в настройках вообще (D11a называет «Люди» #7154 поглощаемыми, P9 «только поведение») | решено: D12-B9 ⚑ (DEC-188) | M1, M6 | C |
| Q22 | Опора «над доком» на `LandingLayout` без дока; нижняя зона: фильтр 56px vs CookieConsent z40, InstallPrompt z39, PasskeyPrompt z38 | решено: D12-C2, C3 (DEC-189) | M1, M7 | D, F |
| Q23 | `FlowRing ?feed=` каталога и `FlowSegmented` вида `/classes` — поглощаются D11a или остаются | решено: D12-B10 (DEC-188) | M1 | D |
| Q24 | Категории публичных списков: «Викладач» есть в коде, нет в HO; Формат/Час/Пошук новые; `?q=` каталога ≠ `?q=` ленты | решено: D12-B11 (DEC-188) | M1 | D |
| Q25 | Foot action: объединить 4 реализации; `AuthDock` с 3 ключами под P4; куда ведёт колокольчик гостя; ключ на `/s` без занятий; `.sh-actions` при переносе CTA | решено: D12-E1, E2 (DEC-191) | M7, M10 | D |
| Q26 | D11b: сессии на `/p` (5 + «Показати ещё»), превью на `/s` — путь в `/classes` у практика отсутствует | решено: D12-E3 (DEC-191) | M7 | D |
| Q27 | P1 для embed, шторки email входа (`.auth-sheet`), `LauncherSheet`: свои шторки — исключение или привести | решено: D12-A4 (embed — исключение), A1 (LauncherSheet, email-шторка) | M2, M10 | D, F |
| Q28 | OG при hero-фото (HO Q6); растровая антиква `og-default.png`; `/s` без дефолта | решено: D12-E4 (DEC-191) | M7, M9 | D, F |
| Q29 | P8: один токен `--serif` на ~180 мест vs точечная Cormorant; h1 staff-страниц; письма (стек без подгрузки); Spectral/Zen | решено: D12-H1–H3 (DEC-194, DEC-199); H2 ⚑ | M10, M11 | F, E |
| Q30 | Staff: D11 на staff-списки (дока нет); инлайн `.xx-key` → док; аудит под P5; `FlowSegmented` в Admin-формах — поле, не сужение; шторки Platform без дока | **открыт** (D12 решает для staff только токены, H3) | T3 | E |
| Q31 | Confirmation C (inline `alertdialog`) и D (Danger-ключ дока) — шторки по P1 или отдельный вид | решено: D12-A5 (DEC-187) | M2 | F |
| Q32 | Гейты: что видит новый ученик при пустом фильтре Discover (`[]`); гейты препода/простора; куда приземлять «Профіль»/«Дисципліни» после D4 | частично: D12-G5 (DEC-193); **открыт остаток:** что видит новый ученик при пустом фильтре на Discover | M3, M6 | F, C |
| Q33 | Hybrid: замок Pro на «онлайн+офлайн»; вместимость; дефолт `ClassFormat`; INV-SCH-010/011; DEC-163 «out of scope» (`decision-log.md:8309`) | решено: D12-F1 (DEC-196); INV-SCH-008…010 переписываются в доменном слайсе | M4, M5 | B Q-B2 |
| Q34 | Пауза: место (док правки vs деталь), `resumeAt`, confirm inline или шторкой | решено: D12-F2 (DEC-192) | M5 | B Q-B3 |
| Q35 | Словарь «Формат»: `ClassFormat` vs `SessionFormat` (`CalendarSessionProposal.razor:49-53`) | решено: D12-F3 (DEC-192) | M5 | B Q-B5 |
| Q36 | Адаптив ≥880 / 844×390 / 1440 для FlowSheet-пикеров, карточки фильтра, foot action | решено: D12-C4 (DEC-189); артборды ≥880/1440 — волна 2 | все | B Q-B6, A, D |
| Q37 | D4: куда tz, вход Google/FB, public feed; судьба `SocialMediaLink` ученика; «Практикую з»; название студии без редактора; GBP; slug; **URL-контракт «режим правки + раздел»** | решено: D12-I2, G1, G2 (DEC-186, DEC-193) | M3, M6 | C |
| Q38 | Категории вне HO-таблицы: `student-people`, `teacher-people`, `space-people` («Доступи»?), `*-subscription`, `public-feed`, `*-notification-defaults`, вход Google/FB; состав «Заняття й політики» (перенос/отключения/возвраты не найдены) | частично: D12-G1, G3 (DEC-193); **открыт остаток:** `*-subscription`, `*-notification-defaults`, состав «Заняття й політики» | M6 | C |
| Q39 | Запись студии двумя вызовами и имя в два агрегата vs «один агрегат за раз» (HO:150) | решено: D12-G4 (DEC-193) | M3 | C |
| Q40 | Аватар в хедере: инициал без диска читается как «3» или «?» | решено: D12-Q40 ⚑ (DEC-195) — диск `--paper-2` 32px, инициал на диске; тап → профиль (I11) | M9 | разбор скриншотов, `decisions-draft-D12.md` |
| Q41 | Время без даты в строке клиента (ячейки без оси времени) | решено: D12-D3 (DEC-190) — справа дата последнего события | M8 | то же |
| Q42 | `/practitioner/schedule` («Розклад просторів») — третий календарь | решено: D12-I3 (DEC-186) — сворачивается в `/calendar`, категория «Джерело → Простори» | M1 | то же |
| Q43 | Разные подписи одного действия (словарь «Формат», «Тип», «Створити», окно отмены) | решено: D12-F3 (DEC-192) | M5 | то же |
| Q44 | Вид по умолчанию на пустом сегменте «Контакти» | решено: D12-B12 (DEC-188) — первый непустой | M1 | то же |
| Q45 | Залитые `Filled`-контролы («Організатор», «Формат», главный ключ двери) | решено: D12-Q45 (DEC-195) — заливок нет; «Організатор» — `OptionPicker`; поправка к DEC-172 п.1 | M5, M10 | то же |


**Реально открытыми после D12 остаются** (решения их не покрыли): **Q30** (staff/platform: D11 на staff-списки, инлайн `.xx-key`, аудит под P5, шторки Platform без дока, `FlowSegmented` в Admin-формах); остаток **Q14** (ключ «Назад» на доке detail-шторки, R22); остаток **Q32** (пустой Discover у нового ученика); остаток **Q38** (подписка и умолчания уведомлений студии, состав «Заняття й політики»); **HO Q1–Q4, Q6 (портретный кроп, модерация), Q7**; наблюдения владельца без решения — §8 («Наблюдения владельца»), п. 8–11, 13; вопросы, поднятые `route-map.md` §9.

### 9.4 Новые конфликты канона (нет в CI §5) — предложение к R-списку, формулировки «для обсуждения»

| № | Конфликт | Ссылки | Предложение |
|---|---|---|---|
| R19 | D11 заменяет «плашку ленты как носитель фильтра» и «The plate shows ONE axis at a time» | `component-canon.md:514-523`; рег. A §5.2 | переписать §6a-subview после ответа на Q9/Q17 |
| R20 | Высота плашки как инвариант (#3332, #7218) и sticky-офсеты | `FlowFeedToolbar.razor.css:16`, `FeedPage.razor.css:15-16,49,121`; `FeedTopOccluderCssGuardTests`, `FeedWideOffsetTests` | решить судьбу гардов вместе с плашкой |
| R21 | HO «Состояния дока»: «Назад (· Фільтр в Розкладі)» и «в профиле фильтр — ключ дока» сняты D11b | HO «Строки, фильтр, настройки» | править HO |
| R22 | Detail-шторки на `FlowMasterDetail Sheet` не подпадают под R5 | `FeedPage.razor:87`; R5 | либо расширить R5, либо отдельное правило «detail-шторка» |
| R23 | Карточка выбора с «назад» в шапке vs R5 | `FilterRail.dc.html`; `SheetCloseContractGuardTests` | зафиксировать, поверхность это или нет |
| R24 | R10 vs `CalendarDayRow` person-focus в «Календар» | `CalendarDayRow.razor:10–30` (#6495 owner-confirmed «lighter sibling») | разрешить противоречие внутри R10 |
| R25 | D1 «Cormorant только имена в hero и заголовки шторок» vs токен `--serif` на ~180 мест | `radzen-theme.css:558-560`; рег. F §5 | второй токен или точечная правка |
| R26 | OG-карточка и письма не следуют шрифтам | `og-default.png`; `EmailLetterPalette.cs:94-96` | отдельная задача, не токен |
| R27 | P4 «до двух ключей» vs `AuthDock` с тремя и четыре реализации foot action | рег. D §2 | единый примитив или разграничение |
| R28 | Гейты: D10 снимает только ученика; D4 уносит «Профіль»/«Дисципліни» — приземление не определено | рег. F §3, C §6 | уточнить в HO |
| R29 | Нижняя зона: фильтр 56px/док/cookie/install/passkey, z-слои без документа | `CookieConsent.razor.css:13`; рег. F §7 п.4 | одна таблица z-слоёв в каноне |
| R30 | Публичные страницы без дока: «над доком» не определено | рег. D §3.1 | определить опору |
| R31 | INV-SCH-011/DEC-163 «Hybrid out of scope» против D9 | `decision-log.md:8309`; `invariants.md:365-386` | новая запись в decision-log |
| R32 | `?date=` приписан календарю (CI §4a.1) — это параметр формы | `FlowCalendar.razor:1028` | поправить CI/канон |
| R33 | CI §4a.1 по под-видам не совпадает с кодом (Клієнти, Бронювання, Простори, Абонементи) | `FeedGroupPolicy.cs:385–418`, `:294–295` | обновить CI §4a.1 |
| R34 | Двойное значение «Формат» | `SessionFormat.cs:11-15` | словарь |
| R35 | Правило 4 §5b (мгновенно) vs единственное ручное «Зберегти» в настройках | `SpaceBookingSettingsBody.razor:88-93` | зафиксировать исключение или перенести |
| R36 | Спеки без `mockup`/«scaffolded», устаревшие страницы и комментарии (R16-класс): `D/pages/admin/*` retired, `SettingsStubBody` без ссылок, `RolesSettingsBody`/`SettingsCategoryDrum` спеки без razor, комментарии `SignInPage.razor:4-6`, `*.razor.css:57/44`, англ. хардкод `Routes.razor:9-26` | рег. C §1b, D §4.1, F §0 | чистка при любом варианте |

### 9.5 Что не удалось установить (как CI §6.5)
Подробные списки — «Самопроверка» в конце каждого реестра. Главное: (1) поведение в браузере (landscape 844×390, перекрытие футера плашкой, cookie над `.pub-cta-wrap`, веер 56px при шторке) — **не проверялось**; (2) содержимое `FlowClientPicker`/`FlowSlotPicker`/`FlowEntityPicker` и самого `FlowSheetPanel` (ручка/свайп); (3) индивидуальные спеки `*Detail`; (4) затронутость `HoverGuardTests`, `FeedTopOccluderCssGuardTests`, `FeedPageTests` публичными страницами; (5) кириллица/веса/метрики Cormorant и Golos; (6) подписчики `StudentDisciplinePreferencesSet`, assist-строки ленты без дисциплин; (7) `HasTimelineAxis` (~`FeedPage.razor:1861`), `[Authorize]` у `TerminalChargeReturnPage`; (8) спеки F-04, F-08, F-13, F-14; (9) detail-страницы по `?item=` не снимались (нужны id слотов).

### 9.2ae Дельта ТЗ по D46–D50 (2026-10-13, #7654)

`decisions-D46-navigation.md` (DEC-349), `decisions-D47-scroll-select-pickers.md` (DEC-350, DEC-351), `decisions-D48-space-amenities.md` (DEC-352), `decisions-D49-disciplines.md` (DEC-353, DEC-354) и `decisions-D50-event-facets.md` (DEC-355, DEC-356) добавляют в ТЗ: три кнопки дока и экран «Акаунт», рейку на десктопе; пикеры (выбор, дата, время, период) и токены прокрутки; условия помещения и дисциплины как один каталог «система + своё»; экран предстоящего занятия по ролям, действия с учеником, перенос и сценарии. Конфиденциальные занятия и аудитория — после privacy-ревью.

### 9.2af Дельта ТЗ по D51 (2026-10-13, #7683)

`decisions-D51-landing-directions.md` (DEC-357, DEC-358) добавляет в ТЗ лендинга нейтральные по направлениям тексты и примеры (сразу, только ресурсы) и раздел «Напрями» с «Для кого» и карточкой своей дисциплины (за default-off флагом после справочника v4). Структура лендинга D35 не меняется.

## 10. Сверка ссылок (выборочная перепроверка, ≥10% строк каждой группы)

Главный агент сам перепроверил (grep/sed) эти утверждения; все совпали, кроме отмеченных.

| Группа | Что проверено | Итог |
|---|---|---|
| A (83 строки; ~10: 8 + счёты) | `CalendarPage.razor:2` `@page "/calendar"`; `FeedPage.razor` 3446 строк; `FlowFeedToolbar.razor.css:16` `height: 44px`; `feed-prefs.js` ключ `flowos-feed-period`; `StudentMeLayout.razor:37-49` (гейт, `NavigateTo("/settings?active=disciplines")`); `Dock.Enter` 39 в 35 файлах; `<FlowSheet` 23 тега в 20 файлах (+1 doc-комментарий `FlowSheet.razor:3`); `SettingsTree` 33 категории | подтверждено |
| B (28) | `ClassFormat` = `InPerson=0, Online=1`; `ScheduleSlotStatus` = `Draft=0, BookingOpen=1, Cancelled=2`; `CreateSlotPage.razor:363-366` (`FlowSegmented`, `LockedIndex`); `:690-691` (`CanChooseFormat`, `IsOnline`); `VenuesPage.razor:134-137` сырой `<input>` | подтверждено |
| C (38) | `StudioSettingsBody.razor` 1270 строк; `:146-149` `Disabled="true"` `Value="@_settings.Name"`; `PeopleSettingsBody.razor:31-40` `.ppl-filter`, `.ppl-filter-key`; `LegacySettingsRoutes.razor:15-27` | подтверждено |
| D (31) | `PractitionerPublicProfilePage.razor:330-337` (`.pub-cta-wrap > .pub-cta > a.pub-cta-key`); `LandingLayout.razor.css:22-29` sticky `88%`; `CookieConsent.razor.css:13` `z-index: 40`; `BookingWidgetPage.razor:9` `@page "/embed/s/{Slug}"`; `StudioClassesPage.razor:166-182` три триггера | подтверждено |
| E (13) | `WaitlistPage.razor:30` (`view=ViewQueue`); `AuditLogPage.razor:495` (`.au-en-at`, `TimeText`); `Admin/_Imports.razor` (`AdminDisciplineGateLayout`, `StudioStaff`) | подтверждено |
| F (36) | `radzen-theme.css:558-560` (токены), `:609` (`--dock-h`), 41 `@font-face`; `og-default.png` существует (35 270 байт); Cormorant/Golos в `src`/`tests` — 0; `FontAttributionGuardTests.cs:27-34` массив `Bundled` (5 семейств) | подтверждено; **опровергнуто:** отчёт F писал «40 вызовов `Dock.Enter` в 33 файлах» — верно 39/35, исправлено в `registry/F-system-offroute.md` |
Сверка sitemap: §2.2. Строки, не перепроверенные главным агентом, помечены в реестрах как «по чтению».
