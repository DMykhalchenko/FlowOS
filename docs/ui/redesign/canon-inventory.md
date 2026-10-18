# Инвентаризация канона UI и проверка решений v3 на конфликты

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Предыдущий отчёт: [`profile-inventory.md`](profile-inventory.md). Здесь он не пересказывается; на него ссылаются по номерам (§6 №N).

**Что это.** Чтение репозитория без изменений кода и канона. Каждое утверждение — `файл:строка`. Где правило канона и код
расходятся, указаны оба. Решения v3 здесь **оцениваются**, а не принимаются.

**Как читать ссылки.** Пути от корня репозитория. Голые имена: `page-canon.md`, `component-canon.md` → `docs/ui/`;
`Profile.razor`, `FlowDock.razor` и пр. → `src/Web/FlowOS.Web/Components/Shared/`; `MainLayout.razor` → `…/Components/Layout/`;
`FeedPage.razor` → `…/Components/Pages/Student/`; `FeedGroupPolicy.cs`, `FeedWindowPolicy.cs`, `FeedFilter.cs` → `src/Web/FlowOS.Web/Feed/`;
`radzen-theme.css` → `src/Web/FlowOS.Web/wwwroot/css/`. Тесты — `tests/…`.

**Чего я не проверял.** E2E-набор `RequiresE2E` не запускался (он не входит ни в один гейт — `AGENTS.md`, «Testing and Quality»).
Архитектурные и компонентные тесты **не запускались**: что именно упадёт, выведено чтением кода теста и кода под тестом, а не прогоном.
Помечено «(чтение)» там, где это важно.

---

## Открытые вопросы (статус на 2026-10-12)

| № | Вопрос | Статус |
|---|---|---|
| 1 | №11: «тревог нет» — какие именно | **закрыт**: воздушные тревоги, их закрывают специализированные приложения; в FlowOS не добавляются |
| 2 | №2: «карточка над доком» — перекрывает док или нет | **решается на макетах** |
| 3 | Порядок иерархии канон/эталон (R1) и шрифты (R14) | **решается на макетах** (шрифты); иерархия — не названа отдельно, остаётся открытой |

## Сводка по решениям v3 (подробно — §5)

| № | Решение | Вердикт |
|---|---|---|
| 1 | Фото на весь экран, прозрачный хедер → сплошной при открытой карточке | **конфликтует** (§5a hero, §7 аватар/аура, sticky-hero, хедер — строка сетки, а не оверлей) — нужны изменения канона и `MainLayout` |
| 2 | Круглые кнопки справа + карточка над доком с шапкой («назад» · заголовок · действие) | **частично совместимо**: карточка = `FlowSheet`/§6b; **конфликт** — шапка с «назад» и действием (§4d, §6b: назад и действия живут на доке) |
| 3 | Публичный профиль: разделы витрины + «Записатися» и колокольчик внизу | **совместимо с оговоркой**: это третий публичный экземпляр §4a standalone-foot-action; нужна запись в каноне |
| 4 | Свой профиль: разделы справа + «Редагувати» → режим правки на месте, док «Скасувати · Зберегти» | **совместимо с §4a** (контекстный док), **конфликт** с #2823/#5602/§5a «правка только в настройках» и с instant-apply строками |
| 5 | Один компонент для ученика / преподавателя / студии; хост видит студию; «Інші ваші профілі» | **частично совместимо** (§5a «один компонент»); конфликт — состав данных (3 агрегата) и «одно лицо» для студии |
| 6 | Всё публичное правится в профиле; настройки — поведение; без кольца сверху; разделы по ролям | **конфликтует** с §5a/§5b и #5602; внутренне противоречиво (абонементы публичны, но остаются в настройках) |
| 7 | Строка: время слева крупно · название антиквой + контекст · состояние справа; толстая линия между группами | **конфликтует** с законом person-focus строки (§6) и #5941/§0.2; частично совместимо с day-divider (#2481/#6862) |
| 8 | Фильтр: круглая кнопка → веер → карточка; поиск как категория; дисциплины ученика = состояние фильтра, заменяет гейт | **частично совместимо**: гейт-замена уже в бэклоге (#6959); **конфликт** — поиск как категория (#6172 ратифицирован иначе), веер (нет в каноне) |
| 9 | Подписка: колокольчик; подписки в разделе профиля и во вкладке «Обране» | **совместимо** (колокольчик на `/p` уже есть; «Обране» — существующая ячейка) |
| 10 | Cormorant Garamond (имена) + Golos Text (всё остальное) везде | **конфликтует** с эталоном: `design-concept.md:283` явно отвергает Cormorant |
| 11 | Тревог нет; укрытие и питание — свойства простора; пауза занятия — вручную | **нового в каноне нет вообще**: полей и состояний в коде нет (§5 №11); трактовка требует уточнения |
| 12 | Онлайн / офлайн / онлайн+офлайн как формат занятия | **требует изменения домена**: `ClassFormat` — два значения, CHECK-констрейнты, ~32 файла (§5 №12) |

---

## 1. Карта канона

### 1.1 Документы

«Ссылаются» — число файлов (docs, src, tests, `.claude`, `AGENTS.md`/`CLAUDE.md`), в которых встречается имя файла
(`grep -rlF`); это верхняя оценка зависимости, а не граф ссылок. TRC-документы упоминаются **по Trace ID, а не по пути**.

| Путь | О чём | Статус (как заявлен) | Ссылаются |
|---|---|---|---|
| `docs/ui/README.md` | входная карта, легенда статусов, правило «docs vs mockup» (`:5-31`) | ✅ authoritative | — |
| `docs/ui/page-canon.md` | оболочка, layout law, навигация, гейты, §5a профиль, §5b настройки, §6 фид-проекция, §8 архетипы/состояния | «authoritative … the эталон wins on conflict» (`:6`) | 583 |
| `docs/ui/component-canon.md` | §0 два закона, §2 поля, §3 кнопки, §4a форма+док, §4d шторки, §6 строка, §6a кольцо/лента, §6b master-detail, §7 аватар, §9 темы | «single authoritative … where the эталон is silent, this doc is the rule» (`:6`) | 1213 |
| `docs/ui/design-tokens.md` | значения токенов | «Source of truth is `radzen-theme.css` … the values there win» (`:6`) | 173 |
| `docs/ui/design-policy.md` | Radzen vs custom, язык продукта, локализация | ✅ | 248 |
| `docs/ui/archetypes.md` | архетипы страниц, адаптив, переключение тем | Active, «scope narrowed» (`:8`) | 310 |
| `docs/ui/ux-foundation.md` | метод, device matrix, тест-контракт | Foundation — VERIFIED 2026-06-11 | 55 |
| `docs/ui/icon-system-spec.md` | стиль иконок | SETTLED | 90 |
| `docs/ui/sitemap.md` | маршруты/layout/auth | ✅ (`README.md:24`: «~10 routes to re-sync») | 125 |
| `docs/ui/contracts/*` (6 файлов) | сквозные контракты: a11y, auth, mobile-nav, loading, data-access | locked, «не визуальный канон» (`README.md:73`) | — |
| `docs/ui/blueprints/*` (18) | сквозные потоки (settings-ux, public-storefront …) | «subordinate to canon» (`README.md:90`) | settings-ux 165 |
| `docs/ui/components/*/spec.md` (124) · `mockup.html` (105) | спека и эталон-макет каждого компонента | per-spec; «когда код и § расходятся — спека фиксирует расхождение» (`README.md:51`) | — |
| `docs/ui/pages/**/spec.md` (126) · `mockup.html` (112) | спека/макет маршрута | per-spec | — |
| `docs/product/shell-os-navigation-feed-path.md` | **TRC-SHELL-001** — оболочка | CONFIRMED (owner 2026-06-19, revised) | 0 по пути · 376 по ID |
| `docs/product/feed-projection-and-forward-navigation.md` | **TRC-FEED-PROJECTION-001** | CONFIRMED 2026-06-19 | 0 · 194 |
| `docs/product/feed-component-vocabulary.md` | **TRC-FEED-VOCAB-001** | CONFIRMED 2026-06-19 | 0 · 169 |
| `docs/product/calendar-grid-of-feed-stacks.md` | **TRC-CALENDAR-001** | CONFIRMED, FOLDED INTO TRC-SHELL-001 | 0 · 120 |
| `docs/product/avatar-nebula-ring.md` | **TRC-AVATAR-001** | DIRECTION CONFIRMED 2026-06-19 | 83 · 121 |
| `docs/product/icon-adapter-solar-registry.md` | **TRC-ICON-ADAPTER-001** | CONFIRMED | 0 · 136 |
| `docs/product/information-architecture-and-navigation.md` | **TRC-IA-NAV-001** — 12 решений IA | CONFIRMED, «refined by TRC-SHELL-001» | 66 · 239 |
| `docs/product/design-concept.md` | **TRC-DESIGN-CONCEPT-001** — washi-палитра, **шрифты**, список «что отвергнуто» | (статуса нет) | 154 · 130 |
| `docs/product/design-philosophy.md` | **TRC-DESIGN-PHILOSOPHY-001** | Active | 70 · 75 |
| `docs/product/search-discovery.md` | **TRC-PRODUCT-SEARCH-001** | (статуса нет) | 64 · 30 |
| `docs/product/onboarding-spec.md` | **TRC-ONBOARDING-001** | Settled at model level | 80 · 95 |
| `docs/product/role-as-activated-facet-ux-entry.md`, `role-spaces-ux.md` | роль как активируемый facet | Resolved and shipped (2026-07-01) | 45 · 35 |
| `docs/architecture/frontend-testing-spec.md` | **TRC-FE-TESTING-001** | ✅ Done | 40 · 58 |
| `docs/architecture/adr/0011-media-storage-and-serving.md`, `0014-web-client-scope-isolation…`, `0015-domain-events-as-the-feed-backbone.md`, `0016-what-can-be-followed.md`, `0024-embeddable-booking-widget-is-a-framed-flowos-page.md` | ADR, затрагивающие UI-поведение | — | — |
| `AGENTS.md:44-52` | **hard gate**: канон до любого изменения `src/Web/**`; «Never invent a parallel mockup» | обязателен | — |
| `CLAUDE.md` «UI Development» (`:53-`) | спека+макет, `flowos canon`, скриншоты в PR | обязателен | — |
| `.claude/skills/frontend-ux/references/*` (7), `washi-tokens.md` | копия правил для агентов; `washi-tokens.md` содержит имена шрифтов | skill | — |
| `docs/domain/decision-log.md` (DEC-*), `docs/domain/invariants.md` (INV-SCH-*) | решения владельца, инварианты (в т.ч. онлайн-формат — `invariants.md:365,372`) | — | — |

### 1.2 Иерархия: что главнее при конфликте

В тексте канона **три несовместимые формулировки**:

| Источник | Что сказано | Следствие |
|---|---|---|
| `page-canon.md:6` | «Derived from the эталон docs in `docs/product/` … **the эталон wins on conflict**» | эталон (TRC) > page-canon |
| `component-canon.md:6` | «where this doc and a mockup disagree, **the эталон wins**; where the эталон is silent, this doc is the rule» | эталон > component-canon > mockup |
| `docs/ui/README.md:31` | «When this index and a mockup disagree, **canon wins**; when canon is silent, **the эталон wins**» | canon > эталон > … (порядок **обратный**) |
| `page-canon.md:10` | «Doc wins over mockup (e.g. the dock is **3** buttons per spec, even where a mockup draws 4)» | doc > mockup |
| `design-tokens.md:6` | «the values in `radzen-theme.css` win if this doc drifts» | код токенов > doc токенов |
| `AGENTS.md:57-63` | иерархия источников: `docs/architecture/*` > `docs/domain/*` > `docs/process/*` > шаблоны | про UI молчит |

**Рабочая иерархия, как она фактически применялась** (по датам правок в самом каноне): **владелец (ruling с датой) > page-canon/component-canon
(новейшая дата выигрывает: «canon = newest by date», `component-canon.md:510`) > эталон TRC > per-page spec > mockup**.
Эталон при этом формально выше, но канон меняется чаще: в шапках TRC стоит `2026-06-19`, а в каноне — решения до 2026-10-08 (#7184).
`git log` показывает, что файлы-эталоны тоже трогались позже (`design-concept.md`, `avatar-nebula-ring.md` — 2026-08-13/14), так что «эталон» не заморожен.
Состав дока в TRC-SHELL-001 («the dock is **three** buttons, not four», `docs/product/shell-os-navigation-feed-path.md:11`) с каноном `page-canon.md:26` согласуется;
расходится набор ключей (в TRC — Стрічка/Календар/…, в каноне — Актуальне · Меню · Календар).

**Следствие для v3.** Любой пункт, меняющий то, что описывает эталон (шрифты — `design-concept.md:149-151`; shell — TRC-SHELL-001; аватар — TRC-AVATAR-001),
формально требует правки **эталона**, а не только `component-canon.md`. Какой из трёх порядков выше «правильный» — решение владельца; без него
спор «канон или эталон» разрешается произвольно.

### 1.3 Что канон принуждают машины

Все guard'ы ниже — `tests/Architecture/FlowOS.Tests.Architecture/Web/*GuardTests.cs`, если не сказано иное; подробно — §4.

`NavDockThreeKeysGuardTests` · `SheetCloseContractGuardTests` · `DetailSheetExitKeyGuardTests` · `DockLifetimeGuardTests` · `DockBottomReserveGuardTests` ·
`CanonNoFillGuardTests` · `CanonStatusNoPillGuardTests` · `FullWidthButtonGuardTests` · `TokenAllowlistGuardTests` · `DesignTokenDocFidelityGuardTests` ·
`InkContrastGuardTests` · `FlowCardSizingGuardTests` · `AssistRowDetailBudgetGuardTests` · `ScopedCssBorrowGuardTests` · `PublicChromeOwnershipGuardTests` ·
`PublicFunnelLandingLayoutGuardTests` · `PageSpecRouteGuardTests` · `SitemapDocCoverageGuardTests` · `WebUiCanonCitationGuardTests` (`…/Docs/`) ·
`FontAttributionGuardTests` (`tests/Architecture/FlowOS.Tests.Architecture/`) · `ActiveFacetGateGuardTests` (`…/Security/`) · `NoKanjiInUiGuardTests` · `ThemeSingleCarrierGuardTests`;
хук `canon-remind` (`.claude/hooks/canon-remind.py`) и `flowos ui canon-check` (CLAUDE.md «UI Development»).

---

## 2. Правила, которые затрагивает редизайн

Формат: **§** · цитата · источник `файл:строка` · **код**, если он иначе.

### 2.1 Hero профиля, аватар, аура, «одно лицо», «Довіра никогда»

| § | Правило (дословно, сокращено) | Источник | Код |
|---|---|---|---|
| page-canon §5a | «**Hero:** frosted avatar over a **nebula aura** (uneven discipline-colour clouds), name, role, disciplines, location, **practice time + classes conducted** (a student shows classes attended instead). **Довіра (trust) is never shown publicly or numerically; there are no reviews.**» | `page-canon.md:117` | `Profile.razor:14-60`; публичный `/p` города/стажа не показывает (`profile-inventory.md` §2.3) |
| page-canon §5a | «**One page, two modes by viewing angle:** own profile = editable; another in-system user's = read-only. One component gated by who is looking — not separate pages per role/route.» | `page-canon.md:116` | один `Profile.razor` на две страницы (`PractitionerProfilePage.razor:58`, `StudentProfilePage.razor:62`); «peer»-режима страницы нет вообще |
| page-canon §5a | «**NO button row** … the profile is identity + a role-scoped event list, not an action surface» | `page-canon.md:119` | `Profile.razor:2-10`; действий нет, но есть три текстовые ссылки в hero (`:89-97`, `:120-125`) |
| component-canon §7 | «**Default = a soft-edged core + initial** (serif), no ring, no backing disc» · «**No ring, ever.**» | `component-canon.md:618,622` | `FlowAvatar` без кольца; но `components/Profile/spec.md:41` ещё пишет «thin ring + discipline-light aura» — внутреннее противоречие |
| component-canon §7 | «**Profile hero variant (`Ambient`):** the aura fills its container full-bleed, no core/initial» · «`CorePortion = 0.85` for every avatar at or above the ~36px icon-size threshold» | `component-canon.md:620-621` | `Profile.razor:17` (ambient) + `:224-226` (Size 140); `Profile.razor.css:63-96` |
| component-canon §7 | «**Intensity ← practice … hue ← disciplines … saturation ← Довіра** (never a number)» | `component-canon.md:619` | аура считается `ProfileHeroClient.cs:104-117` (мастерство + заявленные дисциплины) |
| «одно лицо» #2681 | «A face belongs to the PERSON … `FlowOSUser.AvatarRef` alone … A role is a FACET of a human, not an entity beside them. A facet has no face of its own.» | `PractitionerProfile.cs:28-40`; `pages/practitioner/profile/spec.md:18` | `ProfileHeroClient.cs:119-122`, `IPersonAvatarClient` |
| §6 person-focus | «**person = circle** … **feed-type = squircle** (`border-radius:33%`)»; ProfileEventRow: «`Focus=Studio` swaps the circle for the squircle (place, not person)» | `component-canon.md:497,504` | `ProfileEventRow.razor:38-45`; `/s` лого — squircle (`StudioPublicHomePage.razor:96`) |
| sticky | «The **pinned cluster is avatar + name + role only** … `.pf-hero` is `position: sticky; top: 0`, opaque, flush under the app header» | `components/Profile/spec.md:40` | `Profile.razor.css:28`; `app.css:2224` `.flow-content:has(.pf)` |
| gallery | «**Practitioner & host only — a student consumes events and carries no gallery.**» · «The gallery (profile) is the same drum, horizontal» | `page-canon.md:118`; `component-canon.md:540` | `StudentProfilePage.razor:71` `ShowGallery="false"` |

### 2.2 Док: состав, контекстный режим, кто и когда подменяет

| § | Правило | Источник | Код |
|---|---|---|---|
| page-canon §1 | «**Nav-dock** = bottom floating island, **exactly three buttons: Актуальне · Меню · Календар** … **Identical for all facets** … never as extra dock/nav items» | `page-canon.md:26` | `FlowDock.razor:88,100,121` |
| §1 | «**Меню is not a destination** — it raises the **launcher sheet** … Only the nav-mode dock carries «Меню»; a contextual dock (§4a) does not.» | `page-canon.md:26` | `FlowDockMenuTests.A_ContextualDock_HasNoMenuKey_AndDropsAnOpenSheet_ForGood` |
| §1 | «**Пошук is per-surface** (feed toolbar, the gate, etc.), **never a dock key**» | `page-canon.md:26` | **устарело**: поиск в хедере (`MainLayout.razor:57`), per-surface поиска в ленте нет (`FeedPage.razor:1574-1580`) |
| §1 | «**On mobile** the dock **floats over** the content with a **fade (not blur)** … `--dock-h`, `--dock-fade-ramp`, `--dock-fade-h` … A body holding content at REST — a form, a settings list, a detail sheet, **a profile** — reserves `--dock-fade-h`» | `page-canon.md:26` | `Profile.razor.css:10` `padding-bottom: var(--dock-fade-h)`; `DockBottomReserveGuardTests` |
| §1 | «**On large screens** the dock sits **below** the floating window … **no outline, no shadow**» | `page-canon.md:26` | `CanonComputedStyleTests` проверяет `.dock` (E2E, `tests/UI/…/CanonComputedStyleTests.cs:97-127`) |
| §4a | «A settings category carries no dock of its own … except while a hard/soft activation gate holds it open, when Save/Guide/Close is the gate's own dock» | `component-canon.md:296` (§4a, последний пункт) | `NewAccountGateBody`, `AdminDisciplinesSettingsBody` вызывают `Dock.Enter` |
| контекстный режим | `ShellDockState.Enter(DockContext)` подменяет три ключа; `Keys` или тройка Close·Guide·Save; `CanSave`, `GuideOpen`; **один контекст на цепь**; `ExitIfForeign` при навигации | `ShellDockState.cs:12-122`, `DockContext.cs:5-27` | `FlowDock.razor:40-85` |
| кто входит | 38 компонентов/страниц вызывают `Dock.Enter` (список — §3.6): формы создания, **все detail-шторки**, `CalendarPage`, `FeedPage`, `ProfileGalleryEditBody`, `NewAccountGateBody`, `MeFeedbackPage` … | `grep -rl "Dock.Enter"` | — |
| жизненный цикл | «whoever ENTERS the dock must also EXIT it» · `MainLayout` сбрасывает чужой док при навигации | `DockLifetimeGuardTests`; `ShellDockState.cs:96-110` | — |
| выход | «The exit key is «Назад» with the `back-arrow` glyph, never «Закрити»/`close`, and it is present in every state» | `component-canon.md:551` | `DetailSheetExitKeyGuardTests`; `DockKey.Exit` |
| шторки | «**No dock «Закрити» key** … swipe-down … a tap on the scrim … never a ×, a header close button» | `component-canon.md:433-486` | `SheetCloseContractGuardTests` |
| публичные | «a **standalone foot action**, not a `ShellDockState` dock key … **bounded width** (never full-width) … one take-coloured key at NORMAL weight … **Absent entirely** — not disabled» | `component-canon.md:295` (§4a, «Second public instance», #5452) | `/p` sticky CTA (`PractitionerPublicProfilePage.razor:330-`) |

### 2.3 Хедер, переключатель facet, аватар в хедере, launcher

| § | Правило | Источник | Код / расхождение |
|---|---|---|---|
| §1 | «**Top-bar** = system minimum. **Left:** the **wordmark** only … no role label» | `page-canon.md:25` | **расходится**: `FlowRoleBadge` стоит **слева, сразу за вордмарком** (`MainLayout.razor:36-45`, комментарий «owner, 2026-10-07») |
| §1 (#7053) | «the role is a badge-dropdown in the bar — `[search][bell][role badge][account]` … it alone carries the facet switch and the activation rows; `FlowAccountMenu` is only the account again … «Профіль» and «Зворотній звʼязок» left the menu for the launcher sheet … **#7053 wins**» | `page-canon.md:25` | порядок в тексте «`[search][bell][role badge][account]`» ≠ коду «`[wordmark][role badge] … [search][bell][account]`» |
| §1 | «**Right … bell** (Сповіщення + unread badge) · **`FlowAccountMenu`** (`FlowAvatar`, neutral/no-aura, as the trigger — `aria-haspopup="menu"`)» | `page-canon.md:25` | `MainLayout.razor:57-80`; колокольчик — `<a href="/me/notifications">` (`:59`) |
| §1 | «**The search (#6172, owner-ratified 2026-09-24) is the third item, LEFT of the bell** … searches every feed cell … Collapsed to an icon at every width» | `page-canon.md:25` | `FlowHeaderSearch.razor:1-17`; `CrossFeedSearch.cs:21-44` |
| §1 | «**Header path / breadcrumb: removed** — superseded by the **feed-drum label**» | `page-canon.md:28` | — |
| §1 | «Profile = the launcher sheet's **Профіль** tile (#7053; it was an account-menu item #6944, a dock button before that, #6368)» | `page-canon.md:29` | `LauncherSheet.razor:253-260` |
| §1 | «Landing page after an explicit facet switch: **always the facet's home**» | `page-canon.md:30` | `FlowRoleBadgeTests.SwitchingFacet_AlwaysLandsOnThatFacetsOwnHome` |
| §1 | «**A gate looks at what its effect looks at** (TRC-SHELL-FACET-GATE-001, #2762)» — `IsActiveAsync` vs `HoldsAsync` | `page-canon.md:31` | `ActiveFacetGateGuardTests`; `ActiveFacetState.Active` резолвится асинхронно (`ActiveFacetState.cs:7-20`) |
| §8 | «`LandingLayout` owns the public surface's chrome — the skip link, one `<header>` banner … one `<footer>`» | `page-canon.md:549` | `PublicChromeOwnershipGuardTests` |

Реальная геометрия хедера: `.flow-header` — **строка сетки** оболочки, `min-height:54px`, `position: relative`, без фона и с градиентной нижней линией (`MainLayout.razor.css:6-24`);
страница рисуется в `<main class="flow-content">` **под** ним (`MainLayout.razor:32,85`), а не за ним.

### 2.4 FlowRing, master-detail, SettingsShell, §4a edit-drum

| § | Правило | Источник | Код |
|---|---|---|---|
| §6a | «Стрічка = flow-feed GROUPS … a horizontal **RING** … flush under the header — a thin **symmetric** tonal band … **opaque tonal gradient, never a `mask`**» | `component-canon.md:513,533` | `FlowRing.razor`; `FeedTopOccluderCssGuardTests` |
| §6a-gesture | «**One gesture = one ratchet** … The tap affordance is never removed … ←/→ ratchet» | `component-canon.md:525-532` | `FlowRingGestureTests` |
| §6a-group | **SUPERSEDED** (#7184, 2026-10-08): «The Стрічка ring is **one flat ring of feed cells** again» | `component-canon.md:524` | `FeedGroupPolicy.cs:470-522` (плоские списки) |
| §6a-subview | «a sub-view is a FILTER on the plate, never a sibling cell … The plate shows ONE axis at a time … period collapses into a **44px period key** … **`filter`** icon» | `component-canon.md:515-523` | `FlowFeedToolbar.razor:20-40` |
| §6b | «Every feed-row drill-in … uses the same `FlowMasterDetail` … **Narrow → bottom sheet** … **Wide → side-by-side pane**; **the ring stays full-width above the split**» | `component-canon.md:545` | `FlowMasterDetail.razor:24-38`; `MasterDetailFadeBufferGuardTests` |
| §5b правило 5 | «on wide (≥880px) the ring is suppressed; the master list is the only navigation» | `page-canon.md:159-163` | **не реализовано**: `SettingsShell.razor:10-11` рендерит `FlowRing` всегда; на снимках 1440 кольцо над списком (`profile-inventory.md` §6 №19) |
| §5a | «Settings groups are a **RING** … line-rows … **no Save/Guide/Close dock** (removed — each row saves itself inline). **Master-detail on web**» | `page-canon.md:125` | `SettingsShell.razor:1-9`; `SettingsRingFlushTests` |
| §4a «edit-drum» | «The drum (feed-ring turned sideways, ✓ per block, Guide help-strip) is **retired for create/edit forms**» | `component-canon.md:264` | — |
| Profile §4a | «**Own → an edit FORM available to the owner**: the profile's editable fields open in the **§4a editing surface** — a category **drum** (Фото · Основне · Дисципліни · Соцмережі · Галерея) with the **contextual dock** (Закрити · Guide · Зберегти)» | `components/Profile/spec.md:46` | **устарело**: drum = только «Галерея» (`EditProfilePage.razor:44-52`); остальное — в настройках (#6958) |
| §5b правило 4 | «one inline commit per row … **never a second «Зберегти»** … A page-level Save on a settings surface is the #5611 defect» | `page-canon.md:154-158` | `PersonalInfoSettingsBody.razor:254-430` (instant-apply) |

### 2.5 «Барабан»: ленты, линии, фейд, динамические размеры — где описан и где реализован

| Аспект | Где описан | Где реализован | Примечание |
|---|---|---|---|
| вертикальная лента — плоский список, без 3D | `component-canon.md:496,534` (§6, §6a; «third reversal», #2382) | `FeedPage.razor.css` (`.fd`), `FlowCard.razor.css`; CSS scroll-timeline `view(block)` | `component-canon.md:510`: «Canon = newest by date» |
| линия строки | «each row is now one quiet even `--line-1` hairline … the take-lit 2px line + glow belongs to `FeedNowMarker`» | `component-canon.md:499` (#5941) | `FeedNowMarker.razor.css`; **старое «converging border»** осталось в `:538` («width converges as the row recedes») — устарело |
| фейд | «the opacity floor is DERIVED from the ink it fades … `.68` light / `.513` dark» · «opaque horizontal gradient in the plate's own background … never `mask`» | `component-canon.md:533,535` | `FlowCardSizingGuardTests`; `InkContrastGuardTests` |
| «динамические размеры» (tuning-fork) | «the graphic slot is the tallest object and **sets the row height**; every other size is `calc()`-derived from `--accent` — never per-breakpoint absolutes» | `component-canon.md:496` | `FlowCard.razor.css:509-524` (`calc(var(--text-base) * var(--k))`); `FlowCardSizingGuardTests` |
| ink внутри лестницы | «inside a depth ladder there is exactly ONE legal neutral text ink, and it is `--sumi` … hierarchy … by SIZE and WEIGHT» | `component-canon.md:536` | `FlowCard.razor.css:290-292` |
| горизонтальный барабан (галерея) | «The gallery (profile) is the same drum, horizontal — centre tile in focus» · «a separate mechanism … scale-based barrel» | `component-canon.md:22,540` | `Gallery.razor` (5 потребителей, §3) |
| reduced motion | «`prefers-reduced-motion` → the drum flattens to an evenly-lit static list» | `component-canon.md:541,637` | `@supports not (animation-timeline: view())` |

### 2.6 Законы строк (§6, §6a), AssistRow, ProfileEventRow, строки людей и студий

| Правило | Источник | Код |
|---|---|---|
| «**Person-focus row law.** … the **left column stacks three lines** beside the accent: **studio** (context eyebrow) → **instructor's name** (the essence — `fc-title`, largest) → **practice/class name**» | `component-canon.md:498` | `FlowCard.razor.css:280-315` |
| «**Assist rows are feed rows, not a separate component.** … marked as an assist purely by **its title's colour** (`--take`)» | `component-canon.md:501` | `AssistRow.razor`; 20 потребителей (§3) |
| «**Trailing affordance** — chevron or inline action (`AssistRow.Trailing`) … the row then **saves itself inline**» | `component-canon.md:502` | `AssistRow.razor` (параметры `Trailing`, `Static`, `Menu`) |
| «an action row has **no Detail line**; a Detail states a fact or a state in **at most 40 characters**» | `component-canon.md:327-335` | `AssistRowDetailBudgetGuardTests` |
| «**Light static sibling — `ProfileEventRow`** … 36px avatar, **no** capacity dots, chevron, perspective, or «зараз» focus … a **record, not a next-move**» | `component-canon.md:504` | `ProfileEventRow.razor`; но с `Href` рисует шеврон (`:16-23`) — расхождение с «no chevron» |
| «**Light interactive sibling — `CalendarDayRow`** … keeps an `OnOpen` callback» | `component-canon.md:506` | `CalendarDayRow.razor` |
| «a **settings line-row** … `Trailing` slot **replaces** the chevron» | `component-canon.md:502`; `page-canon.md:149-153` (§5b правило 3) | `AssistRow.razor` |
| День: «the divider is the ONLY place a date appears … A cell with a clock gets a divider at the first row of each day exactly when its rows span two or more distinct days» | `FeedDayMarkerRule.cs:8-18` (#2481, #6862) | `FeedPage.razor` (маркеры дня) |
| Строки «человек/студия» в публичных списках — **не описаны единым законом** | — (`component-canon.md:583` §6d «Public surfaces — feed grammar without a shell») | `pd-row`, `sh-teacher`, `pub-studio-row`, `per`, `in-card` (`profile-inventory.md` §4.1) |

### 2.7 Поля ввода (§2), подсказки, ключ-кнопки (§3), подтверждения

| Правило | Источник | Код |
|---|---|---|
| «**Line field** (`FlowLineField`): Bottom line only, **no box**. Floating label … Input ≥ 16px.» | `component-canon.md:119` | `FlowLineField.razor:83-129`; `CanonInputSizeGuardTests` |
| «`OptionPicker<TValue>` … presentation (Static/Inline/Sheet) is **derived from option count**» · `FlowSelect` «fully retired» | `component-canon.md:121` | `OptionPicker.razor` |
| «**Time field** … Always 24-hour … Never a native `<input type="time">`» | `component-canon.md:122` | `FlowTimeField.razor` |
| «**no optional help comment under a field; the only exception is a gate banner**» | `page-canon.md:144-148` (§5b правило 2) | `AssistRowDetailBudgetGuardTests`; `PersonalInfoSettingsBody.razor:132` (плейсхолдер вместо абзаца) |
| «**Primary / confirm = take-coloured text, NORMAL weight, NO glow** … **No bold, no `text-shadow` glow, no fill, no underline.**» | `component-canon.md:134` | `CanonNoFillGuardTests` |
| «**Full-width single-action buttons are forbidden**» | `component-canon.md:259` | `FullWidthButtonGuardTests` |
| «**One primary action per surface**» | `component-canon.md:137` | — |
| Подтверждение: «a consequential conflict surfaces as an inline hint / **confirmation bottom-sheet** (Змінити / Все одно …), not a silent accept» | `component-canon.md:272` (§4a «Validation») | `FlowSheet` |
| «Confirmation sheets that guard a destructive act … dismissal is swipe / outside tap; the act itself stays a body key» | `component-canon.md:467` (§4d) | `SheetCloseContractGuardTests` |
| Два уровня помощи: inline-hint (факт/состояние) и Guide-панель; «**No tooltip**» | `component-canon.md:323-345` (§4b) | — |
| «**Lines, not boxes**» · «**Boundaries by tone** … No `box-shadow` for depth» · «**no fills**» · «A rounded `--paper-1` plane is reserved for the **dock / FlowPlate button-group** and the **Guide strip** only; it is never a content card» | `component-canon.md:16-22` (§0; закон 1 — `:16`, закон 2 — `:18`, «no fills» — `:20`, закон 3 — `:22`) | `CanonNoFillGuardTests`, `FlowCardSizingGuardTests` |

### 2.8 Состояния страниц (page-canon §8): loading / skeleton, empty, error

| Состояние | Правило | Источник | Код |
|---|---|---|---|
| loading | «Skeleton layout — zero layout shift while data is in flight.» | `page-canon.md:523` | у студента — скелетон (`StudentProfilePage.razor:31-36`), у практика — строка текста (`PractitionerProfilePage.razor:34`) |
| empty | «Friendly empty-state message + the one relevant next action (never just a blank list)» · feed: «assist rows continue the same list» | `page-canon.md:525`; `component-canon.md:501,539` | `FlowFeedAssist.razor` |
| error | «partial failure … forbidden (403) … tenant missing / suspended … mutation failure» | `page-canon.md:526-533` | `FlowErrorState.razor`; `MainLayout.razor:93-100` (ErrorBoundary) |
| «A narrowing names itself» | «A list narrowed below what its cell holds says so, on screen, in words, and offers the way back.» | `page-canon.md:229-233` | `FeedPage.razor:1868-1901` (период), Discover «declared filter» |
| spinner/skeleton | «Spinner (take ring) for async; skeletons reserve exact final dimensions, 150ms show-delay» | `component-canon.md:257` | `FlowSkeleton.razor`; `docs/ui/contracts/loading-and-progress-spec.md` |

### 2.9 Темы, токены цвета, типографика, шрифты, размеры

| Правило | Источник | Код |
|---|---|---|
| «**light + dark, one law** (token sets only; text in dark is warm `--sumi`, never pure white)» | `component-canon.md:635` | `radzen-theme.css:452-460` (light), `:738-749` (dark); `ThemeSingleCarrierGuardTests` |
| Палитра: `--paper #e8ddc8`, `--sumi #2a2620`, `--take #5e7a3f`, `--take-ink #495e30`, элементы `--wood/fire/earth/metal/water` | `design-tokens.md` | `radzen-theme.css:457-513` |
| Шрифты: `--sans: 'Zen Kaku Gothic New'`, `--serif: 'Zen Old Mincho'`, `--num: 'Zen Kaku Gothic Antique'` | `design-tokens.md:135-137`; `design-concept.md:149-151` | `radzen-theme.css:558-559`; 41 `@font-face` (`:32-155`) |
| Кириллица: `--sans` ← **Onest**, `--serif` ← **Spectral** через `unicode-range` | `wwwroot/fonts/README.md` («Two of the families do not serve the script their name suggests») | `radzen-theme.css:24-31` |
| Размеры: `--text-xs 11px`, `--text-sm 13px`, `--space-6 24px` | `design-tokens.md` | `radzen-theme.css:580-581,568` |
| «**Contrast floor:** decoration may dissolve; structure is a soft step; **content & actions always hold full contrast**» · «`prefers-contrast` → deepen tone, **don't add lines**» | `component-canon.md:18,637` | `InkContrastGuardTests`; `TokenAllowlistGuardTests` |
| Шрифты самохостятся: CSP `font-src 'self'` | — | `src/Web/FlowOS.Web/Middleware/SecurityHeadersMiddleware.cs:106,122,156` |
| Лицензии: «Adding a `.woff2` here means adding its notice in the same change» | `wwwroot/fonts/README.md` | `FontAttributionGuardTests` |

### 2.10 Фильтры и поиск: что есть сейчас и какие правила их описывают

| Что | Правило | Источник | Код |
|---|---|---|---|
| период «Сьогодні · Тиждень · Усе» | «the plate … holds the **period scope** … on every other cell, **nothing — an empty plate of the same height**» | `component-canon.md:514` | `FlowFeedToolbar.razor:1-40`; `FeedPeriod.cs:7-12` |
| хранение периода | «Persisted by NAME in a cookie, never by ordinal» | `FeedPeriod.cs:3-5` | `wwwroot/js/feed-prefs.js:8,22-28` — cookie **и** localStorage (читает `localStorage ?? cookie`); вызов `FeedPage.razor:2623-2655` |
| глобальный поиск | «The search (#6172) … searches every feed cell … Typing suggests cells by name; Enter searches their rows, grouped by cell; every result leads into the feed» | `page-canon.md:25` | `FlowHeaderSearch.razor`, `CrossFeedSearch.cs` |
| поиск внутри ленты | «The feed has no search box of its own any more» | `FeedPage.razor:1574-1577` (комментарий) | параметр `?q=` (`:1578`) |
| «клиентский фильтр поверх окна» | «The feed's search is a **client-side filter over a loaded window** … the answer is **not** to bolt a server-side query language onto the feed; it is to **bound the data**» | `page-canon.md:209-213` | `FeedFilter.cs:10-14` (Title/StudioName/InstructorName) |
| каталог `/practitioners` | фильтры: имя, город (`OptionPicker`), дисциплины (`DisciplineMultiSelect` Dropdown); «collapsible filter bar on phones» | `pages/practitioners/spec.md` (#5488, #6720) | `PractitionerDirectoryPage.razor:61-126` |
| «Де навчають» | студии: только фильтр по городу | `pages/practitioners/spec.md` (#6706) | `PractitionerDirectoryPage.razor:236-288` |
| расписание студии | «in-view filtering only (canon § Filters)» (комментарий кода): преподаватель · дисциплина · зал | `StudioClassesPage.razor:163-164` | `StudioClassesPage.razor:166-181` |
| гейты дисциплин | «The disciplines gate stays; **a future feed-discipline-filter will replace it (#6959, backlog)**» | `docs/ui/pages/settings/spec.md:26,326` | `StudentMeLayout.razor`, `SettingsPage.razor:306-329` |
| «narrowing names itself» | см. §2.8 | `page-canon.md:229-233` | — |

### 2.11 Редактирование «одна точка входа» (#2823), город только в «Особисті дані» (#5602)

| Правило | Источник | Код |
|---|---|---|
| #2823: «consolidated own-profile editing. A page that provides EditHref folds every per-field edit behind ONE «Edit» button (→ the §4a drum)» | `Profile.razor:82-92`; `components/Profile/spec.md:25,46` | `PractitionerProfilePage.razor:173` — теперь ведёт в `/settings?active=profile` (#6958) |
| #5602: «a person's city edits in exactly one place, never on Profile … the profile is where a person is SHOWN, settings is where they are EDITED, for every role» | `Profile.razor:6-9`; `PersonalInfoSettingsBody.razor:8-12`; `pages/me/profile/spec.md:46` | `PersonalInfoSettingsBody.razor:103-108` |
| #6958: bio · соцсети · slug · стаж ушли из drum в «Профіль» настроек | `components/PersonalInfoSettingsBody/spec.md`, `pages/profile/edit/spec.md:12` | `EditProfilePage.razor:11-16` |
| #7145: «Practice-since has no editor here any more (UI removal only — domain untouched)» | `PersonalInfoSettingsBody.razor:19-20` | `SetPracticeSinceAsync` без вызовов из `.razor` |
| «Каталог того, что роль предлагает, живёт в настройках; событие — в ленте» (rule C) | `page-canon.md:223` | `SettingsTree.cs:101-139` |

---

## 3. Поверхности, использующие те же кирпичи

Список — `grep -rlE "<Компонент[ />]" --include=*.razor`, файлы относительно `src/Web/FlowOS.Web/Components/`
(`Shared/…` и `Pages/…` опущены, где однозначно). Это **прямые** использования; косвенные (через обёртки) — отдельной строкой.

### 3.1 Profile · ProfileEventRow

| Компонент | Использует | Что сломается при изменении вида/поведения |
|---|---|---|
| `Profile.razor` | `Profile/PractitionerProfilePage.razor`, `Student/StudentProfilePage.razor` (2) | оба own-профиля; `app.css:2219-2224` (`.flow-content:has(.pf)` — sticky-hero и обнуление padding); `ProfileComponentTests` (14), `ProfileHeroStudioFaceTests`, `StudentProfileMembershipTests`; claim `profile-nebula-is-full-bleed-and-edge-free` (`.claude/skills/verify/scripts/claims.js:1598-1620`) ищет `.pf-nebula` |
| `ProfileEventRow.razor` | `PractitionerProfilePage.razor:115`, `StudentDetail.razor` (2) | «Де викладає» / «Заняття в студії»; `ProfileEventRowTests` (7) |
| CSS-классы `pf-*` | `Profile.razor.css`; `.pf-halls`/`.pf-hall-chip` в `PractitionerProfilePage.razor.css` (через слот) | префикс разделён между двумя файлами; `ScopedCssBorrowGuardTests` |
| публичный hero | **не** `Profile`: свой `pub-hero`/`pub-nebula`/`pub-aura` (`PractitionerPublicProfilePage.razor.css`) | изменение `Profile` не затрагивает `/p`; обратное — тоже |

### 3.2 AssistRow (20)

`FlowCalendar` · `FlowFeedAssist` · `Student/FeedPage` · `Student/StudentProfilePage` · `Settings/`: `BookingWidgetSettings`, `ContentPagesSettingsBody`, `InstructorsSettingsBody`,
`LearningPathsSettingsBody`, `MembershipPlansSettingsBody`, `NotificationsSettingsBody`, `PaymentsSettingsBody`, `PeopleSettingsBody`, `PublicCalendarFeedSettingsBody`,
`RoomsSettingsBody`, `SecuritySettingsBody`, `ShopSettingsBody`, `StudioSettingsBody`, `SubscriptionSettingsBody`, `TelegramSettingsBody`, `TenantNotificationDefaultsBody`.
**Сломается:** любое изменение вида строки меняет **все** настройки, ленту (assist-строки: `FeedPage` — 24 использования тега), календарь и профиль студента одновременно.
Тесты: `AssistRowTests`, `AssistRowDetailBudgetGuardTests`, `SystemPageTouchTargetGuardTests`, `PaymentsSettingsBodyTests`, `PeopleSettingsBodyTests`, `SecuritySettingsBodyTests`,
`NotificationsSettingsBodyTests`, `FlowCalendarTests`, `FeedPageTests`, `StudentProfileMembershipTests` (по `grep` имён).

### 3.3 FlowRing · FlowMasterDetail · SettingsShell

| Компонент | Использует | Что сломается |
|---|---|---|
| `FlowRing` | `FlowFeedGroupBar` (лента), `SettingsShell`, `Public/PractitionerDirectoryPage` (2 ячейки) | лента, **все настройки**, каталог; `FlowRingTests`, `FlowRingGestureTests`, `SettingsRingFlushTests`, `FeedTopOccluderCssGuardTests`, `FlowRingLabelLineHeightGuardTests`, `FeedPageRingCountTests` |
| `FlowMasterDetail` | `SettingsShell`, `CalendarPage`, `Student/FeedPage` (3) | **все detail-шторки ленты** (≈20 типов, §3.6) и настройки на wide; `MasterDetailFadeBufferGuardTests`, `DetailPaneClearSelectionGuardTests` |
| `SettingsShell` | `Settings/SettingsPage`, `Practitioner/EditProfilePage` (2) | `/settings` и drum галереи; `SettingsRingFlushTests`; `app.css:2175` `.flow-content:has(.ss)` |
| CSS `.ss-*` | `SettingsShell.razor.css`, `SettingsPage.razor.css`, `Platform/Studios/StudioStatusSheet.razor.css` | **Platform-шторка делит классы `.ss-*` с настройками** (§3.9) |

### 3.4 Dock · MainLayout · хедер

| Элемент | Что затрагивает | Тесты |
|---|---|---|
| `FlowDock` (1 потребитель — `MainLayout.razor:111`) | все аутентифицированные страницы; 38 контекстных входов (§3.6); `LauncherSheet` | `NavDockThreeKeysGuardTests`, `DockBottomReserveGuardTests`, `DockKeyIconGuardTests`, `DockKeyLocalizationGuardTests`, `DockLifetimeGuardTests`, `FlowDockMenuTests` (11), `LauncherSheetTests`, `LauncherSheetIconCssGuardTests` |
| `MainLayout` | **каждая** страница, кроме `Account*`/`Landing`/`Embed`; `app.css` содержит ≥7 правил `.flow-content:has(<класс страницы>)` (`:65,2146-2148,2156,2175,2193,2201,2224,2417`) — **страницы подстраивают оболочку своими классами** | `FlowAccountMenuTests`, `FlowRoleBadgeTests`, `FeedHeaderSearchTests`, `IosRotationShellGuardTests` |
| `FlowRoleBadge` / `FlowAccountMenu` / `FlowHeaderSearch` | только `MainLayout` | `FlowRoleBadgeTests` (14), `FlowAccountMenuTests` (11) |
| `LandingLayout` (публичное) | `/`, `/p`, `/s`, `/practitioners`, `/pages`, юр. страницы | `PublicChromeOwnershipGuardTests`, `PublicFunnelLandingLayoutGuardTests` |

### 3.5 FlowAvatar · FlowLineField

| Компонент | Использует (число) | Список |
|---|---|---|
| `FlowAvatar` | 16 | `CalendarDayRow`, `CrmClientDetail`, `Embed/BookingWidgetPage`, `EventDetail`, `FlowAccountMenu`, `FlowCard`, `PractitionerDetail`, `ProfileEventRow`, `Profile`, `Public/BookingPage`, `PublicClassCard`, `Public/PractitionerDirectoryPage`, `Public/PractitionerPublicProfilePage`, `Public/StudioPublicHomePage`, `Public/VenuelessBookingPage`, `SlotDetail` |
| `FlowLineField` | 47 | формы `Account/*` (5), `Admin/*` (7), `Practitioner/*` (8), `Scheduling/CreateSlotPage`, `Public/BookingPage`, `Embed/BookingWidgetPage`, `Settings/*` (11), листы (`QuickAdd*`, `RecordPaymentSheet`, `SendNotificationSheet`), `EventDetail`, `PractitionerDetail`, `ClientDetail`, `SocialLinks`, `PlaceSuggestField`, `FlowClientPicker`, `FlowEntityPicker`, `LearningPathEditor`, `CalendarSessionProposal` |

**Сломается (Avatar):** шапка (`FlowAccountMenu`), все строки ленты/календаря, публичные страницы, обе страницы профиля, детали; `FlowAvatarTests`, `FlowCardTests`,
`ProfileEventRowTests`, `CalendarDayRowTests`, `PractitionerDirectoryPageTests`, `PractitionerPublicProfileAuraTests`.
**Сломается (LineField):** `CanonInputSizeGuardTests` (≥16px), `FormsCanonGuardTests`, `FlowLineFieldTests`, `AuthFunnelInFlowKeyTests`.

### 3.6 Detail-шторки, календарь, ленты

| Элемент | Использует | Примечание |
|---|---|---|
| `PractitionerDetail` (1290 строк) | только `Student/FeedPage` | деталь человека; не публичная и не `Profile` |
| `SpaceDetail` (153 строки) | только `Student/FeedPage` | **свободное занятие**, не пространство |
| `FlowCard` | `FlowCalendar`, `Student/FeedPage` (26 тегов) | строка ленты |
| `FlowCalendar` | `CalendarPage`, `Practitioner/SchedulePage`, `Practitioner/ProposeHostLeasePage` | + `FlowSegmented`, `CalendarDayRow` |
| `Dock.Enter` | `CalendarSessionProposal`, `DebtDetail`, `SendNotificationSheet`, `HostLeaseDetail`, `LearningPathDetail`, `SlotDetail`, `FlowCreatePanel`, `BookingDetail`, `LearningPathEditor`, `CollaborationRequestDetail`, `EnrolSheet`, `JoinWaitlistSheet`, `RentChargeDetail`, `EnrollmentDetail`, `WaitlistDetail`, `SessionInterestDetail`, `StudentDetail`, `PaymentDetail`, `ClientDetail`, `SpaceDetail`, `CreditDetail`, `RecordPaymentSheet`, `OrderDetail`, `EventDetail`, `PractitionerDetail`, `MembershipDetail`, `Settings/NewAccountGateBody`, `Settings/AdminDisciplinesSettingsBody`, `Settings/ProfileGalleryEditBody`, `Pages/Feedback/MeFeedbackPage`, `Pages/Practitioner/ContentHub/{Create,Edit}PlatformContentPage`, `Pages/Practitioner/FindSpacePage`, `Pages/Scheduling/{ImportSchedulePage,CreateSlotPage}`, `Pages/Admin/Content/EditContentPage`, `Pages/Student/TrustReflectionPage`, `Pages/CalendarPage`, `Pages/Student/FeedPage` | **любое изменение контекстного режима дока** (v3 №2, №4) — 38 точек входа |
| `FlowSheet` | 21 файл: `AddressMapPicker`, `OptionPicker`, `FlowUpload`, `FlowParticipants`, `FlowTimeField`, `QuickAdd*`, 9 платформенных шторок … | v3 №2 «карточка над доком» пересекается с `FlowSheet` и `SheetCloseContractGuardTests` |
| `FlowSegmented` | 16 файлов (календарь, формы, `PeopleSettingsBody`, `StudioClassesPage`, `FlowFeedToolbar`, …) | v3 №8: период — это `FlowSegmented` |

### 3.7 Строки людей/студий (inline, без общего компонента)

| Класс | Где | Тесты |
|---|---|---|
| `.pd-row--person`, `.pd-row--studio` | `PractitionerDirectoryPage.razor:178-205,262-287` | `PractitionerDirectoryPageTests`, `StorefrontDiscoveryGraphTests` |
| `.sh-teacher*` (`TeacherRow`) | `StudioPublicHomePage.razor:425-445` | `StorefrontDiscoveryGraphTests` (*по имени*) |
| `.pub-studio-row` | `PractitionerPublicProfilePage.razor:262-284` | `PractitionerPublicProfileAuraTests` (28) |
| `.per` (`ProfileEventRow`) | `ProfileEventRow.razor.css` | `ProfileEventRowTests` |
| `.in-card` | `InstructorsSettingsBody.razor:35-50` | — |
| карточка зала `.rm-*` | `RoomsSettingsBody.razor:45-81` | — |

### 3.8 Страницы вне профилей, делящие с профилем стили/классы

| Что делится | Кто | Проверено |
|---|---|---|
| ядро аватара/ауры (`FlowAvatar`, `fa-ambient`) | `FlowCard` ссылается на «`.pf-nebula` law» в комментариях (`FlowCard.razor.css:26-27,149`) | комментарий, не зависимость |
| `.flow-content:has(.pf)` | `app.css:2224` — только профиль | да |
| `.flow-content:has(.ss)` | `app.css:2175` — настройки | да |
| `.sh-*` | `EventDetail.razor.css`, `PractitionerDirectoryPage.razor.css`, `StudioClassesPage.razor.css`, `StudioPublicHomePage.razor(.css)` — **пересечение префикса** | grep по селектору |
| `.pd-*` | `PaymentDetail`, `StudentDetail`, `CreditDetail`, `DebtDetail`, `DisciplineMultiSelect`, `HostLeaseDetail`, `RentChargeDetail`, `PractitionerDetail`, `Platform/Practitioners/PractitionersPage`, `Public/PractitionerPublicProfilePage`, `Public/PractitionerDirectoryPage` — **префикс `pd-` означает «payment detail» и «practitioner directory»** | grep |
| `.dk-*` | `app.css`, `LauncherSheet.razor.css`, `FlowDock.razor.css` | grep |
| `.fam-*` | `FlowAccountMenu.razor.css`, `DisciplineMultiSelect.razor.css`, `MainLayout.razor.css` | grep |
| `.fr-*` | `app.css`, `FlowRing.razor.css`, `FlowCard.razor.css` | grep |
| `Gallery` | `Profile`, `StudioSettingsBody`, `ProfileGalleryEditBody`, `StudioPublicHomePage`, `PractitionerPublicProfilePage` (5) | прямые теги |

---

## 4. Тесты и проверки, которые зависят от текущего вида

«Ломает №» — пункт из §5, который (по чтению) приведёт тест к падению или потребует его правки.
Тесты не запускались.

### 4.1 Архитектурные guard'ы (`tests/Architecture/FlowOS.Tests.Architecture/Web/`)

| Тест | Что проверяет | Ломает |
|---|---|---|
| `NavDockThreeKeysGuardTests` (3 факта) | в доке ровно три ключа Актуальне · Меню · Календар; профиль **не** href дока | №4 (если режим правки добавит ключи в **nav**-док, а не контекстный); №3 если «колокольчик» попадёт в `FlowDock` |
| `SheetCloseContractGuardTests` (6) | внутри `FlowSheet` нет `close`-иконки, «×», `*-close` | №2 (круглая «назад»/«закрыть» в шапке карточки, если названа/сделана как close) |
| `DetailSheetExitKeyGuardTests` (2) | выход detail-шторки — «Назад» + `back-arrow`, построен `DockKey.Exit` | №2 (кнопка «назад» в шапке вместо дока) |
| `DockLifetimeGuardTests` (2) | кто `Dock.Enter` — тот `Dock.Exit` | №2, №4 (режим правки + карточка раздела одновременно) |
| `DockBottomReserveGuardTests` (8) | `--dock-h`/`--dock-fade-*`: у тела со статичным контентом резерв = `--dock-fade-h` | №1, №2 (полноэкранное фото и карточка над доком), №7 |
| `CanonNoFillGuardTests` (1) | `.dk-key*`, `.adk` без заливки `--take` | №2 (круглые залитые кнопки — если они стилизуются как `.dk-*`; *другие классы guard не видит*) |
| `CanonStatusNoPillGuardTests` (1) | селекторы со словом «status» без `border-radius ≥ 20px` + фон | №2 (плашка-подпись, если называется `*status*`) |
| `FullWidthButtonGuardTests` (1) | `*-btn`/`*-cta` без `width:100%` | №3 (нижняя панель гостя) |
| `TokenAllowlistGuardTests` (3) | в CSS компонентов — только токены, определённые в теме | №10 (новые токены шрифтов), №1 (новые токены оверлея) |
| `DesignTokenDocFidelityGuardTests` (2) | `design-tokens.md` не расходится с `radzen-theme.css` | №10 |
| `InkContrastGuardTests` | muted-лестница чернил ≥ AA на `--paper` | №1 (текст поверх фото — статический guard его **не видит**), №7 (серифный заголовок) |
| `FlowCardSizingGuardTests` (4) | `--accent` задаёт высоту; нет пиксельных min-height/48px аватаров | №7 |
| `AssistRowDetailBudgetGuardTests` (2) | `Detail` у `AssistRow` ≤ 40 символов uk | №2 (если подпись раздела уезжает в `Detail`) |
| `ScopedCssBorrowGuardTests` (3) | класс из чужого `.razor.css` в чужой разметке | №5 (единый компонент профиля, перенос разметки между файлами) |
| `DeadComponentGuardTests` (1) | компонент, который никто не монтирует | №5 (старые `Profile`/страницы после слияния) |
| `PublicChromeOwnershipGuardTests` | страницы `LandingLayout` не рисуют свою шапку/подвал | №3 |
| `PublicFunnelLandingLayoutGuardTests` | `/p`, `/s`, `/pages` — только на `LandingLayout` | №3 |
| `PageSpecRouteGuardTests` | каждый route в `pages/*/spec.md` существует | №5, №6 (удаление/слияние маршрутов) |
| `SitemapDocCoverageGuardTests` | множество `@page` = множество маршрутов в `sitemap.md` | №5, №6 |
| `WebUiCanonCitationGuardTests` | `verified:`-пометка без цитаты кода — падение | любые правки канона |
| `FontAttributionGuardTests` (`tests/Architecture/`) | каждый `.woff2` в `wwwroot/fonts` имеет нотис/лицензию | №10 |
| `NoKanjiInUiGuardTests` | в UI нет иероглифов (бренд-марка «flow») | №10 (если вернётся kanji-подмножество — наоборот, не сломает) |
| `ThemeSingleCarrierGuardTests` | один носитель темы (cookie + `theme.js`) | №1 (если хедер получит свою тему над фото) |
| `ReconnectModalShipsNoTextGuardTests` | баннер переподключения не отдаёт текст в HTML | — (но затрагивает любой `App.razor`-шаблон) |
| `HoverGuardTests`, `FlowSegmentedTouchTargetGuardTests`, `SystemPageTouchTargetGuardTests`, `CanonInputSizeGuardTests` | hover — только pointer; touch-target ≥44px; input ≥16px | №2, №8 (круглые кнопки, веер) |
| `FeedAssistRoutingGuardTests`, `FeedTerminusGuardTests`, `FeedGroupPolicyProGatedIdsGuardTests`, `FeedHostGuardTests` | `/discover` — единственный вход assist; terminus — последний элемент ленты; Pro-ячейки | №8 |
| `MasterDetailFadeBufferGuardTests` | фейд в шторке master ≤60% | №2, №7 |

### 4.2 Компонентные (bUnit, `tests/Component/FlowOS.Tests.Component/`, всего 530 файлов)

| Тест | Что проверяет | Ломает |
|---|---|---|
| `ProfileComponentTests` (14) | инициал/фото, `OwnMode_WithEditHref_ShowsSingleEditButton`, `OwnMode_NeverRendersAnyLocationEditingAffordance`, `Student_HasNoGallery_EvenWhenRefsSupplied`, `PeerMode_HasNoEditAffordances`, `NeverRendersTrust`, `RendersTheAmbientNebulaLayer_BehindTheHeroContentWrapper` | №1, №4, №5 |
| `ProfileEventRowTests` (7) | фокус, squircle/circle, «No capacity dots, no chevron» | №7 |
| `ProfileHeroStudioFaceTests` (1), `StudentProfileMembershipTests` (5) | лого студии в строке; «Всі заняття» link-row, факт-строка абонемента | №5, №6 |
| `PractitionerPublicProfileAuraTests` (28) | аура, follow/share, sticky CTA «бронює перше заняття», бейджи пробного | №3 (нижняя панель), №9 |
| `PersonalInfoSettingsBodyTests` (35) | instant-apply: имя/город/bio/соцсети/аватар; `ChangingCity_WithBothFacets_CommitsThroughBothClients` | №4, №6 |
| `SettingsRingFlushTests` (5) | кольцо настроек sticky, flush, hairline снизу | №6 («без кольца сверху») |
| `FlowRingTests`, `FlowRingGestureTests`, `FeedPageRingCountTests` | поведение кольца | №6, №8 |
| `FlowDockMenuTests` (11), `LauncherSheetTests` | «Меню» поднимает шторку; контекстный док без «Меню» | №2, №4 |
| `FlowRoleBadgeTests` (14), `FlowAccountMenuTests` (11) | бейдж роли, переключение facet, аватар как триггер | №1 (хедер), №5 |
| `FeedPageTests`, `FeedPagePaymentsTests`, `FeedPageItemDeepLinkTests`, `FeedHeaderSearchTests`, `FlowFeedComponentsTests` | поведение ленты, поиск, период | №7, №8 |
| `FlowCardTests`, `CalendarDayRowTests`, `FlowCalendarTests`, `AssistRowTests` | вид строк | №7 |
| `PractitionerDirectoryPageTests`, `StorefrontDiscoveryGraphTests` | каталог, граф публичных переходов | №8, №5 |
| `PageTitleSuffixTests` | разделитель «—» в `<PageTitle>` | — |

### 4.3 E2E и скриншотные (`tests/UI/FlowOS.UI.E2E.Tests/`, не входят в гейты)

| Тест | Что проверяет | Ломает |
|---|---|---|
| `CanonComputedStyleTests` | `.lf-input` ≥16px; `.dock` без `box-shadow`, с `backdrop-filter` (`:27-127`) | №2, №10 |
| `VisualRegressionTests`, `SeededPageBaselineTests`, `BrandAlignmentBaselineTests` | попиксельные базлайны (2% порог) — в т.ч. `/practitioner/profile` (`BrandAlignmentBaselineTests.cs:81-96`), 5 профилей × 2 темы | №1, №6, №7, №10 — **любое** визуальное изменение |
| `TouchTargetTests`, `AccessibilityTests` (axe) | ≥44px; доступность (в основном `/account/*`, `/admin/*`) | №2, №8 |
| `FeedHoverLineTests`, `FeedBottomFadeGeometryTests`, `CalendarHoverLineTests` | линия строки при hover; геометрия фейда | №7 |
| `NavSmokeTests`, `Infrastructure/FoldedRoutes.cs` | редиректы свёрнутых маршрутов (`:24-41`) | №5, №6 (добавление/удаление маршрутов) |

### 4.4 Скрипты проверки и хуки

| Что | Зависит от | Ломает |
|---|---|---|
| `.claude/skills/verify/scripts/claims.js` | селекторы `.dk-act--save`, `.dk-act--danger`, `.dk-key`, `.fc-card`, `.pf-nebula` (`:197,230,252,382,1598`) | №4, №7 |
| `.claude/skills/verify/scripts/check-drift.js` | наличие этих селекторов в дереве | №1–№8 |
| `shot-all.js`, `cdpshot.js` | `/me/profile` в манифесте (`shot-all.js:39`), `.disc-gate …` гейт-проход (`_cdp.js:267-284`) | №8 (замена гейта) |
| `.claude/hooks/canon-remind.py`, `flowos ui canon-check` | наличие спеки/макета на каждую правку `src/Web/**` | все пункты (процесс) |
| `scripts/canon-check-staleness.ps1` | `verified:`+цитата в Discrepancy-пунктах (`README.md:60-65`) | любые правки |

---

## 4a. Ленты и элементы лент (для фильтра и поиска)

### 4a.1 Все ленты

Единый экран-ленты — **`/me/feed`** (`FeedPage.razor`, 3446 строк, layout `StudentMeLayout`). Набор ячеек определяет `FeedGroupPolicy.Resolve` по роли
(`FeedGroupPolicy.cs:193-447`), порядок — `*RankOrder` (`:470-522`), окно — `FeedWindowPolicy.For` (`FeedWindowPolicy.cs:44-80`), сортировка — по `FeedTime`
(время вперёд сверху, прошлое снизу: `component-canon.md:537`).

**Пагинации и бесконечной прокрутки у ленты нет.** Лента — окно по времени (`page-canon.md:211-213` «bound the window, don't scale the filter»);
`Take`/лимитов в `Feed/*FeedSource.cs` нет (`grep Take(` — пусто); ограничения сидят в запросах модулей (например `GetNewStudents` Take=20 — комментарий `FeedGroupPolicy.cs:273`).
Исключение — публичные списки с «Показати ще» (каталог, сессии на `/p`).

| Ячейка (uk) | facet | `FeedRole` | Окно | Ось «зараз» / период | Под-виды | Элемент |
|---|---|---|---|---|---|---|
| **Актуальне** (`actual`) | все три | Student/Teacher/Host | `now−12h … now+7d`, ближайшие (`FeedWindowPolicy.cs:46-48`, #6833) | да | — | `FlowCard`; повторы серии → «ще N» (`FeedSeriesCollapse`) |
| **Навчання** (`enrollments`) | Student (чистый) | Enrollments | forward-default `now…+90d`; backward-роль в фильтре (`FeedFilter.cs:30-34`) | да | — | `FlowCard` (EnrollmentFeedItem) |
| **Досліджуйте** (`discover`) | Student (чистый) | Discover | `now…+90d` | **нет** (Timeless, `FeedDayMarkerRule.cs:24-31`) | — | `FlowCard` (человек, не слот: `DefaultActiveFeedStore.cs:471-487`) |
| **Обране** (`favorites`) | Student, Teacher, Host | Favorites (+ StudentInterest `view=interest`, follows) | `now…+90d` | нет (Timeless) | interest · follows | `FlowCard` |
| **Розклад** (`schedule`) | Teacher | Teacher + Spaces + Slots | `now…+90d` / `±90d` | да | Відкриті · Простори(вільні) · Усі | `FlowCard`, `AssistRow` («Додати подію») |
| **Розклад** (`studio`) | Host | Host + Slots | `±90d` | да | Відкриті · Чернетки · Усі | `FlowCard`, `AssistRow` |
| **Учні** (`new-students`) | Teacher | NewStudents | `now…+90d`, Take=20 | нет (Timeless) | — | `FlowCard` (NewStudentFeedItem) |
| **Оплати** (`payments`) | Teacher, Host | Payments | `now−90d … now` | да (backward) | — | `FlowCard` (PaymentFeedItem) |
| **Бронювання** (`bookings`) | Teacher, Host | Bookings (+Waitlist `view=queue`) | `±90d` | да | Бронювання · Черга (· Інтерес у Teacher) | `FlowCard` |
| **Клієнти** (`clients`) | Host | Clients | `now−365d … now` | да (backward) | — | `FlowCard` (ClientFeedItem) |
| **Замовлення** (`orders`) | Host (Pro) | Orders | `now−90d … now` | да (backward) | — | `FlowCard` |
| **Абонементи** (`memberships`) | Host | Memberships | `±90d` | да | Видані (каталог → `/settings`) | `FlowCard` |
| **Повідомлення** (`notifications`) | Host | Notifications | `now−90d … now` | да (backward) | — | `FlowCard` (NotificationFeedItem) |
| **Викладачі** (`practitioners`) | Host | Practitioners | `now…+90d` | нет (Timeless) | — | `FlowCard`; деталь — `PractitionerDetail` |
| **Оренда** (`host-leases`) | Host | HostLeases | `now…+90d` (backward-роль) | да | — | `FlowCard` (HostLeaseFeedItem) |
| **Простори** (`studio-relations`) | Teacher | LeasedHalls (+CollaborationRequests) | `now…+90d` | да | Запити · Оренда | `FlowCard` |
| **Довіра** (`trust`) | Teacher (приватно) | Trust (+TrustHistory `view=history`) | история `now−365d … now` | нет (Timeless для «Підсумок») | Підсумок · Історія актів | `FlowCard` (Trust*FeedItem) |
| Досягнення (`achievements`) | — (скрыта #6945) | Achievements | `now−90d … now` | да | — | `FlowCard` |

(Источники: `FeedGroupPolicy.cs:193-447`, `FeedWindowPolicy.cs`, `FeedDayMarkerRule.cs:24-31`, `FeedFilter.cs:30-34`; подписи — `PublicResource.uk.resx` `Feed.Group*`.
Точные окна `Student/Teacher/Host` для «Обране», «Навчання», «Простори» — по умолчанию `_ => (now, now+90d)` (`FeedWindowPolicy.cs:~76`); **не проверял**, переопределяет ли их конкретный источник.)

Остальные списки:

| Список | Маршрут / файл | facet / layout | Источник | Сорт./лимит | Фильтры и поиск | Состояние в URL / хранение |
|---|---|---|---|---|---|---|
| **Календарь** (месяц/неделя) | `/calendar` · `CalendarPage.razor` + `FlowCalendar` | все, `MainLayout` | тот же `IActiveFeedStore.GetAggregateLoader` («Актуальне»-лоадер, произвольный диапазон) | по дню | `FlowSegmented` режимов; range-pick; поиск нет | `?date=` (`component-canon.md:558`) |
| **Каталог преподавателей** | `/practitioners?feed=teachers` · `PractitionerDirectoryPage.razor` | анонимно, `LandingLayout` | `IDiscoverClient.SearchPractitionersAsync` (запрос `pageSize+1`) | `_pageSize` шагами `PageStep`; «Показати ще» (`:212`) | имя (`?q=`), город (`?locality=`), дисциплины (`?disciplines=`); сервер | **URL** (`:334-344`); не сохраняется |
| **«Де навчають»** | `/practitioners?feed=studios` · тот же файл | то же | `IPublicStudioDirectoryClient.GetListableStudiosAsync(size, locality)` | `_studiosPageSize`; «Показати ще» (`:288`) | только город | URL |
| **Занятия студии** | `/s/{slug}/classes` · `StudioClassesPage.razor` | анонимно | `IPublicScheduleClient` | окно 30 дней (agenda), неделя/месяц | преподаватель · дисциплина · зал (client-side, `:166-181`); вид Agenda/Week/Month | локальное состояние (query-параметров не нашёл — *не проверено*) |
| **Студия — публичная** | `/s/{slug}` · `StudioPublicHomePage.razor` | анонимно | `IStudioPublicHomeClient` | `UpcomingSlotLimit = 5` (`StudioPublicHomeClient.cs:113`) | нет | — |
| **Преподаватель — публичная** | `/p/{slug}` · `PractitionerPublicProfilePage.razor` | анонимно | `IPublicScheduleClient` (cap 20 → показать 5 + «ще») | по времени | нет | локальное |
| **«Де викладає» / «Заняття в студії»** | `/practitioner/profile` | Teacher / Host | `ProfileHeroClient` (`EventListLimit = 8`, `:32`) | новые сверху, группы по месяцам | нет | — |
| **Списки настроек** | `/settings?active=…` | по facet | `*SettingsBody` через `AssistRow` | по телу | «Люди»: сегмент связи + сегмент состояния (`PeopleSettingsBody`, #7154) | `?active=` |
| **Поиск в хедере** | любая страница | все аутентифицированные | `CrossFeedSearch.SearchAsync` — по всем ячейкам роли, в дочернем DI-scope | `TopPerCell = 3` | текст по Title/StudioName/InstructorName | `/me/feed?group=…&q=…` |
| **/discover** | `DiscoverPage.razor:2` | auth | редирект → `/me/feed?group=discover` | — | — | — |
| **/me/feed** | `FeedPage.razor:2` | см. выше | см. выше | см. выше | период + `?q=` | `?group=`, `?view=`, `?item=`, `?client=`, `?q=` (`:1566-1596`); период — `feed-prefs.js` |

### 4a.2 Все виды элементов

| Компонент | Файл | Где | Поля (eyebrow · заголовок · деталь · время · …) | Действие по тапу | Состояния |
|---|---|---|---|---|---|
| `FlowCard` | `Shared/FlowCard.razor` (424) | `FeedPage` (26 тегов), `FlowCalendar` (неделя) | студия (eyebrow) · **имя преподавателя** (essence) · практика/локация · время справа · вместимость (6 точек) · цена · аватар+аура; `Depth`, `HideEyebrow`, `ShowSource`, `Stream` | `OnOpen` → detail-шторка (`FlowMasterDetail`) | focus «зараз», depth 1-4, прошедшее («Відбулося»), `Completed` — *частично, см. `FlowCardPastMarkSubjectLawTests`* |
| `AssistRow` | `Shared/AssistRow.razor` (142) | 20 файлов | иконка/`ImageSrc` · `Context` · `Title` · `Detail` (≤40) · `Trailing` | `Href` / `OnClick` / `Static` | `Static`, `Menu`, `Submit` |
| `ProfileEventRow` | `Shared/ProfileEventRow.razor` (108) | `PractitionerProfilePage`, `StudentDetail` | контекст · заголовок · деталь `d MMM · HH:mm · N/M присутні` · `Trailing` | `Href` → `/me/event/{id}` | `Completed` «✓ Відвідано» |
| `CalendarDayRow` | `Shared/CalendarDayRow.razor` (115) | `FlowCalendar` day-panel | eyebrow · деталь · время · тип · источник | `OnOpen` | — |
| `PublicClassCard` | `Shared/PublicClassCard.razor` (89) | `/s`, `/s/classes` | название · преподаватель · время · цена · вместимость · статус | ссылка на бронь | `BookingOpen`, `Open/Full/…` (`PublicClassStatus`) |
| строка каталога `pd-row` | inline | `/practitioners` | аватар 36 · имя · до 10 дисциплин цветом элемента · `›` | `/p/{slug}` | — |
| строка студии `pd-row--studio` | inline | `/practitioners` | лого squircle · имя · город · `›` | `/s/{slug}` | — |
| `TeacherRow` | inline | `/s` | аватар 36 · имя · «орендує зал» | `/p/{slug}` (если Active) | — |
| `pub-session-row` | inline | `/p` | название · студия · время · цена · метка пробного | `/s/{slug}/book/{id}` | cap + «показати ще» |
| detail-шторки | `EventDetail`, `StudentDetail`, `SpaceDetail`, `PractitionerDetail`, `PaymentDetail`, `DebtDetail`, `CreditDetail`, `RentChargeDetail`, `HostLeaseDetail`, `MembershipDetail`, `OrderDetail`, `BookingDetail`, `SlotDetail`, `ClientDetail`, `CrmClientDetail`, `WaitlistDetail`, `EnrollmentDetail`, `SessionInterestDetail`, `CollaborationRequestDetail`, `LearningPathDetail` | `FeedPage` | один грамматический шаблон — `DetailSheet/spec.md` | действие на доке | loading/error по типу |

**Дубли одного типа элемента, нарисованного по-разному:**

| Тип | Реализации |
|---|---|
| **Занятие** | `FlowCard` (лента) · `CalendarDayRow` (день календаря) · `ProfileEventRow` (профиль, прошедшее) · `PublicClassCard` (`/s`) · `pub-session-row` (`/p`) · `WeekRow`/агенда-строка (`StudioClassesPage`) · `SpaceDetail`-hero (свободное) |
| **Человек (преподаватель)** | `FlowCard` person-focus · `pd-row--person` · `TeacherRow` · `PractitionerDetail`-hero · `StudentDetail`-hero · `in-card` (викладач студии) · `FlowAccountMenu`-триггер |
| **Студия** | `pd-row--studio` · `pub-studio-row` · `ProfileEventRow Focus=Studio` · eyebrow в `FlowCard` · hero `/s` |
| **Абонемент** | `AssistRow` на `/me/profile` · строка плана на `/s` · `MembershipDetail` · `MembershipPlansSettingsBody`-строка |
| **Приміщення** | `pf-hall-chip` · карточка `rm-*` · `hall` в `VenuesPage` · фото в галерее `/s` |

### 4a.3 Гейты и предпочтения

| Гейт | Файл | Кого блокирует | Что требует | Куда ведёт |
|---|---|---|---|---|
| **ключ аккаунта** (телефон, DEC-116 (ruling 3 is DEC-117's)) | `MainLayout.razor` (`_keyGateRoute`, `:93,141,414`), `SettingsPage.razor:308-309` | любой аккаунт без подтверждённого идентификатора | привязка телефона | `/settings?active=security` |
| **new-account name** (DEC-121 (its SMS-only ruling 2 is DEC-122's)) | `SettingsPage.razor:311-312` | аккаунт по телефону | имя | `/settings?active=profile&gate=new-account` |
| **дисциплины студента** | `StudentMeLayout.razor:25-50`; `SettingsPage.razor:323-326` | «чистый» ученик (не Teacher, не Host) | ≥1 дисциплина (`StudentProfile.IsOnboardingComplete`, `StudentProfile.cs:39`) | `/settings?active=disciplines` |
| **дисциплины практика** | `PractitionerGateLayout.razor:32-42`, `PractitionerGateState.cs:13-18` | Teacher с профилем `Draft` и 0 дисциплин | дисциплины | `/settings?active=teach-disciplines` |
| **дисциплины простора** | `AdminDisciplineGateLayout.razor`, `AdminDisciplineGateState` | Host без `place_characteristics` | welcomed-дисциплины | `/settings?active=space-disciplines` |

**Где хранятся и кто читает предпочтения ученика** (`StudentProfile.DisciplinePreferences`, `StudentProfile.cs:19`):

| Читатель | Что делает | Файл |
|---|---|---|
| лента «Досліджуйте» | **жёсткий фильтр** (`#2500`) — пустой список → ничего для практика, у ученика — зависит от `PractitionerDiscoveryFeedSource` (*поведение при пустом списке не проверено*) | `DefaultActiveFeedStore.cs:471-487` |
| аура профиля | вес по мастерству; «declared base + mastery» | `ProfileHeroClient.cs:174-181` |
| строка «дисциплины» в hero студента | имена | `ProfileHeroClient.cs:199-201` |
| гейт | `IsOnboardingComplete` | `StudentOnboardingState.cs:12-17`, `StudentMeLayout.razor:47` |
| настройки | редактор | `StudentDisciplinesSettingsBody.razor:72,115,137` |
| уведомления/рекомендации | *не проверял* (`StudentDisciplinePreferencesSet` — доменное событие, `StudentProfile.cs:109`; подписчиков не искал) | — |

**Что сломается, если гейт заменить сохранённым фильтром.**
(1) `StudentMeLayout` перестанет выталкивать пустого ученика в настройки → страницы `/me/*` откроются без дисциплин; `Досліджуйте` — «A narrowing names itself» требует сообщения «Фильтр: …» (`page-canon.md:229-231`).
(2) Хранилище должно остаться на аккаунте: поле читают аура (`ProfileHeroClient`), лента Discover и сид-сценарии (`DemoStudent*Scenario`).
(3) Гейты Teacher/Host — **другой смысл** (что человек преподаёт / что принимает простор), это не фильтр; заменить их нельзя.
(4) Тесты: `StudentOnboardingState`, `SettingsPage` gate-ветки, `NavDockThreeKeysGuardTests` (док блокируется `ShellGate.HardGateActive` — `FlowDock.razor:28`), `claims.js` `passDisciplinesGate` (`_cdp.js:267-284`).
(5) `docs/ui/pages/settings/spec.md:26,326`: «The disciplines gate stays; a future feed-discipline-filter will replace it (#6959, backlog)».

### 4a.4 Поиск

| Поиск | Что ищет | Где реализован | Как показывает |
|---|---|---|---|
| **глобальный (хедер)** | сначала ячейки по имени (из дескрипторов кольца, без загрузки), по Enter — строки всех ячеек, сгруппированных по ячейке | `FlowHeaderSearch.razor`, `CrossFeedSearch.cs:21-60`, `FeedFilter.MatchesText` | панель с `TopPerCell = 3` + «усі ›» → `/me/feed?group=…&q=…` |
| **в ленте** | `?q=` — клиентский фильтр по загруженному окну | `FeedPage.razor:1578`, `FeedFilter.cs:10-14` | отдельного поля нет; поле хедера остаётся открытым и держит фильтр |
| **каталог** | имя (сервер, по `?q=`), город, дисциплины | `PractitionerDirectoryPage.razor:80-126,519-528` | список + «Показати ще» |
| **занятия студии** | клиентский фильтр по преподавателю/дисциплине/залу | `StudioClassesPage.razor:166-181` | панель-popover (`.cls-filter-panel`, §4d «Anchored dropdowns are not sheets») |

**Один запрос для «искать в этой ленте» и «искать всюду»?** Да, по построению: `CrossFeedSearch` вызывает **те же загрузчики и то же окно** (`FeedWindowPolicy`) и тот же предикат (`FeedFilter.MatchesText`) — это сказано в коде как требование честности
(`FeedFilter.cs:5-9`, `FeedWindowPolicy.cs:3-8`). Разница только в области: одна ячейка против всех, доступных роли. Публичный каталог — **другой механизм** (серверный поиск по имени), и сводить его с лентой без нового API нельзя.

### 4a.5 Вывод по фильтру

Для единого компонента (одна кнопка → категории → выбор; поиск как категория; дисциплины и город — общие, остальное — по экрану):

**Какие ленты получат его без изменений бэкенда.** Все ячейки `/me/feed`: период и текст — клиентские предикаты над уже загруженным окном (`FeedFilter.cs`).
Новых параметров запроса не требуют: «период», «текст», «под-вид» (`view=`) — уже есть. Календарь использует тот же лоадер.
**Нужны новые параметры/запросы:**
- **Дисциплина** на ленте — сейчас её нет ни как фильтра, ни как поля `IEventFeedItem` (есть `DisciplineElement` как цвет); `FeedFilter` её не знает → нужен либо новый предикат (если поле есть в `IEventFeedItem` — *не проверено*), либо серверный параметр.
- **Город** — у слота/студии есть `AddressLocality` (`Tenant.cs:42`), но в `IEventFeedItem` не вынесен (*не проверено*); каталог фильтрует на сервере (`GetListableLocalitiesAsync`).
- Каталог, `/s/classes`, «Люди» имеют **свои** серверные/клиентские фильтры; чтобы они жили в одном компоненте, нужен общий «контракт фильтра» (набор категорий + значения), а не общий запрос.

**Общий набор категорий:** дисциплины, город, период, текст (поиск). **Специфичные:** преподаватель/зал (`/s/classes`), состояние/связь («Люди»), под-вид (ячейки с `SubViews`), цена/формат (в ленте нет).

**Где хранить выбор.** Сейчас: период — на устройстве (`feed-prefs.js`, по ячейке); дисциплины — на аккаунте (`StudentProfile`); фильтры каталога — только URL.
Для «дисциплины = состояние фильтра, заменяет гейт» хранилище — **аккаунт** (уже есть). Гостю (каталог, `/s`) — URL + устройство. Период ячейки остаётся устройством.

**Порядок внедрения по лентам с наименьшим риском.**
1. Каталог `/practitioners` — фильтры уже на сервере и в URL, без шторок/дока, публичный экран; ломает только `PractitionerDirectoryPageTests` и `pages/practitioners/spec.md`.
2. «Досліджуйте» — единственная ячейка, где дисциплины **уже** жёсткий фильтр (`DefaultActiveFeedStore.cs:471-487`).
3. Ячейки с осью «зараз» (период) — компонент заменяет `FlowFeedToolbar`/period key; `FlowFeedToolbar` и `FeedPage` имеют высоту плашки как инвариант (#3332).
4. Календарь (общий лоадер).
5. Ячейки с под-видами (`§6a-subview`): один компонент должен нести **две оси** (период и под-вид) — самое рискованное.
6. Заменa гейта дисциплин — последней, после того как фильтр умеет держать состояние и называть сужение.

---

## 5. Проверка решений v3 на конфликты с каноном

Обозначения: **совместимо** · **конфликтует** с `<правило, файл:строка>` · **требует изменения канона**.

### №1 Профиль: фото на весь экран, хедер прозрачный поверх фото, сплошной при открытой карточке

**Вердикт: конфликтует; требует изменения канона и оболочки.**

| Что | Правило / факт | Источник |
|---|---|---|
| hero | «frosted avatar over a **nebula aura** … name, role, disciplines …» — фото это *ядро* аватара внутри ауры, не фон страницы | `page-canon.md:117`; `component-canon.md:618-621` |
| «одно лицо» | лицо — фото человека, квадратный кроп (`FlowUpload CropShape.Square`, `FlowUpload.razor:176-179`); для полного экрана нужен другой кроп (портрет) и перезагрузка у всех пользователей | `PractitionerProfile.cs:28-40` |
| sticky-hero | «pinned cluster is avatar + name + role only … opaque» | `components/Profile/spec.md:40`; `Profile.razor.css:28` |
| хедер | `.flow-header` — **строка сетки**, не оверлей; страница в `.flow-content` под ним | `MainLayout.razor:32,85`; `MainLayout.razor.css:6-24` |
| оболочка | `app.css` подстраивает `.flow-content` под страницу (`:has(.pf)` `:2224`); «прозрачный поверх» потребует нового `:has(...)`-правила или режима layout | `app.css:2219-2224` |
| контраст | «content & actions always hold full contrast» — текст/иконки хедера поверх произвольного фото **ничем не гарантированы**; `InkContrastGuardTests` — статический, по токенам, фото не видит | `component-canon.md:22`; `tests/…/InkContrastGuardTests.cs` |
| темы | `ThemeSingleCarrierGuardTests`: хедер получит собственную «тему» над фото (светлые иконки на тёмном фото) — второй носитель темы | `ThemeSingleCarrierGuardTests.cs` |
| резерв | тело профиля резервирует `--dock-fade-h` | `page-canon.md:26`; `Profile.razor.css:10` |

**Совместимые части:** «frosted glass» разрешён для поднятых полупрозрачных поверхностей (`component-canon.md:18` (§0.2)) — подходит для кнопок поверх фото.
**Задевает кроме профиля:** `MainLayout` (все страницы); `FlowAccountMenu`/`FlowRoleBadge`/`FlowHeaderSearch` (должны читаться на фото); `/p` (свой hero, `pub-hero`) — иначе два разных профиля; E2E-базлайн `/practitioner/profile` (`BrandAlignmentBaselineTests.cs:81-96`).

### №2 Справа круглые кнопки разделов с плашкой-подписью слева; раздел открывается карточкой над доком (шапка: круглая «назад», заголовок, действие)

**Вердикт: карточка совместима с §6b/§4d; шапка — конфликтует.**

| Часть | Вердикт | Правило | Источник |
|---|---|---|---|
| карточка над доком, не закрывая его | **совместимо** | «The dock is above the sheet, not under it … stacked **below** the dock … the page's keys stay reachable» | `component-canon.md:460` (§4d) |
| закрывается свайпом/тапом по scrim | **совместимо** | «Every sheet closes by the same two means … neither is a button» | `component-canon.md:433-441` |
| круглая **«назад»** в шапке | **конфликтует** | «The exit key is «Назад» with the `back-arrow` glyph … **on the dock**» · §4d: «never a ×, a header close button» · page-canon §3: «not a ← Назад back-arrow» | `component-canon.md:551`; `page-canon.md:43,324` |
| **действие раздела** в шапке | **конфликтует** | «**Actions live on the dock, never in the body**» · «A detail sheet MUST NOT open another sheet» | `component-canon.md:551,557` |
| круглые кнопки | **требует канона** | «feed-type = squircle … person = circle»; круглая «кнопка-раздел» не описана; «no fills», «plane reserved for dock/FlowPlate» | `component-canon.md:16-22,497` |
| плашка-подпись слева | **конфликтует** | «A rounded `--paper-1` plane is reserved for the dock / FlowPlate … never a content card»; допустим только frosted glass | `component-canon.md:22` |
| касание | совместимо | 44px target, hover только pointer | `component-canon.md:57-62` (§1, §1a); `FlowSegmentedTouchTargetGuardTests` |

**Тесты:** `SheetCloseContractGuardTests` (иконка `close`/`*-close` внутри панели — если «назад» называется иначе, guard **не поймает**, а §6b нарушится), `DetailSheetExitKeyGuardTests`, `DockLifetimeGuardTests`.
**Задевает:** все detail-шторки ленты (`FlowMasterDetail`, 20+ типов) — если карточка станет новым шаблоном шторки; иначе профиль получит **второй** вид шторки рядом с `FlowSheet`.
**Двойственность формулировки:** «карточка над доком» можно прочитать как «карточка перекрывает док» (тогда — конфликт с `component-canon.md:460`) или «карточка поднята над доком, док виден» (совместимо). Нужно уточнить.

### №3 Публичный профиль: разделы витрины + внизу «Записатися» и колокольчик подписки вместо дока для гостя

**Вердикт: совместимо с оговоркой; требует записи в каноне.**

- Гостю дока и не показывают: публичные страницы идут на `LandingLayout` без `FlowDock` (`page-canon.md:547`; `MainLayout` — единственный потребитель `FlowDock`, `MainLayout.razor:111`). «Вместо дока» — это не замена дока, а новая нижняя панель.
- Такая панель уже есть: «**Second public instance — persistent single-action sticky CTA (`/p/{slug}`, #5452)** … a standalone foot action … bounded width (never full-width) … one take-coloured key at NORMAL weight … Absent entirely — not disabled» (`component-canon.md:294-295`; код `PractitionerPublicProfilePage.razor:330-`).
- **Различие с v3:** ключей **два** (книга + колокольчик). §3: «A one-key plate draws no vertical hairline slit … separates ≥2 cells» — допускает две ячейки.
- Колокольчик уже на `/p` — «Слідкувати» (`PractitionerPublicProfilePage.razor:122-130`, `FlowIcon Name="bell"`), но в **тулбаре**, а не внизу.
- `PublicChromeOwnershipGuardTests`: страница авторит **содержимое**; нижняя панель — содержимое, не chrome — допустимо (как #5452).
- Не должно: попасть в `FlowDock` (`NavDockThreeKeysGuardTests`).
- **Для вошедшего пользователя** `/p` тоже на `LandingLayout` — дока нет (`profile-inventory.md` §5.4); «вместо дока для гостя» верно для всех.

**Задевает:** `/s/{slug}` (тот же паттерн для студии, `StudioPublicHomePage`), `/s/{slug}/classes`, `ConversionForm` (первый публичный экземпляр); `PractitionerPublicProfileAuraTests` (sticky CTA — 4 теста).

### №4 Свой профиль: справа приватные разделы роли, под ними «Редагувати» → режим правки на месте; док «Скасувати · Зберегти»; кнопки справа = публичные разделы с карандашом

**Вердикт: механизм совместим с §4a; конфликтует с действующими ратификациями «правка — в настройках».**

| Часть | Вердикт | Правило | Источник |
|---|---|---|---|
| контекстный док «Скасувати · Зберегти» | **совместимо** | «Create = `Скасувати · Створити`. Edit = … `Зберегти`» · `DockContext` с `OnSave/OnClose` | `component-canon.md:268` (§4a «Bottom action dock»); `DockContext.cs:5-27` |
| правка профиля пачкой (Save) | **совместимо с §4a/Profile-spec**, **конфликтует с §5b/#5611** | профиль исторически правился drum'ом с «Закрити · Зберегти» (`components/Profile/spec.md:46`); а **настройки**: «never a second «Зберегти»» | `page-canon.md:154-158` |
| правка **в профиле** | **конфликтует** | «the profile is where a person is SHOWN, settings is where they are EDITED, for every role» (#5602); «#2823: ONE «Edit» button → the §4a drum» | `Profile.razor:6-9`; `PersonalInfoSettingsBody.razor:8-12` |
| режим «на месте» (inline) | **конфликтует с историей** | «Per-field inline editors on the view were retired by #2823 — «one Edit», not scattered affordances» | `components/Profile/spec.md:46` |
| один контекстный док | **требует решения** | `ShellDockState` держит **один** `Current`; карточка-раздел (№2) тоже `Dock.Enter` | `ShellDockState.cs:12-50` |
| вложенность | **конфликтует** | «A detail sheet MUST NOT open another sheet (#2494)» | `component-canon.md:557` |
| аватар | **неоднозначно** | сейчас мгновенный (`Profile.razor:30-50`, `PractitionerProfilePage.razor:325-362`); в «режиме правки» — Save/Cancel или мгновенно? | — |

**Тесты:** `ProfileComponentTests.OwnMode_*`, `PersonalInfoSettingsBodyTests` (35: instant-apply — идут вразрез с батчем «Зберегти»), `DockLifetimeGuardTests`, `FlowDockMenuTests`.
**Задевает:** `PersonalInfoSettingsBody` (переезд/удаление), `/settings?active=profile` как deep-link (`NotificationTarget`, `sitemap`), `NewAccountGateBody` (гейт имени живёт в этой же категории).

### №5 Один компонент для ученика, преподавателя и студии; хост в «Профіль» видит студию; «Інші ваші профілі»

**Вердикт: частично совместимо.**

- **Совместимо:** «One page, two modes … One component gated by who is looking» (`page-canon.md:116`); `Profile.razor` уже один на роли.
- **Конфликт данных:** три агрегата в трёх модулях — `StudentProfile` (Relationships), `PractitionerProfile` (Practitioner), `Tenant` (Platform). Модули друг на друга не ссылаются; сборка — в Web-слое через клиенты (ADR-0014, `ProfileHeroClient`). Студия потребует четвёртого клиента с `IServiceScopeFactory`.
- **«Одно лицо»:** у студии — лого (`Tenant.LogoRef`), у человека — `FlowOSUser.AvatarRef`; «A facet has no face of its own» относится к *роли человека*, студия — место (squircle, `component-canon.md:497`) → совместимо, если студия не называется «facet».
- **Состав:** у студента нет bio/галереи (`StudentProfile.cs:15-38`, `StudentProfilePage.razor:71`); канон это фиксирует (`page-canon.md:118`). «Один компонент для всех» потребует **отменить** «student carries no gallery» или оставить условный показ.
- **Хост без профиля:** сейчас hero строится из человека и tenant (`ProfileHeroClient.cs:73-149`); для «хост видит студию» это естественное расширение — но тогда страница «профиль хоста» меняется с «я» на «моё место».
- **«Інші ваші профілі»:** связывает facet'ы — это функция `FlowRoleBadge` (переключение facet и активация). Дублирование переключателя (`page-canon.md:25-29`: «it alone carries the facet switch») → решение владельца.
- **Тесты:** `DeadComponentGuardTests` (старые страницы), `PageSpecRouteGuardTests`, `SitemapDocCoverageGuardTests`, `ProfileComponentTests`.
- **Задевает:** `FacetRoutes.Profile` (`FacetRoutes.cs:20-23`), `LauncherSheet.razor:253-260`, `ActivateFacetPage.razor:36` (ссылка на `/practitioner/profile`), `FindSpacePage.razor:66`, `TeacherDisciplinesSettingsBody.razor:129`, `MediaLibraryPage`/`EditProfilePage` (`/practitioner/profile/edit`).

### №6 Всё, что видят другие, правится в профиле; настройки — только поведение; без кольца сверху; разделы по ролям

**Вердикт: конфликтует; внутренне противоречиво.**

| Часть | Вердикт | Источник |
|---|---|---|
| «публичное — в профиле» | **конфликтует** с #5602 и §5a; **требует** реверса «profile = shown / settings = edited» | `Profile.razor:6-9`; `page-canon.md:116-117` |
| «настройки — поведение» | **совместимо** с принципом «catalog of what a role OFFERS lives in settings» частично (правило C) | `page-canon.md:223` |
| «без кольца сверху» (всюду) | **конфликтует** на narrow: «Settings groups are a **RING** … narrow: ring + body only» (§5a, §5b); на wide — **совместимо** (правило 5, и уже заявлено) | `page-canon.md:125,159-163` |
| «разделы по ролям» | **совместимо** — уже так: Акаунт · Учень · Викладач · Простір | `SettingsTree.cs:101-139` |
| состав | **противоречие внутри v3** | список «поведение»: «политики, **абонементы**, оренда…», но абонементы **видят другие** (`/s` — `StudioPublicHomePage.razor:272-309`), а канон: «**catalogue of what a role OFFERS lives in settings**» (`page-canon.md:223`). Критерий «видят другие» и перечень не сходятся |

**Что должно переехать из настроек в профиль по критерию «видят другие»** (по `SettingsTree.cs:103-138` и телу):
«Профіль» (имя/фото/город/bio/соцсети), «Профіль простору» (лого, about, галерея, адрес, телефон, GBP, соцсети — часть тела; часовой пояс, вход через Google/Facebook, «Публікація власних подій» — поведение),
«Дисципліни» (3 категории), «Приміщення», «Викладачі» студии, «Сторінки» (публичные), «Плани навчання», «Магазин»/«Абонементи» (публичные каталоги — спорно).
**Остаётся:** безопасность, сповіщення, вигляд, оплаты, підписка, інтеграції, Telegram/Messenger, бронювання/політики, Google Calendar, «Люди»/доступы, публичный фід.
Часть тел (`StudioSettingsBody`, 1270 строк) смешивает показ и поведение — **их придётся разрезать**.

**Тесты:** `SettingsRingFlushTests` (5), `PersonalInfoSettingsBodyTests` (35), `StudioSettingsPageTests`, `SettingsPage` gate-ветки, `FoldedRoutes.cs` (`/me/settings` → `/settings`).
**Задевает:** 124 `*Body`-спеки/маппинг «было→стало» (`pages/settings/spec.md`), `SettingsDeepLinks`, все исходящие `?active=…` (уведомления, e-mail, `NotificationTarget`), `SettingsCategoryCoverageTests` (предложен, не построен).

### №7 Строка списка: время/число слева крупно · название антиквой + контекст · справа состояние; группы — жирной линией; строки — тонкой, тон плотнее к центру группы; фейд сверху/снизу

**Вердикт: конфликтует с законом строки; фейд и разделитель дня — совместимы.**

| Часть | Вердикт | Правило | Источник |
|---|---|---|---|
| время слева крупно | **конфликтует** | person-focus: «left column stacks three lines **beside the accent**» (аватар — «tuning fork», он задаёт высоту); время — в правой колонке `.fc-right/.fc-rtime` | `component-canon.md:496,498`; `FlowCard.razor.css:400-415` |
| название антиквой | **конфликтует с токенами строки** | `.fc-title` = `--sans` 600 (`FlowCard.razor.css:290-292`); серифом набраны имена в hero, не строки; §6a-ink «hierarchy by SIZE and WEIGHT» | `component-canon.md:536` |
| исчезновение аватара | **конфликтует** | лицо — «the trust signal»; `CorePortion 0.85` «at everyday sizes (feed cards …) the person's face or initial *is* the trust signal» | `component-canon.md:620` |
| «толстая линия между группами» | **частично**: day-divider уже есть; «жирная» — нет в каноне | divider — «the ONLY place a date appears» (#6862); `FeedNowMarker` — единственная take-lit 2px линия | `FeedDayMarkerRule.cs:8-18`; `component-canon.md:499` |
| «тон линии плотнее к центру группы» | **конфликтует** | #5941 **убрал** «centre-lit converging border»: «each row is now one quiet even `--line-1` hairline»; §0.2 «never by a divider line» | `component-canon.md:499,19` |
| фейд сверху/снизу | **совместимо** | «opaque horizontal gradient … never a `mask`»; «fade (not blur)» над доком | `component-canon.md:533`; `page-canon.md:26` |
| состояние справа | **совместимо** | right column уже: время · вместимость · `Completed` | `FlowCard.razor.css:400-420` |

**Тесты:** `FlowCardSizingGuardTests` (4: `--accent` задаёт высоту, нет `min-height:72/80px`, 48px аватар), `FlowCardTests`, `FeedHoverLineTests` (E2E), `InkContrastGuardTests`, `DockBottomReserveGuardTests`, `MasterDetailFadeBufferGuardTests`.
**Задевает:** все 26 `FlowCard`-сайтов `FeedPage`, `FlowCalendar` (неделя), `CalendarDayRow` («тот же закон»), `ProfileEventRow` (тот же закон), `AssistRow` (эталон «assist row = feed row»).

### №8 Фильтр: одна круглая кнопка → веер категорий → карточка выбора; поиск — категория; дисциплины ученика = сохранённое состояние фильтра (заменяет гейт)

**Вердикт: частично совместимо.**

| Часть | Вердикт | Источник |
|---|---|---|
| одна кнопка-фильтр | **зародыш есть**: 44px `filter`-ключ периода, «lit while a period is narrowed» | `component-canon.md:517`; `FlowFeedToolbar.razor:30-36` |
| веер категорий (радиальный) | **требует канона**: choice-контролы — `OptionPicker` (Static/Inline/Sheet по числу опций); «веера» нет; `FlowSelect` retired | `component-canon.md:121` |
| карточка выбора | **совместимо**, если это `FlowSheet` / `OptionPicker` Sheet | §4d, §0a |
| поиск — категория фильтра | **конфликтует**: поиск ратифицирован владельцем как **глобальный элемент хедера** (`[search]` слева от колокольчика), «belongs to no one page»; `?q=` hand-off | `page-canon.md:25`; `FlowHeaderSearch.razor:1-17` |
| «Пошук is per-surface … never a dock key» | **устарело**, но фиксирует, что поиск не в доке | `page-canon.md:26` |
| дисциплины ученика = состояние фильтра | **совместимо с бэклогом #6959**; хранилище уже на аккаунте; «A narrowing names itself» обязателен | `docs/ui/pages/settings/spec.md:26,326`; `page-canon.md:229-233`; `DefaultActiveFeedStore.cs:471-487` |
| замена гейта | **совместимо только для ученика**; гейты Teacher/Host — иной смысл (§4a.3) | `StudentMeLayout.razor:25-50` |
| плашка фиксированной высоты | **ограничение**: «a plate that changes height moves the whole feed when the ring switches cells (#3332)» | `component-canon.md:514` |
| две оси | **ограничение**: «The plate shows ONE axis at a time» | `component-canon.md:517` |

**Тесты:** `FeedTopOccluderCssGuardTests`, `FlowSegmentedTouchTargetGuardTests`, `FeedHeaderSearchTests`, `FeedPageTests`, `FlowFeedComponentsTests`; E2E `FeedBottomFadeGeometryTests`.
**Задевает:** `/me/feed` (все ячейки), `/calendar`, `/practitioners`, `/s/{slug}/classes`, `PeopleSettingsBody` (сегменты связи/состояния), гейт-страницы.

### №9 Подписка: колокольчик; подписки ученика — раздел профиля и вкладка «Обране»

**Вердикт: совместимо.**

- Колокольчик подписки уже на `/p` (`PractitionerPublicProfilePage.razor:122-130`: `FlowIcon Name="bell"`, `ToggleFollowAsync`, `IFollowClient`), для студий — «Стежити» на `/s` (`#6668`, `StudioPublicHome.TenantId`, `StudioPublicHomeClient.cs:~80`).
- «Обране» — существующая ячейка всех трёх facet'ов (`FeedGroupPolicy.cs:470-522`), с под-видами `interest`/`follows` (`FeedGroupPolicy.cs:81-94`).
- **Путаница в терминах:** в шапке тоже колокольчик, но это **«Сповіщення»** (inbox, `/me/notifications`, `MainLayout.razor:59-69`) — два разных колокольчика с разным смыслом (подписка vs входящие). Иконка `bell` для подписки и `inbox` для входящих сейчас различимы; v3 «колокольчик» в хедере и на `/p` усиливает риск смешения.
- Подписки ученика сегодня в настройках: «Викладачі» (`SettingsTree.StudentPeople`, #7118), т.е. «раздел профиля» = перенос из `PeopleSettingsBody` (`Lens=Student`) — это ещё и решение №6.
- **Тесты:** `PractitionerPublicProfileAuraTests` (follow), `PeopleSettingsBodyTests`, `FeedGroupPolicyProGatedIdsGuardTests` (не затрагивается).

### №10 Cormorant Garamond (имена) + Golos Text (всё остальное) во всём приложении

**Вердикт: конфликтует с эталоном; требует правки токенов, лицензий и эталона.**

| Факт | Источник |
|---|---|
| Эталон **отвергает** Cormorant: «**Cormorant/decorative serifs** — replaced by Mincho (structural, calligraphic)» (раздел «What this deliberately rejects») | `docs/product/design-concept.md:283` |
| Эталон задаёт три шрифта и их роли (Mincho — имена/заголовки/вордмарк; Gothic — UI; Antique — числа) | `design-concept.md:149-158`; `design-tokens.md:135-137` |
| Токены определены один раз | `radzen-theme.css:558-559` (+`--num`) |
| Использование токенов: `var(--serif)` 141 строка/83 файла, `var(--sans)` 308/97, `var(--num)` 83/40 (Components + `wwwroot/css`, без `obj`) | grep |
| Литерал `'Zen …'` вне токенов: 43 файла (CSS компонентов, `app.css`, `EmailLetterPalette.cs:94-95`, hooks/probe-скрипты, `.claude/skills/frontend-ux/references/washi-tokens.md`) | grep |
| 41 `@font-face`, 37 `.woff2` (312 КБ), 5 семейств, Cyrillic из Onest/Spectral | `radzen-theme.css:24-155`; `wwwroot/fonts/README.md` |
| CSP `font-src 'self'` — внешние шрифты запрещены → самохост | `SecurityHeadersMiddleware.cs:106,122,156` |
| Каждый новый `.woff2` → лицензия+нотис, иначе падает guard | `wwwroot/fonts/README.md`; `FontAttributionGuardTests` |
| Письма: свои стеки шрифтов | `EmailLetterPalette.cs:94-95` |
| Service worker кэширует `/fonts/` | `wwwroot/service-worker*.js:52` |
| `design-tokens.md` не должен расходиться с темой | `DesignTokenDocFidelityGuardTests` |

**Что не сломается технически:** обе пары имеют кириллицу; смена токенов центральна (одно место); в Cyrillic Zen уже заменён Onest/Spectral (`radzen-theme.css:24-31`), т.е. реально кириллицу сейчас рисуют не Zen-шрифты.
**Что надо сделать вручную (по чтению):** заменить `@font-face`, лицензии (оба OFL — *не проверял тексты*), эталон `design-concept.md:149-158,283`, `design-tokens.md:135-137`, письма, 43 файла с литералом, `washi-tokens.md`, бренд-вордмарк (`FlowWordmark` — отдельная геометрия, `brand-mark-wordmark-and-spinner.md`), E2E-базлайны (все).
**Не проверено:** табличные цифры Golos Text (используются `font-variant-numeric: tabular-nums`, `FlowCard.razor.css:511`); наличие весов 400/500/600/700 в subset'ах; метрики (высота строки) — `--k`-масштаб FlowCard зависит от `line-height`.
**Задевает:** вся программа, включая публичные страницы, письма, OG-карточки (*OG на ImageSharp со шрифтами не нашёл* — `grep FontCollection` пусто).

### №11 Тревог в приложении нет; укрытие и питание — свойства простора; пауза занятия — вручную

**Вердикт: канона и модели нет вообще — это новое, а не конфликт.**
**Ответ владельца (2026-10-12):** «тревог нет» = воздушные тревоги; для них есть специализированные приложения, в FlowOS их не будет. Трактовка «in-app уведомления» снята: колокольчик и входящие остаются. Для «укриття/живлення» и «паузи» остаётся вопрос моделирования (ниже); «питание» — не уточнено.

| Часть | Что в репозитории |
|---|---|
| «тревог нет» | поиск `тривог|air raid|повітрян|укритт|shelter|alerts.in.ua` по `docs src` — **пусто**. Если имеется в виду «воздушная тревога» — такой функции нет, снимать нечего. Если «in-app alerts/уведомления» — есть: колокольчик/inbox (`/me/notifications`, `MainLayout.razor:59-69`), `NotificationRequest`, Telegram, e-mail (`docs/architecture/notification-architecture.md`) → **конфликт** с `page-canon.md:25` («bell … the one glanceable signal worth seeing»). Нужно уточнить |
| «укрытие и питание — свойства простора» | у `Tenant` нет таких полей (`Tenant.cs:36-115`), у `Hall` — только `Equipment` (строка, `Hall.cs:17`) и `DisciplinesWelcomed` (`:31`). «Питание» двусмысленно (еда / электропитание) |
| «пауза занятия — вручную» | у слота нет состояния паузы: `ScheduleSlotStatus` = `Draft=0, BookingOpen=1, Cancelled=2` (`ScheduleSlotStatus.cs:4-9`); мутаторы — `Cancel`, `UpdateTimeRange`, `OpenBooking` (`ScheduleSlot.cs:410,662,692`) |

**Если делать:** новые поля `Tenant` (миграция в схеме `platform`, `UpdateStudioSettings`, `StudioSettingsClient`, `StudioPublicHome`, публичная страница, JSON-LD), новое значение `ScheduleSlotStatus.Paused = 3`
(правило AGENTS.md: enum, сохранённый ординалом, — append-only; *формат хранения статуса не проверял*), события `Schedule*`, уведомление участникам, iCal (`TRC-ICAL-FEED-001`), `FeedSlotMapper`.
**Тесты:** доменные (инварианты `INV-SCH-*`), `FeedSlotMapper`-тесты, публичные страницы.

### №12 Онлайн / офлайн / онлайн+офлайн как формат занятия

**Вердикт: требует изменения домена; UI — вторично.**

| Факт | Источник |
|---|---|
| `ClassFormat { InPerson = 0, Online = 1 }` | `src/BuildingBlocks/FlowOS.BuildingBlocks.Domain/Online/ClassFormat.cs:11-15` |
| «Format fixed at creation (INV-SCH-011)»; «`MeetingLink` present iff Format is Online (INV-SCH-008/009)» | `ScheduleSlot.cs:76-82`; `docs/domain/invariants.md:365,372` |
| хранение: `format` — **строка**, default `InPerson`, **два CHECK-констрейнта** на `schedule_slots` | `docs/domain/decision-log.md:8320` (DEC-163) |
| использований `ClassFormat`: 32 файла (Scheduling, Practitioner, Platform, Web: `DiscoveryFeedSource`, `FeedSlotMapper`, `StudioAnnouncementHandlers` (Telegram)) | grep |
| у `Tenant` и `PractitionerProfile` есть «формат по умолчанию» (`DefaultClassFormat`) | `Tenant.cs:92`, `PractitionerProfile.cs:65` |
| ссылка на встречу «never travels in an event, a shared DTO or a log line»; окно доступа `MeetingLinkUnlockLead` 30 мин | `ScheduleSlot.cs:80-81,88-93` |

«Онлайн + офлайн» (hybrid) = третье значение `Hybrid`; инвариант «ссылка есть ⇔ Online» нужно переписать на «ссылка есть ⇔ Online или Hybrid»; CHECK-констрейнты — миграция;
`EnsureFormatUnchanged` (`ScheduleSlot.cs:555`); события `ScheduleCreated`/`ScheduleUpdated`; публичные страницы/ленты (метка формата), Telegram-анонсы, iCal, фильтр (если «формат» станет категорией фильтра, №8).
**Тесты:** доменные unit-тесты слота (`tests/Unit/Scheduling*`), архитектурные по миграциям (`EveryMigrationHasDesignerGuardTests`), `FeedSlotMapper`.

---

## 6. Итог

### 6.1 Правила канона, которые придётся изменить, и предложенные формулировки

Формулировки — **предложения для обсуждения**, не готовый канон.

| № | Что менять | Где | Предлагаемая формулировка |
|---|---|---|---|
| R1 | Иерархия документов | `README.md:31`, `page-canon.md:6`, `component-canon.md:6` | «Порядок разрешения конфликта: (1) решение владельца с датой в `decision-log`; (2) эталон TRC-*; (3) `page-canon`/`component-canon`; (4) спека страницы/компонента; (5) mockup. Источник токенов — `radzen-theme.css`.» — одна формулировка вместо трёх |
| R2 | «Profile = shown, settings = edited» | `page-canon.md:116-117`, `Profile.razor:6-9`, `PersonalInfoSettingsBody.razor:8-12` | «Всё, что видят другие, правится **на самом профиле** в режиме правки (§4a: контекстный док «Скасувати · Зберегти»); настройки хранят поведение. Поле правится ровно в одном месте.» (#5602 меняет **место**, но сохраняет принцип «одно место») |
| R3 | Профильный hero | `page-canon.md:117`, `component-canon.md:618-622`, `components/Profile/spec.md:40-41` | «Hero — фото человека на всю ширину (ratio …), аура — ореол/подложка; закреплённый кластер — имя+роль. Текст и иконки поверх фото держат AA за счёт тонального скрима (`--paper` градиент), не линии.» |
| R4 | Хедер | `page-canon.md:25` | привести текст к коду (бейдж слева) и добавить режим «оверлей» страницы: «страница может объявить прозрачный хедер; при открытой карточке/скролле он становится сплошным» |
| R5 | Шторка-карточка | `component-canon.md:433-486,551-557` | «Карточка раздела профиля — `FlowSheet`; заголовок — часть тела; **назад — свайп/scrim**; действие раздела — ключ дока (контекстный режим)» (сохраняет §4d, §6b) |
| R6 | Круглые кнопки разделов | `component-canon.md:16-22,497` | описать новый примитив «круглая кнопка раздела»: frosted glass (не fill), 44px, подпись — frosted-плашка; без `.dk-*` класса |
| R7 | Публичная нижняя панель | `component-canon.md:294-295` | «Третий публичный экземпляр §4a: standalone foot action, **до двух** ключей (действие + подписка), hairline между ними (§3); отсутствует целиком, когда действия нет» |
| R8 | Правка пачкой на профиле | `page-canon.md:154-158` (§5b правило 4) | «Правило 4 относится к `/settings`. Профиль в режиме правки — §4a: батч-коммит и док «Скасувати · Зберегти» разрешены» |
| R9 | Настройки без кольца | `page-canon.md:125,159-163` | «На любой ширине навигация настроек — список групп (master) → тело; кольцо отменено» (подтверждает правило 5, распространяет на narrow) |
| R10 | Закон строки | `component-canon.md:496-499` | либо оставить person-focus, либо ввести вторую грамматику «строка-момент» для таймлайн-ячеек: время слева, заголовок, состояние справа — **с аватаром или без**, и назвать, где она применяется |
| R11 | Линии | `component-canon.md:18,499` | «Группы разделяет day-divider; допускается утолщённый вариант (…px, `--line-1`); тон линии не зависит от позиции» (иначе вернуть #5941) |
| R12 | Фильтр | `component-canon.md:514-523`, `page-canon.md:25` | «Фильтр ленты — одна кнопка в плашке; открывает `OptionPicker`-подобный выбор категории. Поиск остаётся глобальным (хедер) **и** доступен как категория, ведущая в тот же `?q=`» |
| R13 | Гейт дисциплин ученика | `page-canon.md` §5, `pages/settings/spec.md` | «Дисциплины ученика — сохранённый фильтр аккаунта; гейт снят; пустой фильтр называет себя (§6 «narrowing names itself»)» (закрывает #6959) |
| R14 | Шрифты | `design-concept.md:149-158,283`, `design-tokens.md:135-137` | замена трёх токенов; удалить «Cormorant … rejects»; список самохостимых семейств в `wwwroot/fonts/README.md` |
| R15 | Формат занятия | `docs/domain/invariants.md` INV-SCH-008/009/011, `decision-log.md` DEC-163 | «Format ∈ {InPerson, Online, Hybrid}; ссылка обязательна ⇔ Online или Hybrid» |
| R16 | Устаревшие места (чистка при любом варианте) | `page-canon.md:26` («Профіль» в destinations; «Пошук is per-surface»), `:118` («Фото/Основне/Дисципліни remain unbuilt»), `components/Profile/spec.md:10,25,41,46` | привести к факту; см. `profile-inventory.md` §6 |

### 6.2 Решения v3, которые лучше адаптировать к канону, чем наоборот, и почему

| № | Адаптировать v3 | Почему |
|---|---|---|
| 2 | Шапка карточки: убрать круглую «назад» и действие из шапки; назад — свайп/scrim, действие — ключ контекстного дока | §4d и §6b — самые «охраняемые» правила (guard'ы, 38 точек `Dock.Enter`, 20+ detail-шторок); шторка профиля иначе станет вторым видом шторки |
| 3 | Принять как есть, оформить как третий публичный экземпляр §4a | совпадает с #5452/#2635; нет конфликта |
| 7 | Сохранить person-focus и аватар; «время слева» — вариант для **таймлайн-ячеек** без человека (Календар/Розклад), не для всей ленты | «лицо — сигнал доверия» (`component-canon.md:620`); `FlowCardSizingGuardTests` |
| 7 | Серифное название — только в hero/деталях, не в строке | `component-canon.md:536` (иерархия размером/весом, один нейтральный ink) |
| 8 | Оставить глобальный поиск в хедере, в фильтре дать «текст» как категорию, ведущую в тот же `?q=` | владелец ратифицировал поиск в хедере (#6172); `CrossFeedSearch` уже единый для «всюду» и «в ленте» |
| 8 | Гейт заменять только для ученика, через #6959 | у Teacher/Host гейт — это «что я веду», не предпочтение |
| 6 | Критерий «видят другие» применять с учётом правила C: каталоги (абонементы, магазин, планы) — остаются в настройках; переезжают описательные поля | иначе v3 противоречит себе (§5 №6) и #6954/#6955/#6956 |
| 1 | Не менять `MainLayout` глобально: ввести режим «оверлей» для страницы профиля через `:has()`-паттерн, уже принятый в `app.css` | оболочка уже так подстраивается (`app.css:2146-2417`) — наименьшее вмешательство |

### 6.3 Порядок изменений, при котором ничего не ломается между шагами

Условные зависимости: **→** «строго после», **‖** «параллельно».

| Шаг | Что | Зависит от |
|---|---|---|
| 0 | **Решения владельца**: иерархия (R1), шрифты (R14), толкование №11 (тревоги/питание), «карточка над доком» (№2) | — |
| 1 ‖ | Чистка устаревшего канона и спек (R16; `profile-inventory.md` §6): нулевой риск, снимает «двойную правду» | 0 |
| 1 ‖ | Поправить мёртвые данные: `AttendedEvents` не строить (`ProfileHeroClient.cs:169-172`) — отдельным PR, без UI | — |
| 2 | Модель данных профиля-студии: клиент сборки (`Profile` для Tenant), без UI | 1 |
| 3 ‖ | Домен: `ClassFormat.Hybrid` (R15, миграция, CHECK, инварианты, события) | 0 |
| 3 ‖ | Домен: поля простора «укрытие/питание», `ScheduleSlotStatus.Paused` (если №11 принято) | 0 |
| 3 ‖ | Шрифты: добавить `.woff2`+лицензии рядом со старыми, переключить 3 токена, прогнать базлайны | 0 (R14) |
| 4 | Компонент профиля «один для трёх» за **default-off флагом** (`docs/process/feature-flags.md`), старые страницы живы | 2 |
| 5 | Режим правки (R8) + контекстный док — на новом компоненте; `PersonalInfoSettingsBody` пока не трогать | 4 |
| 6 | Карточка-шторка раздела (R5) на `FlowSheet` | 4 |
| 7 | Публичный профиль: нижняя панель (R7) | 4 ‖ 6 |
| 8 | Перенос полей из настроек в профиль — **по одному полю**, редирект старого `?active=` (`SettingsDeepLinks`, `FoldedRoutes`) | 5 |
| 9 | Настройки: убрать кольцо (R9) и разрезать `StudioSettingsBody` | 8 |
| 10 | Фильтр: каталог → Discover → период → календарь → под-виды → гейт (§4a.5) | 0 (R12, R13); не зависит от профиля |
| 11 | Hero на весь экран + прозрачный хедер (R3, R4) | 4, 5; **последним** — самый широкий по `MainLayout` |
| 12 | Строка списка (R10, R11) | 0; отдельно от профиля; ломает E2E-базлайны |
| 13 | Выключить флаг, удалить старые страницы, `DeadComponentGuardTests`, sitemap и спеки | 4–9 |

Шаги **10** и **12** независимы от профиля и друг от друга; **3** — независимы друг от друга и от UI.

### 6.4 Риски, которых в решениях v3 нет

1. **Откат/частичная миграция.** Поле, которое переехало в профиль, но ещё лежит в настройках, редактируется в двух местах (§2.1 `profile-inventory.md`). Нужна одна «точка правды» на каждое поле и редирект `?active=`.
2. **Публичная видимость и приватность.** «Правка на месте» делает видимое и приватное соседями на одной странице; приватные разделы справа (v3 №4) на скриншоте/шеринге экрана → утечка. Для гостя и для «Переглянути публічно» нужен единый предпросмотр.
3. **Фото на весь экран — контент-риск.** Любое пользовательское фото теперь hero: модерация, пропорции (сегодня 1:1), качество (кроп на клиенте), размер, CSP `img-src 'self' data:`, OG-карточка.
4. **Доступность контраста** поверх произвольных фото: статический `InkContrastGuardTests` её не гарантирует; нужны скрим и проверка в рантайме.
5. **Один контекстный док на цепь** (`ShellDockState.Current`): режим правки + карточка раздела + detail-шторка одновременно — не определены (стек или приоритет). Сегодня `ExitIfForeign` сбрасывает «чужой» док.
6. **Три источника правды в одном компоненте** (`StudentProfile`, `PractitionerProfile`, `Tenant`): конкурентная правка, частичные ошибки, разные политики прав (`IPlatformOwned` vs `ITenantOwned`), мультитенантность — один компонент пишет в разные агрегаты разными политиками авторизации.
7. **Гейт Teacher/Host путают с фильтром.** Снять гейт ученика безопасно; перенос того же шаблона на Teacher/Host уберёт то, что гарантирует непустой публичный профиль (`PractitionerGateState.cs:13-18`).
8. **Два колокольчика** (подписка vs входящие) — смешение смыслов (§5 №9).
9. **E2E-базлайны и скриншот-скрипты.** `BrandAlignmentBaselineTests`, `VisualRegressionTests`, `claims.js` (`.pf-nebula`, `.dk-act--save`) — не в гейтах, поэтому поломка **не заметна** до ручного прогона; нужен явный план их обновления.
10. **Шрифты и email/OG/PWA.** `EmailLetterPalette.cs:94-95`, service worker кэш `/fonts/`, `font-src 'self'`, лицензии; метрики шрифта сдвинут `--k`-масштаб `FlowCard` и высоту плашек (#3332).
11. **Расширение `ClassFormat`** затрагивает Telegram-анонсы, iCal, Google Calendar-синхронизацию и отчёты — не только UI.
12. **Локализация.** Новые слова («Інші ваші профілі», подписи кнопок, формат «онлайн + офлайн») — `PublicResource.uk/en.resx`, `UserVisibleLiteralGuardTests`, `AssistRowDetailBudgetGuardTests` (≤40 символов).
13. **Производительность.** «Один компонент» грузит сразу 3 клиента + события; сегодня hero собирается в одном скоупе (`ProfileHeroClient.cs:42-150`); ADR-0014 требует отдельного scope на операцию.
14. **Архитектурное правило модулей.** Модули друг на друга не ссылаются; «студия в профиле» допустима только как сборка в Web-слое (`ProfileHeroClient` уже так делает) — любая попытка протащить `Tenant` в `Practitioner` нарушит `ProjectDependencyRulesTests`.

### 6.5 Что я не смог установить

- Поведение `PractitionerDiscoveryFeedSource` при **пустом** списке дисциплин ученика (влияет на №8 «заменяет гейт»).
- Есть ли в `IEventFeedItem` поле дисциплины/города (влияет на фильтр без бэкенда).
- Подписчики `StudentDisciplinePreferencesSet` (уведомления/рекомендации).
- Полные тексты лицензий Cormorant Garamond и Golos Text и наличие нужных весов/табличных цифр.
- Прогон тестов: ни один не запускался; «ломает №» — чтение.
