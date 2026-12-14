# Попит (`/admin/demand`) — page spec

Trace ID: TRC-UI-DEMAND-001 · DEC-270, D25-D1…D4 · #7469 (domain read: #7464, `GetSpaceDemandQuery`)

| field | value |
|---|---|
| **Route** | `/admin/demand` |
| **Auth** | owner or administrator of the space (`ISpaceAuthority`, the same check `GetSpaceDemandHandler` makes). Anyone else gets the standard no-access state |
| **Board** | `canvas/Demand.html`, `canvas/DemandEmpty.html`, `canvas/DeskDemand.html`, `canvas/DeskDemandEmpty.html` — via [`board-index.md`](../../../redesign/board-index.md) |
| **Entries** | the row «Попит · N запитів від 3+ людей · без імен ›» on «Огляд» (drawn on `DeskOverview`); the row «Попит» in the menu «Усе про простір → Розклад» ([`menu-places-coverage.md`](../../../redesign/menu-places-coverage.md)) |
| **Release flag** | none of its own: the page is new and unlinked until both entries ship |

## What it shows

Two groups, read through `GetSpaceDemandQuery(actor, space, timeZoneId)` and never anything finer than the result holds (INV-PRIV-003):

- **Запити на заняття** («за 30 днів»): open `SessionInterestRequest`s naming the space, grouped by weekday and hour of the requested window in the space's zone, and by format. A request has **no discipline** (it is addressed to a teacher), so a row is *what time and what format*: «середа · 19:00», sub-line «групове» or «індивідуальне» (`SessionFormat`), the count on the right («6 людей»).
- **Інтерес до дисциплін** («серед ваших учнів»): a discipline the space's students declared in their profiles, with the count. Confidential disciplines are never counted (#7464).

A group exists only from `AggregateDisclosure.MinimumGroupSize` people (3). Below it nothing is drawn — no row, no «2 людини», no name, no id. With no group at all, one line and no action: `DemandEmpty` / `DeskDemandEmpty`.

Counts read «N людей» / «N людини» by Ukrainian plural rules (3–4 → «людини», 5+ and 11–14 → «людей»).

## «Створити»

Every row carries «Створити» (phone: the pill in the row; desktop: the main key, with its label, in the foot of the panel of the chosen group). It opens the event wizard (`/admin/schedule/new`) and the wizard fills in what the group holds; the person can change any value:

| From | Query |
|---|---|
| a request row | `?days=<mon…sun>&from=HH:00&format=<individual\|group>` |
| a discipline row | `?discipline=<key>` |

The page creates nothing itself and writes nothing: it reads aggregates, and the wizard's own save is the only write (DEC-270, D25-D3).

## Desktop

The list (two sections) on the left, the panel of the chosen group on the right (`FlowMasterDetail`, as `DeskStudents`): the condition (when, format, how many — «без імен»), a note that a group is visible from 3, and the main key «Створити» in the foot. The first row is chosen on open; «×» clears the choice.

## Data gaps recorded for the board (board-authoring §7)

- «онлайн» / «у залі» is not what a request holds — `SessionFormat` is `Individual` / `Group`. The board uses those.
- A request is one weekday and one hour, not «будні · вечір»: grouping several days or hours into one row would also change what counts as «3 people», so it is not drawn. If the owner wants day or time ranges, that is a change to #7464's read model first.

- **Назва напряму (#12375):** рядок, панель і шторка «Шукати викладача» показують назву напряму з таксономії мовою інтерфейсу; ключ таксономії лишається в посиланні «Створити» й у запиті.
- **Напрям, якого ніхто в просторі не веде (D52-X63c, дошка `DeskDemandSeekTeacher`, #12375):** поки запиту викладача немає, панель каже «серед ваших учнів», «в просторі її ніхто не веде», рядки «Хто веде», «Напрям», «Скільки» і що зробить «Шукати викладача». Коли запит уже відкрито, дошки немає: панель лишається панеллю інтересу з рядком про запит у нижній частині.
- **Хто веде напрям (D52-X91, дошки `DemandLed`, `DeskDemandLed`, `DemandLedPast`, `DeskDemandLedPast`, #12868):** «ніхто не веде» і «Шукати викладача» стоять, лише коли в просторі за період немає жодного заняття цього напряму. Напрям слота й інтересу порівнюються за ключем таксономії, не за назвою: той самий ключ або та сама родина (слот «Yoga» закриває інтерес «Hatha» і навпаки). Період: майбутні заняття й заняття за останні 8 тижнів; чернетки й скасовані не рахуються; слот практика-власника (оренда, запрошення) без `instructor_id` рахується, ведучий — власник слота. Панель показує імена з дисципліною їхніх занять («Марія · йога»); якщо майбутніх занять немає, лише минулі, — «Останнє заняття — 3 груд.». Якщо майбутні є, ведучі лише з минулими не показуються. Правило — `DemandLeadRule`.
