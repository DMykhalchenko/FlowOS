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
| `/admin/memberships/plans` | `MembershipPlans`, `DeskMembershipPlans` | done: `MembershipPlansEmpty` | «+ Новий вид» in the header |
| `/admin/memberships` | — (no board) | done: `FeedMembershipsEmpty` (feed cell) | «Новий абонемент» above the cell |
| `/admin/shop/products` | `Shop`, `DeskShop` | done: `ShopEmpty` | «+ Додати» in «Товари» |
| `/admin/shop/orders` | — | done: `FeedOrdersEmpty` (feed cell) | «Нове замовлення» above the cell |
| `/practitioner/packages` | `TeacherPackages` | `TeacherPackagesEmpty` | create in the header |
| `/admin/practitioners` | `Leaders` | done: `LeadersEmpty` — both section headers drawn at 0 (D52-X6a) | «+ Запросити» / «+ Додати» in the section headers |
| `/admin/content`, `/practitioner/content` | `ContentPages`, `PractitionerPages` | done: `ContentPagesEmpty` | «Нова сторінка» in the header |
| `/admin/gamification` | `RewardRules` | `RewardRulesEmpty` | «+ Нове правило» |
| `/practitioner/host-leases` | `RentRequest`, `Halls` | done: `FeedHostLeasesEmpty` (feed cell) | «Запропонувати оренду» above the cell |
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

## Code side — what `src/Web/**` does at 0 items (read 2026-11-25 on `main` 9a329bb15)

Read, not rendered: the render proof is the test fence (D52-X38 part 2, #11456). «At 0» is what the source draws when the list has no rows.

**The search, so it can be repeated** (run from the repo root):

1. Every «add» key drawn in a component: `grep -rnE 'Name="(plus|add|person_add)"|Icon="(plus|add|person_add)"' --include=*.razor src/Web`, plus the buttons and links whose label key says Add / New / Create / Invite / Issue / Grant in `src/Web/**/*.razor` (the localizer key is the handle).
2. Every page action: `grep -rn 'new DockPageAction\|DockPageAction(' src/Web` — a key with `Create: true` is a create key; `FeedPage.DockPageActionList()` is the one list per feed group, and `FeedGroupPolicy.cs` (`AllowsCreate`) names the groups that may create.
3. For each hit, read the enclosing blocks upward: an `@if (… .Any() / .Count > 0 / != 0 …)`, an `@else` of a `Count == 0` branch, or a `@foreach` around the key means the key can vanish at 0. A key in a section header, above the list, in the dock or in the head does not.
4. Routes that are now only a redirect (`Nav.NavigateTo`) are followed to the screen they land on — the audit above lists the route, the code draws the screen behind it (`/me/feed?group=…`, `SettingsDeepLinks`).

Result: of the 12 «blocks work» rows above, **none hides its action at 0 on `main` today**. Two did, and were fixed before this table: `EventOwnerView` (#11447) and the leaders' section headers (#11183, D52-X6a). The rest already keep the action outside the list; what the boards of state 0 change there is where the key stands and how the empty line reads, not whether a person can start.

| Component | Route (today) | Action | At 0 items | Verdict | State-0 board |
|---|---|---|---|---|---|
| `EventOwnerView` | `/me/event/{SlotId}` | «+ Додати» | header «Записані» + «+ Додати» + one quiet line (`Roster.Rows.Count > 0 \|\| CanAdd`) | fixed, #11447 | `EventOwnerEmpty` ✓ |
| `EventDetail` conduct step | the class sheet «Провести заняття» (`/admin/attendance`, `/me/close/{id}` redirect here) | «+ Без запису» (opens the search, «За номером», «Відвідувач») | with no student: header «Хто прийшов» + «+ Без запису», the organizer's row, one quiet line, no counter «0 з 0»; the add block is drawn only after the key is pressed | fixed, #11506 (layer 3 of #11456) | `AttendEmpty` ✓ |
| `EventDetail` sign-ups | the class sheet | «Додати учасника» (`ev-signup-add`) | drawn while `!SignUpsKnownEmpty \|\| CanAddParticipant \|\| …` — present for whoever may add | OK | `EventOwnerEmpty` ✓ |
| `FlowParticipants` | `CreateSlotPage`, `EventDetail` | `fp-add` | after the rows, drawn unless `MaxCount` is reached | OK | — |
| `InstructorsSettingsBody` | `/admin/practitioners` → settings «Ведучі» | «+ Додати» / «+ Запросити» in each section header | both headers always drawn («· 0 · + Додати»), no line under a zero header | fixed, #11183 | `LeadersEmpty` ✓ |
| `MembershipPlansSettingsBody` | `/admin/memberships/plans` | `mp-new` «+ Новий вид» | key above the list, then `mp-empty` line | OK | `MembershipPlansEmpty` ✓ |
| `FeedPage`, group Memberships | `/admin/memberships` → `/me/feed?group=memberships` | «Видати абонемент» (`Create`) | page action of the group, independent of rows; `Feed.MembershipsEmpty` line | OK | `FeedMembershipsEmpty` ✓ |
| `ProductListPage` | `/admin/shop/products` | `shp-add` «Додати товар» | in the section header, drawn for a Pro space; `_products.Count == 0` adds a line | OK (a non-Pro space gets the lock row, by design) | `ShopEmpty` ✓ |
| `FeedPage`, group Orders | `/admin/shop/orders` → feed | «Нове замовлення» (`Create`) | page action of the group | OK | `FeedOrdersEmpty` ✓ |
| `ContentPagesSettingsBody` | `/admin/content`, `/practitioner/content` | «Нова сторінка» (`AssistRow`) | row above the list, before the load state | OK | `ContentPagesEmpty` ✓ |
| `FeedPage`, group HostLeases | `/practitioner/host-leases` → feed | «Запропонувати оренду» (`Create`) | page action of the group; `Feed.HostLeasesEmpty` line | OK | `FeedHostLeasesEmpty` ✓ |
| `TeacherDisciplinesBoard` | `/me/settings/disciplines` | pick from the catalogue; «+ Власна» chip | the catalogue is the list, so it is never empty; the chip is drawn while `Mine.Count(IsOwn) < MaxOwn` | OK | `…Empty` not needed — no empty list |
| `SpaceDisciplinesBoard` | `/admin/settings/disciplines` | pick from the catalogue | same — the catalogue is the list | OK | `…Empty` not needed |
| — | `/practitioner/packages` | — | no `@page` in `src/Web` for this route; only the board `TeacherPackages` exists | nothing to fence | `TeacherPackagesEmpty` — wait for the screen |
| — | `/admin/gamification` | — | redirect to «Навчання»; no screen | nothing to fence | — |
| `FeedPage`, group Clients | `/admin/crm`, `/me/feed?group=clients` | «Додати учня», «Імпорт» | page actions of the group (`FeedRole.Clients when _tenantId is not null`) | OK | not in the owner's table — `MyStudentsEmpty` is the teacher's list, the studio's `/admin/crm` has no `…Empty` board |
| `TeacherStudentsPage` | `/practitioner/students` | «Запросити» | head key only from the first student; at 0 the same key stands in the empty section (`ts-invite`) | OK — the key is present both ways | `MyStudentsEmpty` ✓ |
| `FeedPage`, group NewStudents | `/me/feed?group=new-students` | «Запросити» (`Create`) | page action of the group | OK | — |
| `FeedPage`, groups Schedule, Studio | `/me/feed` | «Створити заняття» | `AllowsCreate` page action, same in every view | OK | `CalendarMonthEmpty` ✓ |
| `FlowCalendar` | `/calendar` | «+ Заняття на {date}» in the day header | drawn for whoever may create, with or without classes on the day | OK | `CalendarMonthEmpty` ✓ |
| `VenuesPage` | `/practitioner/venues` | «Додати зал» | 0 halls: the key stands in the empty block; with halls: in the dock (`ShowHeroAdd`) — one key either way | OK | — |
| `MessagesPage` | `/me/messages` | «Нове повідомлення» | key while `_canStartChat && IsIdle`, whatever the list holds | OK | — |
| `RoomsSettingsBody`, `LearningPathsSettingsBody`, `ShopSettingsBody` | settings | «+ …» `AssistRow` | row above the list | OK | — |
| `AccessSettingsBody` | `/settings` (place «Доступ») | «Запросити» | the administrators list always holds the owner | OK | — |
| `FeedPage`, groups Payments, RentLedger | `/me/feed?group=payments` | «Записати платіж» | key only for a studio actor (`_actualFacet != Teacher`); a teacher's payments have no create key by design | OK by design | `PaymentsEmpty` — to draw |
| `FeedPage`, groups Favorites, Enrollments, Trust, SessionInterest, Practitioners | `/me/feed` | — | read-only cells: no add action exists to hide; the empty cell offers «Знайти» / «Змінити дисципліни» | nothing to fence | — |

## Where #11456 (D52-X38) stands — 2026-11-26

| Part of the issue | Done in | What it holds |
|---|---|---|
| 1 — the table of this section | #11501 | the search, repeatable, and one row per screen with its verdict |
| 2 — the fence | #11502 | `EmptyStateMainActionFenceTests`: six feed groups, the shop page and the studio's pages rendered with no rows still draw their create key; red against three scratch mutations. The other screens of the table already had a zero-items test (named in the class comment) |
| 3 — blocking rows | #11447, #11183 (before the table), #11506 | none of the 12 «blocks work» rows hides its action at 0 on `main` today; the conduct step's key moved into the header on `AttendEmpty` |
| 4 — the remaining rows | this table | each row carries its verdict in the column above |

The rows still marked «to draw» (`MembershipPlansEmpty`, `MembershipsEmpty`, `ShopEmpty`, `OrdersEmpty`, `LeadersEmpty`, `ContentPagesEmpty`, `HostLeasesEmpty`, `PaymentsEmpty`, and the «only empty» screens of the first two tables) have **no code to change**: their action already stands outside the list, so what the board will fix is where the key stands and how the empty line reads. They are the owner's boards; when one is ratified, its row here gets a layer of its own and the fence above already holds the action in place. `/practitioner/packages` has no screen in `src/Web`.

Open question for the owner, not a definition-of-done item: the dock of the empty conduct step reads «Завершити» (as on `AttendAllCame`, D52-E2) while `AttendEmpty` draws «Готово».
