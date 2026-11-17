# D52-N17 — шесть страниц из «Налаштувань» в «Меню»: что есть сегодня → новый адрес

Trace ID: TRC-UI-N17-INVENTORY-001 · #10622 · решение владельца 2026-11-17 (D52-N17) · список «новый адрес → что на странице сейчас» **до досок и до кода**. Составлен по коду на `main` 2026-11-17 (`SettingsPage.razor`, `SettingsTree.cs`, `LauncherSheet.razor`, `SettingsDeepLinks.cs`) и [`route-registry.md`](route-registry.md). Предложения адресов — **мои**, владелец или дизайн-чат их правят; ничего из этого не построено.

Что общее: сегодня все шесть живут как категории `/settings?active=<id>`, а исторические «настоящие» маршруты (`/admin/content`, `/admin/learning-paths`, `/practitioner/content`, `/admin/memberships/plans`) — редиректы в эти категории (#6954, #6955). N17 по сути **разворачивает** эти редиректы: страница снова становится маршрутом, а `?active=` — редиректом на неё. Редакторы (`…/new`, `…/{id}`) маршрутами уже являются.

| # | Страница (роль) | Сегодня: адрес → тело | Предлагаемый новый адрес | Что на странице сейчас | Доски, что есть | Чего не хватает |
|---|---|---|---|---|---|---|
| 1 | «Сторінки» — простір | `/settings?active=space-pages` → `ContentPagesSettingsBody Studio=true`; `/admin/content` — редирект туда | `/admin/content` (редирект снимается) | каталог страниц студии, строка открывает редактор `/admin/content/{id}`, «＋» → `/admin/content/new` | `ContentNew*`, `ContentEdit*` (редакторы); `ContentPage` — публичная страница | доски **списка** нет: в индексе «страницы нет; список — категория дерева» |
| 2 | «Сторінки» — викладач | `?active=pages` → `ContentPagesSettingsBody Studio=false`; `/practitioner/content` — редирект | `/practitioner/content` | то же для личных страниц; редакторы `/practitioner/content/new`, `/{id}` | те же | доски списка нет |
| 3 | «Плани навчання» — простір | `?active=space-learning-paths` → `LearningPathsSettingsBody Studio=true`; `/admin/learning-paths` — редирект | `/admin/learning-paths` | каталог планов, шторка плана и шага; редактор `/admin/learning-paths/new`, `/{id}` | `LearningPlansCreated` + `DeskLearningPlansCreated` (категория после создания), `LearningPlanEdit`, `LearningPlanStep`, `DeskLearningPlanStep`, `MenuPlacesPlans*` | `Learning` — ячейка **ученика**, не список автора; подтвердить, что `LearningPlansCreated` и есть доска списка |
| 4 | «Плани навчання» — викладач | `?active=learning-paths` → `LearningPathsSettingsBody`; **маршрута списка нет** (есть только `/practitioner/learning-paths/new` и `/{id}`) | `/practitioner/learning-paths` (новый) | то же для личных планов | те же | новый маршрут + то же подтверждение доски |
| 5 | «Мої викладачі» — учень | `?active=student-people` → `MyTeachersSettingsBody` (DEC-283, #7501: преподаватели и пространства, что видит каждый, одностороннее удаление) | `/me/teachers` (такого маршрута нет) | список + «Прибрати», согласие на контакт | `MyTeachers`, `MyTeachersEmpty`, `DeskMyTeachers`, `DeskMyTeachersEmpty`, `TeacherShare*`, `SwipeTeachers` | доски есть; проверить, что они рисуют страницу, а не шторку настроек |
| 6 | «Мої оплати» — учень | `?active=payment-methods` → `StoredPaymentMethodsBody` (сохранённые способы оплаты) | `/me/payment-methods` (такого маршрута нет; не путать с ячейкой «Оплати» ленты `/me/feed?group=payments`) | список способов оплаты, удаление | отдельной строки в индексе нет | **доски нет** (`BookedSheetWallet` — про Wallet-пропуск) — нужна, если страница отдельная |
| 7 | «Види абонементів» — простір | `?active=membership-plans` → `MembershipPlansSettingsBody`; `/admin/memberships/plans` — редирект | `/admin/memberships/plans` | каталог видов, строка → `/admin/memberships/plans/{PlanId}/edit`, «＋» → `/new` | `PlanNew`, `PlanNewUnlim`, `SwipePlans`, `Memberships` (ячейка) | отдельной доски списка видов нет (`SpacePlans` — проверить) |
| 8 | «Зали й оренда» — хост | `/practitioner/venues` — **настоящая страница** (залы; плитка «Приміщення» меню). `/practitioner/host-leases` — **редирект** в ячейку ленты «Оренда приміщень» (подвид «Студії», #5953, #6296), а не страница. В настройках простора остаётся `?active=rooms` → `RoomsSettingsBody` (правила залов) | `/practitioner/venues` остаётся; оренда — ячейка ленты, не маршрут; `?active=rooms` → редирект на `/practitioner/venues` | зал, правила, вечерний тариф, удобства (страница); запросы и леджер аренды (ячейка ленты, доски `RentRequest`, `RentLedger*`) | `Venues`, `HallRules*`, `HallDay`, `Halls`, `Amen*`; `RentRequest`, `RentLedger*`, `RentOffer*` | вопрос ниже: «Зали й оренда» — один пункт меню на `/practitioner/venues` + ячейка, или два пункта |

## Что нужно решить, прежде чем рисовать и строить

1. **Один пункт или два для «Зали й оренда».** Сегодня это страница `venues` и ячейка ленты «Оренда приміщень» (`host-leases` — её редирект); N17 называет их одним пунктом.
2. **«Мої оплати» (`/me/payment-methods`) — своя страница или остаётся шторкой.** Доски нет вообще; D52-N17 говорит «собственными маршрутами».
3. **Куда ведёт старая ссылка, когда у роли нет пункта в меню** (например, администратор без «Простору»).
4. **Адреса:** п. 1–4 и 7 возвращают исторические маршруты (редакторы уже под ними); п. 5–6 — новые `/me/*`.

## Порядок слоёв (одна задача #10622, слои — PR)

1. Доски (docs PR, одобряет владелец): список «Сторінки» (1–2), подтверждение `LearningPlansCreated` как списка (3–4), «Мої оплати» (6); остальное — по подтверждению.
2. Маршруты и редиректы `?active=` → новые адреса (как `SettingsDeepLinks`) за default-off release-флагом (имя — на утверждение) + пункты меню по ролям.
3. Снятие категорий из дерева настроек, `settings-redirect-table.md` и `board-index.md`, статьи справки (#10626).
