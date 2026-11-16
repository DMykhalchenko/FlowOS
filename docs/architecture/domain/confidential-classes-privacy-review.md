# Confidential Classes and the Audience «Для кого» — Privacy Review

Trace IDs: TRC-PRIVACY-CONFIDENTIAL-001, DEC-354, D49-D6, D49-D12, INV-PRIV-003, DEC-243, DEC-276, DEC-355
Status: **REVIEW RECORDED 2026-11-17 (#7672). Findings are measured; every rule in §6 is a PROPOSAL — nothing here is a ratified decision.** DEC-354 says no flag and no facet is built before this review is recorded; it does not say the owner has accepted the rules below. Lifting the dashes of D51-L5 / D51-L6 (DEC-358) and the lock on the four sensitive audiences (`PractitionerAudiences.Sensitive`) wait for the owner's word on §6 and §7.
Author: an agent session on #7672. **Reviewer: another agent, not the author, and the owner.**

Method: read-only. Every `file:line` below was read on `main` (`5e9e92609`) on 2026-11-17 by opening the file or with `grep`; no app, database or log was run or read, and no test was executed. What was not measured is said in §9. A list of files below that came from a `grep` is a sample unless it says «all».

## 1. The question

DEC-354 ratified a principle (D49-D12): the disciplines of psychological support and the groups «Ветерани» and «Родини військових» are **confidential by default** — the participants' names are seen only by the leader, the space and the owner of a hall see only a count, `/s` and the catalogue show no counter of the registered («Є місця» / «Запис закрито») — and it made the implementation wait for a review of what a roster, a count or an audience reveals on `/privacy`, the export and deletion, the logs, the notifications, the audit, the catalogue and `/s`.

The reason is in the decision itself: attending such a class can reveal a state of health or a war experience. This review answers three things: **what each surface reveals now**, **which surfaces may show a count and which may not**, and **which rules the flag must keep** so that the day it is switched on it holds.

What the decisions already settle (read, not re-decided here):

| Source | What it fixes |
|---|---|
| `decision-log.md` DEC-354 / `decisions-D49-disciplines.md` D49-D12 | the principle above; the review comes first; the leader may switch it on for any class (board W33-12) |
| `invariants.md` INV-PRIV-003 | a student sees only their own data; a number without names only where a decision allows it, **from a threshold of 3** (`AggregateDisclosure.MinimumGroupSize`, one constant); a confidential discipline is excluded from demand «whatever the count» |
| DEC-276 (D27-G1/G2/K8) | a booking follows the owner of the slot; on a teacher's slot in a rented hall the student is the teacher's data and the host is shown **only a number** |
| DEC-355 (D50-E1…E6, facets item 10) | the roster and the student's note are the leader's; the space sees no notes; the hall's owner sees a count; «the platform operator does not see classes» |
| DEC-358 (D51-L4…L6) | no counters on a landing tile; the four audiences and the tile «Психологічна підтримка» are «незабаром» until this review is recorded |
| Board `canvas/EventConfidential.html` (W33-12) | the space owner sees «7 / 10 учасників» and «Імена бачить лише ведуча»; the public sees «Є місця» or «Запис закрито» |

## 2. What a count of a small N reveals

A count looks harmless because it carries no name. In a group it is not. Five things make a small number identifying; each is the reason for a rule in §6.

1. **N = 1 and N = 2 name people to whoever already holds a per-person fact.** «1 записаний» on a class that exists once a week is one person. A space that also sees its own payments, its CRM client list or a «хтось щойно записався» message needs no name from the count — the count tells it which of those people it is. N = 2: each of the two knows the other exists.
2. **A count is read twice, and the difference is a person.** 5 on Monday and 6 on Tuesday, next to any signal that says who registered in between (a notification, a new CRM row, a payment), is a roster.
3. **A total minus its parts.** If a screen shows a space's attendance total and every non-confidential class, the confidential class is the remainder.
4. **«Seats left», «full» and a fill bar are the count under another name.** `capacity − left = registered`. «Запис закрито» for a class that is full is `N = capacity`, which for a small group is the whole group.
5. **A count says nothing about a door.** A space owner who stands in the building sees who walks into a hall. No software rule protects against that; the rules below protect **the record**, not the room. This is a limit, not a defect to fix.

The threshold of 3 already in the code (`AggregateDisclosure`, `src/BuildingBlocks/FlowOS.BuildingBlocks.Domain/Privacy/AggregateDisclosure.cs`) is the right unit for «a number about people without names», and its tests pin 2 absent / 3 present for demand. It is a **floor for an aggregate**, not a proof of anonymity — 3 people in a small town can still be three known people. §6 R3 says what to do about that.

## 3. Findings that the whole review rests on

Four facts decide most of the verdicts in §4. All four were read in code.

**Fact A — the confidentiality of a class has no source anywhere.** `EventAccess` (`src/Web/FlowOS.Web/Scheduling/EventAccess.cs:70-90`) already knows the rule (`facts.Confidential` removes the names from the space and `Availability` from a follower), but `EventAccessClient` (`EventAccessClient.cs:28`) builds `new EventFacts()` — every fact is `false`, and its own comment says the source of «a confidential class» does not exist yet (#8359). There is no `Confidential`/audience member on `ScheduleSlot` or in Booking (grep of `src/Modules/Scheduling` and `src/Modules/Booking`: none). The only live notion is **per discipline**: `DisciplineTaxonomyEntry.Confidential`, set by `JsonDisciplineTaxonomyReader.IsConfidential` (`.../Practitioner.Application/Taxonomy/JsonDisciplineTaxonomyReader.cs:52`) for direction `psychological-support` or family `post-injury`. It is consumed in exactly three places: the catalogue supply (`ClassCatalogueSupplyBuilder.cs:51,66`), the demand reader (`EfSpaceDemandReader.cs:61-71`) and the ICS-import discipline choices (`ImportSchedulePage.razor:835`).

**Fact B — the audiences «Ветерани» and «Родини військових» cannot be confidential by that route.** D49-D12 names them, but they are audiences, not disciplines (`config/disciplines/taxonomy.json`, `audiences`, keys `audience.veterans`, `audience.military-families`, `audience.displaced`, `audience.post-injury`), and the reader's comment says they «never reach this list». A class has no audience field at all; the audiences exist only on the teacher's profile (`PractitionerProfile.SetAudiences`, `PractitionerProfile.cs:340-355`), where the four sensitive keys are **refused by the domain** (`practitioner.audience_not_yet_available`, `PractitionerAudiences.Sensitive`). That refusal is the real lock the flag has to open, and it is correct to keep it shut until §6 is done.

**Fact C — the space's own data about a person is structural, not a screen.** A booking in a slot the space owns has a `Client` subject: the person becomes a CRM client of the space (`BookingSubjectKind.Client`, `BookingCreated.Describe` → `booking.booking`). The space then sees that person in its roster, in the client card (`ClientCardFactsClient.cs:66-84` returns the next class **by title**; `ClientVisitsClient` counts visits from all sealed classes), in `SendToBookedClient`, in its notifications and, because it is the payee, in its payments. Hiding a name on one screen does not make the class confidential; the **row existing** is the leak. The model that already solves this for a rented hall is `GetClassRosterQuery`: a booking by a `PlatformActor` subject stamped with the tenant of the place is «**a number, never a row**» (`ActorSeatCount`, `GetClassRosterQuery.cs:29-31,58-60`; DEC-276 variant B).

**Fact D — nothing about attendance reaches the export or the logs by class title.** `booking.booking`, `attendance.attendance_record` and `booking.student_note` describe themselves into the export by ids and a status (`BookingCreated.cs`, `AttendanceMarked.cs`, `BookingStudentNoteSet.cs`); the note's text is `[JsonIgnore]` so the outbox log holds «a note exists», not what it says. The operator audit has a closed registry of four fields (`OperatorAuditFieldChange.cs`, `OperatorAuditFields.All`) and no subject kind for a class or a booking (`OperatorAuditSubjectKind.cs`). Those are good and are not touched below.

## 4. Surface by surface

For each surface: what it reveals now about **who attends** a confidential class, the verdict on a count (**MAY** = may show a count; **MAY NOT**), the evidence, and the rule the flag must keep. «Today» means the code at `5e9e92609`; because Fact A holds, **none of the confidentiality below is switched on anywhere**, so every «today» is also what a confidential class would get if the flag were switched on now.

### 4.1 Public surfaces (no sign-in)

| Surface | Reveals today | Count | Evidence | Rule for the flag |
|---|---|---|---|---|
| `/s/{slug}` schedule rows, `/s/{slug}/classes`, desk schedule | the exact number of free seats on every class | **MAY NOT** | `Shared/PublicClassRow.razor:21` (`Capacity − BookedCount`) and its `Seats(...)` cell; `Pages/Public/StudioDeskSchedule.razor:53` prints `slot.Available` for every row; `StudioScheduleSheet.razor:97` prints «N місць» when ≤ 4 | one bit only: «Є місця» or «Запис закрито»; no number, no «ще N», no fill |
| Booking page `/s/{slug}/book/{id}` | the booked count (`Capacity − Available`); the class title as `<title>` and `og:title`, i.e. in a link preview and, with consent, in the analytics page title | **MAY NOT** | `Pages/Public/BookingPage.razor:1338`, `:72`, `:78` | no count; for a confidential class the title and preview are the leader's choice, never a default |
| Widget / embed | a fill bar of registered / capacity on a third-party site | **MAY NOT** | `Pages/Embed/BookingWidgetPage.razor:212` (`FlowFillDots Booked/Capacity`); `Embed/BookingWidgetClient.cs:21,90-93` carry `Booked` | the widget view model must not carry `Booked` for a confidential class |
| JSON-LD / search engines | in-stock / sold-out only, no number | **MAY** (bit only) | `SEO/JsonLdSchemas.cs:444` | keep a bit; «sold out» is `N = capacity` — see R3 |
| Catalogue `/classes/{city}/{group}` | a class of a confidential **discipline** is dropped from the catalogue entirely | n/a | `ClassCatalogue/ClassCatalogueSupplyBuilder.cs:66` (`Reasons.Confidential`); tests in `ClassCatalogueSupplyBuilderTests.cs` | **stricter than D49-D12's text**, which says the catalogue shows «Є місця» / «Запис закрито». Decide which (§7 Q3). A class made confidential by the leader's switch or by audience is **not** dropped today (Fact A) |
| `/p/{slug}` | «Для кого», disciplines; a follower count when > 0 | audience: n/a; follower count: **MAY** with the threshold (R3) | `PractitionerPublicProfilePage.razor:787` (`FollowerCount > 0` → «N підписників», so «1»); sensitive audiences refused at `PractitionerProfile.cs:340-355` | the audience is the teacher's offer, not an attendee fact, and is safe to show once unlocked; a follower count below 3 should not print (a «1» is one person) |
| Landing `/`, directions, `LandingDirections` | no counters by design (D51-L4) | **MAY NOT** | `decision-log.md` DEC-358 item 3 | keep; supply counts of classes or teachers on a page are allowed, a count of people is not |

### 4.2 The student (a person with an account)

| Surface | Reveals today | Count | Evidence | Rule |
|---|---|---|---|---|
| `/me/event/{id}` as a booked student | «Записано X з Y · ще N місць» — the full count to every participant | **MAY NOT** (proposal; D50-E4 shows it for an ordinary class) | `EventDetail.razor:2052-2058` (`Detail.Booked.OthersCount`, `SeatsLeft`) prints it from `_model.Booked`; `EventDetail` reads only three booleans of `EventAccess` (`:2678-2684`), **not** its `Fields`, so a fixed `EventAccess` alone would not remove the line; `EventAccess.StudentView` includes `EventField.BookedCount` (`EventAccess.cs:34`) and `Limit` strips only `Availability`, and only for a lone follower (`:84-87`); the comment at `:88` says «a count of a confidential class stays for the space», the code does not do it | strip `BookedCount` and `Availability` from the student's and the queue's view of a confidential class; the student keeps their own booking and own queue place |
| Past class, sealed | the names of those present, to whoever was Present as **Teacher or Host** of that occurrence | names: **MAY NOT** to a Host who is not the leader | `Profile/PastClassClient.cs:68,87` (`CanSeeNames`) has no confidentiality check; a student gets only `PresentCount` | for a confidential class `CanSeeNames` is the leader only; a count to others by R3 |
| Own export and deletion | see §4.6 | | | |

### 4.3 The leader

The leader is the one role that may see names, the student's note, the payment of each and the queue (`EventAccess.LeaderView`, `ClassRosterClient` role `Leader`). **MAY** show a count and names. The rules that matter for the leader are the ones that stop the leader's data reaching **others**: R1, R2, R6. One more: the leader's switch is a promise to attendees (R5).

### 4.4 The space and the owner of a hall

| Surface | Reveals today | Count | Evidence | Rule |
|---|---|---|---|---|
| Class roster for the space | names, faces, first-time mark, payment of each, source (`utm`), the queue with names | names **MAY NOT**; count **MAY** with R3 | `Booking/ClassRosterClient.cs:105-116` — any host of the tenant gets role `Space` and the rows, with no confidentiality test; `Components/Shared/EventOwnerView.razor:92-95` renders `Named(row.Name)` | see R1: the rows must not exist for a confidential class |
| «Написати записаним» | the **named list** of the booked with an account («Кому · N»), in preview, to the owner and admins | names **MAY NOT** | `Conversations/SendToBookedClient.cs:20-24,143`; INV-PRIV-003 says it names recipients «to no one but the owner and administrators» — that is the space | for a confidential class the space gets a count and may write only through the leader, or the preview shows no names |
| CRM client card / list | the next class **by title** of each client; visit counts over all sealed classes | **MAY NOT** | `CRM/ClientCardFactsClient.cs:66-84`; `CRM/ClientVisitsClient.cs` | R1: no CRM `Client` for a confidential booking, or the card and the counts skip it |
| Per-booking message to the host | **name + class title**, by e-mail, Telegram and Messenger, for every new booking, to the slot's linked instructor or else the tenant's host | **MAY NOT** | `Notifications/BookingHostNotifiedNotificationHandler.cs:177-182`; registered at `Program.cs:921`; recipient chain `BookingHostRecipientResolver.cs`; the template body `Email.booking.host_notified.Body.Templated` is «Новий запис на заняття «{ClassName}»: {Name}» | contradicts DEC-356 S1 («the leader gets no message per booking») even for an ordinary class; for a confidential one the host gets no per-booking message at all (R6). Its cancellation sibling shares the resolver — read, not line by line |
| Overview / «Нові учні» / attendance totals | totals over all closed classes, including a confidential one | **MAY** only if the confidential class is out of the breakdown (R3 c) | `Overview/SpaceOverviewClient.cs:64,97-101,125-137` | exclude a confidential class's participants from «нові» and from per-class breakdowns |
| Demand («Огляд і попит») | interest in disciplines, threshold 3, **confidential disciplines excluded** | **MAY** | `EfSpaceDemandReader.cs:61-76`; `GetSpaceDemandHandlerTests` | already right; keep, and add the `audience.%` keys it already skips |
| Payments / debts of the space | the payer's name and the class of an order the space is the **payee** of | **MAY NOT** (names) | DEC-094 supplement (INV-PAY-040): a venue's admin does not see a guest teacher's orders; the converse holds — a space-owned class's orders are the space's. **From the decision text; the payment lists were not read in code** | R2 |
| Owner of a rented hall | `RentedHallView`: time, place, the renter's class, **a number** — never a row | **MAY** (number) | `EventAccess.cs:32`; `GetClassRosterQuery.cs:29-31`; `facts.RentedOutToOther` is also unfed (`EventAccessClient.cs:8`, #8360) | keep «a number, never a row»; the number gets R3 |

### 4.5 The platform operator

| Surface | Reveals | Count | Evidence | Rule |
|---|---|---|---|---|
| Operator audit | who, the object, four registered fields, a free-text **reason** (≤ 1000), no personal data of students | no class counts | `OperatorAuditEntry.cs`, `OperatorAuditFieldChange.cs:16-30` (registry of 4), `OperatorAuditSubjectKind.cs` (no class, no booking); search terms masked (`SearchTermMask.cs`); kept 730 days (DEC-306) | **sound — do not widen.** Never add a field or a subject kind that names a class, a discipline of a person, an audience or an attendee. The free-text reason is the one open door: it must not be used to name an attendee |
| Outbox page | stuck events, payload never shown | none | `docs/ui/pages/platform/outbox/spec.md` (spec only; the page code not read) | keep |
| Notification delivery board | recipient masked, template key, no text of a personal message | none | DEC-305; `Platform/NotificationsOperabilityAdminClient.cs` **not read** | the board must not group by class or discipline |
| Platform metrics | sums of new bookings by first-touch channel, platform-wide | **MAY** | `Platform/MetricsAdminClient.cs:142-158` | nothing by discipline or audience |
| Privacy-request queue | masked person, the type, the steps; «the spaces are notified N of M» | none about classes | DEC-303 | a person with only confidential bookings has no CRM client (R1) and so is in no space's notice |

### 4.6 `/privacy`, the export and the deletion

| Surface | Reveals | Count | Evidence | Rule |
|---|---|---|---|---|
| `/privacy` (the policy) and `/me` privacy settings | the policy is text; it names «the classes you book, whether you attended» as collected data and says **the studio decides** what is in its client record | none | `Legal/privacy-policy.en.md` (and `.uk.md`), `PrivacySettingsBody.razor` | **text gap, for legal review:** it says nothing about attendance revealing health or war experience, nor about a leader — not the studio — holding the roster of a confidential class. It also reads as a manual fulfilment («handled by the operator; not an instant automated download») while the architecture doc says assembly and delivery are automated — check that it is still true |
| The person's data export | their **own** rows: bookings and attendance by ids and status, their note, the space's private note about them, their messages, their trust rollup; no roster, no other person, no class title or discipline | none | `Privacy/DataExportPackageAssembler.cs:100-185`; the describing events listed in Fact D; manifest carries section counts of the person's own rows only | safe against the roster threat. Keep: **never** add a section about the others of a class |
| Export gap | the student's **declared interests** (`StudentProfile.DisciplinePreferences`) are in no export | | no event of the Relationships module implements `ICarriesPersonalData` (47 files mention `ICarriesPersonalData`, none under `Modules/Relationships`) | see F11 |
| Deletion | the account is tombstoned, the person's CRM clients and payments erased, the bookings stay as «Видалений обліковий запис»; the roster keeps the **count** | count **MAY** stay | `Privacy/PlatformAccountErasureHandler.cs`, `ErasePersonClients.cs`, `EraseDeletedAccountCommand.cs`; an `OccurrenceRelationAccountErasureHandler` exists for the person·occurrence read model (`Scheduling/OccurrenceRelationHandlers.cs:147`; its body was not read) | the anonymised row must not become the «1» that re-identifies: keep it in the count, never show it as a row |
| Deletion gap | `StudentProfile` (declared disciplines, later `audience.*`) is not erased | | `IStudentProfileRepository` has no delete (`Relationships.Application/Queries/IStudentProfileRepository.cs`); the account-erasure fan-out above never touches it | see F11 |

### 4.7 Logs, telemetry, analytics

| Surface | Reveals | Count | Evidence | Rule |
|---|---|---|---|---|
| Request log | the path, which carries a class id (`/me/event/{id}`, `/s/{slug}/book/{id}`); query **values** are masked | none | `Observability/QueryStringRedactionEnricher.cs`; `Program.cs:111-122` (compact JSON to console + OTLP), `Middleware/TenantIdEnricherMiddleware.cs` pushes `TenantId` | a class id in a path is acceptable; it joins to a title only through the database |
| Application log lines | **client or actor id together with a slot id**, no name and no title in the lines read | **MAY NOT** log per-class counts with ids | `Attendance/AttendanceAdminClient.cs:437,926`; `Adapters/SealedVisitConsumptionAdapter.cs:124`; `Payments/SelfServiceBookingCheckout.cs:69,78`; account mailers log the e-mail (`PhoneClaimMailer`, `EmailConfirmationMailer`, `PasswordResetMailer`) but not with a class | pseudonymous but it is a roster in ids; the rule is R7 |
| GTM / GA4 | the booking funnel is **out** of the layer (DEC-331 K2, #7607); the page title and URL of a visited booking page still go with a page view, with consent | **MAY NOT** | `docs/architecture/seo-analytics-attribution.md:50-51`; `BookingPage.razor:72` | R7: neutral page title for a confidential class |
| `EventRollup` | counts by (tenant, event type, hour) | internal only | `BuildingBlocks.Infrastructure/Analytics/EventRollup.cs` | never exposed per class; an hour with 1 booking is one person to a space with one class a week |
| Zoom | participant events keep **no name, e-mail or phone**, only Zoom's per-meeting uuid and, with registration, a registrant id | none | `Integrations.Domain/Zoom/ZoomParticipantEvent.cs:5-9` | good; a registrant in Zoom is still a name held by Zoom — see §9 |

### 4.8 Notifications to the person and to others

| Surface | Reveals | Count | Evidence | Rule |
|---|---|---|---|---|
| Letter to the booked person | the class title in the **body**, and since #10567 in the **Subject** («heading + class (+ time)»), from «{Простір} через FlowOS» | none | `Email.booking.confirmed.Body.Templated` (`SharedResource.uk.resx:1290`); `git show 5e9e92609` («`EmailLetterSubject`: Subject = heading + class (+ time)»); `Notifications/SpaceSender.cs` | an inbox list, a lock screen and a shared device see the title: for a confidential class the Subject and any push title are neutral, the detail is behind the sign-in (R6) |
| To the leader | «Завтра: 9 записано, 1 вперше» (D50-S3) | **MAY** | DEC-356 | fine; «1 вперше» is a count of 1 inside a roster the leader already sees |
| To the space | the per-booking message above; the low-attendance warning «мало записаних» (D50-S4, not built) | per-booking **MAY NOT**; the warning **MAY** at R3 | DEC-356; `BookingHostNotifiedNotificationHandler` | R6 |
| The «Сповіщення» cell of a space | recipient name + template key + time | **MAY NOT** for a confidential booking | `Notifications/NotificationsAdminClient.cs:19-31` | it names who got «booking.confirmed» and when; with R1 there is no such row |
| Retention | notification rows 12 months | | `docs/architecture/data-retention.md:21`; `NotificationRetentionWorker` | parameters `Name` and `ClassName` live in those rows: a confidential booking's notification must carry neither |

## 5. Verdict: which surfaces may show a count

For a **confidential** class. «Number» means a count of registered or of seats left or a fill bar; «bit» means one of «Є місця» / «Запис закрито».

| Surface | Names | Number | Bit |
|---|---|---|---|
| The leader (roster, dock, push «Завтра: N») | yes | **MAY** | n/a |
| The space owner and admins (class view, hall day, overview) | **MAY NOT** | **MAY, from 3** (below: «менше 3») | n/a |
| The owner of a rented hall | **MAY NOT** | **MAY, from 3** (below: «менше 3») | n/a |
| A booked or queued student | own row only | **MAY NOT** (own queue place only) | own status |
| A follower, a guest, `/s`, `/p`, widget, embed, JSON-LD, catalogue, discover, landing | **MAY NOT** | **MAY NOT** | **MAY** (one bit) |
| Search facets and landing tiles by audience | n/a | **MAY NOT** for people; counts of classes or teachers (supply) **MAY** | n/a |
| Platform operator (audit, outbox, delivery board, privacy queue, metrics) | **MAY NOT** | **MAY NOT** by class, discipline or audience; platform-wide sums without those dimensions **MAY** | n/a |
| Demand («Огляд і попит») | **MAY NOT** | **MAY NOT** for confidential disciplines and any `audience.*`; others from 3 (exists) | n/a |
| Notifications to anyone but the leader | **MAY NOT** | **MAY NOT** (the space's low-attendance warning excepted, at ≥ 3) | n/a |
| Logs, analytics, telemetry | **MAY NOT** | **MAY NOT** per class beside an id or a title | n/a |
| The person's own export and deletion | own rows | **MAY NOT** add any count or row of others | n/a |

## 6. Rules the flag must keep — PROPOSALS

**R1. The row must not exist, the mask is not a rule.** A confidential class creates **no CRM `Client` of the space** and no per-person record any space or hall surface can read. The booking is a `PlatformActor` subject stamped with the tenant of the place — exactly the shape `GetClassRosterQuery` already counts and never lists for a rented hall (Fact C, DEC-276 variant B). Every surface in §4.4 then needs no confidentiality branch, because there is nothing to leak; the roster for the leader is read by the leader's own relation. Consequence to design: memberships that cover a space's classes, the space's notices to the person, and any report built from CRM clients all have to be re-read for a booking that has no `Client`.

**R2. Only a class whose data its leader owns may be confidential.** If the space owns the slot and the money, the payee sees the payer and R1 cannot hold. A class may be confidential only when the slot's owner is its leader (a practitioner-owned slot, or the owner who leads «особисто», DEC-276 D27-K8); otherwise the switch is refused with a reason shown to the leader.

**R3. Minimum count — one constant, four clauses.**
a. A number about the registered of a confidential class goes to the space or the hall owner only from `AggregateDisclosure.MinimumGroupSize` (3); below it the screen says «менше 3», never 1 or 2 (§2 items 1, 2). The board W33-12 needs that state drawn (`board-authoring.md`).
b. The public gets **one bit**. «Запис закрито» is shown for both «full» and «closed by the leader», so the bit never reads as `N = capacity` (§2 item 4).
c. A confidential class's participants are **out** of every per-class breakdown and of «нові»/attendance totals that sit beside such a breakdown (§2 item 3).
d. A number is never shown together with a per-booking event stream (timestamps, «щойно записався»), which would turn it into a roster (§2 item 2).
Why the existing constant and not a stricter one: a second threshold is how two readers drift, the very reason `AggregateDisclosure` exists. If the owner wants 5 for confidential classes because of a small town (D51-L4's own worry), raise the one constant for everything rather than add a second. **The number is the owner's call.**

**R4. One fact, computed once.** «Is this class confidential» is a single function over three inputs — the discipline default (`Confidential` in the taxonomy), the audience default (R9) and the leader's switch — consumed by every surface in §4, and an architecture guard (in the style of `WebClientScopeIsolationGuardTests`) lists the surfaces that must consult it. Today the fact has no source (Fact A) and three consumers read the taxonomy flag directly; the flag must not add a fourth reading.

**R5. The switch is a promise.** The leader may turn confidentiality **on** at any time (it hides retroactively). Turning it **off** once anyone has booked is refused, or needs each booked person's consent, because they booked under the promise.

**R6. Notifications are neutral outside the leader's own view.** For a confidential class: no per-booking message to the space; the Subject, the push title and the lock-screen text name no class and no audience (a neutral «Запис підтверджено»); the detail table of the letter shell (#10567) is either omitted or only a link behind the sign-in; the sender line does not pair a space with the class; the notification row carries no `Name` and no `ClassName` parameter.

**R7. Logs, analytics, previews.** No log line pairs a person id with a confidential slot at Information or above; no analytics event, page title, `og:title`, JSON-LD `name` or sitemap entry names a confidential class unless the leader published it; no per-class count is written to a log or an event. `QueryStringRedactionEnricher` stays.

**R8. Export, deletion, the person's own interest.** The person's export keeps to their own rows. **Before any audience or confidential discipline can be declared, `StudentProfile` joins the export and the erasure** (F11). A deleted person stays in the count and is never a row.

**R9. Which audiences are confidential by default** is a product rule for the owner (§7 Q1). The code today covers psychological-support and post-injury **disciplines**; D49-D12 names the audiences «Ветерани» and «Родини військових»; DEC-358 also holds back «ВПО» and «Після поранень». I propose all four audiences, as one set, and the discipline defaults, because one rule is harder to get wrong than two; «Вагітні» and «Діти/Підлітки» (neutral today) have the same inference — a prenatal class roster names a pregnancy — and are for the owner to place.

**R10. The audit stays closed.** No field, subject kind or free text of the operator audit names a class, an audience, an attendee. The operator never opens a class roster (DEC-355 facets).

**R11. The unlock order.** Dashes of D51-L5/L6 and the lock in `PractitionerAudiences.Sensitive` come off **last**, after R1–R8 are built and an architecture guard (R4) exists; the flag is default-off (`docs/process/feature-flags.md`) and each step is its own PR.

## 7. Open questions for the owner

1. **Q1 (R9).** Which audiences are confidential by default: the two named in D49-D12, all four, plus «Вагітні»? Is «ВПО» in?
2. **Q2 (R1, R2).** Do you accept that a confidential class has **no CRM client in the space** and may exist only where its leader owns the data? The alternative (the space keeps its clients and the screens mask them) is a much larger and weaker design: every future surface must remember the mask.
3. **Q3 (§4.1).** Is a confidential class **in** the catalogue and `/s` with one bit (D49-D12's text), or **out** of the catalogue (today's code for a discipline-level class)? The leader's switch and audiences have no catalogue rule yet.
4. **Q4 (R3).** The minimum number: 3 (the existing constant), or higher for everything? And is «менше 3» acceptable on the board for a space that needs to prepare a hall?
5. **Q5 (R3 b).** Is a student in the **queue** shown their position? A position of 4 says three are ahead; my reading is that it is the person's own fact and may stay.
6. **Q6 (R5).** Switching off after the first booking: refuse, or ask each person?
7. **Q7 (F12).** The privacy policy needs a paragraph on attendance that reveals health or war experience and on the leader as the holder of a roster; this needs legal review (the classification of the data under the Ukrainian law and GDPR is **not** decided here).

## 8. Defects and gaps found in existing code (one list)

No code was changed and no issue is opened per item; the PR body says which ones should become issues, and the owner decides.

| # | Where | What | Blocks the flag? |
|---|---|---|---|
| F1 | `Scheduling/EventAccessClient.cs:28`; `EventFacts.cs` | the fact «confidential» has no source; `EventAccess` rules are dormant | yes (Fact A) |
| F2 | `Booking/ClassRosterClient.cs:105-116`; `Components/Shared/EventOwnerView.razor:92-95` | the space gets names, faces, payments, source of every booked person; no confidentiality or `slot.Owner` test | yes |
| F3 | `Profile/PastClassClient.cs:87` | `CanSeeNames` lets a Host present at the occurrence see all names | yes |
| F4 | `Conversations/SendToBookedClient.cs:20-24,143` | the space sees the named list of the booked | yes |
| F5 | `CRM/ClientCardFactsClient.cs:66-84`; `CRM/ClientVisitsClient.cs` | the space's client card shows a client's next class by title and counts visits of all classes | yes (R1) |
| F6 | `Notifications/BookingHostNotifiedNotificationHandler.cs:177-182`, `Program.cs:921` | a name and a class title go to the host by e-mail, Telegram and **Messenger (Meta)** per booking; contradicts DEC-356 S1 for **every** class, not only a confidential one | yes; also an existing defect |
| F7 | `Components/Shared/PublicClassRow.razor:21`, `StudioDeskSchedule.razor:53`, `StudioScheduleSheet.razor:97`, `Embed/BookingWidgetPage.razor:212`, `Embed/BookingWidgetClient.cs:21`, `Public/BookingPage.razor:1338` | public seat counts and a fill bar; D19-C8 / D49-D12 say no public counter | yes for a confidential class; for an ordinary class a decision, not a defect |
| F8 | `Components/Shared/EventDetail.razor:2052-2058,2678-2684`; `Scheduling/EventAccess.cs:34,84-89` | a booked student sees «Записано X з Y»; the comment at `:88` describes a rule the code does not implement, and `EventDetail` does not read `Fields` at all | yes |
| F9 | `ClassCatalogue/ClassCatalogueSupplyBuilder.cs:66` vs DEC-354 item 2 | the code drops a confidential-discipline class from the catalogue; the decision says the catalogue shows a bit | decision (Q3) |
| F10 | `JsonDisciplineTaxonomyReader.cs:52`; `PractitionerAudiences.cs`; `ScheduleSlot` | no class-level audience; the audiences of D49-D12 cannot make a class confidential | yes |
| F11 | `Relationships.Application/Queries/IStudentProfileRepository.cs`; `Privacy/PlatformAccountErasureHandler.cs`; no `ICarriesPersonalData` in `Modules/Relationships` | `StudentProfile.DisciplinePreferences` is **not exported and not erased** on account deletion. `EfSpaceDemandReader.cs:71` already skips `audience.%`, so the store is expected to hold audiences later | yes, and an existing right-of-access and erasure gap |
| F12 | `Legal/privacy-policy.{uk,en}.md` | no word on special-category inference; «the studio decides» is wrong for a leader-held roster; the fulfilment sentence may be stale | yes (text; legal review) |
| F13 | `Notifications/Letter/EmailLetterSubject` (#10567), `SpaceSender.cs`, `Email.booking.confirmed.Body.Templated` | the class title in the Subject and body of a letter sent in the space's name | yes (R6) |
| F14 | `Overview/SpaceOverviewClient.cs:64,97-101,125-137` | totals and «Нові учні» include every class; a confidential class is the remainder of a breakdown | yes (R3 c) |
| F15 | `PractitionerPublicProfilePage.razor:787` | a public follower count of 1 | no; small-N hygiene |
| F16 | `Attendance/AttendanceAdminClient.cs:437,926`; `SealedVisitConsumptionAdapter.cs:124` | log lines with client/actor id + slot id | no today; becomes R7 |

## 9. What could not be verified

- **Nothing was run.** No app, database, log store, test or build; only code and documents. A claim of the form «the screen shows X» is from the markup or the client's code, not from a render.
- **Production and staging logs, their sink and retention:** Serilog goes to the console and an OTLP sink (`Program.cs:111-122`); what Loki/Grafana keep, for how long and who reads them was not seen. **Outbox row retention** was not found in code or docs.
- **The flowos-ops daemon and the team chat:** whether booking or privacy events are posted there with a name or a class was not read (a different repository).
- **Not read line by line:** `BookingHostCancellationNotificationHandler`, `ParticipantReminderService`, the Telegram and push senders, `NotificationsOperabilityAdminClient`, the platform outbox page code, the ICS export («У календар»), the Google Calendar mirror of a teacher's classes (titles go to Google), `TrustReflectionClient` and the practitioner trust rollups (small-N), and whether the sitemap lists class pages.
- **The space's payment and debt lists:** F-rows rely on DEC-094's supplement for «the payee sees the payer»; the lists were not opened in code.
- **A student's profile as seen by others** (`ProfileHeroClient` reads `DisciplinePreferences`): whether any viewer other than the person sees it was not checked.
- **Rented-hall rosters in practice:** `GetClassRosterQuery` counts actor-subject seats and never lists them (read); how `ClassRosterClient` builds `Registered` for a host over such a class, and whether `RentedOutToOther` is ever set, was not run (the fact is unfed — #8360).
- **Zoom and Google Meet as processors:** a registrant in Zoom is a name Zoom holds; its terms were not reviewed.
- **The legal classification** of attendance of such a class (health, war experience, displacement) under the Law of Ukraine on personal data protection and GDPR was not assessed; the review only says why it matters.
- **File lists** in §4 from `grep` are samples: a surface not named here was not found, which is not proof that it does not exist. Two of the searches were run with a line cap and re-read by name rather than counted.
