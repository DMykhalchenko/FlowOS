# Empty states — audit of list surfaces

Trace ID: TRC-UI-EMPTY-STATES-001 · D52-X38 · started 25.11.2026

Why: on prod the owner of the space «Синтез» created a class he leads himself and could not add a participant from its detail, in the calendar or in «Актуальне». Every board of the event detail drew a class that already had participants; the add action lived only inside the filled list, so with no participants it was gone. The rule now in `board-authoring.md` §5: every surface that shows a list has a board of its state 0, and the add action lives outside the list.

How this table was made: a script read every route row of `board-index.md` and looked for a board whose text says the list is empty («поки немає», «нікого», «нічого», …) or whose name ends in `Empty`. 39 of 180 rows have one. The rows below are the **list surfaces** among the other 141 (forms, errors, sign-in and single records are left out), classified by hand. «Blocks work» means a person cannot start: nothing to add from, nothing to create from.

Code side (agent): every place in `src/Web/**` where an add action is drawn inside `@if (… .Any())` / `@foreach` or a section hidden at `Count == 0`, and a guard test that renders each list surface empty and checks its main action. The two tables are merged here.

## State 0 missing — blocks work (draw first)

| Route | Boards today | State 0 to draw | Add action |
|---|---|---|---|
| `/me/event/{SlotId}` owner / leader | `EventOwner` (9 / 12), `EventOwnerEmpty` (#11447) | done: `EventOwnerEmpty`; `EventOwner` now carries «+ Додати» in the «Записані» header too | «+ Додати» in the section header |
| `/admin/attendance`, `/me/close/{id}` | `Attend` (6 booked) | done: `AttendEmpty` — «Ви · організатор», one line, «Готово» alone | «+ Без запису» in the header (moved out of the list end on `Attend` too, D52-X6) |
| `/admin/memberships/plans` | `MembershipPlans`, `DeskMembershipPlans` | `MembershipPlansEmpty` | «+ Новий вид» in the header |
| `/admin/memberships` | — (no board) | `MembershipsEmpty` | «Видати абонемент» |
| `/admin/shop/products` | `Shop`, `DeskShop` | `ShopEmpty` | «+ Новий товар» |
| `/admin/shop/orders` | — | `OrdersEmpty` | «Нове замовлення» |
| `/practitioner/packages` | `TeacherPackages` | `TeacherPackagesEmpty` | create in the header |
| `/admin/practitioners` | `Leaders` | `LeadersEmpty` — both section headers drawn at 0 (D52-X6a) | «+ Запросити» / «+ Додати» in the section headers |
| `/admin/content`, `/practitioner/content` | `ContentPages`, `PractitionerPages` | `ContentPagesEmpty` | «+ Нова сторінка» |
| `/admin/gamification` | `RewardRules` | `RewardRulesEmpty` | «+ Нове правило» |
| `/practitioner/host-leases` | `RentRequest`, `Halls` | `HostLeasesEmpty` | «Запропонувати оренду» |
| `/admin/settings/disciplines`, `/me/settings/disciplines` | `SpaceDisc`, `SettingsDiscLearn` | `…Empty` | «+ Додати дисципліну» |

## State 0 missing — the screen is only empty, nothing is blocked

| Route | Boards today | State 0 to draw |
|---|---|---|
| `/practitioner/payments`, `/admin/payments` | `Payments` | `PaymentsEmpty` |
| `/practitioner/rent-charges` | `RentCharges` | `RentChargesEmpty` |
| `/practitioner/students/{id}`, `/admin/crm/{id}` — a new student with no history | `MyStudentCard`, `StudentCard` | `StudentCardNew` (no bookings, no memberships; the actions «Записати», «Продати абонемент» stay) |
| `/s/{Slug}/classes` | `SpaceClasses` | `SpaceClassesEmpty` |
| `/s/{Slug}/shop` | `SpaceShop` | `SpaceShopEmpty` (live already shows «Товарів поки немає», #11381 row 14) |
| `/p/{slug}` — a teacher with no classes | `PublicProfile`, `PublicProfileQuiet` | check `PublicProfileQuiet` covers it |
| `/practitioners` — no results | `PractitionersPhone`, `Practitioners` | `PractitionersNoResults` |
| `/practitioner/find-hall` — no halls found | `FindHall…` | `FindHallEmpty` |
| `/guides` | `Guides` | not needed while the guides are ours |
| `/platform/*` lists | `Platform…` | low: the owner's console |

## Not list surfaces (left out)

Sign-in and account forms, errors, legal pages, the landing, wizards, single records, the «сразу после создания» rows (they are state 1 by definition), alarm and power states.
