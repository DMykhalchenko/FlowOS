# Booking audit — issue drafts (not created)

Source: `docs/audit/booking-audit.md` (issue #8609, parent #8594). Create each locally with `flowos issue create` (cloud sessions cannot). **Priorities and rulings below are the STOP 1 decisions of 2026-10-26** (I1 P1, I2 P2, I3 P2, I4 P2, I6 P2, I7 P3, I8 P3, I9 P3; **I5 is «decision needed» — the owner reads the 2026-07-22 ruling and no answer is assumed**). Duplicate check against open issues was not possible from the cloud VM (`gh issue` is blocked): search the board for each title before creating.

Common fields for every draft: Milestone `M5 - Practitioner Platform` · Project `FlowOS Roadmap` · labels `domain:booking` + the `type:*`/`priority:P*`/`severity:S*` shown. Tasks carry `Parent relation: #8594`; Bugs need none (link it under *Affected issue / relation*).

Not issues: **AUD-BOOK-009** → the evidence list for #8602 at the end of this file; **AUD-BOOK-013** → the comment draft for #7353 at the end. The maintainer posts both.

---

## I1 — Waitlist join: duplicate queue entries and shared positions under concurrent joins

**Type:** Bug · **Labels:** `type:bug` `domain:booking` `priority:P1` `severity:S2` · **Covers:** AUD-BOOK-001

### Priority
P1

### Severity
S2

### Environment
Code at `main@eb74c5d`; reproduced against Postgres (Testcontainers) in a cloud VM. Not observed in staging or production.

### Module/feature
Booking — `WaitlistEntry`, `JoinWaitlistHandler`, `WaitlistRepository`

### Affected issue / relation (optional)
Parent audit #8594 · #8609. Related: #2575 (one freed seat answered once), #3291 / #6178 (the booking path's unique index and slot lock, which the waitlist lacks).

### Steps to reproduce
1. Check out `fix/booking-repro-tests-8609`.
2. `dotnet test tests/Integration/FlowOS.Tests.Integration.Booking.Domain --filter "FullyQualifiedName~WaitlistJoinReproTests"` (Docker running).
3. Eight concurrent `JoinWaitlistHandler` calls for one client and one full slot; then eight for eight different clients. Every call is held between its reads and its write, an interleaving two real requests can produce.

### Expected behavior
One `Queued` entry per `(tenant, slot, client)` (`aggregates.md:276`) and a distinct `Position` per entry of a slot, whatever the interleaving; the loser of a race is answered with `booking.duplicate_waitlist_entry`, as the sequential path already does.

### Actual behavior
Eight `Queued` entries for one client; positions `1,1,1,1,1,1,1,1` for eight clients. The database also accepts, outside any handler, a second entry with the same client+slot and a second with the same position. `GetQueuedBySlotAsync` orders by `Position` only, so tied entries are promoted in an unspecified order.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped (`WaitlistEntry : ITenantOwned`); every row involved shares one tenant.

### Trace IDs
AUD-BOOK-001

### Broken Invariant
`docs/domain/aggregates.md:276` «one active waitlist entry per client-slot policy»; `INV-BKG-005` (promotion order) — a tie in `Position` leaves the order undefined.

### Regression Test Needed
Yes — `WaitlistJoinReproTests` (4 tests, on `fix/booking-repro-tests-8609`) move into the fix PR and must pass.

### Design sources reviewed
Design sources reviewed: `Booking.cs`/`WaitlistEntry.cs`, `JoinWaitlistCommand.cs`, `WaitlistRepository.cs`, `BookingRepository.cs` (slot lock, unique-index translation), `BookingDbContext.cs`; `docs/domain/invariants.md` INV-BKG, `aggregates.md`; `docs/audit/booking-audit.md` M17b. Module class diagram not generated (no `flowos` in the cloud VM).

**Fix shape (proposal):** take the slot capacity lock in `JoinWaitlistHandler` as `CreateBookingHandler` does; add partial unique indexes `(tenant_id, slot_id, client_id) WHERE status = 0` and `(tenant_id, slot_id, position)` (check the filter against the `Queued = 0` ordinal); translate the violation to `booking.duplicate_waitlist_entry` in `WaitlistRepository.SaveChangesAsync`. A migration is needed; existing duplicate rows, if any, must be cleaned first.

---

## I2 — The waitlist ignores the client's own booking

**Type:** Bug · **Labels:** `type:bug` `domain:booking` `priority:P2` `severity:S2` · **Covers:** AUD-BOOK-002

### Priority
P2

### Severity
S2

### Environment
Code at `main@eb74c5d`; reproduced with in-memory fakes (no database).

### Module/feature
Booking — `JoinWaitlistHandler`, `PromoteFromWaitlistHandler`

### Affected issue / relation (optional)
Parent audit #8594 · #8609. Related: #7322 / #7353 (accepting a promotion).

### Steps to reproduce
1. Check out `fix/booking-repro-tests-8609`.
2. `dotnet test tests/Unit/FlowOS.Tests.Unit.Booking.Application --filter "FullyQualifiedName~WaitlistBookingReconciliationReproTests"`.
3. (a) A client with a confirmed booking for a full slot joins that slot's queue. (b) A queue holds client A (who has a confirmed booking for the slot) ahead of client B; a seat frees.

### Expected behavior
(a) **Ruled at STOP 1 (2026-10-26):** a client with an active booking on the class may not join its waitlist; the door answers with a dotted key (the fix PR picks it; `booking.duplicate_active_booking` is the nearest existing one). (b) **Not ruled — confirm before building:** promotion skips a queued client who has since booked and offers the seat to B, and a `Queued` entry does not outlive its client's booking. Per the project's «nothing beyond what the task requires», (a) is the task; (b) is a separate decision.

### Actual behavior
(a) The entry is queued (`JoinWaitlistCommand.cs:53-69` asks only for a duplicate queue entry; `WaitlistEntry.Join` has no such parameter; the student, staff and API doors pass nothing). (b) A is promoted: `PromoteFromWaitlistCommand.cs:61-84` checks only membership, and nothing removes a `Queued` entry when its client books. A promotion holds no seat (owner ruling 2026-07-12), so a queued client can book directly and still be offered the next seat; accepting ends in `booking.duplicate_active_booking` after B was passed over for up to two hours.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped.

### Trace IDs
AUD-BOOK-002

### Broken Invariant
None documented before the ruling; the ruling above is the rule. Related: `INV-BKG-003` (one active booking per client-slot), and the accept path ending in `booking.duplicate_active_booking`. Add the rule to `invariants.md` in the fix PR.

### Regression Test Needed
Yes — `Join_WhenTheClientAlreadyHoldsAnActiveBookingForTheSlot_IsRefused` moves into the fix PR. `Promote_SkipsAQueuedClientWhoAlreadyHoldsABookingForTheSlot` stays on the repro branch until (b) is ruled.

### Design sources reviewed
Design sources reviewed: `JoinWaitlistCommand.cs`, `PromoteFromWaitlistCommand.cs`, `WaitlistEntry.cs`, the three join doors (`EventDetailClient.cs`, `WaitlistClient.cs`, `BookingEndpoints.cs`), `aggregates.md` WaitlistEntry; `docs/audit/booking-audit.md` M18.

---

## I3 — A cancelled class keeps its waitlist alive and the expiry sweep re-offers its seats

**Type:** Bug · **Labels:** `type:bug` `domain:booking` `priority:P2` `severity:S2` · **Covers:** AUD-BOOK-003 · **Status of evidence: from reading, not reproduced.** First step is a live check or a Web Component test.

### Priority
P2

### Severity
S2

### Environment
Code at `main@eb74c5d`; not run.

### Module/feature
Booking (waitlist) composed with Scheduling in Web — `CancelBookingsOnClassCancelledHandler`, `WaitlistPromotionExpiryWorker`, `GetClassAvailabilityQueryHandler`

### Affected issue / relation (optional)
Parent audit #8594 · #8609. Related: #6591 (a cancelled class must not invite anyone), #2602 (offer expiry).

### Steps to reproduce
1. A full class has queued entries and one `Promoted` entry (offer live).
2. The host cancels the class (`ClassCancelled`).
3. Wait for the offer to lapse, or run `WaitlistPromotionExpiryWorker.ExecuteTickAsync` with a clock past `PromotionExpiresAtUtc`.
4. Read the queue (`GetQueuedByClientsAcrossTenantsAsync`) and the `WaitlistPromoted` events.

### Expected behavior
Cancelling a class closes its queue (entries `Removed`, offers withdrawn); the sweep never offers a seat of a class that is not `BookingOpen`; a student's «my waitlist places» does not list it.

### Actual behavior (by reading)
`CancelBookingsOnClassCancelledHandler` cancels bookings only; `WaitlistEntry.Remove` is called only by `LeaveWaitlistCommand`. The cancellation-triggered promotion path already returns for `class_cancelled` (`WaitlistPromotionOnCancellationHandler.cs:68-71`), but the expiry path does not: `GetClassAvailabilityQueryHandler` (`GetClassAvailabilityQuery.cs:18-20`) returns the slot whatever its status, so a lapsed offer re-promotes the next person for a class that will never happen.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped.

### Trace IDs
AUD-BOOK-003

### Broken Invariant
None documented. The intent is the one stated in #6591.

### Regression Test Needed
Yes — a Component/Web test over the two handlers; the Booking test projects cannot see Scheduling.

### Design sources reviewed
Design sources reviewed: `WaitlistPromotionOnCancellationHandler.cs`, `WaitlistPromotionExpiryWorker.cs`, `CancelBookingsOnClassCancelledHandler.cs`, `GetClassAvailabilityQuery.cs`, `WaitlistRepository.cs`; `docs/audit/booking-audit.md` M19.

---

## I4 — The typed cancellation reason reaches the never-edited outbox; a blank one throws `ArgumentException`

**Type:** Bug · **Labels:** `type:bug` `domain:booking` `priority:P2` `severity:S2` · **Covers:** AUD-BOOK-004

### Priority
P2

### Severity
S2

### Environment
Code at `main@eb74c5d`; reproduced at domain level (no database).

### Module/feature
Booking — `Booking.Cancel`, `BookingCancelled`, cancel doors in Web

### Affected issue / relation (optional)
Parent audit #8594 · #8609. Related: #7675 (the student's note kept out of the outbox log), #4618 (personal-data projection).

### Steps to reproduce
1. Check out `fix/booking-repro-tests-8609`.
2. `dotnet test tests/Unit/FlowOS.Tests.Unit.Booking.Domain --filter "FullyQualifiedName~BookingCancellationReasonReproTests"`.
3. Or by hand: as a student, cancel a booking and type a reason (the required field on the cancel sheet, `EventDetail.razor:448`); read the `BookingCancelled` row in the outbox.

### Expected behavior
**Ruled at STOP 1 (2026-10-26):** only a system code goes to the outbox; typed free text stays out of the payload (#7675, `BookingStudentNoteSet.cs:12-17`). The typed text is kept on the booking, described into the export and cleared on erasure; the system codes consumers read (`class_cancelled`, `walk_in_admission_failed`, `moved_online`, `client_request`, …) stay in the payload. A blank reason is a domain error with a dotted key, answered with 400 by the API.

### Actual behavior
The typed text is `ReasonCode`: stored in `cancellation_reason_code` (no max length), serialised into `BookingCancelled`, copied into the projection, and not cleared by `EraseStudentNotesHandler` (nothing in `src` clears it). A blank reason escapes `Booking.Cancel` as `ArgumentException` (the two UIs refuse a blank themselves; `DELETE /bookings/{id}` does not).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped and venue-less bookings both (`Booking.Cancel` serves both subjects).

### Trace IDs
AUD-BOOK-004

### Broken Invariant
`docs/architecture/data-retention.md:151-152` («nothing purges outbox payloads, so [personal data] is stripped from the event before it is» written) and the #7675 design: personal text must not enter the unerasable log. Domain-error convention (`AGENTS.md`): `InvalidOperationException` with a dotted key.

### Regression Test Needed
Yes — `BookingCancellationReasonReproTests` (2 tests) move into the fix PR.

### Design sources reviewed
Design sources reviewed: `Booking.cs`, `BookingCancelled.cs`, `BookingStudentNoteSet.cs`, `EraseStudentNotesCommand.cs`, `EventDetail.razor`, `BookingDetail.razor`, `BookingEndpoints.cs`; `docs/audit/booking-audit.md` M21. The ruling fixes the outcome, not the shape; pick the smallest that satisfies it.

---

## I5 — Decide: does a cancelled trial booking use up the one-trial-per-discipline right?

**Status: decision needed.** The owner reads the 2026-07-22 ruling; this draft assumes no answer and proposes no fix. **Type:** Task · **Labels:** `type:task` `domain:booking` `priority:P2` · **Covers:** AUD-BOOK-005 · **Parent relation:** #8594

### Task objective
Settle, as an owner ruling, what the 2026-07-22 rule «any prior CONFIRMED booking in the discipline disqualifies a trial» means for a booking that was confirmed and then cancelled — by the student, or by the class being cancelled — and make the code say it. Today `TrialEligibilityLookup.cs:55-76` counts only bookings that are `Confirmed` **now** (`BookingRepository.GetConfirmedSlotIdsByClientAsync`, `:65-72`), so a student can claim a free or discounted trial, cancel inside the window, and claim another in the same discipline. Separately, two simultaneous trial claims in one discipline for **different** slots are not serialised (the advisory lock is per slot), so both can pass the check.

### Definition of done for this task
- [ ] Ruling recorded in `docs/domain/decision-log.md` (cancelled by student / by class / never charged).
- [ ] `TrialEligibilityLookup` and, if needed, the booking history query implement it; `Booking.Create`'s re-guard unchanged or updated with the new fact.
- [ ] The cross-slot race is either closed (a per-client+discipline lock or constraint) or recorded as accepted with its cost.
- [ ] Tests: the cancelled-trial case at the lookup, and the race if closed.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-BOOK-005

### Design sources reviewed
Design sources reviewed: `Booking.cs:164-167,255-266`, `TrialEligibilityLookup.cs`, `BookingRepository.cs`; `docs/audit/booking-audit.md` M12. The ruling's original text was not read (second-hand through the comment in `Booking.cs`).

### Command/Query Scope
`CreateBookingCommand` (trial facts), `GetConfirmedSlotIdsByClientAsync`; Web lookup. No schema change expected unless the race is closed with a constraint.

---

## I6 — Booking domain and repository test gaps

**Type:** Task · **Labels:** `type:task` `domain:booking` `priority:P2` · **Covers:** AUD-BOOK-012 (rows M03b, M13, M22, M28, M29) · **Parent relation:** #8594

### Task objective
Close the `enforced-untested` rows of the Booking traceability matrix. No production code.

### Definition of done for this task
- [ ] `Confirm_OnACancelledBooking_ThrowsInvalidTransition` and `Cancel_OnACancelledBooking_IsASilentNoOp_AndRaisesNothingTwice` (Domain).
- [ ] `Cancel_AtTheExactDeadline_StillSucceeds` (Domain).
- [ ] Key assertions for `booking.tenant_id_not_applicable_for_platform_subject`, `booking.client_id_not_applicable_for_platform_subject`, `booking.platform_actor_id_not_applicable_for_client_subject` (Domain; replace the type-only assertions at `BookingTests.cs:596-597`).
- [ ] `CancelBecauseClassCancelled` at the aggregate: reason code, idempotent, one event (Domain).
- [ ] An assertion in `MoveBookingSubjectsOnMergeHandlerTests::Handle_WhenRetiredAccountHasNoVenuelessBooking_IsANoOp`.
- [ ] Integration (Testcontainers), if the maintainer wants them in this task: the tenant-scoped duplicate-booking index and its translation to `booking.duplicate_active_booking`; `BookingRepository` and `WaitlistRepository` reads as another tenant return nothing.
- [ ] Each new guard test is seen to fail with the guard removed locally, then restored.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-BOOK-012

### Design sources reviewed
Design sources reviewed: the Booking Domain/Application/Integration test projects; `docs/audit/booking-audit.md` section 5.

### Command/Query Scope
tests only

---

## I7 — Booking docs drift

**Type:** Task · **Labels:** `type:task` `domain:booking` `priority:P3` · **Covers:** AUD-BOOK-008 · **Parent relation:** #8594

### Task objective
Bring the Booking documentation in line with the code: remove or mark `BookingCompleted` / «complete booking» (`aggregates.md:266,271`, `traceability-matrix.md:74`, `first-vertical-slice.md:183,368,646,682`); decide `INV-BKG-005` (`booking.waitlist_promotion_invalid` is thrown nowhere and no «configured» order rule exists — document FIFO by position, or drop the key); add the 28 thrown keys that no invariant entry names (`booking.` unless noted: `booked_after_class_moved_online`, `cancel_not_slot_owner`, `class_already_started`, `class_not_moved_online`, `client_id_not_applicable_for_platform_subject`, `duplicate_waitlist_entry`, `email_not_confirmed`, `instructor_cannot_book_own_class`, `invalid_transition`, `invalid_waitlist_transition`, `not_found`, `not_venueless`, `online_join_requires_confirmed`, `phone_not_confirmed`, `platform_actor_id_not_applicable_for_client_subject`, `promotion_expired`, `promotion_not_yet_expired`, `slot_not_at_capacity`, `slot_not_open_for_booking`, `student_note_not_allowed`, `student_note_too_long`, `subject_not_platform_actor`, `tenant_id_not_applicable_for_platform_subject`, `waitlist_entry_not_found`, `walk_in_rollback_not_allowed`; `tenant.booking_not_open`; `trial.discounted_flag_without_trial`, `trial.not_eligible_for_discipline`) and the four undocumented events (`TrialClassClaimed`, `OnlineJoined`, `BookingStudentNoteSet`, `BookingSubjectReassignedOnMerge`); add the walk-in, venue-less, moved-online, class-cancelled, online-join and note behaviours to the Booking aggregate section.

### Definition of done for this task
- [ ] Every item above is reflected in the docs, with `Trace ID` headers intact.
- [ ] No doc names an event or key the code does not have (grep check recorded in the PR).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-BOOK-008

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` INV-BKG, `aggregates.md`, `events.md`, `traceability-matrix.md`, `first-vertical-slice.md`; the Booking source; `docs/audit/booking-audit.md` M05 and AUD-BOOK-008.

### Command/Query Scope
docs only

---

## I8 — Booking aggregate hardening: `Confirm` only from `Requested`; time passed in

**Type:** Task · **Labels:** `type:task` `domain:booking` `priority:P3` · **Covers:** AUD-BOOK-006, AUD-BOOK-007 · **Parent relation:** #8594

### Task objective
(a) `Booking.Confirm` refuses a `Cancelled` booking but not a `Confirmed` one (`Booking.cs:344-347`): a second call re-stamps `ConfirmedAtUtc` and raises a second `BookingConfirmed`. Latent today (no caller does it; Payments' consumer is idempotent). Decide refuse or no-op and implement it. (b) Time is read from the wall clock inside `Confirm` (two reads), `WaitlistEntry.Remove`, `TryPromote` (default) and `MoveSubjectToActor`, and in `CancelBookingCommand`, `CancelBookingsForCancelledSlotCommand`, `CancelVenuelessBookingCommand`, `SetBookingStudentNoteCommand`, `PromoteFromWaitlistCommand`, `UpdateBookingWidgetSettingsHandler`, while sibling handlers use `TimeProvider`. The walk-in rollback window compares the wall-clock `ConfirmedAtUtc` with an injected `now`, so it cannot be tested through the handler. Pass the instant in, as `Create` and `Cancel` already do.

### Definition of done for this task
- [ ] `Confirm` behaviour on a `Confirmed` booking decided, implemented and tested with the exact key (or documented no-op).
- [ ] No `DateTimeOffset.UtcNow` left in `src/Modules/Booking` outside a composition root; handlers take `TimeProvider`.
- [ ] A handler-level test for the walk-in rollback window with a fake clock.
- [ ] Domain tests stay synchronous; no mocking framework.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-BOOK-006, AUD-BOOK-007

### Design sources reviewed
Design sources reviewed: `Booking.cs`, `WaitlistEntry.cs`, the handlers listed; `OrderOnBookingConfirmedHandler.cs:162` (idempotent consumer); `docs/audit/booking-audit.md` M13, M26.

### Command/Query Scope
`Booking.Confirm`, `WaitlistEntry.Remove/TryPromote`, six command handlers. Changes `Confirm`/`Remove`/`TryPromote` signatures: every caller and test updates in the same PR.

---

## I9 — Booking persistence and merge edges: DEC-119 `CHECK`, DEC-137 skipped duplicate

**Type:** Task · **Labels:** `type:task` `domain:booking` `priority:P3` · **Covers:** AUD-BOOK-010, AUD-BOOK-011 · **Parent relation:** #8594

### Task objective
(a) DEC-119's «Subject.Kind == PlatformActor iff no tenant» holds only by the two factories; `booking.bookings` has no `CHECK` and the `20260905150533` migration adds none. Add `CHECK ((subject_kind = 'PlatformActor') = (tenant_id IS NULL))` after checking existing rows. (b) **Not decided — options only.** `MoveBookingSubjectsOnMergeHandler` skips a retired account's booking when the survivor already holds an active one for the slot (`MoveBookingSubjectsOnMergeCommand.cs:30-40`, comment cites «DEC-137 §6 — re-runnable»; pinned by `MoveBookingSubjectsOnMergeHandlerTests.cs:61`). The skipped booking stays `Confirmed` on the retired actor, keeps counting toward capacity (`CountConfirmedForSlotAsync`), and no step releases it. What DEC-137 says (all marked *(proposal)*): §4 row, `decision-log.md:6938` — «client links …, bookings, attendance, … **move** by re-pointing the person reference; never copy»; §5, `:6944-6946` — «Conflicts refuse, they are not auto-resolved»: both accounts holding a practitioner profile, a tenant-owner membership, or any role conflict → the merge is refused with a typed reason (a booking collision is not in that list); §6, `:6947-6950` — «orchestrated, idempotent and re-runnable … can only be completed, never abandoned». The text does not say what a booking collision does. Options:
- **O1 — leave as is.** Today's behaviour; one person can hold two seats of a venue-less class after a merge. No code change.
- **O2 — cancel the duplicate** with a system reason code. Releases the seat and raises `BookingCancelled` for consumers (refund, notices); new behaviour and a new code.
- **O3 — refuse the merge** on the collision with a typed reason, as §5 does for its conflicts. Needs a pre-check across modules before any step runs, against §6's «each module's step is its own».
Whichever is chosen is recorded in DEC-137 and the handler and its test updated to match.

### Definition of done for this task
- [ ] Rows violating the `CHECK` counted on staging before the migration is written; the migration and its model snapshot added.
- [ ] Option for the skipped duplicate chosen by the maintainer (O1–O3), recorded in `decision-log.md`; handler and its test updated to match (O1: only the record).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-BOOK-010, AUD-BOOK-011

### Design sources reviewed
Design sources reviewed: `Booking.cs:17-58,268,335`, `BookingDbContext.cs`, migration `20260905150533`, `MoveBookingSubjectsOnMergeCommand.cs`, DEC-119, DEC-137; `docs/audit/booking-audit.md` M22, M24.

### Command/Query Scope
`MoveBookingSubjectsOnMergeCommand`; one migration. Tenancy: the `CHECK` is on the nullable-tenant axis (`INullableTenantOwned`).

---

## Evidence for #8602 (AUD-BOOK-009) — to add to its list

Web reaching a module's `DbContext` outside the composition root, Booking side (measured on `main@eb74c5d`):

| File | Lines | What it does with `BookingDbContext` |
|---|---|---|
| `src/Web/FlowOS.Web/CRM/ClientOriginBackfillJob.cs` | `:5` (using `Modules.Booking.Infrastructure.Persistence`), `:35` (ctor), `:57-58` | reads `booking.Bookings` (tenant-scoped, `SubjectKind == Client`) to derive a client's origin |
| `src/Web/FlowOS.Web/Privacy/PersonalDataProjectionBackfillJob.cs` | `:54` (ctor), `:163-179`, `:274` (and `WaitlistStatus` mapping `:386`) | reads `Bookings` and waitlist entries to rebuild the personal-data projection |

Context: `src/Web/FlowOS.Web/Program.cs` is the composition root (fine). `FlowOS.Web.csproj:63-64` references Booking.Application and Booking.Infrastructure. Web files importing `Modules.Booking.Application`: 70; `Modules.Booking.Domain`: 87; `Modules.Booking.Infrastructure`: 3 (the two jobs and `Program.cs`). No other module under `src/Modules` references Booking. Same pattern and same decision as AUD-CRM-012.

## Comment draft for #7353 (AUD-BOOK-013)

> Audit note (Booking, #8609), for whoever builds the «Взяти місце» sheet. `AcceptWaitlistPromotionHandler` ends the entry as `Accepted` (terminal) and keeps `PromotedForBookingId`, but it does not make the booking: "the seat becomes the client's booking through the ordinary booking path" (`aggregates.md`, #7322). The seat is not held (owner ruling 2026-07-12), so between Accept and `CreateBookingHandler` someone else can take it; the booking then fails with `booking.class_is_full` and the client has already left the queue with no seat (`WaitlistEntry.AcceptPromotion`, `WaitlistEntry.cs:235-248`; no caller yet — allow-listed at `OrphanedHandlerGuardTests.cs:270`). The caller needs to compose the two so a failed booking does not strand the client — e.g. book first, mark `Accepted` after, or reverse the accept — which is a choice for this issue, not something the audit decides. Also see the new rule from #8609 I2: a client with an active booking on the class may not join its waitlist.
