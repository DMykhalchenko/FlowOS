# Audit — the unmeasured items of D46–D50 (#7681)

Trace ID: D50-§4-6 · DEC-355, DEC-353, DEC-351 · Task #7681 (epic #7633). Measured on `main` at `e9cd6dd8` (2026-12-13). Step 1 of D50 left six items «не замерено» (`decisions-D50-event-facets.md` §4 row 6); this is the answer to each, with the file it was read in. A measurement here is a reading of the code and the specs, not a run on a stand.

| # | Item | Measured answer | Where |
|---|---|---|---|
| 1 | What `space-disciplines` edits | A settings category of the **host** facet (`?active=space-disciplines`, section «Дисципліни»), body `AdminDisciplinesSettingsBody`, behind the **disciplines gate** (`AdminDisciplineGateState`): the list of disciplines the space welcomes. It is the space's list, not a teacher's «Що викладаю» (that is `teach-disciplines`) and not a student's `disciplines`. D49-D8's own-list check reads the **teacher's** list, so this section is not an input to it. | `docs/ui/pages/settings/spec.md` rows 103, 148, 188, 330 |
| 2 | What the owner of a hall sees of a renter's bookings | Measured and fixed in #7680 layer 1 (PR #12788): before, the owner's roster said **0 registered** for a class booked by the renter's own route (the count of such people was read only for confidential classes), and with `Release.Booking.RouteByOwner` off it was the **full roster**; the contact, the cancel and the «Розсилка» doors were open to it. Now: a count only, no rows, queue, money, contact, cancel or broadcast, for a practitioner's class in the hall on the actor route. | `ClassRosterClient`, `SendToBookedClient`, #7680 |
| 3 | `utm` on `Booking` | **Yes, captured.** `Booking.Attribution` and `Booking.LastTouch` are an `AttributionInfo(UtmSource, UtmMedium, UtmCampaign, UtmTerm, UtmContent, ReferrerHost)`, set at the booking and shown to the space as one «звідки» word (`RosterEntryPoints`); the leader does not get it. | `src/BuildingBlocks/.../Attribution/AttributionInfo.cs`, `Booking.cs:109,113` |
| 4 | The element colour token | **Exists.** `.flow-el-dot` (9 px) with `.flow-el-wood / fire / earth / metal / water` set to `var(--wood)` … `var(--water)`; read from `DisciplineTaxonomy` into `DisciplineElement` and drawn by the learning-path editor, the public plans and the feed item's `AccentElement`. D49-D9's «dot in the pill, the schedule and the calendar» is therefore a use of an existing token, not a new one. | `wwwroot/css/app.css:1840`, `IEventFeedItem.cs` |
| 5 | The existing slot queries by hall | There is **no «slots of a hall» read**. By hall there is only `GetOverlappingAsync(tenant, start, end, hallId?, instructorId?, excludeSlotId)` (the booking-time overlap check, with the hall-window lock) and the window readers `GetInWindowAsync(tenant, from, to)` / `GetOwnedOrLedInWindowAsync(actor, …)`, which the caller filters by `HallId`. A hall owner's «what is held in my hall» list would be a new query or a filter over `GetInWindowAsync`. | `IScheduleSlotRepository.cs:24,49,72` |
| 6 | Six of the seven roles of the facet table | **Measured, cell by cell: the matrix below** (#7681 layer 2). The table is one constant in code, `EventAccess` (`EventField` columns × `EventView` per relation), and `EventAccessMatrixTests` pins every role against every column. Two findings: `PhoneIfConsented` is a flag no reader tests (the number is decided by `HostPhoneRule`), and the account-less instructor and the platform operator are outside `EventAccess` (see the notes under the matrix). | `EventAccess.cs`, `EventField.cs`, `EventAccessMatrixTests.cs`, D50 §2 |
| 7 | `FlowSelect` in the «specs without code» list of #7640 | Not listed. `docs/ui/components/FlowSelect/spec.md` is a retired stub («deleted in #5848, read as `OptionPicker`»), and #7640 carries the comment «do not list it as a component spec without code». No file of the E0 audit names it in that list. | `FlowSelect/spec.md`, `e0-docs-ui-audit.md`, #7640 |

**What this changes for open work.** Row 4 and row 5 settle two things for #7669 layer 4 and #7680 layer 2: the discipline dot needs no new token, and a hall owner's list of classes would be new. Row 6 stays open on purpose: the per-cell matrix is its own piece of work, not a reading of one file.

## Row 6 — the facet matrix (D50 §2, W33-07)

Read from `src/Web/FlowOS.Web/Scheduling/EventAccess.cs` on `main` and pinned by `tests/Component/FlowOS.Tests.Component/EventAccessMatrixTests.cs`, whose expectations are written from D50 §1–§2 and not from the code. «✓» = the role reads the column, «—» = it does not. An ordinary class first, then the confidential one (D49-D12, #7673). «Записано» is the count; «Доступність» is the word «є місця / повно», never a number.

**Ordinary class**

| Role (relation) | Час · місце · ведучий | Ціна | Доступність | Записано | Імена | Вперше | Оплата кожного | Сума | Нотатка учня | Телефон | Звідки | Черга | Своє | Дії |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Leader | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | ✓ | — | write to all, edit, cancel the class, «ведучий не прийде» |
| Space (host) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | ✓ | — | write to all, edit, replace the leader, cancel the class |
| Host who leads (EventOwnerLeads) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | the union of both rows above |
| Owner of a hall rented out | ✓ | — | — | ✓ | — | — | — | — | — | — | — | — | — | end the rental |
| Student, booked | ✓ | ✓ | — | ✓ | — | — | — | — | — | — | — | — | own booking | cancel own booking, write to the leader |
| Student, in the queue | ✓ | — | — | — | — | — | — | — | — | — | — | — | own place | leave the queue |
| Guest / follower | ✓ | ✓ | ✓ | — | — | — | — | — | — | — | — | — | — | book, unfollow |

**Confidential class** (a column changes only where it is written)

| Role | What differs from the ordinary class |
|---|---|
| Leader | Nothing: the leader keeps names, notes and the queue. |
| Space | No names, no «вперше», no payment of each, no phone, no sum, no «звідки», no queue. The count stays and is a number only from three people (`ClassRosterClient`, `AggregateDisclosure`): below it «менше 3», never a 1 or a 2. |
| Owner of a hall rented out | Nothing: a count and the right to end the rental, as for an ordinary class (the count is a number only from three, `ClassRosterClient`). |
| Student, booked | No count of the others; the own booking stays. |
| Guest / follower | No «є місця» either: no counter at all. |

**What the matrix settles**

- Every rule of D50 §2 holds in the table: the note is the leader's alone, names are the leader's and the space's (a confidential class's, the leader's only), the guest reads only «є місця / повно», the hall owner reads a count and nothing else, and a person with no relation to the class (the platform operator) reads nothing (`Visible = false`).
- The sum and the source of each person are the space's columns and are not the leader's. A host who leads reads both, with the notes: the union, not a third role.
- **`PhoneIfConsented` is a flag, not a gate.** No code reads `Shows(EventField.PhoneIfConsented)`; the number is withheld by `HostPhoneRule` (the space's rule, and the teacher's rule for the host who leads) and `ClassRosterClient.GetContactAsync` answers only the space's host. So the table says a leader may see a consented number and the roster client does not hand one to a leader who is not the host; the leader's «Подзвонити» comes from the teacher's rule on the student's card, not from this table. Not a leak: the narrower side wins.

**Not in the matrix, and why**

- The **instructor without an account** (D50 §2: a reminder in Telegram if linked, no names) has no `PersonOccurrence` and so no `EventAccess` row; it is the reminder pipeline's rule, not a screen's.
- The **platform operator** is the empty row: no relation, nothing to read. A role the table does not know is hidden by default (`EventView.Hidden`).
