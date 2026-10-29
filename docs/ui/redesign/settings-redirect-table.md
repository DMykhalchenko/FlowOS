# `/settings?active=<id>` — redirect table (#9134)

Trace IDs: D52-N2, D46-N2, DEC-349 · Owner decision 2026-10-29 (#9134): old links keep working through a redirect table. A role item opens **its «Меню» block on the right tile**; an item that belongs to no role goes to `/me/account`; a bare `/settings` opens «Акаунт». **The owner checks this table together with the boards before any code** (DoD of #9134).

Boards: the blocks and tiles named below are on [`MenuOwner`](canvas/MenuOwner.html), [`MenuOwnerOpen`](canvas/MenuOwnerOpen.html) and their `Desk*` / `Dark` pairs (phone and 1440). «Навчання» = the student block, «Викладання» = the teacher block, «Простір» = a space block of the person's own (the space the old link named).

Source of the keys: every `?active=` id in `docs/ui/pages/settings/spec.md` (the unified tree) plus every `active=` found in `src/**` that the spec does not list. Keys that live only in emails and messengers are **not** in the repository: the owner lists them (open question 3).

## Role items → a «Меню» block

| `active=` | Was (group · category) | Goes to (block · tile) |
|---|---|---|
| `disciplines` | Учень · Дисципліни | Навчання · Дисципліни |
| `payment-methods` | Учень · Оплата | Навчання · Оплати |
| `teach-disciplines` | Викладач · Дисципліни | Викладання · Напрями |
| `teacher-bookings` | Викладач · Заняття | Викладання · Заняття |
| `teacher-notifications` | Викладач · Сповіщення | Викладання · Сповіщення |
| `learning-paths` | Викладач · Плани навчання | Викладання · Плани |
| `pages` | Викладач · Сторінки | Викладання · Сторінки |
| `google-calendar` | Викладач · Google Календар | Викладання · Google Календар |
| `public-feed` | Викладач · Публічний фід | Викладання · Публічний фід |
| `teacher-payments` | Викладач · Налаштування платежів | Викладання · Виплати |
| `teacher-subscription` | Викладач · Підписка і тарифи | Викладання · Тариф |
| `space-profile` | Простір · Профіль простору | Простір · Профіль |
| `space-disciplines` | Простір · Дисципліни | Простір · Дисципліни |
| `rooms` | Простір · Приміщення | Простір · Приміщення |
| `facilitators` | Простір · Викладачі | Простір · Викладачі |
| `leaders` | Простір · Ведучі (D52, 22.10) | Простір · Викладачі |
| `access` | Простір · Доступи (D52, 22.10) | Простір · Доступи |
| `space-bookings` | Простір · Заняття | Простір · Заняття |
| `membership-plans` | Простір · Абонементи | Простір · Абонементи |
| `shop` | Простір · Магазин | Простір · Магазин |
| `space-pages` | Простір · Сторінки студії | Простір · Сторінки |
| `space-learning-paths` | Простір · Плани навчання студії | Простір · Плани |
| `integrations`, `telegram`, `messenger` | Простір · Інтеграції (+ Telegram, Messenger, one row in the list, spec) | Простір · Інтеграції |
| `space-payments` | Простір · Налаштування платежів | Простір · Оплати |
| `space-subscription` | Простір · Підписка і тарифи | Простір · Тариф |
| `space-notification-defaults` | Простір · Сповіщення студії | Простір · Сповіщення |

## Account items stay in Settings

Settings keeps the group «Акаунт» with three rows: «Профіль і вхід» (`profile`), «Безпека» (`security`) and «Приватність» (`privacy`) (owner, 2026-10-29). Their `?active=` ids keep working as they are. `notifications` and `appearance` are not rows of the list (they live in the avatar sheet and the right part of «Меню», as before) and open on `/me/account`; `appearance` already did (#7318). A bare `/settings` opens «Акаунт» (the list). An id nobody knows goes to `/me/account`.

## Keys in code that the spec does not list

| `active=` | Seen in | Goes to | Why |
|---|---|---|---|
| `trust` | `src/**` (3 places) | unchanged — the private feed cell «Довіра» (#6948) | not a settings category |
| `gallery` | `src/**` (2 places) | `/practitioner/profile/edit` | the gallery stays there (spec, #6958) |
| `practice` | `src/**` (1 place) | `/me/account` | «Практика» was removed (#6946, DEC-164) |
| `google` | `src/**` (1 place) | Викладання · Google Календар | same as `google-calendar` |
| `payments` | `src/**` (1 place) | Простір · Оплати if the person holds a space, otherwise Викладання · Виплати | the id does not say which one |
| `subscription` | `src/**` (2 places) | Простір · Тариф if the person holds a space, otherwise Викладання · Тариф | same |
| `teacher-people` | `src/**` (1 place) | Викладання, **no tile** | the three «Люди» categories have no row in the list and no tile on a board; see open question 2 |

## Open questions for the owner

0. **«Сповіщення»** (`notifications`) is an account category the owner did not name among the rows that stay. Proposal: not a row, `/me/account` as before; say if it is a row too.

1. **A person with a role item but without the role.** `?active=space-payments` for someone with no space: «Меню» has no such block. Proposal: `/me/account`, same as an unknown id.
2. **«Люди»** (`teacher-people` and its two siblings): the spec lists three categories that have no row, and the boards draw no tile. Where do they go: a tile in the block of their role, or `/me/account`?
3. **Links that live only in emails and messengers.** Give the list of ids those links carry (for example the booking-reminder and the invitation emails), so the table can be checked against them and not only against `src/**`.
4. **Which tiles an administrator sees** in a space block. The boards give an administrator the four first tiles and «Абонементи» only (the spec says «Host» for every item and does not tell an administrator from an owner).
