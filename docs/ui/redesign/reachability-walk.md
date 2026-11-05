# Прохід досяжності — кожен маршрут з меню чи посилання (#9390)

Дата: 2026-11-05. Автор: Tesseract. Джерела: [`menu-places-coverage.md`](menu-places-coverage.md), [`board-index.md`](board-index.md), таблиця #8226.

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

- Ліміт: 30 сторінок на роль (20 у гостя), решта черги не розкрита; тому «не знайдено» — **не** «недосяжно». Таких маршрутів нижче позначено окремо, і жоден не заведено як дефект без ручної перевірки.
- Один обліковий запис на роль. Рядки меню «лише коли комірка є в кільці» (`Черга`, `Нові учні`, `Види абонементів`, `Замовлення`, `Мої простори`, `Довіра`, див. `LauncherSheet.BuildMenuAsync`, `Held(…)`) залежать від даних і прапорців; демо-запис їх не показав, і це не доказ, що рядок мертвий.
- Прапорці стенду не збігаються зі staging за визначенням; значення `Release.Shell.MenuBoard` на staging не перевірялося.

## Знахідки

1. **Двері в `/platform/*` немає ні в меню, ні в листі «Я».** Адмін платформи (`dev-owner@flowos.local`, роль `PlatformAdmin`): `/platform` відкривається за адресою й показує дерево з 15 пунктами, але зі `/me/feed`, меню (Навчання → «Усе про навчання») і листа «Я» (`/me/feed?menu=me`, 1440 px) жодне посилання на `/platform` не веде (замір: `a[href*="/platform"]` на `/me/feed?menu=me` — порожній список). Таблиця покриття каже, що «Платформа» — значок у ряду місць лише для адміністратора платформи; `LauncherSheet.razor` не згадує Платформу, а `MainLayout._platformLinks` іде лише в `AccountSurface`. Усі 15 маршрутів `/platform/*` досяжні тільки набором адреси. Заведено окремим issue: #9554.
2. Меню власника простору містить усі рядки таблиці покриття, що мають комірку в кільці: Огляд, Розклад, Запити на оренду, Імпорт розкладу, Учні, Ведучі, Оплати, Абонементи, Каса, Магазин, Сторінки, Плани навчання, Налаштування простору (клік-шлях: «Меню» → «Усе про простір»).
3. Меню учня: «Усе про навчання» дає «Мої викладачі» і «Налаштування»; «Мої простори» й «Довіра» рядка не мають (комірки в кільці цього облікового запису немає — див. межі).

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
| `/me/event/{SlotId}` | викладач, власник простору | /me/feed button «Filter» › «Menu» › «MY NEXT
Sat 20:00 Yin та розслаблення» (/me/event/9ee4ad6e-98d6-4958-8907-ece43cd330df) |
| `/me/close/{OccurrenceId}` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/history` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/membership` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/notifications` | учень, викладач, власник простору, адмін платформи | /me/feed link › «Events» (/me/notifications) |
| `/me/whats-new` | учень, викладач, адмін платформи | /settings link › «What's new» (/me/whats-new) |
| `/me/account` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/me/profile` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/me/settings` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/settings/disciplines` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/me/settings/profile` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/me/feedback` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/feedback` | гість | /contacts link › «Send» (/feedback) |
| `/practitioner/find-hall` | викладач | /me/feed button «Menu» › «Everything about teaching» › «Find a hall» (/practitioner/find-hall) |
| `/practitioner/schedule` | викладач | /me/feed button «Menu» › «Everything about teaching» › «My schedule» (/practitioner/schedule) |
| `/practitioner/calendar` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/events/new` | викладач, власник простору | /me/feed button «Filter» › «Menu» › «Create a class» (/practitioner/events/new) |
| `/practitioner/events/{SlotId}/edit` | викладач | /me/feed button «20:00 Yin та розслаблення 0/10» › «Edit» |
| `/practitioner/spaces` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/venues` | викладач | /me/feed button «Menu» › «Everything about teaching» › «Premises» (/practitioner/venues) |
| `/practitioner/venues/new` | викладач | /practitioner/venues button «Додати» |
| `/practitioner/find-space` | викладач | /me/feed button «Menu» › «Everything about teaching» › «Find a space» (/practitioner/find-space) |
| `/practitioner/host-leases` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/host-leases/new` | власник простору | /me/feed?group=host-leases link › «Offer a space» (/practitioner/host-leases/new) |
| `/practitioner/rent-charges` | викладач | /me/feed?group=studio-relations&view=leases link › «Розрахунки» (/practitioner/rent-charges) |
| `/practitioner/payments` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/collaborations` | викладач | /me/feed button «Menu» › «Everything about teaching» › «Collaboration with studios» (/practitioner/collaborations) |
| `/practitioner/instructors` | власник простору | /me/feed button «Menu» › «Everything about the space» › «Hosts» (/practitioner/instructors) |
| `/practitioner/instructors/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/collaborations/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/students/invite` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/invite/{token}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/practitioner/trust` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/profile` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/profile/edit` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/settings` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/settings/disciplines` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/content` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioner/content/new` | викладач | /settings?active=pages link › «Створити сторінку» (/practitioner/content/new) |
| `/practitioner/content/{Id}` | викладач | /settings?active=pages link › «Створити сторінку» (/practitioner/content/new) |
| `/practitioner/media-library` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/schedule` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/schedule/new` | власник простору, адмін платформи | /me/feed button «Filter» › «Menu» › «Create a class» (/admin/schedule/new) |
| `/admin/schedule/{SlotId}/edit` | власник простору | /me/feed button «09:00 Хатха для всіх Оксана Г. 0/14» › «Edit» |
| `/admin/schedule/import` | власник простору, адмін платформи | /me/feed button «Menu» › «Everything about the space» › «Import a schedule» (/admin/schedule/import) |
| `/admin/bookings` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/bookings/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/bookings/waitlist` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/attendance` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/crm` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/students` | викладач | /me/feed button «Menu» › «Everything about teaching» › «My students» (/practitioner/students) |
| `/practitioner/students/{personid}` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/crm/new` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/crm/{ClientId}` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/memberships` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/memberships/new` | власник простору | /me/feed?group=memberships link › «New membership» (/admin/memberships/new) |
| `/admin/memberships/{MembershipId}/edit` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/memberships/plans` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/memberships/plans/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/payments` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/payments/checkout` | власник простору | /me/feed button «Menu» › «Everything about the space» › «Checkout» (/admin/payments/checkout) |
| `/admin/shop/products` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/shop/products/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/shop/orders` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/shop/orders/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/analytics` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/gamification` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/learning-paths` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/practitioners` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/notifications` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings/studio` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings/disciplines` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings/messenger` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings/telegram` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/settings/billing/plans` | власник простору | /settings?active=shop link › «The shop is a Pro feature
Compare plans» (/admin/settings/billing/plans) |
| `/admin/content` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/admin/content/new` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/admin/content/{Id}` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/account/sign-in` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Create a profile» (/account/sign-in?mode=register&intent=teach) |
| `/account/register` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/complete-phone-signup-form` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/complete-facebook-signup-form` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/telegram-signin/waiting` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/forgot-password` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/reset-password` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/verify-email` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/phone-claim` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/sign-out` | адмін платформи | /error/403 link › «Sign in with another account» (/account/sign-out) |
| `/account/tenant-unavailable` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/settings` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/account/settings/security` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/settings` | учень, викладач, власник простору, адмін платформи | /me/feed link › «Change disciplines →» (/me/settings?active=disciplines) |
| `/activate` | учень, адмін платформи | /me/feed button «Menu» › «Create» › «Become a teacher» (/activate) |
| `/onboarding/host` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/practitioner/spaces/new` | учень, викладач | /me/feed button «Menu» › «Create» › «Create a space» (/onboarding/host) |
| `/telegram-miniapp/` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/` | гість | start-or-queued |
| `/pricing` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «» (/pricing) |
| `/bring-flowos` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/discover` | — | переадресація — клік веде на ціль, сам шлях лише за адресою |
| `/practitioners` | учень, викладач, власник простору, адмін платформи, гість | /me/feed link › «Find classes» (/practitioners) |
| `/contacts` | учень, адмін платформи, гість | /pricing link › «Contacts» (/contacts) |
| `/data-deletion` | учень, адмін платформи, гість | /pricing link › «Deleting your data» (/data-deletion) |
| `/privacy` | учень, адмін платформи, гість | /pricing link › «Privacy Policy» (/privacy) |
| `/terms` | гість | /account/sign-in link › «Terms» (/terms) |
| `/offer` | учень, адмін платформи, гість | /pricing link › «Public Offer» (/offer) |
| `/refund-policy` | учень, адмін платформи, гість | /pricing link › «Refund Policy» (/refund-policy) |
| `/error/403` | адмін платформи | /calendar button «+ Class on 5 November» |
| `/error/404` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/error/500` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/p/{slug}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «INSTRUCTOR
Будимир Петлюра
Hatha» (/p/budymyr-petliura) |
| `/p/{ActorSlug}/pages/{PageSlug}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/pages/{TenantSlug}/{Slug}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/s/{slug}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «C
STUDIO · ОДЕСА
Clients Studio — Одеса» (/s/demo-crm) |
| `/s/{Slug}/classes` | учень, адмін платформи, гість | /s/demo-crm/book/993b73f1-e779-4283-a29c-16ee938c520c link › «Close» (/s/demo-crm/classes) |
| `/s/{Slug}/shop` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/s/{Slug}/book/{SlotId}` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Book
nearest — Today, 11:00» (/s/demo-crm/book/993b73f1-e779-4283-a29c-16ee938c520c) |
| `/b/{Token}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/s/{Slug}/buy/{PlanId}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/events/{SlotId}/book` | учень, викладач, власник простору, адмін платформи, гість | /practitioners link › «Book
nearest — Saturday, 20:00» (/events/9ee4ad6e-98d6-4958-8907-ece43cd330df/book) |
| `/embed/s/{Slug}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/payments/mono-terminal/return/{paymentId}` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
| `/platform` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/audit` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/conversion-leads` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/feedback` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/integrations` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/legal` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/metrics` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/notifications` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/outbox` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/practitioners` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/privacy-requests` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/roles` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/studios` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/subscriptions` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/platform/users` | — | обхід не знайшов кліку (ліміт 30 сторінок на роль) — потребує ручної перевірки |
| `/favicon.ico` | — | вхід / токен / системна сторінка — на неї ведуть листи, редиректи або дверi, меню не потрібне |
