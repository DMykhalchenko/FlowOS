# `/settings?active=<id>` — where an old link lands (#9134)

Trace IDs: D52-N2, D46-N2, DEC-349 · Owner decisions 2026-10-29 (#9134): a bare `/settings` opens «Акаунт»; an old link keeps working; the table is checked by the owner with the boards.

**How it works now (layer 3).** The role groups «Учень», «Викладач», «Простір · Синтез» left the Settings list: each of their categories became a button of its role's block in «Меню» (boards `MenuPlacesSpace`, `MenuPlacesSpaceAll`, `DeskMenuPlacesSpaceAll` …). A category keeps its `?active=<id>` and its body: the button opens exactly that address, so **most old links need no redirect — the id is the same**. «‹ Назад» on such a body leads back to «Меню» (`/me/feed?menu=1`); the list beside it (from 768 px) holds the account rows only. What the code does for the ids that do change is in the second and third tables; the code is `SettingsDeepLinks.Alias` / `RouteFor` and `SettingsList.Stack`, tested in `SettingsListTests`.

Source of the ids: every `?active=` id of `docs/ui/pages/settings/spec.md` plus every `active=` found in `src/**` that the spec does not list. Ids that live only in emails and messengers are **not** in the repository: the owner lists them (open question 3).

## D52-N17 (#10622) — categories that became pages of their own

The old `?active=<id>` leaves `/settings` for the page, the rest of the query going with it; whoever holds the link — a role with no such entry reads the page's own «немає доступу». `Release.Menu.OwnPages` that gated this was removed in #10828 layer 7d.

| `active=` | Was | New address |
|---|---|---|
| `space-learning-paths` | Простір · Плани навчання студії | `/admin/learning-paths` |
| `learning-paths` | Викладач · Плани навчання | `/practitioner/learning-paths` |
| `student-people` | Учень · Викладачі | `/me/teachers` |
| `space-pages` | Простір · Сторінки студії | `/admin/content` |
| `pages` | Викладач · Сторінки | `/practitioner/content` |

The five ids above have no node in the settings tree and no row in the settings list; the redirect is all that is left of them.

«Види абонементів» (row 7) left the tree on its own, flag or no flag (#10946). Rows 1 and 2 («Сторінки» of a space and of a teacher) are the last two, on the boards ContentPages, DeskContentPages, PractitionerPages, DeskPractitionerPages (D52-X16).

## Role categories → the button of «Меню» that opens them (the address does not change)

| `active=` | Was (group · category) | «Меню» button (block · tile) |
|---|---|---|
| `disciplines` | Учень · Дисципліни | Навчання · Дисципліни |
| `payment-methods` | Учень · Оплата | Навчання · Оплати |
| `student-people` | Учень · Викладачі | Навчання · Викладачі |
| `teach-disciplines` | Викладач · Дисципліни | Викладання · Напрями |
| `teacher-bookings` | Викладач · Заняття | Викладання · Заняття |
| `teacher-notifications` | Викладач · Сповіщення | Викладання · Сповіщення |
| `learning-paths` | Викладач · Плани навчання | Викладання · Плани |
| `pages` | Викладач · Сторінки | Викладання · Сторінки |
| `google-calendar` | Викладач · Google Календар | Викладання · Google Календар |
| `public-feed` | Викладач · Публічний фід | Викладання · Публічний фід |
| `teacher-payments` | Викладач · Налаштування платежів | Викладання · Виплати (opens `/practitioner/payments`) |
| `teacher-subscription` | Викладач · Підписка і тарифи | Викладання · Тариф |
| `space-profile` | Простір · Профіль простору | Простір · Профіль |
| `space-disciplines` | Простір · Дисципліни | Простір · Дисципліни |
| `rooms` | Простір · Приміщення | страница «Приміщення» `/practitioner/venues` (#10622; категории больше нет) |
| `facilitators` | Простір · Викладачі | Простір · Викладачі |
| `space-bookings` | Простір · Заняття | Простір · Заняття |
| `membership-plans` | Простір · Абонементи | страница «Види абонементів» `/admin/memberships/plans` (доска `MembershipPlans`, #10946; без флага — категории больше нет) |
| `shop` | Простір · Магазин | Простір · Магазин |
| `space-pages` | Простір · Сторінки студії | Простір · Сторінки |
| `space-learning-paths` | Простір · Плани навчання студії | Простір · Плани |
| `integrations` | Простір · Інтеграції | Простір · Інтеграції — **stacks `telegram` and `messenger` under it**, as the merged row did |
| `space-payments` | Простір · Налаштування платежів | Простір · Оплати (feed cell `payments`) |
| `space-subscription` | Простір · Підписка і тарифи | Простір · Тариф |
| `space-notification-defaults` | Простір · Сповіщення студії | Простір · Сповіщення |

## Ids that change

| `active=` | Lands on | Why |
|---|---|---|
| `telegram`, `messenger` | the stacked body of «Інтеграції» | they have no button of their own |
| `leaders` | `facilitators` | «Ведучі» is the space's «Викладачі» (owner 22.10) |
| `google` | `google-calendar` | the same category under an older id |
| `payments` | `space-payments` for a person who holds a space, otherwise `teacher-payments` | the id does not say whose |
| `subscription` | `space-subscription` for a person who holds a space, otherwise `teacher-subscription` | the same |
| `gallery` | `/practitioner/profile/edit?active=gallery` | the gallery stays there (spec, #6958) |
| `practice` | `/me/account` | «Практика» was removed (#6946, DEC-164) |
| `trust` | `/me/feed?group=trust` | unchanged (#6948) |
| `appearance` | `/me/account` | unchanged (#7318) |
| anything unknown, or a role item for a person without the role | the list of «Акаунт» | the page never answers 404 |

## Account categories — they stay in Settings

The list holds «Профіль і вхід» (`profile`), «Безпека» (`security`) and «Приватність» (`privacy`), and the route row «Що нового». `notifications` is not a row; it keeps its body at `?active=notifications` (the bell of «Меню» opens it), and `teacher-people`, `student-people`, `space-people` («Люди») keep their bodies without a button.

## Open questions for the owner

1. **«Сповіщення»** (`notifications`) is an account category the owner did not name among the rows that stay. It keeps its body and the bell opens it; say if it should also be a row of the list.
2. **«Люди»** (`teacher-people`, `space-people`): the spec lists them without a row, the boards draw no button. They are reachable by address only. A button in the block of their role, or not at all?
3. **Links that live only in emails and messengers.** Give the list of ids those links carry (the booking-reminder and the invitation emails, for example), so the table is checked against them and not only against `src/**`.
4. **Which buttons an administrator sees** in a space block. The boards give an administrator the four first buttons and «Абонементи» only (the spec says «Host» for every item and does not tell an administrator from an owner), and the code follows the owner's rules.
5. **«Доступи»** has a button on the boards but no category in the tree, so the code draws none.
