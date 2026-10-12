# Список правок канона R2–R36 — «было → станет»

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `task/task-docs-record-d12-decisions-route-map-7287` от `main` @ `f4eb5405d` · Задача #7287, эпик #7286

**Что это.** Перечень правок, которые канон (`docs/ui/page-canon.md`, `docs/ui/component-canon.md`, `docs/product/design-concept.md`, `docs/ui/design-tokens.md`) и связанные документы потребуют после решений владельца 2026-10-12. **Сами правки в этом заходе не вносятся**: канон не редактировался, формулировки в колонке «Станет» — предложения для обсуждения, а не готовый текст канона. Цитаты в колонке «Было» — точные подстроки строк на ветке выше (многоточие стоит вне кавычек; жирные границы `**…**` по краям фрагмента опущены). Нумерация R2–R18 — `profile-v3.1-handoff.md` (HO) и CI §6.1; R19–R36 — `surfaces-inventory.md` §9.4. «Основание» — запись в `docs/domain/decision-log.md` (DEC-175…DEC-199) и ID решения в `decisions-draft-D12.md`.

**R1 (иерархия документов)** остаётся **открытым**: решениями D12 не покрыт (HO, открытые вопросы). Пока он открыт, каждая правка ниже оспорима по критерию «что главнее при конфликте» (`docs/ui/README.md:31`: «When this index and a mockup disagree, canon wins; when canon is silent, the эталон (`docs/product/` TRC-*) wins»; `page-canon.md:6`: «the эталон wins on conflict»; `component-canon.md:6`: «where the эталon is silent, this doc is the rule»).

Статус по строкам: **к правке** — канон меняется; **без правки канона** — расхождение в CI/HO/коде, не в каноне; **нет основания** — решения D12 вопрос не покрыли.

## A. Профиль, хедер, шторки (R2–R9, R16–R18)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R2 | HO-D2 (DEC-176); D12-A3 (DEC-187) | `page-canon.md:116`; код-комментарии `Profile.razor:6-10`, `PersonalInfoSettingsBody.razor:8-10` | «own profile = **editable**; another **in-system** user's = **read-only**»; в коде: «the profile is where a person is SHOWN, settings is where they are EDITED, for every role» (в самом каноне фразы «shown = profile, edited = settings» нет — она в комментариях кода и CI §5 №6) | «Всё, что видят другие, правится на самом профиле в режиме правки (контекстный док «Скасувати · Зберегти», батч). Настройки хранят поведение. Поле правится ровно в одном месте.» (#5602 меняет место, но не принцип «одно место») | к правке |
| R3 | HO-D3 (DEC-177) | `page-canon.md:117`; `component-canon.md:621` | «**Hero:** frosted avatar over a **nebula aura** (uneven discipline-colour clouds), name, role, disciplines, location»; «**Profile hero variant (`Ambient`):** the aura fills its container full-bleed, no core/initial» | «Hero — главное фото галереи на всю ширину; текст и иконки держат AA за счёт тонального скрима (`--paper` градиент); аура — запасной фон без фото; закреплённый кластер — имя + роль» | к правке |
| R4 | HO-D3 (DEC-177); D12-I11 (DEC-198) | `page-canon.md:25` | «**Left:** the **wordmark** only (`FlowWordmark`, themed via `--sumi`) — no role label» | «Вордмарк · бейдж роли … поиск · аватар на диске (тап → профиль). Страница может объявить прозрачный хедер (`:has()`); при открытой шторке или правке он сплошной» | к правке |
| R5 | D12-A1 (DEC-187) | `component-canon.md:433,435,557` | «## 4d. Sheet close contract (#6831, owner request + rulings 2026-10-02)»; «**Every sheet closes by the same two means, and neither is a button: swipe-down on a phone, a tap on the surface outside the sheet (the scrim) everywhere.**»; «**A detail sheet MUST NOT open another sheet (#2494).**» | Контракт 4d распространяется на **все** нижние поверхности: `FlowSheet`, detail-шторки `FlowMasterDetail Sheet`, `LauncherSheet`, email-шторку входа; ручка, заголовок в теле, действия на доке. Embed — явное исключение (A4) | к правке |
| R6 | HO R6 (принят) | `component-canon.md:18,20` | «Translucent/raised surfaces use **frosted glass** (translucency + `backdrop-filter: blur`), not shadow»; «**no fills.** A solid `--take` fill подложка is not used on controls» | Описать примитив «круглая кнопка раздела»: frosted glass без fill, 48px (≥44 касание), подпись — frosted-плашка, бейдж-число; в правке — пунктир и метка-карандаш | к правке |
| R7 | HO-D7 (DEC-181); D12-E1 (DEC-191) | `component-canon.md:294,295` | «**First PUBLIC instance — `ConversionForm` (#2635).**»; «**Second public instance — persistent single-action sticky CTA (`/p/{slug}`, #5452).**» | «Третий публичный экземпляр §4a и общий примитив foot action (≤ 2 ключа: действие + подписка, hairline между; отсутствует целиком без действия) вместо `.pub-cta`, `.cf-dock`, `.fb-dock`; `AuthDock` — отдельный примитив воронки вне P4» | к правке |
| R8 | HO-D2; D12-A3 (DEC-187) | `page-canon.md:154,157` | «**Rule 4 — one inline commit per row; grouped atomic fields share it; never a second «Зберегти».**»; «Outside the gate there is no Save button — only the row's own commit.» | «Правило 4 относится к `/settings`. Профиль в режиме правки — §4a: батч-коммит и док «Скасувати · Зберегти» (P3 — только профиль). Формы на `FlowCreatePanel`: создание «Скасувати · Створити», правка «Скасувати · Зберегти»» | к правке |
| R9 | HO-D4 (DEC-178) | `page-canon.md:125,159` | «Settings groups are a **RING** — the same law as the feed ring»; «**Rule 5 — on wide (≥880px) the ring is suppressed; the master list is the only navigation.**» | «На любой ширине навигация настроек — список групп (master) → тело; кольцо отменено, в том числе на narrow» | к правке |
| R16 | HO R16 (принят); D12-I11 (DEC-198) | `page-canon.md:26,118`; `components/Profile/spec.md:10,25,41,46` | ««Профіль» moved to the header account menu» (`:26`); «`Фото`/`Основне`/`Дисципліни` remain unbuilt» (`:118`) | Привести к факту: профиль открывается тапом по аватару в хедере (I11), плитка «Профіль» в лаунчере — дубль; убрать описание неосуществлённых категорий барабана | к правке |
| R17 | HO-D8 (DEC-182); D12-F1 (DEC-196) | `docs/domain/invariants.md`, спеки студии и расписания; в каноне UI формулировки нет | — (поля «укриття», «живлення» и статус `Paused` в каноне и в коде отсутствуют; `ScheduleSlotStatus` = Draft / BookingOpen / Cancelled) | «Свойства простора: укриття (в будівлі / поруч + хв пішки) и живлення (генератор, резервний інтернет) — правятся на профиле студии; пауза занятия — вручную, «Пауза · продовжимо о …», без причины» | к правке |
| R18 | HO R18 (принят); D12-A3 (DEC-187) | `component-canon.md` §4a (контекст дока), §4d | — (правила «один контекст дока на цепь» в каноне нет) | «В режиме правки профиля док держит «Скасувати · Зберегти»; шторки раздела входят в док повторно не должны, их правки копятся в батч; вне правки шторка входит «Назад» (фильтр в шторке раздела профиля исключён D11b)» | к правке |

## B. Строки, линии, фильтр (R10–R13, R19–R21)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R10 | D12-D1 (DEC-190, DEC-197); D12-D3 | `component-canon.md:498,506` | «**Person-focus row law (layout Smith 2026-07-09).**»; «**Light interactive sibling — `CalendarDayRow` (calendar day-panel, #6495).**» | «Строка-момент (время слева · название · состояние справа) — везде, где время является ключом: «Календар» (день и неделя), «Розклад», `/s/{slug}/classes`; человек — текст в контексте, без аватара. В ячейках без оси времени person-focus остаётся, справа — дата последнего события («12 жовт.»)» | к правке |
| R11 | HO R11 (принят «как в каноне») | `component-canon.md:499` | «each row is now one quiet even `--line-1` hairline» | Без изменений: ровная `--line-1`, тон не зависит от позиции (#5941 остаётся); группы — day-divider | без правки канона |
| R12 | HO-D10, D11/D11a/D11b (DEC-184, DEC-185); D12-B (DEC-188) | `component-canon.md:514,517` | «present in EVERY cell and every state once an actor is resolved, at ONE fixed height» (`:514`); «**The plate shows ONE axis at a time.**» (`:517`) | «Фильтр — одна плавающая кнопка → веер категорий → карточка выбора; поглощает период, под-виды, бар каталога, панель classes, сегменты списков, `?q=`. Плашка перестаёт быть носителем фильтра. Режимы Місяць/Тиждень/Список — вид, не сужение» | к правке |
| R13 | HO-D10; D12-G5 (DEC-193) | `page-canon.md:108` | «Disciplines are the activation gate.» | «Дисциплины ученика — сохранённое состояние фильтра аккаунта; гейт ученика снят (#6959); пустой фильтр называет себя. Гейты Teacher/Host остаются» | к правке |
| R19 | HO-D11 (DEC-185) | `component-canon.md:515-523` (§6a-subview) | «a sub-view is a FILTER on the plate, never a sibling cell» (§6a-subview, #6263 Principle B); «Why not both axes inline: a second segmented beside the period needs 456px at the segment floor against 314px available with «Прочитати все» present.» | Под-вид становится категорией «Вид» (одиночный выбор) в фильтре; формулировка «на плашке» и аргумент «456 против 314» снимаются | к правке |
| R20 | HO-D11 (DEC-185) | `component-canon.md:514`; `FlowFeedToolbar.razor.css:16`; `FeedPage.razor.css:15-16,49,121` | «present in EVERY cell and every state once an actor is resolved, at ONE fixed height» (#3332, Smith 2026-07-28); в коде `height: 44px` (#7218, было 48) | Инвариант высоты плашки и sticky-офсеты пересматриваются вместе с плашкой; судьба `FeedTopOccluderCssGuardTests`, `FeedWideOffsetTests` — по результату макета | к правке (по итогам макета) |
| R21 | HO-D11 (DEC-185); D12-B | `profile-v3.1-handoff.md` («Состояния дока», «Строки, фильтр, настройки») | «Назад (· Фільтр в Розкладі)»; «В профиле фильтр — ключ дока «Фільтр» внутри шторки Розклад.» | Строки сняты (D11b) | **выполнено** в HO (часть 1.2) |

## C. Нижняя зона, шторки подтверждения, публичные (R22–R23, R27–R30)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R22 | D12-A1 (DEC-187) | `component-canon.md:551` | «**The exit key is «Назад» with the `back-arrow` glyph, never «Закрити»/`close`, and it is present in every state**» | Detail-шторки подпадают под контракт 4d (ручка, свайп, скрим). **Остаётся ли ключ «Назад» на доке detail-шторки — решением не названо** (A1: «действия на доке») | нет основания (ключ «Назад») |
| R23 | D12-A2 (DEC-187) | артборд `FilterRail`; `component-canon.md:435` | «neither is a button: swipe-down on a phone, a tap on the surface outside the sheet (the scrim) everywhere» | «Карточка выбора фильтра — `FlowSheet` без «назад» в шапке; свайп вниз возвращает к вееру, «×» на кнопке закрывает всё» | к правке |
| R27 | D12-E1/E2 (DEC-191) | `component-canon.md:259,295` | «**A solo action that must also stay PERSISTENT while the surface scrolls beneath it** … takes §4a's already-ratified **standalone foot-action dock**» | Один примитив foot action ≤ 2 ключей; колокольчик гостя → вход с намерением «підписатися»; на `/s` без занятий ключа нет; карта и звонок → «Про простір» | к правке |
| R29 | D12-C1/C3 (DEC-189) | `CookieConsent.razor.css:13` (код-комментарий) | «z-index: 40; /* above the dock (30) — a first-visit consent choice precedes navigation */» | «Таблица z-слоёв (снизу вверх): контент → кнопка фильтра → док → шторки → баннеры cookie/install/passkey → гейт»; при открытом веере passkey/install скрыты; не больше одного плавающего элемента сверх дока | к правке |
| R30 | D12-C2/C4 (DEC-189) | `page-canon.md:26` | «**Nav-dock** = bottom floating island, **exactly three buttons: Актуальне · Меню · Календар**» | Опора кнопки фильтра: в `MainLayout` — `--dock-h` + отступ; в `LandingLayout` — safe-area + высота foot action; ≥880 — правый нижний угол окна контента; landscape — веер влево | к правке |

## D. Типографика, письма, OG (R14, R25–R26)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R14 | HO-D1 (DEC-175); D12-H1 (DEC-194, DEC-199) | `design-concept.md:149-151,283`; `design-tokens.md:135-137` | «--serif: 'Zen Old Mincho', Georgia, serif;               /* names, headings, brand */»; «- **Cormorant/decorative serifs** — replaced by Mincho (structural, calligraphic)»; «\| `--serif` \| `'Zen Old Mincho', Georgia, serif` \| Display text, headings \|» | Вводится `--display` (Cormorant Garamond); `--serif` выводится из обращения; `--sans` → Golos Text; запись «Cormorant … replaced by Mincho» снимается | к правке |
| R25 | D12-H2 (DEC-194) | `design-concept.md` («Usage»); `design-tokens.md:136` | «**Mincho serif** for practitioner names, page titles, section labels, the wordmark.» | `--display`: имена и названия сущностей в hero, заголовки шторок **и заголовки страниц** («Розклад», «Нове заняття», 404); day-divider и строки — Golos | к правке |
| R26 | D12-H3 (DEC-194); D12-E4 (DEC-191) | `components/EmailLetter/spec.md:406,467` | «`--sans` and `--serif` are named first and **will not load**.»; «\| Web fonts assumed \| **System stack, no `@font-face`** \| § *Type*. \|» | Письма: имена в стеке меняются без подгрузки (фактически Georgia); `og-default.png` перерисовывается отдельной задачей под HO-D1 (OG страниц — из главного фото, кроп 1.91:1) | к правке |

## E. Домен и словарь (R15, R31, R34)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R15 | HO-D9 (DEC-183); D12-F1 (DEC-196) | `docs/domain/invariants.md:368,382`; `decision-log.md:8309` (DEC-163 п.1) | «an `Online` slot has a `MeetingLink`; an `InPerson` slot has none.» (INV-SCH-008); «an `Online` slot has no `HallId`, no typed address and no GPS point; the link is the venue.» (INV-SCH-010); «Hybrid classes are out of scope.» | `ClassFormat.Hybrid = 2`; «ссылка обязательна ⇔ Online или Hybrid»; INV-SCH-008/009/010 переформулируются в доменном слайсе; вместимость Hybrid — по местам зала | к правке |
| R31 | D12-F1 (DEC-196) | то же | то же | Совпадает с R15; отдельная запись нужна только в `decision-log.md` (DEC-196) | дубль R15 |
| R34 | D12-F3 (DEC-192) | `component-canon.md` (подписи форм), `docs/ui/copy-audit-2026-10.md` | словарь расходится: «Формат» = `ClassFormat` и `SessionFormat` (`SessionFormat.cs:11-15`; метка в `CalendarSessionProposal.razor:49-53`) | «Формат» = Офлайн / Онлайн / Онлайн + офлайн; «Тип» = Заняття / Серія / Майстер-клас / Індивідуальне; «Створити заняття», «Нове заняття»; окно отмены «Скасування — не пізніше ніж за, год»; «Подія» как термин уходит | к правке |

## F. Маршруты, спеки, подтверждения, прочее (R24, R28, R32–R33, R35–R36)

| № | Основание | Где | Было | Станет (для обсуждения) | Статус |
|---|---|---|---|---|---|
| R24 | D12-D1 (DEC-197) | `component-canon.md:506`; `components/CalendarDayRow/spec.md`; `components/FlowCalendar/spec.md:48` | «**Light interactive sibling — `CalendarDayRow` (calendar day-panel, #6495).**… 36px avatar» | День месяца — строка-момент без аватара; #6495 отменён в части «photo + teacher name primary» | к правке |
| R28 | D12-G5 (DEC-193); HO-D10 | `page-canon.md:108`; `pages/settings/spec.md:26,326` | «Disciplines are the activation gate.» (для всех facet) | Гейты имени и дисциплин приземляют в `/profile?edit=<раздел>`; гейт ученика снят (R13) | к правке |
| R32 | — | `component-canon.md:558` (канон верен); CI §4a.1 | «pick a date → that date's events as feed rows + a «Додати подію» assist row, with the date pre-set (`?date=`).» — речь о форме создания | В каноне ошибки нет: `?date=` — параметр формы создания, а не ось календаря. Править нужно CI §4a.1 | **без правки канона** |
| R33 | — | CI §4a.1 | под-виды ячеек не совпадают с `FeedGroupPolicy.cs:294–295,385–418` («Клієнти»: Активні · Усі; «Бронювання»: Записи · Черга; «Простори»: Оренда приміщень · Запити; «Абонементи» без под-вида) | Обновить CI §4a.1 по коду | **без правки канона** |
| R35 | — | `page-canon.md:154,157`; `SpaceBookingSettingsBody.razor:88-93` | «Outside the gate there is no Save button — only the row's own commit.» | Решениями D12 не покрыто: единственное ручное «Зберегти» (пробное) — исключение или перенос в «Абонементи (пробное)» (HO:133) | нет основания |
| R36 | HO R16 (класс) | рег. C §1b, D §4.1, F §0 | `D/pages/admin/*` retired-спеки, `SettingsStubBody` без ссылок, спеки `RolesSettingsBody`/`SettingsCategoryDrum` без razor, комментарии `SignInPage.razor:4-6`, `ForgotPasswordPage.razor.css:57`, `ResetPasswordPage.razor.css:44`, англ. хардкод `Routes.razor:9-26` | Чистка при любом варианте (отдельный шаг) | нет основания (чистка) |

## G. Что следует из пакета I (маршруты) для канона и sitemap

| Что | Основание | Где | Было | Станет |
|---|---|---|---|---|
| Ролевые префиксы в новых маршрутах | D12-I1 (DEC-186) | `docs/ui/sitemap.md`, `page-canon.md`, `FacetRoutes` | `FacetRoutes.Profile`: `AppFacet.Teacher or AppFacet.Host => "/practitioner/profile"`, `_ => "/me/profile"` (`FacetRoutes.cs:20-23`) | `/profile`; остальные — `route-map.md` §2 |
| Таблица редиректов | D12-I9 (DEC-186) | `FoldedRoutes.All` (E2E), `FoldedRouteDeclarationGuardTests`, `SitemapDocCoverageGuardTests` | redirect-only `/admin/*` страницы должны совпадать с E2E-картой | единая таблица: guard'ы читают таблицу, а не файлы страниц (`route-map.md` §6, §7) |
| Пять мест назначения | D12-I (итог) | `page-canon.md:26` | «**exactly three buttons: Актуальне · Меню · Календар**» | Док не меняется; «Профіль» — тап по аватару (I11), «Налаштування» и «Сповіщення» — как сейчас |

## D. Правки D13 (R37–R52, перенос #7304)

База — `decisions-D13-canvas-wave1.md` и DEC-200…207. Блоки D13 внесены в каноны и спеки как пометки поверх прежнего текста (тело старых абзацев не переписано; прежние решения не удалены).

| № | Основание | Где | Было | Станет | Статус |
|---|---|---|---|---|---|
| R37 | D13-N1, N2 (DEC-203) | `page-canon.md:26`; `FlowDock/spec.md:25` | «exactly three buttons: Актуальне · Меню · Календар» (#6944) | Актуальне · Календар · Меню · Профіль (четыре ключа; дополняет #6944); старт — Актуальне; с 768 рейка снизу вверх Меню · Календар · Актуальне · Профіль | внесено блоком D13 (#7304) |
| R38 | D13-N3, N5 (DEC-203) | `page-canon.md:25`; `FlowRoleBadge/spec.md`; `FlowAccountMenu/spec.md` | «`[search][bell][role badge][account]`» (#7053) | В шапке только wordmark и «Вхідні»; бейдж роли и аватар убраны; роль — категория фильтра; меню аккаунта = экран «Профіль» | внесено блоком D13 (#7304) |
| R39 | D13-N2 (DEC-203) | `page-canon.md:50` | «Home landing = «Актуальне» (#6368)» | Остаётся Актуальне; добавляется блок «Потребує дії» сверху (одна строка — одно действие, пилюля справа); источник — открытые ActionItem в Notifications, порядок по сроку, счётчика на ключе нет (D14-H7…H10) | внесено блоком D13 (#7304) |
| R40 | D13-N8, N9, A4 (DEC-203, DEC-207) | `pages/workspace/spec.md`; `LauncherSheet` | Меню — шторка-лаунчер с плитками | Меню — экран (с 768 панель от низа рейки): Моє (Навчання · Обране) · Мої простори · Викладання · Інше; строки активации живут в Меню до создания; пространство — место | внесено блоком D13 (#7304) |
| R41 | D13-F3 (DEC-200) | `component-canon.md` §6a; `FlowHeaderSearch/spec.md`; DEC-184 п.2 | «Search keeps its header field and is also a category» | Поиск — только категория «Пошук»; в шапке приложения поля нет; на `/p` — глобальный поиск (DEC-206) | внесено блоком D13 (#7304) |
| R42 | D13-L6 (DEC-202) | `component-canon.md` §3a (#6670) | «Named exception — the filled public primary» | Исключение снято; главное действие — тонированное стекло, сплошной заливки нет нигде | внесено блоком D13 (#7304) |
| R43 | D13-L1 (DEC-202) | DEC-189 п.1; `component-canon.md` §4d | «content → filter button → dock → sheets» | Док над шторкой (z29/30 над z27/28, как в коде) | внесено блоком D13 (#7304) |
| R44 | D13-L4 (DEC-202) | `component-canon.md` §0 закон 2 | «No `box-shadow` for depth» | Закон 2 — для зон потока; слой поверх контента — стекло с мягкой тенью | внесено блоком D13 (#7304) |
| R45 | D13-A1 (DEC-207) | `component-canon.md` §4d (640); `page-canon.md:159` (880) | «centred dialog from 640px»; «wide (≥880px)» | Одна шкала 600 / 768 / 1024: диалог 640 → 600; настройки 880 → 768 | внесено блоком D13 (#7304) |
| R46 | D13-A6, A9 (DEC-207) | `pages/calendar/spec.md`; DEC-188 B1, B12 | «Month / Week / List»; «default = first non-empty» | С 768 Список · Тиждень · Місяць, по умолчанию Тиждень; на телефоне Тиждень · Місяць; B12 → «Тиждень, прокрутка к сегодня» | внесено блоком D13 (#7304) |
| R47 | D13-W1–W4 (DEC-204) | `component-canon.md` §4a-event; DEC-187 A3; DEC-186 I4 | «create «Скасувати · Створити», edit «Скасувати · Зберегти»; one form» | Визард из 5 шагов, «Чернетка» на каждом шаге; правка — тот же визард с обзора | внесено блоком D13 (#7304) |
| R48 | D13-W5 (DEC-204) | `component-canon.md` §2; DEC-195 п.2; DEC-172 п.1 | «Організатор — `OptionPicker`» | Три типа контролов: подчёркнутый сегмент · строка-выбор · переключатель; «Організатор» — сегмент; пилюли только в карточках фильтра | внесено блоком D13 (#7304) |
| R49 | D13-R1–R7 (DEC-201) | `component-canon.md` §6, §6d; DEC-197 | «moment row: time · title · state» | Одна линия с преподавателем и значком формата; одно состояние; до двух знаков; алерт отдельной строкой | внесено блоком D13 (#7304) |
| R50 | D13-P1–P6, A8 (DEC-206) | `page-canon.md` §8a; `briefs/D-01-public-showcase.md` | «`/p`: foot action, aura / photo» | Герой на весь экран, прозрачная шапка, круглые кнопки разделов, вход шторкой по действию | внесено блоком D13 (#7304) |
| R51 | D13-S1, N6 (DEC-205, DEC-203) | `pages/settings/spec.md` | «Вигляд» в настройках; подзаголовок экрана | Тема и язык в «Профіль»; экран без подзаголовка | внесено блоком D13 (#7304) |
| R52 | D13-F4, F6 (DEC-200) | `component-canon.md` §6a; feed-query «Відкриті» | «Відкриті» — вид без определения предиката | «Відкриті» = не draft и (не done или есть алерт) — меняется запрос ленты | внесено блоком D13 (#7304) |

## E. Правки D14 (хвост) и D15 (R53–R63, перенос #7324)

База — `decisions-D14-canvas-wave2.md`, `decisions-D15-canvas-wave3.md` и DEC-208…217. Блоки внесены в каноны и спеки как пометки; прежние решения не удалены (DEC-188 B9 и DEC-193 G3 помечены superseded в части списка клиентов). H7–H10 перенесены в #7304 (DEC-203 п. 11–15), H11 — п. 16.

| № | Основание | Где | Было | Станет | Статус |
|---|---|---|---|---|---|
| R53 | D14-G1…G4 (DEC-208) | `component-canon.md` §6 | строка списка действий не описана отдельно | одна строка — одно действие, тонированная пилюля справа, подробности в шторке | внесено блоком D14/D15 (#7324) |
| R54 | D14-H1…H6, H11 (DEC-209, DEC-203) | `page-canon.md` §5 | «Потребує дії» — блок без правил видимости | структура Актуальне; роль — подпись; пустое состояние; «Відмітити» видно после конца занятия (`VisibleFrom`) | внесено блоком D14/D15 (#7324) |
| R55 | D14-I1…I4 (DEC-210) | `pages/me/notifications/spec.md` | Вхідні — список уведомлений | история по дням, действие только пока актуально, непрочитанное — точка | внесено блоком D14/D15 (#7324) |
| R56 | D14-T1…T5 (DEC-211) | `pages/admin/attendance/spec.md` | отметка — по списку в шторке слота | шторка «Хто прийшов»: переключатель, «Прийняти», walk-in с записью, «Усі прийшли» | внесено блоком D14/D15 (#7324) |
| R57 | D14-P1…P3 (DEC-212) | `PaymentDetail/spec.md`; `component-canon.md` §4d | оплата — деталь платежа | короткая шторка: срок, список способов, «Оплатити 450 ₴» в ключе | внесено блоком D14/D15 (#7324) |
| R58 | D14-S1…S3 (DEC-213) | `component-canon.md` §4d | короткие подтверждения не описаны | одно решение или один ввод — короткая шторка; «Взяти місце», «Відповідь» | внесено блоком D14/D15 (#7324) |
| R59 | D15-W1…W7 (DEC-214) | `component-canon.md` §6 | свайпы отложены (D13 §10) | только влево, ≤ 2 ключа, плитки tint, один открытый ряд, наборы ключей по ролям | внесено блоком D14/D15 (#7324) |
| R60 | D15-S1…S5 (DEC-215, DEC-203, DEC-207) | `page-canon.md` §5; DEC-203 п. 6; DEC-207 п. 4 | «Розклад · Оплати · Абонементи» | «Оплати · Розклад · Абонементи», по умолчанию Розклад; итог — графика; «Потребує дії» пространства | внесено блоком D14/D15 (#7324) |
| R61 | D15-S6…S8 (DEC-216, DEC-188 B9, DEC-193 G3) | `page-canon.md` §5; `pages/admin/crm/spec.md` | рабочий список «Люди / Контакти» | «Учні» и «Магазин» — разделы пространства вне вкладок; Учні заменяет список клиентов; доступы — в «Доступи» | внесено блоком D14/D15 (#7324) |
| R62 | D15-S9 (DEC-216) | `page-canon.md` §5 | «Досягнення» — ячейка ленты | личный экран: Меню → Моє → Досягнення, серия недель + сетка значков | внесено блоком D14/D15 (#7324) |
| R63 | D15-T1…T2 (DEC-217) | `component-canon.md` §9 | один тонированный токен (`--take-glass` ≈40 %) | два: `--take-glass` (основное действие) и `--tint`/`--tintBd` (пилюли и ключи), светлая/тёмная | внесено блоком D14/D15 (#7324) |

## F. Правки D16 (R64–R71, перенос #7325)

База — `decisions-D16-premises-hoteling.md` v2.1 и DEC-220…229. Прежние решения не удалены: DEC-094 дополнен, DEC-163 помечен superseded в части онлайн-гейта.

| № | Основание | Где | Было | Станет | Статус |
|---|---|---|---|---|---|
| R64 | D16-M1…M5 (DEC-220) | `page-canon.md` §5 | хост = студия; онлайн неявно | хост — владелец помещения; режим помещения; онлайн — формат; выездное — без пространства; формат по контексту | внесено блоком D16 (#7325) |
| R65 | D16-M6, M7 (DEC-221) | `decision-log.md` DEC-094 | аренда — фиксированная ставка (r5), платформа не проводит деньги (r6) | дополнено: монетизация — квоты тарифа, без процента; 1 зал без подписки, Pro без лимита; числа в конфигурации | внесено блоком D16 (#7325) |
| R66 | D16-M8 (DEC-222) | `decision-log.md` DEC-163 п. 5–6 | онлайн — только владельцу с Pro | онлайн по квоте: 4 занятия в месяц без Pro; серия — по каждому месяцу окна | внесено блоком D16 (#7325) |
| R67 | D16-E1…E5 (DEC-223) | `page-canon.md` §5; DEC-203 п. 8 | «Відкрити студію»; вход через Google/телефон равноправно | «Додати своє приміщення»; телефон — главная дверь; «З чого почнемо?»; «Стати викладачем» — шторка | внесено блоком D16 (#7325) |
| R68 | D16-S1…S6 (DEC-224) | `component-canon.md` §4a-event; `page-canon.md` §5b | создание помещения — форма настроек | визард из 5 шагов, все условия при создании; «Правила оренди» — только правка | внесено блоком D16 (#7325) |
| R69 | D16-R1…R6 (DEC-225) | `pages/workspace/spec.md` | три вкладки пространства | внутри «Розклад» — «Заняття · Зали»; «Запити на оренду»; «Знайти зал»; шторка «Забронювати» | внесено блоком D16 (#7325) |
| R70 | D16-W1…W3 (DEC-226) | `component-canon.md` §4a-event | одна дисциплина; место — зал | части практики; «У просторі · Інше місце»; «Розрахунок із простором» | внесено блоком D16 (#7325) |
| R71 | D16-A1…A2 (DEC-227) | `component-canon.md` §4d/§6 | условия и тревога не показываются | значки условий и «Поруч» в шторке; баннер тревоги; состояние занятия «тривога» | внесено блоком D16 (#7325) |
| R72 | D17-K1…K5 (DEC-230) | `component-canon.md` §4d/§4e | четыре формы шторок D14 с eyebrow | одно правило: название + «кто/где», строка времени, строки фактов, цвет значения вместо eyebrow | внесено блоком §4e |
| R73 | D17-L1, L2 (DEC-230) | `page-canon.md` §5; DEC-209 п. 5 | в ленте ученика знаки ₴ / А | знаков нет; исключение — текст справа; кружок типа в «Потребує дії» остаётся | внесено блоком D17 |
| R74 | D17-Q1…Q5 (DEC-231) | `decision-log.md` DEC-221/222 | 4 онлайн-занятия в месяц без Pro | 1 в неделю, гибрид считается, серия — по неделям, граница — пояс владельца | внесено строками Superseded |
| R75 | D17-O1…O4, O6 (DEC-232) | `decision-log.md` DEC-163; `page-canon.md` §5 | ссылка введена, платформа не показывается; «Приєднатися» — только в карточке занятия | платформа распознаётся; действие в «Потребує дії» с −15 хв; экран хоста «Іде зараз · онлайн» | внесено блоком D17 |
| R76 | D17-O5, O7, O8 (DEC-233) | `decision-log.md` DEC-163 п. 9 | открытие ссылки не создаёт отметку | вход через FlowOS = самозаверение; в гибриде формат — при записи | внесено строкой Superseded |
| R77 | D17-O4 (DEC-234) | Профіль → Сповіщення | порога отсчёта нет | личная настройка «Показувати відлік за» | внесено в DEC-234 |
| R78 | D18-H1 (DEC-235) | `decision-log.md` DEC-225 п. 3, DEC-228 п. 5 | действие создаётся по запросу, закрытие не определено | закрывается подтверждением, отказом или отменой; на расчёт действие не создаётся | внесено строкой Refined |
| R79 | D18-H3, C5 (DEC-235) | `decision-log.md` DEC-228 п. 3 | занятость — слоты и проекция грантов | «День зала» дополняет Pending-запросом и суммой; композиция в Web, публично Pending не виден | внесено строкой Refined |
| R80 | D18-H4, H5, H6, C7 (DEC-235) | `decision-log.md` DEC-215 | вкладка «Оплати»: платежи учеников | переключатель «Від учнів · Оренда», «Отримано» только у хоста, строки истории | внесено строкой Refined |
| R81 | D18-C1, C3, LC, EV (DEC-237) | `decision-log.md` DEC-228 п. 4 | расчёт при `ScheduleCreated`, правило на `ClassCancelled` | расчёт на окно при `HallRentalConfirmed`, правило на `HallRentalCancelled`, `LateCancelledAt`, «вечір з» | внесено строкой Superseded in part |
| R82 | D18-T1…T7, C2, C6 (DEC-236) | `invariants.md` INV-SCH-011 | формат фиксируется при создании | узкое исключение `MoveOnline`; повод отмены «перенесено онлайн»; TenantId не меняется | внесено заметкой в INV-SCH-011 |
| R83 | D20-T1…T9 (DEC-245) | `page-canon.md` §5 «Closing form»; `pages/me/close` | страница `/me/close` с формой присутствия и доверия | шторка «Як пройшло?» из «Потребує дії», один вопрос за раз | внесено блоком D20 и баннером спеки |
| R84 | D20-T2, T5 (DEC-245) | `pages/me/feed/spec.md`, `FlowFeedItem/spec.md`, `ActOccurrence.cs` | окно рефлексии «24h» | 48 ч от `ExpectedEndAt`; маршрут двери `/me/close` | исправлено в спеках и комментариях |
| R85 | D20-T10 (DEC-245) | `ClassLifecycleSweeper` | у занятия без студии нет occurrence | occurrence открывается, `hostSubject` = преподаватель | задача P1 |
| R86 | D20-L1…L4 (DEC-246) | `PathStep.ClassTypeId` | висячий `ClassTypeId` | `PathForm`, привязка шага к дисциплине или серии, авто-«Зараховано» | внесено в DEC-246 |
| R87 | D20-A1, A2 (DEC-247) | `decision-log.md` DEC-154 п. 8; DEC-217 п. 4 | «Досягнення» рядом с Enrollments / отдельный экран | «Навчання»; рейтинга нет, leaderboard удаляется | внесено строками Superseded / Refined |
| R88 | D20-R1…R8 (DEC-248) | `decision-log.md` DEC-154 п. 6 | фиксированные правила наград | правила владельца «за що → що», `RewardOwner` | внесено строкой Superseded in part |

## Сводка по статусам

- **К правке — 27:** R2, R3, R4, R5, R6, R7, R8, R9, R10, R12, R13, R14, R15, R16, R17, R18, R19, R20 (по итогам макета), R23, R24, R25, R26, R27, R28, R29, R30, R34.
- **Без правки канона — 3:** R11, R32, R33.
- **Выполнено в HO — 1:** R21.
- **Дубль — 1:** R31 (= R15).
- **Нет основания в решениях D12 — 3:** R22 (ключ «Назад» в detail-шторке), R35 (ручное «Зберегти» пробного), R36 (чистка устаревшего).

Итого 35 пунктов (R2–R36).

**D13 (#7304):** добавлены R37–R52 (16 пунктов), все внесены блоками D13 в каноны и спеки. Итого R2–R52.

**D14/D15 (#7324):** добавлены R53–R63 (11 пунктов), внесены блоками в каноны и спеки. Итого R2–R63.

**D16 (#7325):** добавлены R64–R71 (8 пунктов). Итого R2–R71.

**D17 (#7365):** добавлены R72–R77 (6 пунктов). Итого R2–R77.

**D18 (#7382):** добавлены R78–R82 (5 пунктов). Итого R2–R82.

**D20 (#7390):** добавлены R83–R88 (6 пунктов). Итого R2–R88.
