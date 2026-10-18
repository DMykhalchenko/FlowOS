# Реестр группы D — публичные страницы, бронирование, embed, auth, онбординг

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

Сокращения: `W` = `src/Web/FlowOS.Web/Components`; PI/CI/HO = `docs/ui/redesign/profile-inventory.md`, `canon-inventory.md`, `profile-v3.1-handoff.md`; P1–P10, D11, D11a, D11b — оси и решения из задания. Метки «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Номера строк — на коммите выше; часть строк группа сняла по чтению, главный агент выборочно перепроверил их (см. `../surfaces-inventory.md` §10). Файл — текст отчёта субагента-сборщика группы с минимальной правкой формата; сведение, архетипы, тиры и сводка — в `../surfaces-inventory.md`.


## 0. Главное
1. P4: гостю дока нет — все публичные идут на `LandingLayout` (`Components/Layout/LandingLayout.razor`), `FlowDock` нет. Foot action есть только на `/p/{slug}`: один ключ «Записатись: <дата, время>» (`Public/PractitionerPublicProfilePage.razor:330-337`, CSS `.pub-cta*` `.css:489-549`). На `/s/{slug}` нет совсем; колокольчик/«Поділитись» лежат в теле (`.pub-plate` `.razor:120-167`); на `/s` колокольчик — `.sh-follow` в hero (`StudioPublicHomePage.razor:110-123`).
2. P6: публичных фильтров два — `/practitioners` (только URL) и `/s/{slug}/classes` (только состояние компонента). `/classes` без foot action и без дока.
3. P7: hero на весь экран и прозрачного хедера нет ни на `/p`, ни на `/s`; публичный DTO без главного фото (`PractitionerPublicProfilePage.razor:175-177`); `.lp-nav` sticky, 88% непрозрачный (`Layout/LandingLayout.razor.css:22-29`).
4. Foot action — четыре независимые реализации: `.pub-cta` (`/p`), `.cf-dock` (`/bring-flowos`, `Public/ConversionFormPage.razor.css:121-`), `.fb-dock` (`/feedback`, `Public/FeedbackPage.razor.css:114-`), `.auth-dock` (`wwwroot/css/app.css:417-`); различаются bottom (`0`+padding16 vs `22px`), шириной, z-index (чтение).

## 1. Реестр (ID | маршрут → файл | layout/auth | ракурс | тип/архетип | спека (статус) | mockup | PI/CI | P | тир)
| ID | Маршрут → файл | Layout/auth | Ракурс | Архетип | Спека | Mockup | P | Тир |
|---|---|---|---|---|---|---|---|---|
| D-01 | `/p/{Slug}` → `Public/PractitionerPublicProfilePage.razor:2` | Landing/anon | public | публичная витрина | `p/[slug]/spec.md` (dissolved from spec; trust-boundary) | есть | P4 S (1→2 ключа, колокольчик вниз), P7 S, P8 V, P6 - (D11b), P5 - (личность — название и студия; *не проверено*) | T1 |
| D-02 | `/s/{Slug}` → `Public/StudioPublicHomePage.razor:2` | Landing/anon | public | публичная витрина | `s/[Slug]/spec.md` (built #3629) | есть | P4 S (foot action с нуля), P7 S, P8 V, P6 - | T1 |
| D-03 | `/s/{Slug}/classes` → `Public/StudioClassesPage.razor:2` | Landing/anon | public | публичный список (календарь) | `s/[Slug]/classes/spec.md` (spec-first #2846) | есть | P6 S (поглощение трёх триггеров), P5 S? (`PublicClassCard`/`AgendaCard`), P4 -, P8 V | T1 |
| D-04 | `/practitioners` → `Public/PractitionerDirectoryPage.razor:2` | Landing/anon | public | каталог | `practitioners/spec.md` | есть | P6 S (бар), P5 - (person-focus), P8 V | T1 |
| D-05 | `/s/{Slug}/book/{SlotId}` → `Public/BookingPage.razor:2` (1827 стр.) | Landing/anon | guest+auth | бронирование | `s/[Slug]/book/[SlotId]/spec.md` (scaffolded — pending) | есть (+`verification-6378`) | P4 ! (`.bk-confirm-btn` в потоке), P8 V, P1 - | T1 |
| D-06 | `/events/{SlotId}/book` → `Public/VenuelessBookingPage.razor:2` | Landing/anon+SignInRequired | guest→auth | бронирование без студии | `events/[SlotId]/book/spec.md` (new #6523) | есть | P4 ! (`.vlb-btn`), P8 V | T2 (вариант D-05) |
| D-07 | `/s/{Slug}/buy/{PlanId}` → `Public/MembershipPurchasePage.razor:2` | Landing/anon | guest+auth | покупка | `s/[Slug]/buy/[PlanId]/spec.md` (built #3741) | есть | P4 ! (`.mp-buy`), P8 V | T1 (платёжный путь) |
| D-08 | `/s/{Slug}/shop` → `Public/StudioShopPage.razor:2` | Landing/anon | public | публичный список | `s/[Slug]/shop/spec.md` (new #4765) | есть | P6 - (`product.Category` подпись), P5 V? (карточки), P8 V | T2 |
| D-09 | `/p/{ActorSlug}/pages/{PageSlug}` → `Public/PlatformContentPublicPage.razor:2` | Landing/anon | public | контент | `p/[ActorSlug]/pages/[PageSlug]/spec.md` (scaffolded) | есть | P7 ! (OG `SocialImage.Resolve` `.razor:43`), P8 V | T3 |
| D-10 | `/pages/{TenantSlug}/{Slug}` → `Public/PublicContentPage.razor:2` | Landing/anon | public | контент | `pages/[TenantSlug]/[Slug]/spec.md` (implemented #2227) | есть | P7 ! (OG `.razor:25`), P8 V | T3 |
| D-11 | `/privacy`, `/terms`, `/offer`, `/refund-policy` → `Public/LegalDocumentPage.razor:6-9` | Landing/anon | public | юр. документ | `privacy/spec.md` (new #3540); для /terms,/offer,/refund-policy отдельной — не установлена (есть `platform/legal/spec.md`) | есть | P8 V | T3 |
| D-12 | `/pricing` → `Public/PricingPage.razor:37` | Landing/anon | public | витрина | `pricing/spec.md` (shipped #4151) | есть | P8 V, P6 - | T3 |
| D-13 | `/contacts` → `Public/ContactsPage.razor:13` | Landing/anon | public | контакты | `contacts/spec.md` (shipped #4161) | есть | P8 V | T3 |
| D-14 | `/feedback` → `Public/FeedbackPage.razor:2` | Landing/anon | public | форма + foot action `.fb-dock` | `feedback/spec.md` (new #4153) | есть | P4 ! (дубль примитива), P8 V | T2 |
| D-15 | `/bring-flowos` → `Public/ConversionFormPage.razor:2` | Landing/anon | public | форма + foot `.cf-dock` | `bring-flowos/spec.md` (washi-done #2635) | **нет** | P4 ! (предок примитива; CI §5 №3), P8 V | T2 |
| D-16 | `/data-deletion` → `Public/DataDeletionPage.razor:9` | Landing/anon | public | форма | `data-deletion/spec.md` (new #3855) | есть | P8 V | T3 |
| D-17 | `/embed/s/{Slug}` → `Embed/BookingWidgetPage.razor:9` | `EmbedLayout`/anon, флаг `ReleaseFlags.BookingEmbedWidget` | guest (iframe) | шторка-страница/embed | `embed/s/[Slug]/spec.md` (implemented, dark #7250) | есть | P1 ! (своя шторка, «назад» в шапке `.bw-back`; R5), P4 ! (`.bw-foot`), P6 ? (шаги Discipline/Teacher/день), P8 V | T2 (за флагом) |
| D-18 | `/account/sign-in` → `Account/SignInPage.razor:9` | Account/anon | guest | auth-воронка (дверь) | `account/sign-in/spec.md` (washi-done, DEC-158) | есть (+`verification-5618`) | P4 ! (ключ в потоке), P1 ! (`.auth-sheet` не FlowSheet), P8 V | T2 (D12 ч.3: меняется только шрифт; P1/P4 — вопросы вне T1) |
| D-19 | шторка email `.auth-sheet` в `Account/SignInPage.razor:221-247` | та же | guest | шторка/auth | в sign-in/spec.md | есть | P1 ! (скрим+грип свои) | T2 (D12 ч.3: меняется только шрифт; P1/P4 — вопросы вне T1) |
| D-20 | `/account/register` → `Account/RegisterPage.razor:6` | Account/anon | guest | редирект → `/account/sign-in?mode=register…` | `account/register/spec.md` | есть | - | T3 |
| D-21 | `/account/complete-phone-signup-form` → `Account/CompletePhoneSignupPage.razor:2` | Account/anon | guest | форма/auth (имя+код) | `…/spec.md` (washi-done #5143) | **нет** | P4 - (`AuthSubmit` в потоке) | T2 |
| D-22 | `/account/complete-facebook-signup-form` → `Account/CompleteFacebookSignupPage.razor:2` | Account/anon | guest | форма/auth (email) | `…/spec.md` (scaffolded) | есть | - | T3 |
| D-23 | `/account/forgot-password` → `Account/ForgotPasswordPage.razor:2` | Account/anon | guest | форма/auth | `…/spec.md` (washi-done #5225) | есть | - | T3 |
| D-24 | `/account/reset-password` → `Account/ResetPasswordPage.razor:2` | Account/anon | guest | форма/auth | `…/spec.md` (scaffolded) | есть | - | T3 |
| D-25 | `/account/verify-email` → `Account/VerifyEmailPage.razor:2` | Account/anon | guest | система/`AuthDock` | `…/spec.md` (scaffolded) | есть | P4 ! (`AuthDock`≠foot action) | T3 |
| D-26 | `/account/telegram-signin/waiting` → `Account/TelegramSignInWaitingPage.razor:11` | Account/anon | guest | auth (Telegram-дверь) | `…/spec.md` (shipped #5304) | есть | P4 ! (`AuthDock` 2 ключа) | T2 |
| D-27 | `/activate` → `Account/ActivateFacetPage.razor:2` | Account/Authorize | own | выбор роли | `activate/spec.md` (scaffolded) | есть | P8 V | T3 |
| D-28 | `/account/sign-out` → `Account/SignOutPage.razor:2` | Account/Authorize | own | confirmation/`AuthDock` | `…/spec.md` (scaffolded) | есть | P4 ! | T3 |
| D-29 | `/account/tenant-unavailable` → `Account/TenantUnavailablePage.razor:2` | Account/Authorize | own | гейт/системная | `…/spec.md` (scaffolded) | есть | P4 ! | T3 |
| D-30 | `/account/settings/security` → `Account/SecuritySettingsPage.razor:2` | MainLayout/Authorize | own | редирект → `/me/settings?active=security` (`.razor:14`) | deep-link fallback #1890 | есть | P9 ! (→ группа C) | T3 |
| D-31 | `/onboarding/host` → `Onboarding/HostOnboardingPage.razor:2` | Account/Authorize | own | мастер (4 шага) | `onboarding/host/spec.md` (scaffolded — pending; в спеке «Mockup: none yet», но `mockup.html` есть) | есть | P4 ! (`AuthDock` 2-3 ключа), P10 - | T1 |
31 строка (30 файлов + шторка D-19), 33 маршрута. EnrolSheet/JoinWaitlistSheet на страницах D не используются (`Components/Shared/`, подключены в `FeedPage`, `StudentDetail`, `CrmClientDetail`, `FlowClientPicker`).

## 2. P4 — что внизу сегодня
| Страница | Внизу | Файл:строка | Ключей | Колокольчик |
|---|---|---|---|---|
| `/p/{slug}` | fixed `.pub-cta-wrap > .pub-cta > a.pub-cta-key` «Записатись: d MMM, HH:mm» → ближайшая сессия; только если `_sessions.Count>0` | `PractitionerPublicProfilePage.razor:330-337`; `.css:489-549` | 1 | нет; «Слідкувати» в `.pub-plate`, только вошедшему не-владельцу (`:122-130`, `_canFollow :422`) |
| `/s/{slug}` | ничего fixed; `.sh-actions` (карта·звонок·«Записатися на заняття») в потоке | `StudioPublicHomePage.razor:161-182`; `.css:211-223` | 1-3 в потоке | `.sh-follow` в hero `:110-123` |
| `/s/{slug}/classes` | ничего; футер LandingLayout | `StudioClassesPage.razor` | 0 | нет |
| `/practitioners` | ничего; `.pd-forprac` | `PractitionerDirectoryPage.razor:311-322` | 0 | нет |
| book/buy | ключ подтверждения в потоке (`.bk-confirm-btn`, `.vlb-btn`, `.mp-buy`) | `BookingPage.razor:464`; `BookingPage.razor.css:269` | 1 | — |
| `/bring-flowos`, `/feedback` | `.cf-dock`, `.fb-dock`: `bottom:22px`, `max-width:516px`, blur(12px), radius16 | `ConversionFormPage.razor:79`; `.css:121-`; `FeedbackPage.razor:78`; `.css:114-` | 1 | — |
| auth | `AuthDock` (`.auth-dock flow-bottom-bar`; fixed на мобиле, статичен ≥768) | `Shared/AuthDock.razor`; `app.css:417-` | 1-3 | — |
| embed | `<footer class="bw-foot">` в шторке | `Embed/BookingWidgetPage.razor:241-269` | 1 | — |

Расхождения с R7/D7: два ключа нигде не реализованы; для анонима колокольчика на `/p` нет (`_canFollow` по claim `PlatformActorId`) — куда ведёт колокольчик гостя, неизвестно (связь с HO Q2). «Отсутствует целиком без действия» на `/p` выполнено (`:330`, тест `StickyCta_Absent_WhenNoSessions` `PractitionerPublicProfileAuraTests.cs:328`); на `/s` CTA «никогда не скрывается» (комментарий `StudioPublicHomePage.razor:154-160`). CTA `/s` ведёт на `/s/{slug}/classes` (`:178`), CTA `/p` — в бронь (#5495); `p/[slug]/spec.md:202` называет различие намеренным. Карта и звонок на `/s` лежат в hero в одной группе с CTA (#6926, 2026-10-02) — при переносе CTA вниз они остаются без группы. Hairline между двумя ключами — правило `component-canon.md` §3 (по CI §5 №3); в `.pub-cta` линии нет.
Геометрия (чтение): `.pub-cta-wrap` `position:fixed; bottom:0; padding:0 16px max(16px, env(safe-area-inset-bottom)); z-index:30; pointer-events:none`, плашка `max-width:448px`, padding 6, `background:var(--dock)`, radius16, ключ `min-height:44px`. Резерв: `.pub-shell--has-cta{padding-bottom:var(--dock-h)}` (`.css:546`; не `--dock-fade-h`, комментарий `.css:540-545`); `--dock-h`=`73px + max(env(safe-area-inset-bottom) - 10px, 8px)` (`wwwroot/css/radzen-theme.css:609`). `DockBottomReserveGuardTests` про `FlowDock`, `.pub-cta` в нём по чтению нет. Футер `.lp-footer` после `<main>` перекрывается плашкой (*не проверено*). Cookie-баннер z-index 40 (`Shared/CookieConsent.razor.css:13`), поднимается над `.flow-bottom-bar` через `--consent-floor` (`radzen-theme.css:~721`) — для `.pub-cta-wrap` без этого класса, по чтению, не срабатывает (*не проверено*). Landscape 844×390: медиа-запросов на `.pub-cta*` нет; плашка ≈72px из 390 (~18%) поверх sticky-хедера 56-64px (*не проверено*). Тесты: `PractitionerPublicProfileAuraTests` (4 `StickyCta_*`: `:154,:180,:328,:390`), `ThemeTokenCssGuardTests.cs:32`, `PublicChromeOwnershipGuardTests`, `NavDockThreeKeysGuardTests`.

## 3. P6
### 3.1 `/practitioners` (D-04) — бар каталога
| Ось | Код | Контрол | Хранение | Default |
|---|---|---|---|---|
| Фид Викладачі/Простори | `PractitionerDirectoryPage.razor:47-54,636-642`; параметр `feed :334-335` | `FlowRing` 2 ячейки, без `Count` (`.pd-ring`) | URL `?feed=studios` (`replace:true`) | `teachers` |
| Имя | `:80-88`; `q :344-345`; коммит `:627-631` | `<input type=search>` в `label.pd-search` | URL `?q=` (commit по change/Enter) | пусто (только Викладачі) |
| Город | `:90-106`; `locality :340-341`; `SelectLocality :620` | `OptionPicker` (Inline ≤12, иначе Auto) | URL `?locality=` | «Усі» (оба фида) |
| Дисциплины | `:108-127`; `disciplines :337-338` | `DisciplineMultiSelect` Dropdown | URL `?disciplines=a,b` | пусто (только Викладачі) |
| Сброс | `.pd-clear :122-125`; `ClearFilter :625`; `pd-key :152-157`; у студий `ClearLocality :250,:634` | текст | — | — |
| Сворачивание на телефоне | `.pd-filters-toggle :65-75`; `_filtersOpen :410` | кнопка `filter`, `aria-expanded`, `FilterSummary` | локально, не URL | свёрнут (`@media (max-width:640px)` `.css:69-76`) |
| Страничность | `_pageSize += PageStep(24) :557-561` | «Показати ще» в `.pd-window` (`PublicListFixedWindowCssGuardTests`) | — | 24 |
D11a поглощает: бар целиком (имя, город, дисциплины, `pd-clear`, `.pd-filters-toggle`, `.pd-filters-sum`). **Вопрос:** `FlowRing` (`?feed=`) в D11a не назван (не период, не под-вид). Категории: Пошук(имя) · Місто · Дисципліни (HO без строки каталога; CI §4a.5); для Простори — только Місто (`:413`, `ActiveFilterValues :419-429`). Новых query-параметров не нужно. На каталоге `?q=` — поиск по имени практика (`IDiscoverClient.SearchPractitionersAsync :519-525`), в ленте — клиентский фильтр окна (CI §2.10): одинаковое имя ≠ одинаковая семантика, вопрос. Тесты: `PractitionerDirectoryPageTests.cs` (66 фактов): `FilterBar_StartsCollapsed_AndTheToggleOpensAndClosesIt :1045`, `CollapsedToggle_NamesTheActiveFilters… :1068`, `…WithNoFilter_SaysNothing :1088`, `…UnderTheStudiosFeed… :1101`, `StudiosFeed_WithNoLocalities_HasNoBarToToggle :1114`, `RingPeek_SwitchesToStudios_KeepingEveryFilter :1153`, `NameSearch_* :790-813`, `LocationFilter_* :755-771`, `DisciplineFilter_IsCarriedInTheUrl… :523`, `NoResults_* :313-325,:895-911,:992`; `DisciplineMultiSelectPanelWidthGuardTests.cs:91` (`.pd-filter`), `PublicListFixedWindowCssGuardTests.cs:13` (`.pd-window`); `HoverGuardTests` — *не проверено*. Геометрия: дока нет, «над доком» не определено; опора — safe-area + cookie z40 (`CookieConsent.razor.css:13`); foot action на каталоге не нужен (конфликта P4 нет); `.pd-window` (#6824, fixed-height scroller) — кнопка не должна оказаться внутри прокручиваемого окна; landscape: при >640px бар раскрыт всегда, toggle скрыт (`.css:69-76`).
### 3.2 `/s/{slug}/classes` (D-03) — `.cls-filter-panel`
| Ось | Код | Контрол | Хранение | Default | Условие |
|---|---|---|---|---|---|
| Викладач | `StudioClassesPage.razor:170-173,450` (`_filterInstructorKey`) | `.cls-filter-trigger` + панель | компонент | null («Усі») | `_instructorFilterOptions.Count>1 :166` |
| Дисципліна | `:174-177,451` | то же | компонент | null | `_disciplineFilterOptions.Count>1` |
| Зал | `:178-181,452` | то же | компонент | null | `_hallFilterOptions.Count>1` |
| Вид (Тиждень·Місяць·Список) | `:184-187,389-390,715-718`; `_viewIndex=2` | `FlowSegmented` | компонент; только ≥768px (`.css:486-487`) | Список | CSS |
| Период (пред./след.) | `:237-241,290-296` | `cls-period-nav` | компонент | якорь Today | неделя/месяц |
| Выбранный день | `_selectedDay` (сброс `:662-664`) | клик по ячейке | компонент | null | месяц |
Опции — только из загруженного окна (комментарий `:455-459`, `RecomputeFilterOptions :481-506`); окно agenda 30 дней (`:398`). Инварианты (тесты `StudioClassesPageTests.cs`): ≤1 значения → ряд не рисуется (`:1181`); И-комбинация (`:1236`); пустая комбинация → «период пуст» (`:1262`); фильтр переживает смену периода/вида (`:1313`); устаревший ключ сбрасывается (`:1336,:1385`); ссылка «Забронювати» без фильтра (`:1430`), JSON-LD из неотфильтрованного `_slots` (`:446-447`); сброс при смене Slug (`:659-671`). D11a: панель трёх триггеров поглощается; **вопросы:** Вид Тиждень/Місяць/Список — вид, но «FlowSegmented режимов» формально под D11a; `cls-period-nav` — перемещение окна. Категории (HO «Розклад студії»: Пошук·Зал·Формат·Дисципліна·Час): есть Зал, Дисципліна; **в HO нет, в коде есть — Викладач**; в HO есть, в коде нет — Пошук, Формат (D9), Час. «Пошук» → новый `?q=` (на странице нет, `:444-445`); остальные не в URL — решение «URL или компонент» за владельцем (если URL — заново доказать инвариант `:1430`). Хранение: только компонент (решение #5454); HO «запоминается на экран» для гостя не выполнено — вопрос. Геометрия: панель `position:absolute`, `z-index:61`; `.cls-filter-catch` (`z-index:60`, `position:fixed; inset:0`) (`.css:392-405`); ряд скроллится горизонтально, при открытой панели `overflow:visible` (`:has(.cls-filter-open)` `.css:324-326`, #5504, `ScrollAxisSilenceGuardTests`); при ≥768 `.cls-switcher`, Week-сетка 7 колонок — веер вверх накладывается на низ сетки (*не проверено*). Шторок нет. Тесты: `StudioClassesPageTests.cs:1181-1430` (10 из 85), `ScrollAxisSilenceGuardTests.cs:20-29`, `FlowSegmentedTouchTargetGuardTests`, `HoverGuardTests` (*не проверено*).
### 3.3 Прочие оси
`/p` «Заняття» `#pub-sessions`: лимит 5 + «Показати ще» (`_sessionsExpanded`, `PractitionerPublicProfilePage.razor:248-253,377-380`; cap `GetUpcomingClassesByInstructorAsync` 20) — страничность (D11b); вопрос: при 20 сессиях пути в `/classes` у практика нет. `/s` «Розклад» — превью + «Увесь розклад» (`StudioPublicHomePage.razor:253-263`). `/shop` `product.Category` — подпись. `/pricing` — стопка цен. `/embed/s/{slug}` — мастер Discipline/Teacher/день (`Embed/BookingWidgetPage.razor:190-238,385-387`, состояние компонента) — в D11a не назван, вопрос. `BookingPage` «Онлайн/у студії» `.bk-pay-opt` (`:429-438`) — выбор оплаты.

## 4. Auth-воронка и embed
### 4.1 Дверь `/account/sign-in` (D-18/D-19; DEC-121 (its SMS-only ruling 2 is DEC-122's) «одно поле на двери»)
| Шаг | Условие | Контролы | Куда |
|---|---|---|---|
| 0 | `invite`, `_bookingContext`, `_intent` (`:38-70`) | текст | — |
| 1 Номер | `!_codePhase` (`:110-147`) | одно `FlowLineField Name=PhoneNumber Type=tel Autocomplete="tel webauthn"` (`:128-135`); `AuthSubmit` «Вхід»/`SignIn.DoorKey`, `data-passkey-key` (`:141`); скрытый `auth-default-submit` (`:117`) | POST `FormAction` (`:352-356`): `/account/sign-in/phone` (SMS настроен) или `/account/telegram-signin/start` |
| 2 Код | `?phase=code` (`:76-109`) | одно `FlowLineField Name=Code`, `one-time-code`, 6 цифр; ссылка «змінити номер» → `/account/sign-in/phone/restart` | POST `/account/sign-in/phone/confirm` |
| 3 Другие способы | только шаг 1 (`:156-206`) | `.auth-prov`: Email (шторка); Telegram (`form="af"`+`formaction`, если `SmsChannel.IsConfigured`); Google/Facebook (`<a>`) | шторка / `/account/telegram-signin/start` / `/account/google-challenge`, `/account/facebook-challenge` |
| 4 Шторка email | `_sheetOpen` (`:221-247`) | Email, Password, «Забули пароль?», `AuthSubmit` | POST `/account/login` |
| 5 Подвал | всегда | `AuthLangTheme`, согласие `/terms`+`/privacy` (`ConsentFooterMarkup :364-376`) | — |
Passkey внутри поля и на ключе. Telegram-ожидание (D-26): код `FlowLineField Code` + `AuthDock` «Назад»/«Підтвердити» (`:56-69`), «Відкрити Telegram» (`:74-75`), «Уже підтвердив» (`:93-94`); потеря сессии → `/account/sign-in?error=telegram_session_lost` (`:118,:152`). CompleteFacebook — сырой `<input type=email>` (`:15-27`); CompletePhone — два этапа (`:17-62`). Forgot-password (D-23): три формы (email, телефон, код); переключатель — ссылка `MethodToggleHref` (`:95-100`). Reset (D-24): одно поле, токен+email скрыты.
Замечания: (1) шапка `SignInPage.razor:4-6` говорит DEC-157 «dock is ONE key», код/спека — DEC-158 (ключ в потоке, `:137-141`) — устарело; (2) две модели ключа: в потоке `AuthSubmit` — SignIn, ForgotPassword, ResetPassword, CompletePhone, CompleteFacebook; `AuthDock` (fixed на мобиле, `app.css:417-`) — VerifyEmail, SignOut, TenantUnavailable, TelegramWaiting, HostOnboarding; комментарии `ForgotPasswordPage.razor.css:57`, `ResetPasswordPage.razor.css:44` («Submit is now the shared AuthDock») устарели; (3) `HostOnboardingPage.razor:39-58` шаг 1: три ключа (Cancel·«Моє ім'я»·Next) > «до двух» P4; отнесение auth-дока к P4 — вопрос; (4) ссылки `SignOutPage`→`/admin/schedule`, `ActivateFacetPage`→`/practitioner/profile`,`/admin/crm` — редиректят ли, *не проверено*.
Тесты: `SignInDoorChannelsTests`, `SignInBookingContextTests`, `SignInIntentLineTests`, `SignInErrorBannerTests`, `SignInPhoneHeldRefusalOpensEmailSheetTests`, `AuthFunnelInFlowKeyTests`, `AuthFunnelLangThemeTests`, `AuthProviderButtonsTests`, `AuthConsentFooterLinksTests`, `RegisterFormStateTests`, `HostOnboardingPageTests` (Component); `AuthMethodChooserGuardTests`, `AuthProviderIconSizeGuardTests`, `AuthCaptionKeyboardGuardTests`, `PublicFunnelLandingLayoutGuardTests` (Architecture); `SignInTests` (UI/E2E) — по `ls`, не открывались.
### 4.2 Онбординг `/onboarding/host` (D-31; 4 шага, `_step`, `HostOnboardingPage.razor:19-187`)
Шаг 1 название места — сырой `<input class=ob-text-input maxlength=120>`; док Cancel→`/settings`·«Моє ім'я»·Next. Шаг 2 адрес — два сырых `<input>`; Back·Next. Шаг 3 дисциплины — `DisciplineMultiSelect Mode=Inline`; Back·Next. Шаг 4 первый зал — `<input>` название + `<input type=number>` вместимость; скрытая `<form>`; Back·«Створити» (POST `/account/complete-host-onboarding`). Поля шагов 1,2,4 — не `FlowLineField`. Гейт: уже `StudioStaff` → `FacetRoutes.Feed` (`:223-227`); не авторизован → `/account/sign-in`. Онбординга препода/ученика нет: `ActivateFacetPage` (`:22-48`).
### 4.3 Embed (D-17)
`EmbedLayout` — только `@Body` (`Layout/EmbedLayout.razor`). Флаг `ReleaseFlags.BookingEmbedWidget`, включение #7258 (`embed/s/[Slug]/spec.md`). `.bw-root` fixed, `.bw-scrim`, `.bw-sheet` (bottom-sheet на телефоне, диалог 480px с 640px, `max-height:88dvh`, `.css:5-52`); `.bw-grab`, `.bw-head`: «назад» (44px)·заголовок·имя студии (`Embed/BookingWidgetPage.razor:60-82`). Шаги `Stage` First/Second/Classes/Chosen (`:274`); форма `Form` Terms/HandOff/Phone/Name/Code/Confirm/Done (`:277`; `:104-235`): `FlowLineField` `widget-phone` → `widget-name` → `widget-code` (`one-time-code`) → подтверждение; иначе hand-off на `/s/{slug}/book/{slotId}` (`:246-253`); никого не логинит (ADR-0024 §5). `.bw-foot` цвет студии (`_view.ColourHex`, SVG-fill), `bw-ghost` «Забронювати ще» (`:241-269`). `postMessage` только на origin из списка студии (`:60-67`); UTM — пять параметров (`:302-315`). Конфликты: P1/R5 (свой «назад», не `FlowSheet`), P4 (свой foot). Артборд 390×844 не покрывает iframe (адаптив открыт).

## 5. P7 / OG
| Страница | Hero | Хедер | `og:image` | Фолбэк |
|---|---|---|---|---|
| `/p/{slug}` | `.pub-hero` туманность + `FlowAvatar Size=140` + имя + роль + дисциплины + био по центру (`PractitionerPublicProfilePage.razor:81-112`) | `LandingLayout` sticky 88% (`LandingLayout.razor.css:22-29`) | аватар, иначе `/brand/og-default.png` (`:53-54`, `SocialImage.Default`) | да |
| `/s/{slug}` | `.sh-hero` `.sh-mark` + «Простір» + имя (`StudioPublicHomePage.razor:89-152`) | то же | первая будущая сессия с картинкой, иначе нет; `twitter:card=summary` (`:43-54,:395`) | нет |
| `/s/{slug}/classes` | `.cls-header` + аватар 56px | то же | как `/s` (`StudioClassesPage.razor:36-50`) | нет |
| `/practitioners` | h1 `sr-only` | то же | нет (`:26-33`) | нет |
| book | карточка слота | то же | картинка слота (`BookingPage.razor:73-83`) | нет |
| `/p/…/pages/…`, `/pages/…` | контент | то же | `SocialImage.Resolve` | да |
| `/pricing`, `/contacts`, legal, `/feedback`, `/bring-flowos` | — | то же | не найден; `Home.razor:23` ставит дефолт только на `/` | — |
Для D3/R3 нужны: портретный кроп; `DefaultGalleryRef` в публичном DTO (сейчас нет, `PractitionerPublicProfilePage.razor:175-177`); переопределение хедера `LandingLayout` через `:has()` (механизм есть только в `MainLayout` — `app.css:2224`, CI §3.8). OG при hero-фото — HO Q6: сегодня OG `/p` = `AvatarUrl` (`:442-443`, инвариант атомарности render `:445-455`). Аура `.pub-nebula`, `.pub-aura--*`, `NebulaCss :593-621` уже есть. `PublicProfileNoTrustSignalGuardTests` (Architecture/Security) — «Довіра никогда». P8: имя в hero `/p` — «serif H1» (`p/[slug]/spec.md:120`); гарнитуры в CSS — *не проверено*.

## 6. Вопросы владельцу (D)
1. Куда ведёт колокольчик гостя на `/p`,`/s`; что делает единственный ключ на `/s` без занятий (CTA не скрывается). 2. Что с `.sh-actions` (карта/звонок, #6926) при переносе CTA вниз. 3. Объединять ли четыре foot action; входит ли `AuthDock` с тремя ключами под P4. 4. Где «над доком» на `LandingLayout` (safe-area, cookie z40, футер). 5. `FlowRing ?feed=` каталога и Вид `/classes` — поглощаются или остаются видом. 6. Категории публичных списков: в HO нет строки каталога; «Викладач» есть в коде, нет в HO; Формат/Час/Пошук новые. 7. Хранение публичного фильтра: `/classes` — компонент (#5454); HO «запоминается на экран» для гостя. 8. D11b: 5 сессий + «Показати ще» на `/p`, превью на `/s` без фильтра; путь в `/classes` для практика. 9. P1 для embed и email-шторки входа (свои шторки не `FlowSheet`). 10. OG при hero-фото (HO Q6); расхождение OG `/p` (дефолт есть) vs `/s` (нет). 11. Устаревшие комментарии `SignInPage.razor:4-6`, `ForgotPasswordPage.razor.css:57`, `ResetPasswordPage.razor.css:44`.

## 7. Самопроверка D
31 строка; Public 16 файлов (19 маршрутов), Embed 1, Onboarding 1, Account 12 = 30 файлов, 33 маршрута — все `@page` включены. Не установлено: поведение в браузере (landscape, перекрытие футера, cookie-баннер над `.pub-cta-wrap`) — всё по чтению; содержимое `FlowSegmentedTouchTargetGuardTests`, `HoverGuardTests`, `FeedTopOccluderCssGuardTests`, `FeedPageTests`, `FlowFeedComponentsTests` (только имена); спека для `/terms`,`/offer`,`/refund-policy`; гарнитуры P8; редиректы `/admin/schedule`,`/admin/crm`,`/practitioner/profile`; тиры D-08/D-09/D-10 по критерию без рулинга; сверка с `docs/ui/pages/index/spec.md` и `sitemap.md` не делалась.

## Маршрут после пакета I (D12-I1…I11)

Колонка «маршрут после I» — ссылкой на `../route-map.md` §2 (№ строки в таблице 140 директив); судьба и новый маршрут там, здесь не дублируются.

| `@page` группы | route-map §2 № | решение |
|---|---|---|
| `/account/complete-facebook-signup-form` | №2 | — |
| `/account/complete-phone-signup-form` | №3 | — |
| `/account/forgot-password` | №4 | — |
| `/account/register` | №5 | I9 |
| `/account/reset-password` | №6 | — |
| `/account/settings/security` | №7 | I9 |
| `/account/sign-in` | №8 | — |
| `/account/sign-out` | №9 | — |
| `/account/telegram-signin/waiting` | №10 | — |
| `/account/tenant-unavailable` | №11 | — |
| `/account/verify-email` | №12 | — |
| `/activate` | №13 | — |
| `/bring-flowos` | №53 | — |
| `/contacts` | №55 | — |
| `/data-deletion` | №56 | — |
| `/embed/s/{Slug}` | №58 | — |
| `/events/{SlotId:guid}/book` | №62 | — |
| `/feedback` | №63 | I7 |
| `/offer` | №78 | — |
| `/onboarding/host` | №79 | — |
| `/p/{ActorSlug}/pages/{PageSlug}` | №80 | — |
| `/p/{Slug}` | №81 | — |
| `/pages/{TenantSlug}/{Slug}` | №82 | — |
| `/practitioners` | №130 | — |
| `/pricing` | №131 | — |
| `/privacy` | №132 | — |
| `/refund-policy` | №133 | — |
| `/s/{Slug}` | №134 | — |
| `/s/{Slug}/book/{SlotId:guid}` | №135 | — |
| `/s/{Slug}/buy/{PlanId:guid}` | №136 | — |
| `/s/{Slug}/classes` | №137 | — |
| `/s/{Slug}/shop` | №138 | — |
| `/terms` | №140 | — |
