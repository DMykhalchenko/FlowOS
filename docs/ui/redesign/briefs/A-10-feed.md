# Заготовка ТЗ · A-10 · Лента `/me/feed` и ячейки A-20…A-37 (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/A-feed-calendar-sheets.md` (далее «рег. A»), `../registry/F-system-offroute.md`, HO, CI §4a. Тир T1: P6 меняет структуру плашки и поведение на ключевом пути. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`.

## 1. Назначение
Одна страница-хост `/me/feed` (`Pages/Student/FeedPage.razor:2`, 3446 строк, layout `StudentMeLayout`) показывает 18 ячеек (рег. A §1.2) для Student / Teacher / Host; ракурс own. Входы: ключ дока «Актуальне»; `FacetRoutes.Feed` (`Pages/Home.razor:273–276` — авторизованного с `/` уводит сюда); 20 редиректов `/admin/*` с целями `?group=…&view=…` (рег. E §ключевые находки 1); `/discover`, `/me/bookings`, `/me/history` (рег. A A-03, A-17, A-18); алиасы удалённых ячеек (`Feed/FeedGroupPolicy.cs:103-124`); гейт дисциплин ученика (`Layout/StudentMeLayout.razor:37-49`).

## 2. Данные
Лента — проекция, а не редактор: правка идёт в detail-шторках (бриф A-41). Поля строки (по чтению, рег. A §1.2, §4):
| Поле | Показ | Источник | Где правится после D2/D4 |
|---|---|---|---|
| Название, студия, преподаватель | `FlowCard` (person-focus), текстовый фильтр `FeedFilter.MatchesText` по Title/Studio/Instructor (`FeedPage.razor:1578`) | `IEventFeedItem` и `*FeedItem` | в detail-шторке; не на ленте |
| Время/день | `FlowCard` время справа; day-divider/`fd-period-line` (`FeedPage.razor:1895–1901`) | слот | detail |
| Состояние/цена | `FlowCard` | слот/бронь/платёж | detail |
| Дисциплины ученика (жёсткий фильтр Discover) | не показано; применяется как предикат | `StudentProfile.DisciplinePreferences` (`StudentProfile.cs:19`), `Feed/DefaultActiveFeedStore.cs:471-487`, `Feed/PractitionerDiscoveryFeedSource.cs:61` (пусто → `[]`) | три редактора (PI §2.1); D10 = сохранённый фильтр |
Поля без редактора или в двух местах — как PI §2.1–2.2; здесь новых нет.

## 3. Действия
- Primary: открыть item → detail-шторка (`FlowMasterDetail Sheet`, `FeedPage.razor:1368–1554`). На ячейках с созданием — `AssistRow` «Додати подію» (A-24/A-25).
- Док: «Актуальне · Меню · Календар» (`FlowDock.razor:30-110`); внутри detail — контекст с `Keys` (рег. A §2).
- Тело/плашка: сегмент под-видов (`ftb-views`, `FlowFeedToolbar.razor:51`), сегмент периода и 44px period key (`:55-58`, `FlowFeedToolbar.razor.css:88-94`), «Прочитати все» (`:62-69`, #6257).
- Сохранение: период — **мгновенно, на устройстве, по ячейке** (`wwwroot/js/feed-prefs.js:19`, ключ `flowos-feed-period`, cookie 1 год + localStorage; `All` не хранится; запись `FeedPage.razor:2648-2660`). `view=` и `?q=` — только URL (`replace:true`, `FeedPage.razor:2096`, `:2203–2205`; смена ячейки сбрасывает q/view/item `:2186`).

## 4. Состояния (page-canon §8)
- Loading: placeholder до чтения периода (`_periodReady :1740`, #6600).
- Empty: `period-filtered-empty` (resx `Feed.PeriodFilteredEmpty`) + 15 `fd-empty-action` → `OnPeriodChanged(All)` (`FeedPage.razor:316 … 1310`); пустой Discover при пустых дисциплинах = `[]` (поведение для новичка не проверено, рег. F §3).
- Error/forbidden: `FlowErrorState` (F-06); гейт ключа аккаунта (`MainLayout.razor:393-440`, F-30).
- «Сужение называет себя»: `fd-period-line` с кнопкой «Усе» (`FeedPage.razor:1895–1901`, #6382 C/#6388) — по D11 это и есть «строка + Скинути», уже частично есть.
- P10: «Пауза · продовжимо о …» и метка формата Hybrid в строках A-24/A-25 — в Web статуса `Paused` нет (рег. B §0.1).

## 5. Адаптив
- 390×844: канон + артборды ленты (`docs/ui/pages/me/feed/mockup.html`, + 3 доп.).
- 844×390: канон молчит о кнопке 56px и веере (*не проверено*, рег. A §Геометрия).
- ≥880: `FlowMasterDetail` показывает detail панелью рядом, не шторкой (`FlowMasterDetail.razor:1-30`); позиция «справа над доком» не определена.
- 1440: макета нет (артборды v3.1 только 390×844) — открыто.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P6 | плашка `FlowFeedToolbar` 44px (под-вид · период · «Прочитати все») → плавающая кнопка 56px справа над доком, веер, карточка; категории выводятся из свойств ячейки: «Пошук» всегда, «Вид» если есть под-виды, «Період» если есть ось времени, «Дисципліна» только если элемент её несёт | D11/D11a (DEC-185); D12-B4 (DEC-188) |
| P6 | `view=` → категория «Вид» с одиночным выбором; по умолчанию — первый непустой; строка «сужение называет себя» обязательна | D12-B6, B12 |
| P6 | период — на устройстве, по ячейке (как сейчас); «Скинути» очищает всё, включая `?q=`, и закрывает поле поиска в хедере | D12-B3, B7 |
| P6 | «Прочитати все» — assist-строка в голове списка; бейдж кольца = «непрочитанное», счётчик кнопки = число активных сужений | D12-B5 |
| P5 | «Розклад» — строка-момент, человек текстом в контексте; в ячейках без оси времени справа дата последнего события («12 жовт.») | D12-D1, D3 (DEC-190) |
| P1 | detail-шторки на `FlowMasterDetail Sheet` подпадают под R5 | D12-A1 (DEC-187) |
| P8 | заголовки страницы («Розклад») — `--display`; строки — Golos | D12-H1, H2 (DEC-194) |
| Геометрия | z-слои: контент → кнопка фильтра → док → шторки → баннеры → гейт; при открытом веере PasskeyPrompt/InstallPrompt скрыты | D12-C1…C4 (DEC-189) |

## 7. Конфликты и зависимости
- Канон: `component-canon.md:514` (плашка, #3332/#7218 высота 44px), `:517` («The plate shows ONE axis at a time»), §6a-subview #6267/#6382 — D11 заменяет схему «одна кнопка → категории → карточка» (рег. A §5.2); формулировка требует переписи (R1 открыт).
- Тесты (рег. A §6): `FlowFeedToolbarTests`, `FlowFeedComponentsTests.cs:114–282`, `FeedPageTests.cs:140–545`, `FeedPageClassesFoldTests.cs:86–131`, `FeedHeaderSearchTests.cs:35–261`, `FeedWideOffsetTests.cs:38–61`, `FeedTopOccluderCssGuardTests.cs:17–81`, `FlowSegmentedTouchTargetGuardTests`, `HoverGuardTests` (`:107`), `InkContrastGuardTests.cs:121`, `DockBottomReserveGuardTests`, E2E `FeedBottomFadeGeometryTests.cs:38–56`.
- Sticky-офсеты: `FeedPage.razor.css:15-16,49,121` (`.fgb-dots top:38`, `.ftb top:51`).
- Общие кирпичи (CI §3): FlowRing, FlowMasterDetail, FlowCard, AssistRow, FlowDock.
- Зависит от: бриф P6-filter-fab, A-41 (detail), F-19 (док).

## 8. Новые строки локализации
Кандидаты в `PublicResource.uk/en.resx` (ключи не заданы; бюджет `Detail` ≤ 40 симв.): название кнопки фильтра; названия категорий «Пошук», «Період», «Вид» (под-вид), «Дисципліна»; «Скинути»; «Звужено: …» (строка «сужение называет себя» — сегодня `Feed.PeriodFilteredEmpty`, `Feed.ViewBookings*`, `Feed.ViewMembershipsIssued` без дескриптора).

## 9. Открытые вопросы (после D12)
- **R22** — остаётся ли ключ «Назад» на доке detail-шторки (`component-canon.md:551`); решение A1 говорит «действия на доке».
- **Остаток Q32** — что видит новый ученик в «Досліджуйте» при пустом фильтре (сегодня `[]`, `PractitionerDiscoveryFeedSource.cs:61`).
- **HO Q1** (иерархия документов R1).
Остальные вопросы (Q8–Q20, Q40–Q44) закрыты: статусы — `surfaces-inventory.md` §9.3.

## 10. Что нарисовать (артборды)
**Волна 1** (`mockup-wave-1.md`): M1-1 лента «Розклад», кнопка в покое · M1-2 веер · M1-3 карточка «Період» · M1-4 сужение + «Скинути» · M1-5 то же, тёмная · M1-8 нижняя зона (кнопка + PasskeyPrompt + док) · M1-9 landscape 844×390 · M8-1 «Розклад» строками-моментами.
**Волна 2:** ячейка с под-видами (A-34) и категория «Вид»; ячейка Timeless (A-28) без «Період»; пустое состояние при сужении; ≥880 master-detail + кнопка; ошибка/частичная загрузка; тёмная для остальных.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Аккаунт:** `mock.host` (лента «Розклад» студии, A-25) и `mock.teacher` (A-24).
- **Строки:** ≥12 занятий на текущую неделю в двух залах: открытые, полные с очередью, черновик, скасоване, онлайн, завершённые с присутствием.
- **Состояния:** кнопка в покое (все занятия); сужение «Період = Сьогодні» (подмножество); пусто (период, в котором нет занятий).
- **Не в сиде:** `Hybrid` и пауза — рисуются условно (домена ещё нет, HO шаги 3a/3b).
