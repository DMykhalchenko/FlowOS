# Реестр группы E — staff / platform / admin

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

Сокращения: `W` = `src/Web/FlowOS.Web/Components`; PI/CI/HO = `docs/ui/redesign/profile-inventory.md`, `canon-inventory.md`, `profile-v3.1-handoff.md`; P1–P10, D11, D11a, D11b — оси и решения из задания. Метки «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Номера строк — на коммите выше; часть строк группа сняла по чтению, главный агент выборочно перепроверил их (см. `../surfaces-inventory.md` §10). Файл — текст отчёта субагента-сборщика группы с минимальной правкой формата; сведение, архетипы, тиры и сводка — в `../surfaces-inventory.md`.


Пути: `A/` = `src/Web/FlowOS.Web/Components/Pages/Admin/`, `P/` = `src/Web/FlowOS.Web/Components/Pages/Platform/`. Спеки: `docs/ui/pages/admin|platform/<…>/spec.md`. Артборда v3.1 нет, mockup = нет везде. PI/CI молчат, кроме `/admin/settings*` (PI §2 стр. 50-58) и общих компонентов (CI 315, 345, 368, 794).

## Ключевые находки
1. 20 из 35 Admin-маршрутов — redirect-stub (`OnInitialized → Nav.NavigateTo(replace)`), без разметки: в ячейки ленты `/me/feed?group=…`, `/settings?active=…`, `/calendar`, Home. Цели несут `view=` (`A/Bookings/WaitlistPage.razor:30` `view=ViewQueue`, `A/Schedule/ScheduleListPage.razor:31` `view=ViewAll`) — D11a поглощает `view=`, цели редиректа надо сохранить.
2. Admin-формы (14 маршрутов, 10 файлов) на `FlowCreatePanel` (`Components/Shared/FlowCreatePanel.razor:195` единый `Dock.Enter`) — уже контекстный док «Скасувати · Підтвердити». Заголовок панели `--serif` (комментарий `FlowCreatePanel.razor:11`; в `FlowCreatePanel.razor.css` serif не найден).
3. Platform (18 маршрутов) — отдельный мир: `<section class="<pfx>">` + header + строки + Denied/Loading/Unknown/Empty. Ни `Dock.Enter`, ни `ShellDockState`/`DockContext` (grep `Dock\.`=0). Шторки только `FlowSheet` (9).
4. P8: все Platform-страницы и 3 Admin-страницы берут `var(--serif)` напрямую в `*.razor.css` (по 2 раза; `PlatformRolesPage.razor.css:9,62,72` — 3). `--serif` = `'Zen Old Mincho'` (`wwwroot/css/radzen-theme.css:559`), `--num` = `'Zen Kaku Gothic Antique'` (`:560`). Не Cormorant.
5. P10: grep `Hybrid|Paused|ClassFormat|Shelter|Укритт|Живлен` по Admin/ и Platform/*.razor = 0.
6. P5: законных кандидатов нет; спорный `P/Audit/AuditLogPage.razor:495` (`.au-en-at`, `TimeText(OccurredAtUtc)`).
7. P6: 5 Platform-страниц имеют сужение; D11 про staff молчит; дока на них нет → геометрия кнопки над доком не определена (*не проверено*).

## Реестр Admin
Общее: layout `AdminDisciplineGateLayout` (`A/_Imports.razor:2`; `Components/Layout/AdminDisciplineGateLayout.razor:2-3` наследует `MainLayout`), policy `StudioStaff` (`A/_Imports.razor:5`), facet Host, ракурс own. Исключения: `DisciplinesSettingsPage.razor:3-4` (`@layout MainLayout` + StudioStaff явно, PI §2:53); `ClientDetailPage.razor:5` + `[Authorize]`.

| ID | Маршруты | Файл | Тип | Спека (статус) | P | Архетип | Тир |
|---|---|---|---|---|---|---|---|
| E-1 | `/admin/bookings`, `/admin/bookings/waitlist`, `/admin/crm`, `/admin/crm/{ClientId:guid}`, `/admin/gamification`, `/admin/memberships`, `/admin/notifications`, `/admin/payments`, `/admin/practitioners`, `/admin/schedule`, `/admin/shop/orders` (11) | `A/Bookings/BookingListPage.razor:2`, `Bookings/WaitlistPage.razor:2`, `Crm/ClientListPage.razor:2`, `Crm/ClientDetailPage.razor:2`, `Gamification/GamificationPage.razor:2`, `Memberships/MembershipListPage.razor:2`, `Notifications/NotificationsPage.razor:2`, `Payments/PaymentListPage.razor:2`, `PractitionerBrowsePage.razor:2`, `Schedule/ScheduleListPage.razor:2`, `Shop/OrderListPage.razor:2` | редирект в ячейку `/me/feed?group=<id>[&view=\|&client=]` | `admin/*/spec.md` (в основном «retired as a screen #25xx, epic #2473»; gamification «⏸ cell hidden #6274»; crm/[ClientId] «deep-link fallback #2424»; practitioners «folded #2543») | `-` (D11a затрагивает `view=` как цель) | редирект | T3 |
| E-2 | `/admin/content`, `/admin/memberships/plans`, `/admin/settings/disciplines`, `/admin/settings/messenger`, `/admin/settings/studio`, `/admin/settings/telegram`, `/admin/shop/products` (7) | `A/Content/ContentHubPage.razor:2`, `Memberships/MembershipPlansListPage.razor:2`, `Settings/DisciplinesSettingsPage.razor:2`, `Settings/Messenger/MessengerSettingsPage.razor:2`, `Settings/StudioSettingsPage.razor:2`, `Settings/Telegram/TelegramSettingsPage.razor:2`, `Shop/ProductListPage.razor:2` | редирект в `/settings?active=<id>` (`space-pages`, `SettingsDeepLinks.MembershipPlansRoute`, `space-disciplines`, `messenger`, `space-profile`, `telegram`, `shop`) | retired / fallback #1890 / re-homed #6956; messenger shipped #3709; PI §2:53,55,59 | `-` (P9 приёмник) | редирект | T3 |
| E-3 | `/admin`, `/admin/attendance` (2) | `A/AdminIndexPage.razor:2`, `A/Attendance/AttendancePage.razor:2` | редирект `FacetRoutes.Home(Host)` / `/calendar` | attendance «retired #2527»; `/admin` спеки не найдено | `-` | редирект | T3 |
| E-4 | `/admin/bookings/new`, `/admin/content/new`, `/admin/crm/new`, `/admin/memberships/new`, `/admin/memberships/{MembershipId:guid}/edit`, `/admin/memberships/plans/new`, `/admin/memberships/plans/{PlanId:guid}/edit`, `/admin/shop/products/new`, `/admin/shop/products/{ProductId:guid}/edit`, `/admin/shop/orders/new`, `/admin/payments/checkout` (11) | `A/Bookings/CreateBookingPage.razor:2` (211), `Content/CreateContentPage.razor:2`, `Crm/CreateClientPage.razor:2`, `Memberships/CreateMembershipPage.razor:2-3`, `Memberships/CreateMembershipPlanPage.razor:2-3`, `Shop/CreateProductPage.razor:2-3`, `Shop/PlaceOrderPage.razor:2`, `Payments/CheckoutPage.razor:2` (593) | форма в `FlowCreatePanel` (док «Скасувати · Підтвердити»; `OnDelete` danger на edit у membership и product) | в основном «scaffolded — spec pending»; content/new «washi-done»; plans/new «new #3731» | P3 `?` (отдельный маршрут, не «на месте»); P8 `V?` | форма создания/правки | T3 |
| E-5 | `/admin/content/{Id:guid}` | `A/Content/EditContentPage.razor:2`, `Dock.Enter` `:312` | форма правки Content Hub в `FlowCreatePanel`, свой `DockKey`-набор (Закрити · Гід (disabled) · Зберегти) | washi-done | P3 `?`, P8 `V?` | форма правки | T3 |
| E-6 | `/admin/learning-paths/new`, `/admin/learning-paths/{Id:guid}` | `A/LearningPaths/CreateLearningPathPage.razor:2-3`; редактор `Components/Shared/LearningPathEditor.razor:42`, `Dock.Enter` `:365` (общий с `Practitioner/LearningPaths/PractitionerLearningPathPage.razor`) | обёртка над `<LearningPathEditor OwnerKind=Studio>` | implemented #5244 | P3 `?`, P8 `V?` | форма правки | T3 |
| E-7 | `/admin/settings/billing/plans` | `A/Settings/Billing/PlanComparisonPage.razor:2` (349) | витрина апгрейда Pro; «Назад» ведёт на `/admin/settings` (редирект) | partially real #4477 | P9 `?`, P8 `V` (1× serif) | системная/платная витрина | T3 |

FlowSegmented в формах Admin (поля, не сужение; D11a не применимо, нужно подтверждение): `CreateClientPage.razor:57`, `CreateMembershipPage.razor:78`, `CreateMembershipPlanPage.razor:54,86,92`, `CreateProductPage.razor:103`, `CheckoutPage.razor:63`.

## Реестр Platform
Layout: не указан (кроме `P/Outbox/StuckOutboxPage.razor:3` явный `MainLayout`; default `Components/Routes.razor:5`). `[Authorize]` на `:3` + проверка внутри через `IPlatformAdminGate` / `IPlatformRoleGate` (Support+/Admin+), не policy-атрибут. Ракурс «оператор платформы». Состояния Denied/Loading/Unknown/Empty. Не feed cell (`docs/ui/pages/platform/home/spec.md`).

| ID | Маршруты | Файл | Гейт | Сужение | Шторки | P | Тир |
|---|---|---|---|---|---|---|---|
| E-8 | `/platform` | `P/Home/PlatformHomePage.razor:2` (237) | AdminGate | нет | нет | P8 `V` | T3 |
| E-9 | `/platform/users`, `/platform/studios`, `/platform/practitioners`, `/platform/roles` (4) | `P/Users/UsersPage.razor:2` (поиск `:60`, `?q=` аудит `:212`), `P/Studios/StudiosPage.razor:2` (`:56`, `:133`), `P/Practitioners/PractitionersPage.razor:2` (`:57`, `:153`), `P/Roles/PlatformRolesPage.razor:2` (`:100`) | AdminGate | `<input type=search>` в теле страницы, `?q=` аудируется (#5879) | Users: AccountControlSheet, MergeAccountsSheet, ReleaseEmptyDuplicateSheet, TelegramBindingRevokeSheet; Practitioners: CatalogueHideSheet; Roles: инлайн `:154` | P1 `-` (заголовок в теле *не проверено*), P6 `?`, P8 `V` | T3 |
| E-10 | `/platform/audit`, `/outbox`, `/privacy-requests`, `/feedback`, `/conversion-leads`, `/integrations`, `/notifications`, `/metrics` (8) | `P/Audit/AuditLogPage.razor:2` (587), `Outbox/StuckOutboxPage.razor:2`, `Privacy/PrivacyRequestsPage.razor:2`, `Feedback/FeedbackQueuePage.razor:2`, `Conversion/ConversionLeadsPage.razor:2`, `Integrations/IntegrationsOperabilityPage.razor:2`, `Notifications/NotificationsOperabilityPage.razor:2`, `Metrics/MetricsPage.razor:2` | Admin: audit, privacy, feedback, conversion-leads; RoleGate (Support+): outbox, integrations, notifications, metrics | Audit: `.au-filters` два `<select>` + Apply/Reset, `?action=`/`?kind=` (`:51-99,156`); Conversion: `FlowSegmented` `:43` (`_filterLabels`) | Outbox: `OutboxSubscriberSheet` (`:12`) | P5 `?` Audit `:495`; P6 `?` Audit/Conversion; P8 `V` | T3 |
| E-11 | `/platform/subscriptions`, `/platform/subscriptions/{Kind}/{SubjectId:guid}` | `P/Billing/SubscriptionsPage.razor:2`, `SubscriptionDetailPage.razor:2` | list AdminGate; detail RoleGate | нет (`<select>` `SubscriptionsPage.razor:61,72`, `SubscriptionDetailPage.razor:102` = поля формы) | `SubscriptionActionSheet` (`:10`) | P8 `V` | T3 |
| E-12 | `/platform/studios/{StudioId:guid}` | `P/Studios/StudioDetailPage.razor:2` | AdminGate | нет | `StudioStatusSheet` (`:12`); CSS шторки делит `.ss-*` с настройками (CI 315) | P8 `V` | T3 |
| E-13 | `/platform/legal`, `/platform/legal/{Id:guid}` | `P/Legal/LegalDocumentsPage.razor:2`, `LegalDocumentEditorPage.razor:2` (textarea `:113`, «Назад» `:120`) | AdminGate | нет | нет | P8 `V` | T3 |

Вспомогательное: `P/Home/PlatformBackLink.razor`. Спеки `platform/*/spec.md` почти все spec-done (outbox shipped #5987; home spec-done #5972).

## Скелеты
1. Redirect-stub (20) — новый архетип «редирект». 2. FlowCreatePanel-форма (14 маршрутов в 10 файлах). 3. Platform-секция (18 маршрутов; действия — инлайн `.xx-key` (`au-key`, `sb-key`, `sd-key`, `ox-key`, `pq-key`, `le-key`), не ключи дока). 4. Platform-шторка (9 FlowSheet, serif в заголовках).

## Вопросы владельцу
1. D11 на staff-списки? Дока на Platform нет — куда кнопка? 2. Инлайн `.xx-key` на док или «консоль» вне канона? 3. Аудит под P5 «списки без человека»? 4. FlowSegmented в формах Admin (7) — подтвердить, что D11a их не касается. 5. h1 staff-страниц: Cormorant или Golos (сегодня `--serif`=Zen Old Mincho)? 6. Шторки Platform (9): P1 требует «Назад» на доке, дока нет.

## Самопроверка
53 @page (Admin 35 + Platform 18), 13 строк реестра, 49 файлов (4 Admin-файла по 2 @page). Не установлено: ручка/свайп у шторок Platform; serif у FlowCreatePanel в глобальном CSS; --dock-h на Platform; времена в Outbox/Privacy/Feedback; тесты для этих страниц; спека `/admin`.

## Маршрут после пакета I (D12-I1…I11)

Колонка «маршрут после I» — ссылкой на `../route-map.md` §2 (№ строки в таблице 140 директив); судьба и новый маршрут там, здесь не дублируются.

| `@page` группы | route-map §2 № | решение |
|---|---|---|
| `/admin` | №14 | I9 |
| `/admin/attendance` | №15 | I3, I9 |
| `/admin/bookings` | №16 | I9 |
| `/admin/bookings/new` | №17 | I10 |
| `/admin/bookings/waitlist` | №18 | I9 |
| `/admin/content` | №19 | I9 |
| `/admin/content/new` | №20 | I6 |
| `/admin/content/{Id:guid}` | №21 | I6 |
| `/admin/crm` | №22 | I9 |
| `/admin/crm/new` | №23 | I10 |
| `/admin/crm/{ClientId:guid}` | №24 | I9 |
| `/admin/gamification` | №25 | I9 |
| `/admin/learning-paths/new` | №26 | I6 |
| `/admin/learning-paths/{Id:guid}` | №27 | I6 |
| `/admin/memberships` | №28 | I9 |
| `/admin/memberships/new` | №29 | I10 |
| `/admin/memberships/plans` | №30 | I9 |
| `/admin/memberships/plans/new` | №31 | I10 |
| `/admin/memberships/plans/{PlanId:guid}/edit` | №32 | I10 |
| `/admin/memberships/{MembershipId:guid}/edit` | №33 | I10 |
| `/admin/notifications` | №34 | I9 |
| `/admin/payments` | №35 | I9 |
| `/admin/payments/checkout` | №36 | I10 |
| `/admin/practitioners` | №37 | I9 |
| `/admin/schedule` | №38 | I9 |
| `/admin/settings/billing/plans` | №43 | — |
| `/admin/settings/disciplines` | №44 | I9 |
| `/admin/settings/messenger` | №45 | I9 |
| `/admin/settings/studio` | №46 | I9 |
| `/admin/settings/telegram` | №47 | I9 |
| `/admin/shop/orders` | №48 | I9 |
| `/admin/shop/orders/new` | №49 | I10 |
| `/admin/shop/products` | №50 | I9 |
| `/admin/shop/products/new` | №51 | I10 |
| `/admin/shop/products/{ProductId:guid}/edit` | №52 | I10 |
| `/platform` | №84 | — |
| `/platform/audit` | №85 | — |
| `/platform/conversion-leads` | №86 | — |
| `/platform/feedback` | №87 | — |
| `/platform/integrations` | №88 | — |
| `/platform/legal` | №89 | — |
| `/platform/legal/{Id:guid}` | №90 | — |
| `/platform/metrics` | №91 | — |
| `/platform/notifications` | №92 | — |
| `/platform/outbox` | №93 | — |
| `/platform/practitioners` | №94 | — |
| `/platform/privacy-requests` | №95 | — |
| `/platform/roles` | №96 | — |
| `/platform/studios` | №97 | — |
| `/platform/studios/{StudioId:guid}` | №98 | — |
| `/platform/subscriptions` | №99 | — |
| `/platform/subscriptions/{Kind}/{SubjectId:guid}` | №100 | — |
| `/platform/users` | №101 | — |
