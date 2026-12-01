# Every list the product shows has a defined order — audit

Trace ID: TRC-UI-LIST-ORDER-001 · FlowOS#11449 (owner 25.11, found while reporting #11448) · read 26.11.2026 on `main` 6629062c7

Why: the event list of a manual booking came back incomplete and out of order because the query returned whatever the database returned. The owner asked whether it is alone. It is not: this table is the sweep.

## What counts, and the rule

A list shown to a person has an **order that is a decision**: a key the person can read on the screen, a direction, and — where the list is paged or a button acts on «the first» row — a tie-break that makes the key total.

| Verdict | Meaning |
|---|---|
| OK | key and direction are what the screen shows or the spec names; pinned or not (the last column says which) |
| NO ORDER | no `OrderBy` at all, or an `OrderBy` on an id (a `Guid.NewGuid()` id sorts randomly but stably) |
| ORDER DIFFERS | the key is not what the person reads (a slug for a name, an enum key for a localized label, recency for a title), or it differs from the spec |
| NO TIE-BREAK | key defined, ties fall to the source order. A defect when the list is **paged** (`Skip/Take` on a non-unique key drops or repeats rows) or a button acts on the first row; otherwise listed and fixed where it is one line in a layer already open |
| PERSON | the person set the order (a drag, an author's block order, the order a form row was added); out of scope beyond its default |
| NOT A LIST | a fixed hand-written set, an enum option set, a single record, a form |

«Pinned» names a test that goes red when the sort is removed. A test that feeds a fake already-ordered input, or re-implements the sort in its own fake, pins nothing and counts as **none**.

## How it was read

Six read-only passes, one per slice of `board-index.md` (account · student · teacher and shared sheets · host space A and B · public · platform), each tracing component → client/handler → repository for every `@foreach`/`@for`/repeated row of the slice's routes. The claims that decide a fix were then re-read on `main` before this table was written (7 of 7 held: `BookingRepository.GetBySlotAsync`, `EfPractitionerProfileRepository.SearchAsync`, `ProductRepository.GetByTenantAsync`, `EfStudioCollaborationRepository.GetByActorAsync`, `ClientRepository.GetByLinkedActorAcrossTenantsAsync`, `LearningPathRepository.GetPagedAsync`, `PlaceCharacteristicsRepository.SearchByDisciplinesAsync`). Nothing was run: orders are read from code, and a collation question (`OrderBy(Name)` in SQL) is read as «the database's».

**One central fact.** Every list of `/me/feed` is ordered in memory by one `switch` in `FeedPage.razor` (`:3287-3383`), one chain per role, and **no chain in it ends in a stable key** (an id). The first keys are the owner's rulings and stay: `Payments` pending first, then `FeedTime` desc (`:3298`, the «зараз» axis of #2479); `Enrollments` active first, then `FeedTime` desc (`:3307`); `Orders` pending first, then `FeedTime` desc (`:3354`); `HostLeases` and `LeasedHalls` needs-attention, live, then window start desc (`:3314-3324`, no `FeedTime` at all); `Practitioners` and `Favorites` has-upcoming, then `FeedTime` (`:3375-3382`); `StudentInterest` and `CollaborationRequests` sent desc (`:3335,3340`); the rest `FeedTime` alone, ascending for «Актуальне», `SessionInterest` and the default (`:3288,3331,3383`), descending for Slots, Clients, Memberships and TrustHistory (`:3290,3350,3360-3368`). `Trust` and `RentLedger` keep the source order on purpose (`:3345,3348`). Rows equal on every key of a chain keep the order the source returned. So the defect is NO TIE-BREAK, not «one key», and the order a source sets is overwritten except in those ties: a test of a source's sort pins nothing the person sees (rows marked «source only» below).

**The search, so it can be repeated** (from the repo root): `grep -rn "@foreach\|@for " src/Web --include=*.razor` for the lists drawn; `grep -rn "ToListAsync" src --include=*.cs` for the reads (369 on 26.11, 221 of them without an `OrderBy` in the statement — most are workers, existence checks and single-row lookups, which the guard of layer 2 names one by one in its baseline).

## Defects by layer of the stack

The layers are decided here, up front (`AGENTS.md` → *A task is finished by its PR, or by layers decided up front*); a defect sits in exactly one.

| Layer | Content | Defects fixed |
|---|---|---|
| 1/9 | this table | — |
| 2/9 | the guard: a read path of a list states its order, with a baseline that only shrinks; the review rule | none (it names every unordered read once) |
| 3/9 | bookings of a class: sign-up list, roster «Хто прийшов», cancel-class bookings, the pay-link attendees | B1 B2 B3 B4 |
| 4/9 | people and spaces: teacher search, collaborations, find-space, studios of a teacher, «Мої викладачі», notification rows per space | P1–P7 |
| 5/9 | catalogues: shop picker and order lines, content pages, learning plans, help, the «recent clients» default, halls | C1–C7 |
| 6/9 | the sources under the feed and the schedule: the repositories and clients that feed the chains, the class catalogue, the schedule lists, the embed (everything outside `.razor`) | F1, F3, F7 (but `StudioClassesPage`), the non-razor part of F6 |
| 7/9 | the platform console and the operability lists | M1–M8 |
| 8/9 | the tests layer 7 left (Telegram duplicate reader, a teacher's own disciplines, role holders, access members, stored cards, Telegram channels, the audit log), the offline snapshot, the city and filter alphabets of the studio directory and `StudioClassesPage`, the schedule agenda | L6, L1 (part), F7 (the page), M2 M4 M7 M8 (tests) |
| 9/9 | the razor leftovers that need their board read and the owner's calls — F2 the calendar, F4 «Потребує дії», F5 favourites, F6 the catalogue page counts and cities, F8 the clients list, L1 `ClassCataloguePage` districts, L2, L3, L4, L5; this table brought to its final state; **the issue closes here** — done in this layer | F2 F4 F5 F6 F8, L1 (rest), L2–L5 |

**Final state (layer 9, 26.11).** Every row B, P, C, F, M and L above is fixed, settled or pinned, each with the test that names it; the ones that stay *pinned, not proven* are the reads that `Include` a collection or run over a unique index ending in the id (memberships, Shop orders, enrolments, learning-path pages, the practitioner's interest list, followed people, the audit log and its status history), where EF or the index already gives the order and the explicit key says so. What the guard still holds is a baseline of **205 unordered reads in 101 files** (`ListReadOrderBaseline.txt`): workers, existence checks, single-row lookups and in-memory sets that the audit's sweep did not find to be a list a person reads (they were classified by their callers, not re-read one by one); the number only shrinks, and a new list read path that states no order fails `ORDER-001`. Two orders are the owner's calls and are recorded as such: passkeys oldest first (26.11), and the student's own unpaid bookings interleaved with the stored rows of «Потребує дії» by deadline (26.11, `NeedsActionBlock/spec.md:18`).

### B — bookings of a class (layer 3)

| # | Defect | Where | Verdict |
|---|---|---|---|
| B1 | the sign-up list «Записані» of a class sheet sorts by `BookingId`, a random Guid | `BookingRepository.GetBySlotAsync:276` → `SignUpListClient:104-118` → `EventDetail.razor:1368`. (The owner's view, `EventOwnerView:147`, reads `ClassRosterClient` → `GetClassRosterQuery`, which sorts `RequestedAtUtc, Id`: defined, and left as it is — layer 3 corrects this row, which first named it.) | NO ORDER — **fixed, layer 3** |
| B2 | the roster «Хто прийшов»: host, teacher, then students in that random order, then walk-ins in `occurrence.Parts` order (a split query with no order of its own) | `AttendanceAdminClient.cs:353-455`, `ResolveConfirmedStudentsAsync:899-906` → `WhoCameList.razor:39` | NO ORDER — **fixed, layer 3** |
| B3 | cancel-class «paid bookings» list: `RequestedAtUtc` desc, no tie-break | `BookingRepository.cs:66-77` (`GetBySlotIdsAsync`) → `EventDetailClient:1700` | NO TIE-BREAK — **fixed, layer 3** (`ThenByDescending(Id)`) |
| B4 | the pay-link picker's attendees: booking order | `ClassCheckoutClient.GetAttendeesAsync:116-126` → `PayLinkSheet.razor:275` (found by the layer-3 scout, not by the sweep) | NO ORDER — **fixed, layer 3** (by name) |

### P — people and spaces (layer 4)

| # | Defect | Where | Verdict |
|---|---|---|---|
| P1 | `/practitioners` «Викладачі» and the teacher half of «Усі»: the 24-row window is cut from `OrderBy(Id)` before the page re-sorts, so *which* teachers appear is arbitrary; the invite search sheet cuts 20 the same way; the discipline page and the JSON endpoint read the same repository | `EfPractitionerProfileRepository.cs:186,134,75` → `DiscoverClient`, `LeaderInviteClient.cs:92-108` | NO ORDER — **fixed, layer 4** (`SearchAsync` and `GetByDisciplineAsync`: name, id last) |
| P2 | collaborations of a teacher: no `OrderBy`, then `Take(20)` on the public profile | `EfStudioCollaborationRepository.GetByActorAsync:29-33` → `CollaborationClient`, `CollaborationsPage`, `SpacesFeedSource`, `/p/{slug}` «Де викладаю» | NO ORDER — **fixed, layer 4** (`CollaborationClient`: studio name, tenant id, id; the studio's name is joined there, not in the Practitioner module). The page's two groups keep that order inside each; a rank of statuses inside «Співпраці» was not added — nothing in the spec asks for one |
| P3 | find-space results: all places loaded, filtered in memory, no sort (the page only moves the recommended one first) | `PlaceCharacteristicsRepository.SearchByDisciplinesAsync:32-37` | NO ORDER — **fixed, layer 4** (`SearchSpacesByDisciplinesHandler`, where the space's name is known: name, tenant id) |
| P4 | «Де веде» on a teacher's detail: instructors by linked actor, no sort | `StudioInstructorRepository.GetByLinkedActorIdsAsync:28-40` → `PractitionerDiscoveryFeedSource` → `PractitionerDetail.razor:334` | NO ORDER — **fixed, layer 4** (in the feed source, after the studio names are resolved: name, tenant id; the repository has 20+ callers that read a set and is left) |
| P5 | «Мої викладачі»: teachers and spaces, no sort (the test applies `.Order()` itself and hides it) | `EfEdgeRepository.cs:42-49`, `ClientRepository.GetByLinkedActorAcrossTenantsAsync:29-33` → `MyTeachersClient.cs:59-98` | NO ORDER — **fixed, layer 4** (`MyTeachersClient`: teachers by name, a teacher with no profile name last; spaces by name; the test no longer sorts the result itself) |
| P6 | notification «where it goes» rows, one per space; `studios[0]` also decides whose preferences load | same `ClientRepository` method → `CrmAdminClient.cs:383-398` → `NotificationsSettingsBody.razor:186,796` | NO ORDER — **fixed, layer 4** (`GetStudiosWhereActorIsClientAsync`: space name, then ids; a person in several spaces now loads the first by name — it was whichever the database returned first) |
| P7 | public profile sessions: `StartUtc` only, and the booking CTA books «the first» row | `PublicScheduleClient.cs:414`, `ScheduleSlotRepository.cs:279` → `/p/{slug}` | NO TIE-BREAK (CTA) — **fixed, layer 4** (`ThenBy(SlotId)` in the client, where the 20 are cut; the repository's six other callers read sets and are left) |

### C — catalogues and content (layer 5)

| # | Defect | Where | Verdict |
|---|---|---|---|
| C1 | the product picker of «Нове замовлення» sorts by a random id, then keeps the first 50 | `ProductRepository.GetByTenantAsync:19` → `FlowProductPicker.razor:43-47` | NO ORDER — **fixed, layer 5: `GetByTenantAsync` reads name, id before Skip/Take** |
| C2 | line items of a shop order: `Include` with no order | `OrderRepository.cs:16-23` → `ShopIssueSheet:24`, `ShopOrderPanel:93` | NO ORDER (the physical order of `shop.order_line_items` is the database's; not shown by code) — **not a defect once read: the owned collection comes back in the order the lines were added; layer 5 pins it (`ShopListOrderTests`) — the first line is the order's label** |
| C3 | content pages: `UpdatedAt` desc only, with `Skip/Take`; the old spec says «draft above» | `ContentPageRepository.cs:38,51,59`, `PlatformContentPageRepository.cs:54,68` → `ContentPagesSettingsBody.razor:45`, `/s/{slug}` «Сторінки», `/p/{slug}` «Сторінки» | NO TIE-BREAK (paged) · ORDER DIFFERS from `admin/content/spec.md:27` (a retired cell) — **fixed, layer 5: a draft first, then the newest edit, the id last, on the three settings lists; the id after `UpdatedAt` on the public published reads; the spec says so** |
| C4 | learning plans: `UpdatedAt` desc only, paged, a silent 500 cap; the feed spec says draft above | `LearningPathRepository.GetPagedAsync:28-42` → `LearningPathsSettingsBody.razor:49`, `EnrolPlanSheet:40` (the enrol sheet reads titles) | NO TIE-BREAK (paged) · ORDER DIFFERS — **fixed, layer 5: the same band and id on `GetPagedAsync`; the two pickers list by title, the id last** |
| C5 | `/help`: role enum then the embedded file name (the English slug), not the Ukrainian title the reader sees | `HelpCatalogue.cs:44-45` → `HelpIndexPage:35,48` | ORDER DIFFERS — **fixed, layer 5: `OfRole` and `Search` (what the index and the panel list) read by title, the slug last; `ForRoute` keeps the file order, its tie-break** |
| C6 | `FlowClientPicker` default list: spec says «recent clients», code is the first 10 by last name | `ClientRepository.SearchAsync:77-92` → `FlowClientPicker.razor:135-147` | ORDER DIFFERS from `FlowClientPicker/spec.md:17` — **settled, layer 5: the list was always by name — the spec says so now, and `ListOrderRepositoryTests` pins it; «recent» would need a field of its own and an owner's word** |
| C7 | halls: `VenuesPage` takes SQL order, `RoomsSettingsBody` re-sorts case-insensitive in memory; the default hall of the wizard is `_halls[0]` | `HallRepository.cs:21` → `VenuesPage:93`, `CreateSlotPage:2444,2451`, `ImportSchedulePage:832` | NO TIE-BREAK · a decision hidden in an order — **fixed, layer 5: the id after the name in the repository; the two clients (wizards, venues) list by the same name, so the first row is the one default space everywhere** |

### F — the feed, the calendar, the schedule (layer 6)

| # | Defect | Where | Verdict |
|---|---|---|---|
| F1 | no chain of the `/me/feed` switch ends in a stable key: Актуальне, Slots, Clients, Memberships, Interest and Spaces «Вільні» end on `FeedTime`; Payments, Enrollments, Orders, HostLeases, LeasedHalls, Practitioners and Favorites end on their own band keys (the first keys are rulings and stay — layer 6 appends the tie-break, it replaces nothing) | `FeedPage.razor:3287-3383` | NO TIE-BREAK — **settled, layer 6, in the sources**: every chain is a stable LINQ sort, so a row equal on every key keeps its source's place, and each source of those chains now ends in a stable key — slots, clients, memberships, payments, orders, host leases, enrolments, interest requests, leased grants, followed people and studios (F3 and layer 4); the chains themselves stay (the first keys are rulings) |
| F2 | the calendar: day cell, popover, panel, week list sort by `FeedTime`; blocks by `StartUtc, EndUtc` | `FlowCalendar.razor:2040,2075,900` | NO TIE-BREAK — **fixed, layer 9**: the month cell, the week's day list, the week's blocks and the requests list end in the id; proven red for the cell and the list (`FlowCalendarTests`); the two others are the same line of the same component |
| F3 | repositories under the feed sort with no tie-break: slots window, clients joined, memberships expiring, payments, orders | `ScheduleSlotRepository:105-112,126`, `ClientRepository:70-75`, `MembershipRepository:21-27`, `PaymentRepository:46-54`, `OrderRepository:35-49` | NO TIE-BREAK — **fixed, layer 6** (the id after the key: slots at SQL and in memory, clients joined and across spaces, memberships expiring, payments, orders of Payments and Shop, host leases, enrolments, session interest requests, leased host grants, studio instructors, products of a tenant, followed actors and studios). Proven red by removing the tie-break: slots, clients, host leases, orders and payments (one test each, `FeedSourceOrderTests`), instructors and the student's interest list. **Pinned, not provable:** memberships, Shop orders, enrolments (each `Include`s a collection, so EF appends the owner's key itself), the practitioner's interest list and followed actors (a unique index already ends in them) |
| F4 | «Потребує дії»: the student's own unpaid rows are appended after the sorted action rows, ignoring the deadline key | `FeedPage.razor:1757-1761` | ORDER DIFFERS from `NeedsActionBlock/spec.md:18` — **fixed, layer 9** (owner, 26.11: interleave): `ActionRowOrder.Merge` puts the student's own unpaid bookings among the stored rows by deadline, then class start (nulls last), a stored row first on a tie; proven red at the unit and at the feed (`ActionRowOrderTests`, `FeedPageStudentPayLineTests`) |
| F5 | favourites: people with no class sort by profile creation date | `FeedPage.razor:3380`, `PractitionerDiscoveryFeedSource:409` | ORDER DIFFERS (unscheduled) — **fixed, layer 9**: people with no class coming stand after the ones who teach soon, by the name the card shows, the id last (proven red, `FeedPageTests`); the classes of «Обране» keep their own time |
| F6 | `/classes` catalogue: counts sort with no `ThenBy` and rely on the supply's slug order; cities by slug, not by the name read | `ClassCataloguePage.razor:346,487,543,561`, `ClassCatalogueSupplyBuilder.cs:126-137`, `ClassCataloguePageContent.cs:42` | NO TIE-BREAK · ORDER DIFFERS (cities) — **rows fixed, layer 6** (`ClassCataloguePageContent`: the slot id after title and start; `ClassCataloguePageContentTests`); **the page, layer 9**: the groups' chips, the online chips and the disciplines end in the name read, the cities stand by the name on the card, not by slug (proven red, `ClassCataloguePageTests`); the builder (`ClassCatalogueSupplyBuilder.cs:126`) keeps its slug order, which the page no longer depends on; the districts sort `count desc, slug` is already total, so settled |
| F7 | `StartUtc`-only schedule lists: `/s/{slug}` sheets, `/s/{slug}/classes`, the embed, reschedule candidates | `StudioScheduleDays.cs:28`, `StudioPublicHomeClient:359`, `StudioClassesPage.razor:462`, `BookingWidgetClient.cs:93`, `RescheduleClient:104-120` | NO TIE-BREAK — **fixed, layer 6** for the schedule days, the home client's classes and teachers (renters by name), the embed and the reschedule candidates (their source, `GetBookingOpenByDateRangeAsync`, ends in the id); **`StudioClassesPage` fixed, layer 8** (the agenda sorts once where `_upcoming` is built, the day grids by id; proven red) |
| F8 | the clients list sorts differently at two widths (table: relationship start; phone: last visit) | `ClientsTable.razor:28,72,93,147-154` | ORDER DIFFERS between widths (spec names both; no desktop test) — **settled and fixed, layer 9**: both orders stay as specced (phone by last visit, desktop by relationship start — the owner's «as specced», the decision is the spec's); the phone list ends in the id (proven red, `FeedPageClientsTests`); the desktop table takes the order of its source, which layer 6 made total |

### M — platform console and operability (layer 7)

| # | Defect | Where | Verdict |
|---|---|---|---|
| M1 | user lookup and the role-grant search: `Id` (a Guid), cap 5 | `PersonAccountReader.cs:55` → `UsersPage:103`, `PlatformRolesPage:120` | NO ORDER — **fixed, layer 7**: by account key, then id (`PersonAccountReader.FindAsync`); the lookup's cap is 50, the role-grant search's 5. Proven red (`PlatformListOrderTests`) |
| M2 | duplicate-phone and duplicate-Telegram groups: no sort inside or between | `UsersAdminClient.cs:242-254`, `PlatformTelegramBindingAdminReader.cs:42-46` | NO ORDER — **fixed, layer 7**: duplicate-number groups by mask then first member, members by account key then id (proven red); the Telegram reader's groups by Telegram user and bindings by activation then actor (proven red, layer 8) |
| M3 | studio detail: owners by `Id`; status history, payment connections without a tie-break | `PlatformAdminStudioRepository.cs:94,103`, `PlatformAdminPaymentConnectionRepository.cs:22` | NO ORDER / NO TIE-BREAK — **fixed, layer 7**: owners by account key then id (proven red); status history by time then id and payment connections by provider then id (**pinned, not proven**: the history test stays green without its tie-break, so an index on the audit table already ends in the id) |
| M4 | a teacher's own disciplines: no sort | `PlatformAdminPractitionerRepository.cs:35` | NO ORDER — **fixed, layer 7**: a teacher's own disciplines by name (a discipline keeps no added-at to read instead); proven red, layer 8 |
| M5 | outbox subscribers in DI order; stuck messages tie on `Attempts` (all at max) | `OutboxRequeueSafetyRegistry.cs:24-27`, `OutboxAdminRepository.cs:28` | NO ORDER · NO TIE-BREAK — **fixed, layer 7**: subscribers by name, stuck messages by time then id after the event type and attempts. Both proven red |
| M6 | privacy requests: `Take(limit)` runs by `RequestedAt` before the in-memory re-sort of the closed rows, so over 200 rows the cut drops the newest closed ones | `PrivacyRequestRepository.cs:45-53` | NO TIE-BREAK + a wrong cut — **fixed, layer 7**: two reads, each cut by its own order — open by request date then id, closed by resolution newest-first then id into what room is left. Proven red (a limit of 3 with two open and three closed rows) |
| M7 | operability pages group by studio **name**, which merges two studios with one name; roles, feedback queue, conversion leads, subscriptions, invoices, access members, stored cards, Telegram channels have no final key | `*OperabilityAdminClient.cs:77-80`, `PlatformRolesAdminClient:119`, `FeedbackSubmissionRepository:47`, `ConversionLeadRepository:46-60`, `SubscriptionsPage:548-551`, `GetSubscriptionForOperatorHandler:68`, `SpaceAccessStore:47`, `StoredPaymentMethodRepository:30`, `TelegramAnnouncementChannelRepository:35` | NO TIE-BREAK — **fixed, layer 7**: the integrations and notifications lists (tenant id, then the failure, after the studio name — two studios of one name no longer share rows), feedback queue, conversion leads, data export packages (all three proven red as a cut at `limit`), role holders (account id, role), access members, stored cards, Telegram channels, invoices; role holders, access members, stored cards and Telegram channels proven red, layer 8 (the invoices are pinned only — the read sorts an included collection) |
| M8 | tests that mirror the order in a fake instead of pinning it: audit, privacy | `OperatorAuditAdminClientTests:196`, `FakePrivacyRequestRepository:38` | pinned: none — **settled, layer 7 for privacy**: the fake already cut after sorting, which is what the real repository now does, and `ThePrivacyQueue_OverTheLimit_…` runs the real one against a database; the audit fake (`OperatorAuditAdminClientTests:196`) stays; **layer 8** adds a database test of the repository itself (**pinned, not proven**: an index on the audit table already ends in the id) |

### L — an order by a key the person does not read (layer 8)

| # | Defect | Where | Verdict |
|---|---|---|---|
| L1 | locality and filter labels sort by ordinal code point: Ukrainian є і ї ґ fall out of the alphabet (read from the code points, not run) | `PublicStudioDirectoryClient.cs:192`, `StudioClassesPage.razor:495`, `BookingWidgetPage:941,948` | ORDER DIFFERS — **fixed, layers 8–9**: the studio directory's city filter and `StudioClassesPage`'s teacher, discipline and hall filters read in the alphabet of the reader (`CurrentCultureIgnoreCase`, the key last; proven red under `uk`); `BookingWidgetPage` was already culture-aware (the row was stale there); **`ClassCataloguePage`'s districts: settled** — they sort by class count, then by slug, which is a total order; showing the name read would change which of two equal-count districts comes first, and nobody reads that |
| L2 | teacher disciplines board sorts by the catalogue key, the chip shows the localized name | `TeacherDisciplinesBoard.razor:282,309` | ORDER DIFFERS — **fixed, layer 9**: by the localized name the chip reads, `IsMain` first stays, the key last; proven red (`TeacherDisciplinesBoardTests`) |
| L3 | «Інші підключення» sort by provider key, the row reads the capability label | `IntegrationsSettingsBody.razor:256-257` | ORDER DIFFERS — **fixed, layer 9**: by the capability label, then provider; proven red (`IntegrationsSettingsBodyTests`) |
| L4 | the audit action picker is in reflection order, not by the phrase shown | `AuditLogPage.razor:219-225`, `AuditActionCatalog.cs:14` | NO ORDER — **fixed, layer 9**: by the phrase shown, the key last; proven red (`AuditLogPageTests`) |
| L5 | passkeys: no sort (the framework store) | `SecuritySettingsBody.razor:115,456` | NO ORDER — **fixed, layer 9**: oldest first (the owner, 26.11), then the credential id; proven red (`SecuritySettingsBodyTests`) |
| L6 | the offline snapshot's upcoming bookings tie on start; the grouping relies on the sort | `offline-snapshot.js:116-118` | NO TIE-BREAK — **fixed, layer 8**: start, end, title, place; proven red (`OfflineSnapshotTests`) |

## The table — every route of `board-index.md`

Rows are lists the person sees. A route that shows no list, or only a redirect to a cell listed elsewhere, is named in the last paragraph of its section. «Defect» is the id above; **—** is OK.

### Account and settings (rows 48-71, 404-441)

| List | Today | Defect / pinned |
|---|---|---|
| passkeys | none | L5 · none |
| notification «where it goes» rows | none | P6 · none |
| Telegram announcement channels | `RegisteredAtUtc` desc | M7 · none |
| «Інші підключення» | provider key, capability | L3 · none |
| «Мої викладачі» teachers, spaces | none | P5 · none (test masks) |
| «Ведучі» groups, invited, requests | name; requests `InvitedAtUtc` asc | tie only · groups pinned (`Rows_AreOrderedByName_WithinAGroup`) |
| «Доступи» owners, administrators | `CreatedAtUtc` asc | M7 · none |
| «Зали» | name (culture, ignore case) | — · pinned (`Cards_AreOrderedByName`) |
| «Магазин» products | unavailable first, then name | — · pinned |
| «Абонементи» kinds | active first, then name | — · withdrawn half pinned, alphabetical half not |
| «Плани навчання» | `UpdatedAt` desc, paged | C4 · none |
| «Люди» (teacher / space) | `LastActAt ?? Since` desc, actor id / last name, first name, id | — · none |
| «Оплати» providers | enum order in fixed groups | — (fixed set) |
| «Способи оплати» saved cards | `SavedAt` desc | M7 · none |
| «Тариф» signing requests | `RequestedAt` desc | — · integration pins the repository |
| time zones | id, ordinal | — |
| disciplines (space, teacher, student) | display name; main first then key; element then name | L2 (teacher) · none |
| `/offline.html` | start asc | L6 · none |

No list: the sign-in, register, phone and Facebook sign-up, Telegram waiting, forgot / reset password, verify e-mail, phone claim, tenant-unavailable, onboarding, mini-app routes, `/activate`, `/invite/{token}` (fixed points), `/settings` category list (fixed rows), sessions (no such list exists in the settings bodies).

### Student — «Моє» (rows 72-117)

| List | Today | Defect / pinned |
|---|---|---|
| «Потребує дії» | deadline, class start, created, id (nulls last) | F4 (own rows appended) · pinned in the repository |
| Актуальне (all facets) | `FeedTime` asc | F1 · `ActualGroup_OrdersNearestFirst_FarthestLast` (three distinct times) |
| Підсумок (trust), Історія актів | overall, role, edge kind; `OccurredAt` desc | — · history pinned, summary not |
| Інтерес (practitioner inbox, student's own) | window start asc; sent desc | F1 · source only |
| Запити, Оренда приміщень, host-leases | sent desc; attention, live, window desc | F1 · none |
| Учні (table, phone) | relationship start desc; last visit desc | F8 · phone pinned |
| Абонементи (timeline, «Закінчуються») | `ValidUntil` | F1, F3 · none |
| Замовлення | pending, `PlacedAt` desc | F1 · none |
| Навчання, значки | active then `FeedTime` desc; earned by `GrantedAt` | F1 · pinned (enrolments) |
| Обране: people, practitioners | has upcoming, then `FeedTime` | F5 · none |
| `/calendar` day lists, week blocks, own requests, undated drafts | `FeedTime`; `StartUtc, EndUtc`; `StartUtc`; `UpdatedAt` desc | F2 · undated drafts pinned |
| `/me/event/{id}` «Записалися» | random Guid | B1 · none |
| same, «У черзі» | queue position | — · pinned |
| same, «Хто прийшов» | host, teacher, random, walk-ins | B2 · none |
| same, «Були присутні» | name | — · none |
| same, owner view roster / queue | `RequestedAtUtc` asc / position | tie only · none |
| same, reschedule candidates | `StartUtc` | F7 · none |
| same, walk-in search | last, first name, id | — · none found |
| `/me/payments` | month desc, `AtUtc` desc then id; debts `StartUtc` | — · history pinned |
| `/me/notifications` «Події» | day desc, `At` desc | tie only · none (repository unbounded) |
| `/me/messages` list, thread, new chat | `LastMessageAt` desc, id; sent, id; kind then name | — · thread pinned; silent 100 cap |
| `/me/whats-new` | window `From` desc | — · test uses a pre-sorted fake |
| `/help`, `/help/{slug}` | role enum, file name | C5 · none |
| `/practitioner/find-hall` | distance, hour price, hall id | — · nearer pinned |
| learning plans (owned) | `UpdatedAt` desc | C4 · none |

No list: `/me/bookings`, `/me/history`, `/me/membership`, `/me/profile`, `/me/settings*`, `/me/close/{id}` (redirects to cells above), `/feedback`, `/me/feedback` (form options), `/me/account` (fixed links).

### Teacher / space (rows 118-147, 289-331)

| List | Today | Defect / pinned |
|---|---|---|
| `/calendar` (via `/practitioner/schedule`) | see student | F2 |
| venues, rooms | name | C7 · none |
| find-space | none | P3 · none |
| «Вільні» (Spaces cell) | `FeedTime` asc | F1 · single-row test |
| host-leases, «Запити», «Оренда» | attention, live, window; sent desc | F1 · none |
| rent charges | `RecordedAt` desc, months desc | tie only · months pinned |
| payments (teacher) | pending, `FeedTime` desc | F1 · pinned (distinct dates) |
| collaborations | none | P2 · none |
| instructors: requests, teachers, invited | `InvitedAtUtc`; name | — · groups pinned |
| invite search sheet | random Guid, cut 20 | P1 · none |
| students, followers | `LastActAt` desc, id | — · pinned |
| pending student invitations | `CreatedAt` desc | tie only · none |
| trust | see student | — |
| content pages | `UpdatedAt` desc, paged | C3 · none |
| disciplines board | key | L2 |
| `PractitionerDetail`: studios, classes, recommendations | none; `StartUtc`; `RecommendedAtUtc` desc | P4 · none |
| `HostLeaseDetail` classes | `StartUtc` | — · paid pinned, free not |
| `LearningPathDetail` enrolments, steps | `EnrolledAt` desc; `Order` | — · steps not checked |

No list: `/practitioner/events/new` (suggestions are the geocoder's), `/practitioner/profile*` (gallery is PERSON), `/practitioner/media-library`, `/invite/{token}`, premises wizard steps (not traced — see the limits).

### Host space — `/admin/*` (rows 148-203)

| List | Today | Defect / pinned |
|---|---|---|
| schedule «Заняття» (Slots drum) | `StartUtc` desc | F1, F3 · none |
| manual booking: event picker | `StartUtc` asc | — · pinned in the component (#11448); repository tie F3 |
| manual booking: client picker | last, first name, id | — · none |
| bookings / waitlist | → Актуальне | F1 |
| class sheet, roster | see student | B1 B2 |
| clients (table, phone) | see student | F3 F8 |
| client card: usable memberships | `ValidUntil`, `PurchasedAt` | — · pinned |
| import preview | file order | PERSON |
| memberships timeline | `ValidUntil` | F1 F3 |
| membership plans | active first, name | tie only |
| issue sheet plans | price, id | — · none |
| payments, «Старіші за місяць» | pending, `FeedTime` desc; oldest first | F1 · the fold's direction is not in the spec |
| rent ledger | `RecordedAt` desc | F1 · none |
| event wizard: leaders, halls, rented halls, substitution candidates | name, name, `EffectiveFromUtc`, name | C7 · none |
| import rows | date | — |
| overview places, weeks, class rows | attendance desc; chronological; fill desc | tie only · weeks and rows pinned |
| shop orders to hand over, products | `PlacedAt` asc; low stock then name | tie · fixture pre-sorted |
| order panel lines | none | C2 |
| product picker | random Guid | C1 |
| orders feed | pending, `FeedTime` desc | F1 · none |
| demand | people desc, day, hour (format missing) | tie · none |
| analytics | fill desc | — · pinned |
| gamification (enrolments) | active, `FeedTime` desc | F1 · pinned |
| learning plans | `UpdatedAt` desc | C4 |
| Telegram channels | `RegisteredAtUtc` desc | M7 |
| content pages | `UpdatedAt` desc | C3 |
| content blocks | `Order` | PERSON · pinned |
| spaces' disciplines | display name | — · none |
| billing plans | fixed periods | NOT A LIST |

### Public (rows 204-239)

| List | Today | Defect / pinned |
|---|---|---|
| `/pricing` tiers, periods | fixed; period rank | — · pinned |
| legal documents | version desc | — · pinned |
| `/guides`, blocks, next classes | `Updated` desc, slug; document; `StartUtc` | — · classes pinned, catalogue not |
| `/classes…` rows, chips, districts, cities | `StartUtc`, title; count desc; classes desc, name; slug | F6 · rows pinned |
| `/practitioners` «Викладачі» | random Guid, cut 24 | P1 · none |
| `/practitioners` «Навч. простори» | name, id | — · pinned |
| `/practitioners` «Усі» | nearest class, name | P1 (the window) · pinned sort |
| cards' nearest classes | `StartUtc`, slot id | — · pinned |
| city chips and picker | display name ordinal | L1 · pinned |
| amenity pills | catalogue pin, then order | — |
| `/p/{slug}` sessions | `StartUtc` | P7 · pinned (distinct) |
| «Де викладаю» | none, cut 20 | P2 |
| chips, audiences, credentials | insertion | PERSON (accepted, `practitioners/spec.md:311`) |
| «Сторінки» | `UpdatedAt` desc | C3 |
| «Інші викладачі» | classes desc, slug | — · pinned |
| `/s/{slug}` schedule sheet and tab | `StartUtc` | F7 · day filter pinned, order not |
| «Абонементи» | price, id | — · repository sort unpinned |
| «Викладачі» (roster, renters) | display name; name | tie only · test sorts the result itself |
| «Зали в оренду» | name | C7 |
| «Умови» | catalogue order, pinned first | — · pinned |
| `/s/{slug}/classes` agenda, week, month, pickers | `StartUtc`; label ordinal | F7, L1 · none |
| `/s/{slug}/shop` | name | tie only · none |
| embed widget classes | `StartUtc` | F7 · pinned |
| menu: plans | progress desc, title | — · pinned |

No list: `/discover` (redirect), `/`, `/bring-flowos`, `/contacts`, `/data-deletion`, error pages, the four booking and purchase pages (a record and a form).

### Platform (rows 240-263)

| List | Today | Defect / pinned |
|---|---|---|
| home queues | rank, fixed order | — · rank pinned |
| audit | `OccurredAtUtc` desc, id desc | — · **mirrored in a fake** (M8) |
| audit action picker | reflection | L4 |
| conversion leads | `SubmittedAtUtc` asc; `ResolvedAtUtc` desc; cities | M7 · open pinned |
| feedback queue | `SubmittedAtUtc` asc | M7 · none |
| integrations, notifications | studio name, count desc | M7 |
| worker heartbeats | name | — |
| legal | kind enum; version desc | — |
| metrics | total desc, channel | — · pinned |
| outbox | event type, attempts desc | M5 · pinned for the pair |
| practitioners | status, name, id | — · status pinned |
| privacy requests, export packages | open asc; closed desc; attention, desc | M6 · packages pinned |
| roles | rank, name | M7 · none |
| studios, detail | status, name, id; owners `Id` | M3 |
| subscriptions, detail | percent desc, label; `IssuedAt` desc | M7 |
| users | `Id`, cap | M1, M2 |

### Shared components (rows 332-403)

| Component | List | Defect |
|---|---|---|
| `FlowSlotPicker` | `StartUtc` | tie only |
| `FlowProductPicker` | random Guid | C1 |
| `FlowClientPicker` | last name | C6 |
| `MenuSearch` / `CrossFeedSearch` | cell order, `FeedTime` desc, top 3 | tie only |
| `FlowEntityPicker`, `OptionPicker` | the caller's | NOT A LIST |
| `FlowDock`, rail, menus, forms, fields | fixed | NOT A LIST |

## Limits of this reading

Not traced: the premises wizard steps and `PremisesStepThree` pills; `FindHallPage` place suggestions and `BookHallSheet`; the outage-window strings of `EventDetailClient` (external data); the order of `ImplicitOwners` in `ListSpaceAccessHandler`; `EditVenuelessEventPage` options. Tie behaviour of the `.ics` import. `shop.order_line_items` physical order. None of these is claimed OK; each is closed by reading it in the layer that touches the neighbouring code, or named in layer 8's final table.

Product decisions the layers take, for the owner to overrule in review: sign-up and roster lists by name (the spec already sorts «Присутні» by name); teacher search and invite search by display name; collaborations by studio name; find-space by place name; plan lists «draft first, then newest edited»; the `/help` index by the Ukrainian title.
