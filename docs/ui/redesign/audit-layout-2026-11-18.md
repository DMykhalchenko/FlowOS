# Аудит раскладки страниц и форм по чеклисту /frontend-ux — D52-N15 (2026-11-18)

Trace ID: N/A (аудит, не канон) · задача #10624 · основание: Step 4 `.claude/skills/frontend-ux/SKILL.md` (чеклист самопроверки), `docs/ui/component-canon.md`, D41-F1 / DEC-333 (кольцо фокуса), D41-F1a (поле: линия вместо кольца).

## Как сделан и чего не доказывает

Статический проход по исходникам: 152 файла с `@page` в `src/Web/FlowOS.Web/Components/Pages/**` (170 директив маршрутов) разделены между пятью проходами (Practitioner 31, Public и мелкие 29, Account/Student/Notifications/Settings/Scheduling 33, Admin 35, Platform и остальное 24). Проход читал `.razor`, соседний `.razor.css` и дочерние компоненты той же папки. **Ничего не запускалось**: нет замеров в браузере, нет скриншотов, нет проверки в тёмной теме. Проверялось только то, что можно показать строкой кода. Большие файлы (`FeedPage` 5077 строк, `BookingPage` 2639, `CreateSlotPage` 2964, `PractitionerPublicProfile`, `PractitionerDirectory`, `StudioPublicHome`, `StudioClasses`) смотрели выборочно (grep по CSS и разметке): «нет находок» для них значит «не нашли поиском», а не «чисто».

Каждая находка ниже — слова прохода, **кроме помеченных «проверено»**: их я сверил сам (grep по репозиторию или чтение файла). Что проход не смог доказать, помечено «не подтверждено» и в задачи не идёт.

## Что отброшено при сверке

- **«Нет `:focus-visible` в файле страницы» — не дефект сам по себе.** Общего правила для `a` и `button` в CSS нет, но и `outline: none` на них нет, так что действует кольцо браузера. Таких строк проходы выдали около двадцати (Public, Account, Platform, Practitioner `venues`); их нет в таблице. Исключения — места, где фокус убран явно (см. «поля»).
- **Поле с рамкой вместо кольца** (`input:focus-visible { outline: none }` + линия 1→2px цвета `take`) — это решение D41-F1a, не дефект (`FeedbackPage`, `ConversionFormPage`, `HostOnboardingPage`, `VenuesPage .ven-input`). Остаётся только вопрос 16px (класс К4).
- Цели `<span>` и карточки целиком (`.pub-teach-chip`, `.cc-book`, `.dd-key` 48px) — не касания.

## Классы дефектов (один класс — одна задача)

| # | Класс | Канон (чеклист / решение) | Проверено мной | Где (сводка) |
|---|---|---|---|---|
| К1 | `outline: 2px solid var(--focus-ring…)` — токен уже содержит `2px solid var(--sumi)`, получается `2px solid 2px solid …`, декларация **невалидна и кольца нет** | «Hover + focus-visible on EVERY interactive element»; D41-F1 / DEC-333 (`--focus-ring` целиком, `outline: var(--focus-ring)`) | **Да**: `wwwroot/css/radzen-theme.css:520` `--focus-ring: 2px solid var(--sumi)`; `grep` по исходникам (без `obj/` и `bin/`) — 20 вхождений в 14 файлах (правильная форма `outline: var(--focus-ring)` встречается сотнями раз); первый счёт «131 в 44» включал копии сборки в `obj/`, это моя ошибка | мастер помещения (`PremisesStep*`, `Premises*Sheet`), карточка ученика и три её шторки (`EnrolPlanSheet`, `InviteClassSheet`, `StudentMoreSheet`) и ещё несколько — всего 14 файлов; вхождения в `PremisesUnderNameSheet` и в строке «Під назвою» шага 3 — из моих PR #10729 (скопировал форму соседей), чиню в той же задаче |
| К2 | `.flow-btn-link`: `font: 600 12px/1; padding: 0; display: inline` — цель ≈ 12px | «All touch targets ≥ 44px (hit area)» | **Да**: `wwwroot/css/app.css:644-654`; 43 использования в `.razor` | подтверждения «Призупинити/Зняти з продажу» (`CreateMembershipPage:58`, `CreateProductPage:54`), `CreateSlotPage` (99, 100, 227, 228, 354, 375), `ImportSchedulePage` (196, 263, 321, 437) и ещё |
| К3 | Интерактивные элементы ниже 44px (точечные) | то же | нет (строки кода из проходов) | см. таблицу К3 |
| К4 | `input`/`textarea` с `font` 14–15px без телефонного переопределения (iOS приближает при фокусе) | «Body text ≥ 16px on mobile» | нет | см. таблицу К4 |
| К5 | Нет состояния загрузки/ошибки: «Завантаження…» простым текстом, голый `<p>` ошибки без повтора, `await` без `try/catch` | «Empty, loading, error states present and styled» | нет | см. таблицу К5 |
| К6 | Технические значения пользователю: GUID, имя enum, код ошибки, ISO в подсказке; непереведённая строка | «No raw GUIDs / ISO datetimes / technical values»; «no raw text statuses» | нет | `/platform/integrations`, `/platform/notifications`, `/platform/roles`, `/platform/audit`, `/content/…` (`PlatformContentPublicPage`), `/practitioner/rent-charges` |
| К7 | Нижний фиксированный док без `env(safe-area-inset-bottom)` | «Bottom tab bar / sticky CTA pads env(safe-area-inset-bottom)» | нет | `FeedbackPage .fb-dock`, `ConversionFormPage .cf-dock/.rq-dock` |
| К8 | Параллельные приёмы там, где есть `Flow*` | «Reused existing Flow* components» | нет | см. таблицу К8 |
| К9 | `var(--token, #hex)` с расходящимися запасными цветами (`--take-ink` → `#4b6132`, `#495e30`, `#b5502e`) | «hard-coded colours outside theme tokens» | нет | `StudioShopPage`, `MembershipPurchasePage`, `PractitionerPublicProfilePage`, `PublicContentPage`, `StudioPublicHomePage` (104, 109, 155: запасной цвет терракотовый для зелёного токена), `EditContentPage`, `HostOnboardingPage`, `BookingWidgetPage:16` (`rgba(24,23,18,.46)` вместо `var(--scrim)`) |
| К10 | Форма шире 640px | «No full-width inputs/buttons on desktop; forms ≤ 640px» | нет | `CreatePlatformContentPage` (колонка 760), `EditPlatformContentPage` (760, в комментарии решение владельца #9605 — возможно ратифицировано) → **вопрос владельцу**, не дефект |

### К3 — цели ниже 44px (строки проходов)

| Маршрут | Файл:строка | Что |
|---|---|---|
| `/admin/demand` | `Demand/DemandPage.razor.css:121-133` | `.dem-pill` 34px |
| `/admin/shop/products` | `Shop/ProductListPage.razor.css:143-144, 9-14, 71-76` | `.shp-issue` 36px, `.shp-chip` 30px, `.shp-add` ссылка 13px без высоты |
| `/admin/shop/orders/new` | `PlaceOrderPage.razor:67-71` | кнопка удаления строки `FlowButtonSize.Small` (не подтверждено: CSS кнопки не открывали) |
| `/admin/schedule/import` | `ImportSchedulePage.razor.css:260-264, 52-55` | `.imp-fix` 36px, `.imp-back` ≈32px |
| `/admin/schedule/new` | `EventWizardDaysPicker.razor.css:12-15, 41, 66`; `EventWizardWhereStep.razor.css:62` | `.wzdy-pill/chip` 36px, `.wzdy-cell` 42/34px, `.wzd-rent-find` 40px |
| `/account/sign-in` | `SignInPage.razor.css:229-244, 127` | `.auth-prov` ≈42px; `.auth-foot` 10px с единственными ссылками на условия |
| `/me/account` | `AccountPage.razor.css:31` | `.acc-public` 32px |
| `/me/notifications` | `NotificationsPage.razor.css:46-56` | `.mn-mark-all` ≈29px |
| `/me/messages` | `ChatSearchField.razor.css:38-41`, `ChatSearchBar.razor.css:16-19` | `.cs-clear` 28px, `.cs-key` 40px |
| `/me/feedback` | `MeFeedbackPage.razor.css:73` | `.mf-chip span` 40px (38px от 768) |
| `/payments/mono-terminal/return/{id}` | `TerminalChargeReturnPage.razor.css:28` | ссылка без высоты |
| `/practitioner/students` | `TeacherStudentsPage.razor.css:224, 47-57` | `.ts-flag` 36px, `.ts-desk-tab` ≈29px (с 1024px) |
| `/practitioner/venues` | `VenuesPage.razor.css:283, 305, 397, 403` | 18px, 32px, 36px, 36px |
| `/practitioner/find-space` | `FindSpacePage.razor.css:148` | `.fsp-pill` 34px |
| `/practitioner/profile/edit` | `EditProfilePage.razor.css:41-42` | `.pge-hero-arrow` 40px (с 768) |
| `/practitioner/content/new`, `/{id}` | `CreatePlatformContentPage.razor.css:36-37`, `EditPlatformContentPage.razor.css:38-39, 128-135` | `.ch-back` 28px, `.ch-seo > summary` ≈32px |
| `/classes` каталог | `ClassCataloguePage.razor.css:324-336` | `.cc-chip` 36px |
| `/book/…`, venueless | `BookingPage.razor.css:523-540`, `VenuelessBookingPage.razor.css:324-337, 410-420` | три кнопки 40px |
| `/s/{slug}/classes` | `StudioClassesPage.razor.css:463-473` | `.cls-page-btn` 40×40 |
| `/data-deletion` | `DataDeletionPage.razor.css:98-102` | `.dd-link` строчная ссылка |
| `/platform/integrations`, `/notifications`, `/metrics`, `/outbox` | `IntegrationsOperabilityPage.razor.css:184`, `NotificationsOperabilityPage.razor.css:160`, `MetricsPage.razor.css:136`, `StuckOutboxPage.razor.css:43` | `.ig-retry`, `.nf-retry`, `.mt-retry`, `.ox-retry` 36px |
| `/platform/feedback` | `FeedbackQueuePage.razor.css:373` | `.fb-chip` 36px |

### К4 — поля ниже 16px

`/onboarding/host` (`.ob-text-input` 15px), `/me/messages` (`.ib-search-field` 14px, `.nc-field` 14px), `/me/feedback` (textarea 15px), `/practitioner/venues` (`.ven-input` 15px), `/platform/feedback` (`.fb-reply-text` 15px), `/platform/legal/{code}` (`.le-reason-in` 15px, переопределение для телефона его не называет), `/platform/roles` (`.rl-sheet-reason` 15px).

### К5 — состояния загрузки и ошибки

| Маршрут | Файл:строка | Что |
|---|---|---|
| `/admin/memberships/new`, `/{id}/edit` | `CreateMembershipPage.razor:225-228, 200-206` | `LoadForEditAsync` и `GetClientAsync` без `try/catch`; форма показывается с датами по умолчанию, пока идёт загрузка |
| `/admin/shop/products/new`, `/{id}/edit` | `CreateProductPage.razor:182-186` | то же |
| `/admin/memberships/plans/new`, `/{id}/edit` | `CreateMembershipPlanPage.razor:214-218` | то же |
| `/admin/content/{id}` | `EditContentPage.razor:35-37, 360-369` | загрузка текстом; `try/finally` без `catch`, сбой читается как «не найдено» |
| `/admin/bookings/new` | `CreateBookingPage.razor:150, 161` | два чтения без `try/catch` |
| `/admin/shop/products`, `/admin/settings/billing/plans` | `ProductListPage.razor:37`, `PlanComparisonPage.razor:107` | свой пустой «скелет» вместо `FlowSkeleton` |
| `/practitioner/students/{id}` | `TeacherStudentCardPage.razor:33, 29` | загрузка текстом; ошибка голым `<p>` без повтора (`FlowErrorState` есть) |
| `/practitioner/students` | `TeacherStudentsPage.razor:39, 35` | то же |
| `/practitioner/collaborations` | `CollaborationsPage.razor:200-208, 41` | нет `try/catch`, загрузка текстом |
| `/practitioner/rent-charges` | `RentChargesPage.razor:92, 25, 78` | нет `try/catch`, состояние `Loading` не снимается при сбое; `StatusLabel` печатает сырой статус для неизвестного |
| `/practitioner/find-space` | `FindSpacePage.razor:54` | ошибка голым `<p>` без повтора |
| `/practitioner/events/{id}/edit` | `EditVenuelessEventPage.razor:34-75, 259-304` | нет ветки загрузки (пустая страница), нет `try/catch` |
| `/practitioner/content/{id}` | `EditPlatformContentPage.razor:34` | загрузка текстом |
| `/content/…` (платформенная страница) | `PlatformContentPublicPage.razor:27-29` | «не найдено» жёстким английским, без `Localizer`, ссылка без стиля |

### К6 — технические значения

`/platform/integrations` (`IntegrationsOperabilityPage.razor:114, 150`: `TenantId.ToString()`, `Provider.ToString()`, `ErrorCode`), `/platform/notifications` (`NotificationsOperabilityPage.razor:107, 142`: то же, `Channel.ToString()`, `FailureCode`), `/platform/roles` (`PlatformRolesPage.razor:261`: префикс GUID в подписи), `/platform/audit` (`AuditLogPage.razor:549`: `title` со временем в формате «u» — и подсказка только при наведении), `/practitioner/rent-charges` (`StatusLabel` по умолчанию).

**Решение владельца 2026-11-18 (#10735): оператор-страницы `/platform/*` — диагностические значения намеренно.** Сырой id арендатора, код ошибки, короткий id аккаунта и полный UTC в `title` — то, по чему оператор разбирает сбой, а не непереведённый текст; спеки страниц побеждают аудит. Из шести мест дефектами были два (`PlatformContentPublicPage` — английский текст, `RentChargesPage.StatusLabel` — сырой статус; исправлены в #10755). На `/platform/integrations` и `/platform/notifications` заголовок студии без разрешённого имени теперь «Назва недоступна · 3f2a…» (локализованная метка плюс короткий id).

### К7 — нижние доки без safe-area

`FeedbackPage.razor.css:112-125` (`.fb-dock`, `bottom: 22px`), `ConversionFormPage.razor.css:170` (`.cf-dock`, `bottom: 22px`) и `:459` (`.rq-dock`, `bottom: 26px`).

### К8 — параллельные приёмы

`/admin/shop/orders/new` (`PlaceOrderPage.razor:87-92`: действия страницы своим `flow-form-actions`, при каноне §4a «в доке»), `/practitioner/students/{id}` (`TeacherStudentCardPage.razor:97, 102`: SVG-шеврон вместо `FlowIcon`, сырой `<textarea>` вместо `FlowTextarea`), `/practitioner/students` (`TeacherStudentsPage.razor:29`: SVG-плюс), `/practitioner/venues` (`VenuesPage.razor:182, 215`: сырой `<input>` вместо `FlowLineField`), `/practitioner/events/{id}/edit` (`EditVenuelessEventPage.razor:101`: текстовый глиф `⧉` вместо `FlowIcon`), `/practitioner/content/new` (`CreatePlatformContentPage.razor:29-37`: свой верх вместо `FlowCreatePanel`).

### Заведённые задачи

К1 — #10730 (P2, S2) · К2 — #10731 (P2) · К3 — #10733 · К4 — #10734 · К5 — #10732 · К6 — #10735 · К7 — #10736 (все P3) · К8 — #10737 · К9 — #10738 (P4). К10 — вопрос владельцу, задача не заводилась.

## Маршруты без находок и редиректы

- **Admin** без находок: `/admin/analytics`, `/admin/content/new`, `/admin/learning-paths`, `/admin/learning-paths/new`, `/admin/learning-paths/{Id}`. Редиректы (22): `/admin`, `/admin/attendance`, `/admin/bookings`, `/admin/bookings/waitlist`, `/admin/content`, `/admin/crm` (+ `/{ClientId}`, `/new`, `/import`), `/admin/gamification`, `/admin/memberships`, `/admin/memberships/plans`, `/admin/notifications`, `/admin/payments`, `/admin/payments/checkout`, `/admin/practitioners`, `/admin/schedule`, `/admin/settings/disciplines`, `/admin/settings/messenger`, `/admin/settings/studio`, `/admin/settings/telegram`, `/admin/shop/orders`.
- **Public и мелкие** без находок: `/error/403`, `/error/404`, `/error/500`, `/practitioner/spaces/new` (тонкая обёртка мастера), `/whats-new`, `/help`, `/guides`, `/guides/{slug}`, `/legal/*`, `/shop`, `/memberships`, `/booking-link`, `/s/{slug}` (кроме К9), `/practitioners`, общая публичная страница контента. Редирект: `/practitioner/profile`. Файл `/pricing` — запасные цвета и фокус не доказаны («не подтверждено»).
- **Account, Student, Notifications, Settings, Scheduling** без находок: `/account/sign-out`, `/verify-email`, `/phone-claim`, `/complete-phone-signup-form`, `/complete-facebook-signup-form`, `/forgot-password`, `/reset-password`, `/telegram-signin/waiting`, `/invite/{Token}`, `/tenant-unavailable`, `/activate`, `/me/feed` (частично, см. ограничение), `/settings`. Редиректы (17): `/account/register`, `/account/settings/security`, `/me/settings/disciplines`, `/me/reflection/{id}`, `/me/settings/profile`, `/me/history`, `/me/close/{id}`, `/me/membership`, `/me/profile`, `/me/bookings`, `/me/notifications/c/{id}` и `/c/new`, `/me/settings`, `/practitioner/settings`, `/admin/settings`, `/account/settings`, `/me/event/{id}` и `/me/teachers` (по флагам).
- **Practitioner** без находок: `/practitioner/instructors/new`, `/venues/new`, `/events/new`, `/host-leases/new`, `/find-hall`, `/overview`. Редиректы (11): `/practitioner/schedule`, `/students/invite`, `/spaces`, `/collaborations/new`, `/trust`, `/media-library`, `/host-leases`, `/payments`, `/content`, `/calendar`, `/settings/disciplines`. Обёртки без своей разметки (тело вне папки, не аудировалось): `/practitioner/instructors`, `/learning-paths` (+ `/new`, `/{id}`).
- **Platform и остальное** без находок: `/`, `/calendar`, `/platform/users`, `/studios`, `/studios/{id}`, `/practitioners`, `/subscriptions`, `/subscriptions/{kind}/{id}`, `/conversion`, `/legal`. Редирект: `/discover`.

## Итог для планирования

Классы К1 (кольцо фокуса не рисуется, 20 деклараций в 14 файлах), К2 (цель 12px в 43 местах) и К5 (нет состояний ошибки у форм создания и правки) — самые весомые; К3, К4, К6, К7, К8, К9 — длинный хвост точечных правок. Вопрос владельцу — К10 (760px при каноне 640px, у `EditPlatformContentPage` есть ссылка на решение #9605).

Не покрыто аудитом и требует живого замера: реальная ширина форм внутри `FlowCreatePanel`/`FlowForm`/`FlowLineField` (проходы туда не заходили), высота `FlowButton Small`, обе темы, 834px, содержимое `FeedPage` целиком.
