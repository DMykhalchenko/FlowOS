# Прохід досяжності — кожен маршрут з меню чи посилання (#9390)

Дата: 2026-11-05. Автор: Tesseract. Другий прохід: 80 сторінок на роль у власника й викладача, 30 у решти. Джерела: [`menu-places-coverage.md`](menu-places-coverage.md), [`board-index.md`](board-index.md), таблиця #8226.

## Як ходили

Справжні кліки в браузері через сирий CDP (`.tmp/walk-9390.js`, скрипт не в репозиторії): вхід під роллю, потім обхід вшир від `/me/feed` — кожне нове посилання й кожна кнопка-відкривач (меню, «Усе про …», шторки на два рівні) натискається, кінцева адреса читається після кліку. Телефон 390×844. Стенд: локальний dev-сервер з `main`, демо-сид, **`Release.Shell.MenuBoard` увімкнено** (перший прохід йшов по старому меню з 30 кнопок і відкинутий).

| Роль | Обліковий запис |
|---|---|
| учень | `plans.progress@demo.flowos.ua` |
| викладач | `solo.teacher@demo.flowos.ua` |
| власник простору | `collab.host@demo.flowos.ua` |
| адмін платформи | `dev-owner@flowos.local` |
| гість | без входу |

## Межі цього проходу (читати перед висновками)

- Ліміт: 80 сторінок на роль у власника простору й викладача, 30 в учня й адміна, 20 у гостя; решта черги не розкрита; тому «не знайдено» — **не** «недосяжно». Таких маршрутів нижче позначено окремо, і жоден не заведено як дефект без ручної перевірки.
- Один обліковий запис на роль. Рядки меню «лише коли комірка є в кільці» (`Черга`, `Нові учні`, `Види абонементів`, `Замовлення`, `Мої простори`, `Довіра`, див. `LauncherSheet.BuildMenuAsync`, `Held(…)`) залежать від даних і прапорців; демо-запис їх не показав, і це не доказ, що рядок мертвий.
- Прапорці стенду не збігаються зі staging за визначенням; значення `Release.Shell.MenuBoard` на staging не перевірялося.

## Знахідки

1. **Двері в `/platform/*` немає ні в меню, ні в листі «Я».** Адмін платформи (`dev-owner@flowos.local`, роль `PlatformAdmin`): `/platform` відкривається за адресою й показує дерево з 15 пунктами, але зі `/me/feed`, меню (Навчання → «Усе про навчання») і листа «Я» (`/me/feed?menu=me`, 1440 px) жодне посилання на `/platform` не веде (замір: `a[href*="/platform"]` на `/me/feed?menu=me` — порожній список). Таблиця покриття каже, що «Платформа» — значок у ряду місць лише для адміністратора платформи; `LauncherSheet.razor` не згадує Платформу, а `MainLayout._platformLinks` іде лише в `AccountSurface`. Усі 15 маршрутів `/platform/*` досяжні тільки набором адреси. Заведено окремим issue: #9554.
2. Меню власника простору містить усі рядки таблиці покриття, що мають комірку в кільці: Огляд, Розклад, Запити на оренду, Імпорт розкладу, Учні, Ведучі, Оплати, Абонементи, Каса, Магазин, Сторінки, Плани навчання, Налаштування простору (клік-шлях: «Меню» → «Усе про простір»).
3. Меню учня: «Усе про навчання» дає «Мої викладачі» і «Налаштування»; «Мої простори» й «Довіра» рядка не мають (комірки в кільці цього облікового запису немає — див. межі).

## Підсумок

З 145 маршрутів таблиці #8226 кліками досягнуто **52**. Решта 93: 22 — вхід, токени й системні сторінки (меню не потрібне), 19 — переадресації (клік веде на ціль), **52 — обхід не знайшов кліку; другий (ручний) прохід 05.11 розклав їх так:** 30 — переадресації за адресою на ціль, досяжну кліком, або вхід знайдено кліком (`/me/account`, `/admin/crm`, `/onboarding/host` …); 15 — `/platform/*`, дверей немає (#9554); 5 — знято свідомо, за адресою 404, редирект заведено (#9575); 1 — `/me/feedback`, входу немає при `MenuBoard` (#9576); 1 — `/practitioner/instructors/new`, кнопка відкриває шторку, посилання не підтверджено; 6 — вхід є в коді з живої сторінки, але клік не зроблено (у демо-сиді немає учнів і абонементів) або вхід лишився лише в старому меню (`/practitioner/profile`). Межі: один обліковий запис на роль, демо-сид, під учнем майже не ходили.

## Досяжність за маршрутами #8226

Колонки: ролі, у яких маршрут досягнуто кліком, і перший зафіксований клік-шлях.

| Маршрут | Досягнуто (ролі) | Перший клік-шлях / причина |
|---|---|---|
| `/me/feed` | учень, викладач, власник простору, адмін платформи | start-or-queued |
| `/me/messages` | учень, викладач, власник простору, адмін платформи | /me/feed link › «Messages» (/me/messages) |
| `/me/messages/c/{ConversationId}` | власник простору | /me/messages link › «New chat» (/me/messages/c/new) |
| `/me/messages/c/new` | власник простору | /me/messages link › «New chat» (/me/messages/c/new) |
| `/calendar` | учень, викладач, власник простору, адмін платформи | /me/feed link › «» (/calendar) |
| `/me/bookings` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/event/{SlotId}` | викладач, власник простору | /me/feed button «Фільтр» › «Меню» › «МОЄ НАСТУПНЕ
сб 20:00 Yin та розслаблення» (/me/event/9ee4ad6e-98d6-4958-8907-ece43cd330df) |
| `/me/close/{OccurrenceId}` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/history` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/membership` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/notifications` | учень, викладач, власник простору, адмін платформи | /me/feed link › «Events» (/me/notifications) |
| `/me/whats-new` | учень, викладач, власник простору, адмін платформи | /settings link › «What's new» (/me/whats-new) |
| `/me/account` | — | переадресація (хост, відкрито за адресою) → лист «Я»; клік: «Акаунт» (`/me/feed?menu=me`) |
| `/me/profile` | — | переадресація (хост, відкрито за адресою) → лист «Я»; клік: «Акаунт» |
| `/me/settings` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/settings/disciplines` | — | переадресація (хост, відкрито за адресою) → `/settings?active=disciplines`; клік: «Акаунт» → «Налаштування» |
| `/me/settings/profile` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/feedback` | — | **без входу при `MenuBoard`**: клік-шляхи хоста, викладача й учня не знайшли посилання; плитка лишилась лише в старому меню — #9576 |
| `/feedback` | гість | /contacts link › «Send» (/feedback) |
| `/practitioner/find-hall` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Знайти зал» (/practitioner/find-hall) |
| `/practitioner/schedule` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Мій розклад» (/practitioner/schedule) |
| `/practitioner/calendar` | — | переадресація (хост, відкрито за адресою) → `/calendar`; клік: «Календар» |
| `/practitioner/events/new` | викладач, власник простору | /me/feed button «Фільтр» › «Меню» › «Створити заняття» (/practitioner/events/new) |
| `/practitioner/events/{SlotId}/edit` | викладач | /me/feed button «20:00 Yin та розслаблення 0/10» › «Змінити» |
| `/practitioner/spaces` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/venues` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Приміщення» (/practitioner/venues) |
| `/practitioner/venues/new` | викладач | /practitioner/venues button «Add» |
| `/practitioner/find-space` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Знайти простір» (/practitioner/find-space) |
| `/practitioner/host-leases` | — | переадресація (хост, відкрито за адресою) → `/me/feed?group=studio-relations&view=leases` |
| `/practitioner/host-leases/new` | власник простору | /me/feed?group=host-leases link › «Offer a space» (/practitioner/host-leases/new) |
| `/practitioner/rent-charges` | викладач | /me/feed?group=studio-relations&view=leases link › «Settlements» (/practitioner/rent-charges) |
| `/practitioner/payments` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/collaborations` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Співпраця зі студіями» (/practitioner/collaborations) |
| `/practitioner/instructors` | власник простору | /me/feed button «Menu» › «Everything about the space» › «Hosts» (/practitioner/instructors) |
| `/practitioner/instructors/new` | — | хост: «Меню» → «Усе про простір» → «Ведучі» → «+ Додати інструктора» відкриває шторку на місці (адреса не змінюється); посилання на сторінку в шторці клік не показав — не підтверджено |
| `/practitioner/collaborations/new` | — | переадресація (хост, відкрито за адресою) → `/practitioner/instructors`; клік: «Меню» → «Усе про простір» → «Ведучі» |
| `/practitioner/students/invite` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/invite/{token}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/practitioner/trust` | — | переадресація (хост, відкрито за адресою) → `/me/feed?group=trust` |
| `/practitioner/profile` | клік, 05.11 (#9580) | Меню → плашка «Я» (фото, імʼя, роль; стрілка «›») → `/practitioner/profile`. Клік зроблено вручну справжньою мишею CDP на демо-сиді, при `MenuBoard`: викладач (`s6.teacher`) і власник простору з профілем (`s7.host`), 390 і 1440 px — усі чотири потрапили на `/practitioner/profile`; учень без профілю (`s2.student`) плашки-посилання не має. Дошки: `MeOwner*`, `DeskMenuOwnerPhoto*` (PR #9581) |
| `/practitioner/profile/edit` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/settings` | — | переадресація (хост, відкрито за адресою) → `/settings`; клік: «Акаунт» → «Налаштування» |
| `/practitioner/settings/disciplines` | — | переадресація (хост, відкрито за адресою) → `/settings?active=teach-disciplines` |
| `/practitioner/content` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/content/new` | викладач | /settings?active=pages link › «Create page» (/practitioner/content/new) |
| `/practitioner/content/{Id}` | викладач | /settings?active=pages link › «Create page» (/practitioner/content/new) |
| `/practitioner/media-library` | — | переадресація (хост, відкрито за адресою) → `/practitioner/profile/edit?active=gallery` |
| `/admin/schedule` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/schedule/new` | власник простору, адмін платформи | /me/feed button «Filter» › «Menu» › «Create a class» (/admin/schedule/new) |
| `/admin/schedule/{SlotId}/edit` | власник простору | /me/feed button «09:00 Хатха для всіх Оксана Г. 0/14» › «Edit» |
| `/admin/schedule/import` | власник простору, адмін платформи | /me/feed button «Menu» › «Everything about the space» › «Import a schedule» (/admin/schedule/import) |
| `/admin/bookings` | — | **404 за адресою** (хост); комірку знято свідомо (#8329), редирект — #9575 |
| `/admin/bookings/new` | — | вхід у коді з `FlowClassCheckoutPicker`, `JoinWaitlistSheet`, `RoleBasedFeedAssistProvider`; клік не зроблено |
| `/admin/bookings/waitlist` | — | **404 за адресою** (хост); комірку знято свідомо (#8329), редирект — #9575 |
| `/admin/attendance` | — | переадресація (хост, відкрито за адресою) → `/calendar` |
| `/admin/crm` | — | переадресація (хост, відкрито за адресою) → `/me/feed?group=clients`; клік: «Меню» → «Усе про простір» → «Учні» |
| `/practitioner/students` | викладач | /me/feed button «Меню» › «Усе про викладання» › «Мої учні» (/practitioner/students) |
| `/practitioner/students/{personid}` | — | вхід у коді з `TeacherStudentsPage`, `AddStudentSheet`; клік не зроблено: у демо-сиді списки «Учні» порожні (замір 05.11, `collab.host`, `s5.host`) |
| `/admin/crm/new` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/crm/{ClientId}` | — | переадресація на `/me/feed?group=clients&client={id}`; клік: «Меню» → «Усе про простір» → «Учні» → рядок учня → «Відкрити» (картка відкривається на місці, адреса не змінюється); виміряно 05.11 на локальному стенді з одним доданим учнем (`collab.host`) |
| `/admin/memberships` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/memberships/new` | власник простору | /me/feed?group=memberships link › «New membership» (/admin/memberships/new) |
| `/admin/memberships/{MembershipId}/edit` | — | вхід у коді з `ClientDetail`, `MembershipPlansSettingsBody`; клік не зроблено: у демо-сиді немає абонементів |
| `/admin/memberships/plans` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/memberships/plans/new` | — | вхід у коді з `MembershipPlansSettingsBody` (місце «Абонементи» в налаштуваннях); клік не зроблено |
| `/admin/payments` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/payments/checkout` | власник простору | /me/feed button «Menu» › «Everything about the space» › «Checkout» (/admin/payments/checkout) |
| `/admin/shop/products` | — | переадресація (хост, відкрито за адресою) → `/settings?active=shop`; клік: «Усе про простір» → «Магазин» |
| `/admin/shop/products/new` | — | переадресація (хост, відкрито за адресою) → `/me/feed` |
| `/admin/shop/orders` | — | переадресація (хост, відкрито за адресою) → `/me/feed?group=orders` |
| `/admin/shop/orders/new` | — | переадресація (хост, відкрито за адресою) → `/me/feed` |
| `/admin/analytics` | — | **404 за адресою** (хост); комірку знято свідомо (#8329), редирект — #9575 |
| `/admin/gamification` | — | переадресація (хост, відкрито за адресою) → `/me/feed?group=achievements` |
| `/admin/learning-paths` | — | **404 за адресою** (хост); комірку знято свідомо (#8329), редирект — #9575 |
| `/admin/practitioners` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/notifications` | — | **404 за адресою** (хост); комірку знято свідомо (#8329), редирект — #9575 |
| `/admin/settings` | — | переадресація (хост, відкрито за адресою) → `/settings`; клік: «Акаунт» → «Налаштування» |
| `/admin/settings/studio` | — | переадресація (хост, відкрито за адресою) → `/settings?active=space-profile` |
| `/admin/settings/disciplines` | — | переадресація (хост, відкрито за адресою) → `/settings?active=space-disciplines` |
| `/admin/settings/messenger` | — | переадресація (хост, відкрито за адресою) → `/settings?active=messenger` |
| `/admin/settings/telegram` | — | переадресація (хост, відкрито за адресою) → `/settings?active=telegram` |
| `/admin/settings/billing/plans` | власник простору | /settings?active=shop link › «The shop is a Pro feature
Compare plans» (/admin/settings/billing/plans) |
| `/admin/content` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/content/new` | власник простору | /settings?active=space-pages link › «Create page» (/admin/content/new) |
| `/admin/content/{Id}` | власник простору | /settings?active=space-pages link › «Create page» (/admin/content/new) |
| `/account/sign-in` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Create a profile» (/account/sign-in?mode=register&intent=teach) |
| `/account/register` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/complete-phone-signup-form` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/complete-facebook-signup-form` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/telegram-signin/waiting` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/forgot-password` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/reset-password` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/verify-email` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/phone-claim` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/sign-out` | адмін платформи | /error/403 link › «Sign in with another account» (/account/sign-out) |
| `/account/tenant-unavailable` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/settings` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/account/settings/security` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/settings` | учень, викладач, власник простору, адмін платформи | /me/feed link › «Change disciplines →» (/me/settings?active=disciplines) |
| `/activate` | учень, адмін платформи | /me/feed button «Menu» › «Create» › «Become a teacher» (/activate) |
| `/onboarding/host` | — | хост; клік: «Меню» → «Створити» → «Створити простір»; викладач: «Menu» → «Create» → «Create a space» |
| `/practitioner/spaces/new` | учень, викладач | /me/feed button «Menu» › «Create» › «Create a space» (/onboarding/host) |
| `/telegram-miniapp/` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/` | гість | start-or-queued |
| `/pricing` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «» (/pricing) |
| `/bring-flowos` | — | власна сторінка; клік-шлях ще не знайдено (відкривається за адресою) |
| `/discover` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioners` | учень, викладач, власник простору, адмін платформи, гість | /me/feed link › «Find classes» (/practitioners) |
| `/contacts` | учень, викладач, власник простору, адмін платформи, гість | /pricing link › «Contacts» (/contacts) |
| `/data-deletion` | учень, викладач, власник простору, адмін платформи, гість | /pricing link › «Deleting your data» (/data-deletion) |
| `/privacy` | учень, викладач, власник простору, адмін платформи, гість | /pricing link › «Privacy Policy» (/privacy) |
| `/terms` | викладач, гість | /account/sign-in?mode=register&intent=teach link › «Terms» (/terms) |
| `/offer` | учень, викладач, власник простору, адмін платформи, гість | /pricing link › «Public Offer» (/offer) |
| `/refund-policy` | учень, викладач, власник простору, адмін платформи, гість | /pricing link › «Refund Policy» (/refund-policy) |
| `/error/403` | адмін платформи | /calendar button «+ Class on 5 November» |
| `/error/404` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/error/500` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/p/{slug}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «INSTRUCTOR
Будимир Петлюра
Hatha» (/p/budymyr-petliura) |
| `/p/{ActorSlug}/pages/{PageSlug}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/pages/{TenantSlug}/{Slug}` | викладач | /s/demo-studio link › «About Demo Studio
›» (/pages/demo-studio/about) |
| `/s/{slug}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «C
STUDIO · ОДЕСА
Clients Studio — Одеса» (/s/demo-crm) |
| `/s/{Slug}/classes` | учень, викладач, власник простору, адмін платформи, гість | /s/demo-crm/book/993b73f1-e779-4283-a29c-16ee938c520c link › «Close» (/s/demo-crm/classes) |
| `/s/{Slug}/shop` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/s/{Slug}/book/{SlotId}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Book
nearest — Today, 11:00» (/s/demo-crm/book/993b73f1-e779-4283-a29c-16ee938c520c) |
| `/b/{Token}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/s/{Slug}/buy/{PlanId}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/events/{SlotId}/book` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Book
nearest — Saturday, 20:00» (/events/9ee4ad6e-98d6-4958-8907-ece43cd330df/book) |
| `/embed/s/{Slug}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/payments/mono-terminal/return/{paymentId}` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
| `/platform` | — | без входу: двері з меню немає — #9554 |
| `/platform/audit` | — | без входу: двері з меню немає — #9554 |
| `/platform/conversion-leads` | — | без входу: двері з меню немає — #9554 |
| `/platform/feedback` | — | без входу: двері з меню немає — #9554 |
| `/platform/integrations` | — | без входу: двері з меню немає — #9554 |
| `/platform/legal` | — | без входу: двері з меню немає — #9554 |
| `/platform/metrics` | — | без входу: двері з меню немає — #9554 |
| `/platform/notifications` | — | без входу: двері з меню немає — #9554 |
| `/platform/outbox` | — | без входу: двері з меню немає — #9554 |
| `/platform/practitioners` | — | без входу: двері з меню немає — #9554 |
| `/platform/privacy-requests` | — | без входу: двері з меню немає — #9554 |
| `/platform/roles` | — | без входу: двері з меню немає — #9554 |
| `/platform/studios` | — | без входу: двері з меню немає — #9554 |
| `/platform/subscriptions` | — | без входу: двері з меню немає — #9554 |
| `/platform/users` | — | без входу: двері з меню немає — #9554 |
| `/favicon.ico` | — | вхід, токен або системна сторінка — на неї ведуть листи, редиректи чи двері; меню не потрібне |
