# Commands and Queries

## Purpose

Define application-layer contracts that operate on domain aggregates.

This document bridges domain design to implementation planning without introducing code.

## Global Rules

- Commands change state.
- Queries read state.
- Commands return `Result` / `Result<T>`.
- Queries return read models and typed not-found/authorization errors when needed.
- Tenant-owned command/query flows require tenant scope.
- Commands should emit domain/integration events through aggregate/application flow.

## Command Contract Template

Use this template when defining or refining any command:

- Command Name
- Owning Bounded Context
- Aggregate Root
- Purpose (business intent)
- Input Contract (required fields, optional fields)
- Preconditions (domain + authorization + tenant scope)
- Idempotency Rule (idempotency key and duplicate behavior)
- State Transition
- Events Produced
- Error Codes (stable, non-localized)
- Side Effects / Integrations
- Observability (correlation id, audit signal, metrics/logging)

## Query Contract Template

Use this template when defining or refining any query:

- Query Name
- Owning Bounded Context
- Purpose
- Input Contract (filters, paging, sorting)
- Tenant Scope Rule
- Authorization Rule
- Read Model Shape (high-level)
- Error Codes
- Performance Expectations (latency/page size baseline)

---

## Platform / Tenancy

### Commands
- CreateTenant
- ActivateTenant
- SuspendTenant
- ConfigureTenantSettings
- RequestDataExport (#2144 — self-service GDPR request, platform-scoped)
- RequestAccountDeletion (#2144 — self-service GDPR request, platform-scoped)

### Queries
- GetTenantById
- GetTenantSettings
- GetTenantFeatureState
- GetMyPrivacyRequests (#2144 — self-only, ActorId resolved from the caller's own claims)

### Typical errors
- `tenant.already_exists`
- `tenant.invalid_state_transition`
- `tenant.settings_invalid`
- `privacy.request_already_pending` (INV-PRIV-001)

---

## Identity & Access

### Commands
- RegisterUser
- LinkExternalLogin
- AssignRole
- RevokeRole
- LockUser

### Queries
- GetUserById
- GetUserRoles
- GetTenantUsers

### Typical errors
- `auth.user_not_found`
- `auth.role_invalid`
- `auth.forbidden`

---

## CRM

### Commands
- CreateLead
- QualifyLead
- ConvertLeadToClient
- ArchiveLead
- UpdateClientProfile

### Queries
- SearchLeads
- GetLeadById
- SearchClients
- GetClientById
- GetClientTimeline

### Typical errors
- `crm.lead_not_found`
- `crm.lead_already_converted`
- `crm.client_not_found`

---

## Leasing

### SumRentSettledForLandlord
- Owning Context: Leasing (#7462, DEC-268 D25-O4) — the rent half of a space's «надійшло»: kopecks of `Settled` charges in `[From, To)`, by `SettledAt`, counted once. Due, Waived and Cancelled are no money. Web adds it to Payments' half; the two modules never meet.

### ListRentChargesForLandlord
- Owning Context: Leasing (#7388, DEC-235 item 7, D18-H4..H6) — «Оплати → Оренда»
- Purpose: the landlord's rent charges with the two figures the screen leads with: **«Чекає»** — the sum of EVERY Due charge, whenever it arose — and **«отримано за місяць»** — the sum of charges Settled inside the month asked, by `SettledAt`. Rows are filtered by status and by month, newest first, paged (default 50, at most 100).
- The month filter selects a row by the moment it is ABOUT: settled / waived / cancelled at, or recorded at for a Due one, so the list of a month and its «отримано» agree. The «Потребує дії» block is `Status = Due` with no month.
- The month is the STUDIO's: its first instant to the first instant of the next, read in the studio's `TimeZoneId` (a settlement at 23:30 on the 31st local belongs to that month whatever UTC says).
- A Due charge that stayed Due after a late cancellation is told apart from a plain one by `LateCancelledAt` / `LateCancellationReasonCode` (D18-LC); the mark survives Settle. `RentChargeStatus` has no value for it.
- Tenant scope: the landlord is the tenant the caller supplies, and the Web layer must take it from the signed-in session, never from a request field. The payer's own list is a different read (`ListForPayer`); a teacher has no door to the landlord's rows from here. Payer NAMES are not in Leasing (a payer is an opaque subject): Web composes them.
- Error Codes: `rent_charge.month_incomplete`, `rent_charge.month_invalid`, `rent_charge.page_invalid`.

### CancelHallRentalOperation
- Owning Context: Leasing, composed in Web (#7389, DEC-236 items 2/6/7, D18-T1/T2/T5/T7) — "cancel a rental" as ONE operation, because modules meet only through events and contracts.
- Order (DEC-236): the teacher's live in-person classes of this hall that start inside the window are found by (hall, the teacher as owner, the window); then ONE choice for all of them — `MoveOnline` (`MoveSlotOnline.HandleMany`, on the teacher's link) or the ordinary `CancelSlot` of each; then `CancelHallRental` (→ `HallRentalCancelled`, the lease ends). None found → the request is cancelled alone.
- Checked before the first class is touched: who may do it (the requester must be the teacher; a stranger changes nothing), the link, and the owner's weekly online quota for ALL the classes' weeks together (`platform.quota_exceeded.online_classes`) — so a refusal leaves everything as it was. The studio cancelling cannot move a teacher's class online (`hall_rental.landlord_cannot_move_online`); it can cancel them.
- Idempotent: a class already cancelled or moved is no longer found / is skipped; a request already cancelled is a no-op; a repeat after a partial run finishes the rest.
- `Preview` returns what the teacher is shown first (DEC-237): the classes the choice reaches and whether the window is free to cancel (the request's `FreeCancelHours` snapshot, B-4) or the price stays.
- Not here: telling the booked that the class moved online (a follow-up task — nothing consumes `ScheduleUpdated` for people today), and the host's `ActionItem` for a rental request (no handler creates one yet, so there is none to close).

## Scheduling

### GetLeaderClasses
- Owning Context: Scheduling (#7463, DEC-269, D25-K2) — the classes a person leads or owns across EVERY organiser in `[From, To)`: «особисто», in the spaces they host (`OwnSpaceIds`, passed by the caller) and in foreign studios. The platform twin of the tenant read `GetInWindow`, keyed by the leader's `ActorId`.
- Only the leader's own: a class is theirs when its `SlotOwner` is them or one of their linked roster entries leads it. A leader with no account (an instructor) has no `ActorId` and is never reached: an instructor has no overview (DEC-254). Drafts, cancelled classes and classes waiting for a new time are left out; a class owned AND led is one.
- Cut to what the leader may read: `LeaderClassDto` carries the date, the title, where (`Personal` / `OwnSpace` / `Studio`) and whom the class pays (`SlotOwner`: `Leader` / `OwnSpace` / `Studio`). `Capacity` is set only for the leader's own class or one in a space they host; a foreign studio contributes the fact «я там вів» and nothing else — no places, price, hall, description or roster.

### GetHallOccupancy
- Owning Context: Scheduling (#7339, DEC-228 item 3, D18-H3) — a hall for 1–14 local days, hour by hour: `Free` / `OwnSchedule` / `Rented` / `NotOffered`, and the free hours of each day.
- `OwnSchedule`: a non-cancelled class owned by the STUDIO in the hall. `Rented`: a class owned by a person in the hall, or a live (not ended) leased grant of THIS hall whose window covers the hour; a grant for no particular hall is a standing permission and is not an occupation. The studio's own class wins over a rented window in the same hour — unless the hall's terms say the own schedule does not win (`RentalTerms.OwnScheduleWins` off, DEC-380): then a CONFIRMED rental closes its window to the studio's own classes (`schedule.window_rented`).
- `NotOffered`: the hour has begun (`NowUtc` is a parameter, never read inside), or it is outside `OfferedHours` — the per-weekday spans the caller reads from Leasing's `RentalTerms.Hours` (DEC-362 B-2) and passes as data, because Scheduling does not know Leasing. `null` offers every hour. Neither `NotOffered` nor busy hours count as free.
- Read on the hall's own clock (`TimeZoneId`); a day of a clock change has 23 or 25 hours. Two reads for the whole range (the hall's slots, its grants) bucketed in memory: a week of five halls is ten reads.
- Tenant scope: the hall must be the tenant's own; another studio's hall and an unknown one are the same `schedule.hall_not_found`. Error Codes: `schedule.hall_not_found`, `schedule.occupancy_days_invalid`.
- Limit: a long standing lease of one hall (a month of per-class rent) shows the hall as `Rented` for its whole window — DEC-228 names the grants as the source and the projection carries no «rental window» marker. Open for the owner.

### Commands
- CreateClassType
- CreateSchedule
- CreateScheduleSlot
- CreateScheduleSlotDraft
- AssignInstructorToSlot
- UpdateScheduleSlot
- CancelClass
- OpenBookingForSlot
- SetSessionIncludeInPublicFeed — TRC-ICAL-FEED-001 (#4403). Toggles whether a slot appears in the
  practitioner's/studio's public iCal feed; default true.
- UpdateAvailabilityBlocks(practitionerId, windowStart, windowEnd, blocks) — TRC-TBD-SCHEDULING-AVAILABILITY
  (#4479/#4486). Window-replace write into PractitionerAvailability (IPlatformOwned, cross-studio — not
  ITenantOwned; see the aggregate's own remarks): every existing range fully inside
  `[windowStart, windowEnd)` is superseded by `blocks` in one unit, idempotent under redelivery. Production
  caller: `PractitionerCalendarPullSyncJob.RunAsync` (Web/Practitioner, #4401), which maps each pull-synced
  Google Calendar busy block to an `AvailabilityBlockInput` for the same window immediately after
  persisting that run's `PractitionerCalendarBusyBlock` set; a failure here does not abort the sync run for
  other targets. `ClaimSlotHandler` and `UpdateScheduleSlotHandler` (instructor reassignment) both read the
  resulting aggregate via `PractitionerAvailabilityGuard` (#4480) to hard-block assigning a practitioner
  into one of their own Unavailable ranges.

### Queries
- GetSchedule
- GetScheduleByDateRange
- GetSlotAvailability
- GetInstructorSchedule
- GetPublishedSessionsForFeed(actorScope, from, to) — TRC-ICAL-FEED-001 (#4403). Explicit cross-module
  contract to Integrations/Web: BookingOpen slots with IncludeInPublicFeed=true across a caller-resolved
  tenant scope, windowed `[now-7d, now+90d]`, truncated to the newest 500 with a logged warning.

### Typical errors
- `schedule.slot_conflict`
- `schedule.instructor_unavailable`
- `schedule.slot_not_found`
- `schedule.practitioner_calendar_unavailable` — PractitionerAvailabilityGuard (#4480), raised by
  ClaimSlotHandler/UpdateScheduleSlotHandler when the target window overlaps one of the practitioner's own
  Unavailable ranges.

---

## Booking

### Commands
- RequestBooking
- ConfirmBooking
- CancelBooking
- CreateWalkInBooking (#7328 — «Прийшла без запису»: a confirmed booking made by the conductor for a person who came without one, on a class that may be under way. Skips only the "class already started" guard of `CreateBooking`; keeps suspension, the instructor rule, slot-open, capacity and duplicates. Never a trial; the email/phone-confirmation gates and the public-intake switch are self-service concerns and do not apply. Orchestrated in Web with the presence mark and the optional cash — `WalkInAdmissionClient` — not by one module calling another.)
- CancelWalkInBooking (#7328 — the compensation for the above when the presence mark is refused: window-free, only for a booking of `Source = WalkIn` confirmed within the last 5 minutes, otherwise `booking.walk_in_rollback_not_allowed`)
- JoinWaitlist
- LeaveWaitlist
- PromoteFromWaitlist
- AcceptWaitlistPromotion
- DeclineWaitlistPromotion

### Queries
- GetBookingById
- GetClientBookings
- GetSlotBookings
- GetClientWaitlistEntry
- GetWaitlistPosition
- GetWaitlistBySlot

### Typical errors
- `booking.class_is_full`
- `booking.membership_invalid`
- `booking.cancellation_window_expired`
- `tenant.suspended`

---

## Attendance

### CountPresentStudentsBySlots / ListPresentStudentsBySlots
- Owning Context: Attendance (#7462 DEC-268, #7463 DEC-269) — for these slots of ONE tenant (`null`: the classes with no studio, DEC-364), the Students marked Present at a SEALED occurrence: counts per slot, or one `StudentVisitRef` per student per slot. A slot with no sealed occurrence is absent from the counts — «замало даних» is told from «нікого не було» (a zero). The overview of a space reads the counts; the overview of a teacher reads the students only for the classes that are the teacher's own.

### Commands
- SealActOccurrence
- RecordNoShow
- RemoveAttendance
- MarkAllPresent(TenantId, OccurrenceId, RecordedBy) — #7327 (D14-T5, «Усі прийшли»): marks every **student** part of one occurrence that is still Pending as Present, in one transaction, and returns how many it marked. Raises the same `ParticipantMarkedPresent` per part as the one-at-a-time path, so the trust-edge and mastery handlers need no change. Leaves untouched a part already Present and one already NotFulfilled (a ruled no-show, a dispute, a timeout) — it never overrules an absence somebody decided — and the host's and teacher's parts (not an attendance list; DEC-147 forbids a conducting teacher to rule on the host's part). A part keeps the commit kind it was laid with. Idempotent: zero is an answer, not an error. Allowed while the occurrence is Open or Closing (the roster is reconciled when the class is over, #3087); refused Sealed (`act.occurrence_already_sealed`) and Abandoned (`act.occurrence_abandoned`); only the conductor (`act.not_conductor`); `act.occurrence_not_found` for an occurrence outside the caller's tenant.
- RemoveWalkInAfterSeal(TenantId?, OccurrenceId, Subject, RemovedBy, ActingAsStudioOwner), AddWalkInAfterSeal(TenantId?, OccurrenceId, Student, AddedBy, ActingAsStudioOwner), CorrectPresenceAfterSeal(TenantId?, OccurrenceId, Subject, Present, By, ActingAsStudioOwner) — #9161 (DEC-390, INV-ACT-015): correct the roster of a sealed class inside 48 hours of its end. Only the conductor or the studio owner (the web client answers the owner through `ITenantHostResolver`); a null tenant is a class with no studio. They return the trust eligibilities a flip to Present raised (the client composes them into the ledger), draw a visit through `ISealedVisitConsumptionPort`, and tell the person only because the class is already closed. Refusals: `act.occurrence_not_sealed`, `act.correction_window_closed`, `act.correction_person_answered`, `act.walk_in_with_own_payment_not_removable`, `act.correction_only_for_students`.

### Queries
- GetAttendanceByClass
- GetAttendanceByClient
- GetAttendanceByBooking

### Typical errors
- `attendance.invalid_state_transition` (the opposite outcome of an already-marked record; marking the same outcome again is an idempotent no-op, not an error)

---

## Memberships

### Commands
- CreateMembership
- ActivateMembership
- FreezeMembership
- UnfreezeMembership
- ConsumeVisit
- ExpireMembership
- CancelMembership

### Queries
- GetMembershipById
- GetClientMemberships
- GetActiveMembershipForClient
- GetMembershipUsage

### Typical errors
- `membership.expired`
- `membership.frozen`
- `membership.visits_exhausted`

---

## Payments

### GetTenantReceivedInWindow / GetPayeeReceivedInWindow
- Owning Context: Payments (#7462 DEC-268 D25-O4, #7463 DEC-269 D25-T3) — «надійшло» in `[From, To)`, summed in SQL: `Charge` or `Cash` rows `Completed` / `Accepted`, counted at the moment they settled (`CompletedAt` / `AcceptedAt`). A comp, write-off, credit and refund row moves no money; a payment refunded later is no longer in these statuses and leaves the period it was received in.
- By tenant: orders whose payee is the studio itself (a teacher's own order in that studio's books is not the studio's income). By payee: orders whose payee is the person, in any studio's books — a teacher's overview never shows a studio's income.

### Commands
- CreatePayment
- MarkPaymentPending
- MarkPaymentSucceeded
- MarkPaymentFailed
- MarkPaymentRefunded
- ReconcilePaymentStatus
- ValidatePaymentWebhook
- AcceptPaymentCommand — host confirms offline receipt; transitions Pending → Accepted; requires Method (cash/pos/online)
- RefundPaymentCommand — host initiates refund from Succeeded or Accepted; requires mandatory Reason
- RemindToPayCommand(TenantId, SubjectRef, RequestedBy) — #7329 (A7); the host's manual «Нагадати» for ONE unpaid order, found by its subject reference in the host's own tenant (the tenant comes from the session, never from a request field). Calls `Order.RequestReminder` with the order's settlement rows and saves; **sends nothing and moves no money** — it records `LastReminderRequestedAt` and raises `PaymentReminderRequested` (the Notifications handler, Web, turns that into the message to the payer — slice 2). Refused with `payment.order_not_found`, `payment.order_already_settled` (paid, or nothing owed), `payment.order_voided`, `payment.order_lapsed`, `payment.order_refunded`, `payment.order_attempt_expired` (every online attempt expired and none is live), `payment.reminder_too_soon` (one per order per `Order.ReminderInterval`, 24 h) and `payment.reminder_requester_required`
- RecordOfflinePaymentCommand — host records an offline payment in one step (creates + accepts); used when cash/POS receipt has already been collected
- ConnectPaymentProviderCommand(TenantId, PaymentProvider, PlaintextCredential, PayoutDestination?, ConnectedByUserId) — per-tenant "bring your own credential" (#2141/#2345); creates or reconnects a PaymentProviderConnection; encrypts the credential via ICredentialEncryptionService before it ever reaches the domain
- ExpireStalePaymentsCommand(Now, Ttl, BatchSize) — #3417; expires every payment still Pending past the TTL (INV-PAY-016). **Platform-wide, not tenant-scoped** — no tenant is in context when the sweep's timer fires, and a stranded row blocks its tenant whether or not anyone from it is logged in; each row is expired against its own state only. Driven by `PaymentExpiryWorker` (TTL 24h, sweep every 15min), never by a user action **#12366:** a LiqPay charge is asked about first (`action=status`, 25 per run): a confirmed success takes the callback's own path instead of expiring; no usable answer holds the row for up to 48 h past the TTL, then it expires with an Error line.
- LapseFailedPaymentsCommand(Now, Grace, BatchSize) — #3832 / owner ruling on #3845; the refusal sibling of the sweep above. A REFUSED attempt (`Failed`) can never be reached by the expiry sweep — `Payment.Expire` requires `Pending` — so before this the seat a declined card was holding stayed held forever. Raises `PaymentAbandonmentLapsed` once the grace window since `FailedAt` has run out, leaving the row `Failed` (the host keeps seeing "declined"). Platform-wide for the same reason, and driven by the same `PaymentExpiryWorker` on the same tick (grace 30min) **#12366:** a LiqPay refusal is asked about the same way before it lapses (unanswered: up to 24 h past the grace). **#12363:** a monobank refusal nothing answers for is held for the same 24 h, then lapsed with an error log naming the invoice; a row that throws is logged and skipped, and the rows behind it still lapse.
- ReconcileMonobankInvoicesCommand(Now, Grace, BatchSize) — #5053; asks monobank what actually happened to a Pending invoice nobody told us about, via the READ-ONLY `GET /api/merchant/invoice/status`. Covers the two outcomes that produce **no callback at all**: an `expired` invoice, which the Acquiring doc says the webhook never delivers («окрім статусу expired»), and a callback swallowed after monobank's three delivery attempts. Both previously waited out `PaymentExpiryWorker`'s LOCAL 24h clock — 23 hours after `validity = 3600` had already killed the invoice at the provider, holding INV-PAY-012's credential block shut throughout, and in the lost-callback case presuming abandonment for a payment that had SUCCEEDED. The provider's answer runs through the same status whitelist the webhook uses (`MonobankInvoiceStatus`), so the two paths cannot drift; an inconclusive query settles nothing and is simply asked again. **`expired` maps to `Payment.Expire`, not to `MarkFailedByMonobank`** (owner ruling on #5053): nobody's card was refused, so an expiry is not a decline. The dead branch grouped it with `failure`/`reversed`, which was invisible precisely because it was unreachable — making it reachable under that mapping would have counted every abandoned monobank checkout as a payment decline and shown the host a `FailureCode` for a card that was never presented. The seat and the membership are released either way (both events have consumers), so what the mapping decides is what the studio is TOLD. Platform-wide for the same reason as the two sweeps above, and driven by its own `MonobankInvoiceReconciliationWorker` (grace 70min — just past the invoice's own validity — sweep every 15min) rather than by `PaymentExpiryWorker`, whose sweeps are all local-clock and must stay cheap. The same worker replays queued callbacks: those whose payee credential did not resolve (#5887) and, since **#12385**, those that lost the concurrency race on every save or could not record a second payment over a manual accept
- InitiatePosChargeCommand(TenantId, ActingParty, ClientId, OrderId, AmountKopecks, Description, Token?, ClientDisplayName?, Provider) — #2872, made rail-neutral in #6407: opens an in-person terminal attempt (Pending) for any `!IsOnline()` provider whose connection of the acting party is Connected (D52-X49, #11727: the terminal is the payee's, and an acting party that is not the order's payee is refused `payment.actor_not_payee`, INV-PAY-040), and records its operation handle — PrivatBank's token.php JWT (required), or for the monobank terminal the PaymentId, which FlowOS mints. Follows the #5582 attempt pattern the online rails use: only a LIVE (Pending) attempt under the subject ref refuses (`payment.order_already_recorded`); a settled order or an over-charge refuses through `Order.EnsureChargeable`; a retry after Failed/Expired is a new row under `…:retry:<n>`, numbered from the recorded attempts so two concurrent retries collide on `uq_payments_tenant_order_id` rather than opening two live charges. Before #6407 ANY prior row refused, so a declined card left the order unpayable at the desk. Not registered in DI until its Web caller exists (#2873/#6359)
- MarkPosChargeCompletedCommand(TenantId, PaymentId, BankReference) / MarkPosChargeFailedCommand(TenantId, PaymentId, FailureCode) — the bank's answer settles or fails the attempt (idempotent at the aggregate); a confirmation stamps `LastVerifiedAt` on the order payee's connection (D52-X49) for the payment's OWN provider (#6407), not PrivatBank's by assumption
- ReconcileTerminalChargesCommand(Now, Grace, NotFoundExpiry, RecentHorizon, MaxAge, BatchSize = 15) → (Settled, Expired) — #6409; **platform-wide**, like ExpireStalePaymentsCommand. For every Pending monobank Tap-to-Phone charge older than `Grace` (oldest first, bounded by `MaxAge`, in two batches split at `RecentHorizon` so rows that never resolve cannot crowd out a fresh lost callback), it asks monobank's status read through ConfirmTerminalChargeHandler with the token of that row's order payee (INV-PAY-023). A 404 that persists past `NotFoundExpiry` expires the attempt as never started (INV-PAY-016 note). A window that is inverted is refused when the command is constructed. The command is driven by `TerminalChargeReconciliationWorker`, which runs every minute with a grace of 2 minutes, a 404 expiry of 30 minutes, a recent horizon of 1h and a MaxAge of 24h30m, and never by a user action.
- StartMonobankTerminalChargeCommand(TenantId, ActingParty, ClientId, OrderId, AmountKopecks, Description, CallbackUrlBase, ReturnUrlBase?, ClientDisplayName?) → (PaymentId, DeeplinkUrl) — #6407; refuses before writing anything when the platform has no monobank integrator id (`payment.terminal_integrator_not_configured`, DEC-151), refuses an acting party that is not the order's payee before the bank is asked anything (`payment.actor_not_payee`), decodes the terminal id from the acting party's `MonobankTerminalCredential` (D52-X49), opens the attempt through InitiatePosCharge, and returns the `https://terminal.mono.bank/payment/start?…` universal link (`IMonobankTerminalDeeplinkBuilder`). Callback = `{CallbackUrlBase}/{tenantId}/{paymentId}` for both success and fail — the body is only a trigger (INV-PAY-023, #6408). Not registered in DI until the desk charge UI exists
- StartMonobankTerminalRefundCommand(TenantId, ActingParty, OriginalPaymentId, AmountKopecks?, Reason, CallbackUrlBase, ReturnUrlBase?) → (RefundAttemptId, DeeplinkUrl) — #6425, the T2P refund's own version of the command above rather than a widened `SettleRefundCommand`/`IRefundProviderRegistry` path (which model a synchronous server-to-server call this desk-handoff rail does not have). Runs on the order payee's terminal (D52-X49). Refuses before writing anything: no integrator id, an acting party that is not the payee (`payment.actor_not_payee`), original row not `Provider: MonobankTerminal` or not `RefundOwed`, a pending refund already in flight (`uq_payments_pending_refund`), an amount over the ledger's remaining (DEC-069-A ruling #1, `RefundLedger`), or — the one refusal specific to this command — the original charge's `rrn` not yet filled in by monobank's statement (`payment.terminal_refund_rrn_unavailable`, INV-PAY-024). Builds the `paymentType=refund&rrn=…` deeplink keyed on the ATTEMPT's own external id (never the original charge's — they are separate T2P operations). Not registered in DI until its desk entry point exists (#6530, same "backend first" shape as the charge command above)
- ConfirmMonobankTerminalRefundCommand(TenantId, RefundAttemptId) → TerminalRefundOutcome — #6425, the refund's settle-by-status sibling of ConfirmTerminalChargeCommand (INV-PAY-024). Asks monobank about the attempt's OWN external id; on `success` calls `MarkRefundConfirmed` and, only once the ledger recomputed with this attempt shows nothing left owed, `MarkRefunded` on the original row (DEC-069-A ruling #1 — no `PartiallyRefunded` status); on a decline `MarkRefundRejected`, leaving the original untouched. A `success` for another amount settles nothing (#12390); a positive figure in UAH is kept on the attempt (`RecordReportedRefundAmount`, #12415, D52-X72), and the host's «Повернення пройшло» records that figure, keeping the asked one beside it. Registered — its caller is `ReconcileTerminalRefundsHandler`, independent of any UI
- ReconcileTerminalRefundsCommand(Now, Grace, NotFoundExpiry, RecentHorizon, MaxAge, BatchSize = 15, UnconfirmedAfter?) → (Settled, Failed) — #6425, the Refund-kind sibling of `ReconcileTerminalChargesCommand` below, asking through `ConfirmMonobankTerminalRefundHandler` instead. An attempt monobank has never seen is closed as rejected past `NotFoundExpiry`, leaving the original charge `RefundOwed` for a fresh attempt (#10905; the expiry sweep does not touch refund attempts). With `UnconfirmedAfter` set, an attempt that old with no settling answer, a status read that throws included, is flagged unconfirmed and no longer asked about (#12401, #12415). The exception (D52-X73 п. 2): an attempt the bank reported successful with no positive sum in UAH (`RefundSuccessWithoutAmount`) is still asked about after the flag, until the bank names the sum (one kept from an earlier read counts, even if a later answer names none); it is never closed as never opened, and the host cannot record it as made until a sum is known; `ReconcileStuckRefundsCommand` does the same on the online rails. Driven by `TerminalRefundReconciliationWorker`, same windows as `TerminalChargeReconciliationWorker`, never by a user action
- RotatePaymentProviderCredentialCommand(TenantId, PaymentProvider, NewPlaintextCredential) — replaces the encrypted credential on an existing connection, bumps CredentialVersion; blocked while any Pending payment exists on that connection's own rail — counted by the order's `Payee` since #4544, not by tenant (INV-PAY-012; Expired rows no longer count — INV-PAY-016)
- UpdatePayoutDestinationCommand(TenantId, PaymentProvider, PayoutDestination) — updates the masked payout descriptor on an existing connection
- DisconnectPaymentProviderCommand(TenantId, PaymentProvider, ReasonCode?) — idempotent; no-op on an already-Disconnected connection (INV-PAY-014); blocked while any Pending payment exists on that connection's own rail — counted by the order's `Payee` since #4544, not by tenant (INV-PAY-012; Expired rows no longer count — INV-PAY-016)

`IPaymentProviderCredentialResolver.ResolveAsync(TenantId, PaymentProvider, ct)` (#2346) — application port, not a CQRS message. Resolves the plaintext credential `GenerateLiqPayCheckoutHandler`/`ProcessLiqPayCallbackHandler`/`CreateMonobankInvoiceHandler` use per call: the tenant's own connection when Connected, the platform-wide `Monobank:Token`/`LiqPay:PrivateKey` config value only when no connection row exists at all (dev/demo, not a real-studio revenue path per ADR-0009), and throws `payment.provider_not_connected` if the tenant explicitly disconnected rather than silently falling back. `MonobankSignatureService`/`MonobankPublicKeyCache` (webhook ECDSA verification against monobank's own public key) stay platform-wide — that key is monobank's, not per-merchant.

### Queries
- GetPaymentById
- GetPaymentByReference
- GetPaymentHistoryByClient
- GetPlatformBillingPayments
- GetPendingPaymentsForHostQuery — returns all Pending payments for a tenant (paginated); used by host payments list UI
- GetPaymentProviderConnectionsQuery(TenantId) → PaymentProviderConnectionDto[] — never projects CredentialRef/plaintext (INV-PAY-010)

### Queries / Commands — StoredPaymentMethod (target, not yet implemented — #2296, DEC-067)
- HasStoredPaymentMethodsQuery(TenantId, PaymentClientId) → bool — will gate the student «Оплата» settings category once real. **Not implemented in #2272** — a Payments-module read with no caller was found to be dead code by review and removed; #2272 gates the settings category on its own local `false` constant instead (`Student/SettingsPage.razor`). Implement this query only alongside a real caller (#2296), not standalone.
- GetStoredPaymentMethodsByClientQuery(TenantId, PaymentClientId) → StoredPaymentMethodDto[] — excludes ProviderToken by design (INV-PAY-006).
- SaveStoredPaymentMethodCommand — persists a provider-tokenized card reference after webhook signature validation; dedupes by TenantId + Provider + ProviderToken
- RevokeStoredPaymentMethodCommand — student revokes a saved method; idempotent on repeat

### Typical errors
- `payment.already_processed`
- `payment.invalid_signature`
- `payment.invalid_transition`
- `payment.not_found`
- `payment.order_already_recorded`
- `payment.refund_requires_completed`
- `payment_method.not_found` (target — #2296)
- `payment_method.token_required` (target — #2296)
- `payment.provider_already_connected`
- `payment.provider_not_connected`
- `payment.credential_required`
- `payment.payout_destination_invalid`

---

## Conversations

Reading is **by participant**: every query takes the party the caller acts as and returns nothing for a conversation that party is not in (ADR-0025, INV-PRIV-003). A person acts only as themselves; a space is acted for by its owner or an administrator (`ISpaceAuthority`, DEC-257), checked before anything is looked up.

Commands:
- SendMessage — optionally with a `MessageContext` (a kind and an id, e.g. a class — #7865, D24-C1) that is stored and returned by `GetMessages` and the export but never resolved here; a person writes as themselves, or writes for a space; the basis is decided by `WriteBasisPolicy` from the two kernel contracts (`IPlatformWriteBasis`, `ITenantWriteBasis`) and asked on every send; a refused send stores nothing; two first sends of one pair race into one conversation
- MarkConversationRead — advances the read mark of a party (one mark per space)
- SetConversationBlock (#14135, DEC-460) — a party stops the other side's messages in the conversation, or lets them in again; the list shows the row as blocked with no unread count, and only to the side that blocked
- ReportConversation (#14135, DEC-460) — a party complains to «Підтримка FlowOS» about a message of the other side, or about that side itself: the words go into the party's support thread and a `MessageReport` is stored with them in one save; `SupportInbox` and `SupportThread` then show the reason, whom it is about and the one message named, never the conversation
- ErasePerson (#7845) — a deleted account: the texts of the messages written on the person's own behalf are removed and every thread they were in becomes read-only; idempotent, driven by the outbox (`PrivacyRequestCompleted`, `AccountDeletion`)

User templates (#7450, DEC-363) — each asks `PartyAccess` FIRST (a person only as themselves, a space only by its owner and administrators):
- CreateUserTemplate(Author, Owner, Title, Body) → the id; refused over 50 per owner (`conversations.template_limit_reached`) or for a title the owner already has (`conversations.template_title_taken`, also when a second request took it first), and for a bad title or body with the keys of the aggregate.
- UpdateUserTemplate(Author, Owner, Id, Title, Body) — by owner: another owner's template is `conversations.template_not_found`.
- DeleteUserTemplate(Author, Owner, Id) — the same.
- ErasePerson also deletes the templates the person owned.

Web compositions (not module commands — Conversations does not know classes, bookings or CRM):
- SendToBooked (#7451, D24-C4/K3/K7, «Написати записаним») — `ISendToBookedClient.PreviewAsync` / `SendAsync(actor, tenant, slot, text)`. The recipients are the **confirmed** bookings of one class of the space (Booking) whose CRM client has an account (CRM); each gets an ordinary `SendMessage` **as the space** into their own conversation, in a scope of its own so a person who cannot be written to (`conversations.no_basis`, `conversations.participant_deleted`) is reported and does not stop the rest; a client without an account is only counted and receives nothing (there is no spare channel). Only the owner or an administrator of the space, or the **leader of that very class** (DEC-416), may ask, for a class of that space — anyone else and a class that is not the space's are the same `NotFound`, so the names (`Recipients`) go to nobody else (INV-PRIV-003). An empty or too-long text is refused once, before anyone is written to; more than 500 recipients is `conversations.too_many_recipients`. The leader writes as the space through one narrow grant — `PartyAccess.EnsureMaySendAsAsync` with `IClassBroadcastAuthority` (leader of that class, recipient confirmed-booked on it, the class named by the message context) — and is recorded as the message's author; it opens no other conversation of the space, and replies go to the space's inbox. Not idempotent: a second call writes a second message — the sheet must guard against a double press.

Queries:
- ListConversations — the conversations a party is in, with the counterpart, the last activity, the unread count (computed from the read mark) and whether the thread is read-only
- ListUserTemplates(Reader, Owner) (#7450) — the owner's templates by title, each with the substitution keys its body carries; a space's are read by its owner and administrators only
- GetMessages — a page of messages, newest first; each carries its author and on behalf of whom it was written
- ExportConversations (#7845) — what «Забрати копію даних» takes: the person's conversations, **their own** messages and **their own** templates (DEC-363, owner 2026-10-17 — a space's templates are the space's and are not read) (never the counterpart's); read directly by the export assembler, like the trust history

## Notifications

### Commands
- RequestNotification
- MarkNotificationSent
- MarkNotificationFailed
- MarkNotificationUndeliverable — no address on the channel; terminal (INV-NTF-003)
- DispatchByUrgency, SetNotificationPreference, SetPlatformNotificationPreference, SetQuietHours, SetQuietHoursExceptions, SetDigestCadence, SetCountdownPreference, SetTenantNotificationDefaults, SetTenantDefaultQuietHours, SubscribePush
- CreateActionItem, ResolveActionItems, DismissActionItem, ExpireDueActionItems
- MarkNotificationsRead (all variants by recipient or by ids), HideBanner
- ErasePersonNotifications, ScrubClientSubjectNotifications, PurgeExpiredNotifications, MoveNotificationRecordsOnMerge, MoveNotificationRecordsOnClientsMerged, DropNotificationPreferencesOnMerge
- HideNotificationByRecipient(NotificationId, RecipientRefs, HiddenAt) — #7336 (D15-W6), «Сховати»: sets `HiddenAtUtc` on the recipient's own row (and marks it read), idempotent (a second call hides nothing and answers false), recipient-scoped (an id that is not the person's touches nothing); the record is never deleted or altered otherwise

### Queries
- GetNotificationsByRecipient — excludes hidden rows
- GetPendingNotifications, GetUnreadNotificationCount (and by recipient), GetUnreadNotificationRefsByRecipient, GetNotificationPreferences, GetCountdownPreference
- GetOpenActions, GetClosedActions
- ListFailedNotificationsForOperator — the operator's failed-notifications reader (there is no `GetFailedNotifications`)

### Typical errors
- `notification.channel_not_configured` — the recipient or the studio does not allow the channel (INV-NTF-002)
- `notification.duplicate_request`, `notification.invalid_recipient_ref`, `notification.studio_less_requires_actor_recipient`
- `notification.delivery_failed`
- (`notification.template_not_found` was documented here and is thrown nowhere; removed, AUD-NOTI-009)

---

## Commerce

### Commands
- AddProductToCart
- RemoveProductFromCart
- CreateOrder
- MarkOrderPaid
- CancelOrder
- FulfillOrder
- IssueGiftCertificate
- RedeemGiftCertificate
- ExpireGiftCertificate

### Queries
- GetCatalog
- GetProductById
- GetOrderById
- GetClientOrders
- GetGiftCertificateByCode

### Typical errors
- `commerce.product_not_found`
- `commerce.inventory_unavailable`
- `order.invalid_transition`
- `gift_certificate.expired`
- `gift_certificate.already_redeemed`

---

## Gamification

### Commands
- EvaluateGamificationRules
- UnlockAchievement
- GrantReward
- UpdateChallengeProgress
- CompleteChallenge
- CreateRewardRule (#7397 — the owner, resolved from who is acting, never from a request field)
- UpdateRewardRule (threshold, value, badge; the trigger and the kind are the rule's identity)
- DeactivateRewardRule
- AwardForLearningPlan (the owner's rules decide; a stored rule's award is keyed `<fact>@<ruleId>`)
- ReverseLearningPlanAwards (points reversed; a granted reward — a rule's badge included — is not taken back)
- ReconcileAttendedVisits (#7398 — a sealed class's present set; FirstAttendance / TenAttendances, «N attendances» and, #7335, «streak of N weeks» rules)

### Queries
- GetClientAchievements
- GetClientRewards
- GetClientChallengeProgress
- GetOwnerRewardRules (an owner reads their own rules only)
- GetAchievementsOverview (#7335, DEC-403 — one person's streak, last 12 weeks, badges earned and not earned; only the subjects that are them)

### Typical errors
- `gamification.achievement_already_unlocked`
- `gamification.reward_already_granted`
- `gamification.challenge_not_found`
- `gamification.rule_not_found` (also for another owner's rule)
- `gamification.rule_owner_required`, `gamification.rule_trigger_not_allowed`, `gamification.rule_trigger_not_available`
- `gamification.rule_reward_kind_not_allowed_for_owner`, `gamification.rule_threshold_invalid`, `gamification.rule_value_invalid`
- `gamification.rule_badge_required`, `gamification.rule_badge_not_allowed`, `gamification.rule_not_active`
- `gamification.badge_name_invalid`, `gamification.badge_icon_invalid` (a key outside the fixed set of twelve), `gamification.badge_description_too_long`
- `gamification.rule_subject_owner_mismatch`, `gamification.rule_limit_reached` (the 21st active rule of an owner)
- `gamification.visit_owner_required`, `gamification.visit_occurrence_required` (#7398 — an attended visit names the class and its owner)

---

## Integrations

### Commands
- ConfigureIntegration
- ConnectExternalProvider
- DisconnectExternalProvider
- DisableTenantIntegration
- EnableIntegrationWebhook
- DisableIntegrationWebhook
- RefreshExternalToken
- ProcessIntegrationWebhook
- ProcessIncomingIntegrationPayload
- SyncIntegrationData
- IssueFeedToken / RegenerateFeedToken / DisableFeedToken (practitioner and studio scoped — domain shipped #4404; the Application-layer wiring shipped #4406 as `Enable/Regenerate/DisableTenantFeedTokenHandler` in `FlowOS.Modules.Integrations.Application.Feeds` — "Enable" rather than "Issue" because the handler decides Issue-vs-Reactivate internally, matching `TenantFeedToken`'s own split. The practitioner-scoped twin lives in the Practitioner module, see that section below.)

### Queries
- GetIntegrationConfig
- GetTenantIntegrations
- GetTenantIntegrationAdminStatus
- GetIntegrationStatus
- GetIntegrationAuditLog
- GetIntegrationSyncHistory
- GetFeedTokenForActor (owner-facing: current status + raw value while active — domain shipped #4404, wired #4406 as `GetTenantFeedTokenForActorHandler`)
- ResolveActorByFeedToken (unauthenticated feed-fetch path: raw token value in, owning actor out or not-found — #4404; still not required until the Web `.ics` endpoint (#4405) needs it)

### Typical errors
- `integration.configuration_invalid`
- `integration.provider_capability_mismatch`
- `integration.account_not_connected`
- `integration.oauth_state_invalid`
- `integration.oauth_state_expired`
- `feed_token.value_not_url_safe_base64`
- `feed_token.value_too_short`
- `feed_token.not_found`
- `practitioner_feed_token.already_active`, `practitioner_feed_token.cannot_rotate_disabled`
- `tenant_feed_token.already_active`, `tenant_feed_token.cannot_rotate_disabled`
- `integration.provider_auth_failed`
- `integration.configuration_not_found`
- `integration.route_invalid`
- `integration.signature_invalid`
- `integration.webhook_already_processed`
- `integration.credential_exposure_forbidden`
- `tenant.context_required`
- `tenant.isolation_violation`
- `integration.payload_unsupported`

---

## Integration Management Contract Baseline

Trace IDs: TRC-INT-001, TRC-INT-002, TRC-INT-003, TRC-INT-004

### ConnectExternalProvider
- Owning Context: Integrations
- Aggregate Root: ExternalAccount
- Purpose: connect a tenant-scoped provider capability and store encrypted credential references.
- Input Contract: TenantId, Provider, Capability, OAuthStateValue, ExternalAccountReference, AccessToken, optional RefreshToken, optional AccessTokenExpiresAt, ConnectedByUserId, OccurredAtUtc.
- Preconditions: tenant scope is present; provider/capability pair is allowed by registry; OAuth state exists and is not expired; caller has tenant integration management permission.
- Idempotency Rule: one active ExternalAccount per TenantId + Provider + Capability; duplicate active connection must not expose or duplicate credentials.
- State Transition: ExternalAccount disconnected/missing -> connected; credential version starts at 1.
- Events Produced: ExternalProviderConnected, ExternalCredentialStored.
- Error Codes: `integration.provider_capability_mismatch`, `integration.oauth_state_invalid`, `integration.oauth_state_expired`, `tenant.context_required`.
- Side Effects / Integrations: encrypted credential storage; audit entry with scopes/metadata only, never token values.
- Observability: correlate OAuth callback, actor, tenant, provider, and capability.

### DisconnectExternalProvider
- Owning Context: Integrations
- Aggregate Root: ExternalAccount
- Purpose: disconnect an active tenant provider capability.
- Input Contract: TenantId, Provider, Capability, ReasonCode, OccurredAtUtc.
- Preconditions: tenant scope is present; caller has tenant integration management permission; matching account belongs to tenant.
- Idempotency Rule: repeated disconnect for an inactive/missing connection is a safe no-op.
- State Transition: ExternalAccount connected -> disconnected.
- Events Produced: ExternalProviderDisconnected.
- Error Codes: `integration.account_not_connected`, `tenant.context_required`, `tenant.isolation_violation`.
- Side Effects / Integrations: stop outbound sync/webhook side effects for that tenant capability.
- Observability: audit tenant, provider, capability, actor/system, reason, and timestamp.

### RefreshExternalToken
- Owning Context: Integrations
- Aggregate Root: ExternalAccount
- Purpose: rotate a provider access credential without exposing token values outside the integration boundary.
- Input Contract: TenantId, Provider, Capability, NewAccessToken, optional NewRefreshToken, optional NewExpiresAt, OccurredAtUtc.
- Preconditions: tenant scope is present; account exists, belongs to tenant, and is connected; credential encryption service is available.
- Idempotency Rule: each successful refresh increments CredentialVersion exactly once.
- State Transition: ExternalAccount credential version N -> N+1.
- Events Produced: ExternalTokenRefreshed, ExternalCredentialRotated, ExternalProviderAuthFailed on provider auth failure.
- Error Codes: `integration.account_not_connected`, `integration.provider_auth_failed`, `tenant.context_required`.
- Side Effects / Integrations: replace encrypted credential references; never log raw tokens.
- Observability: audit credential version and provider result, not credential values.

### ProcessIntegrationWebhook
- Owning Context: Integrations
- Aggregate Root: IntegrationWebhook
- Purpose: authenticate, normalize, deduplicate, and route provider webhook payloads into FlowOS commands/events.
- Input Contract: TenantId, Provider, Capability, RawPayloadReference, SignatureHeaders, IdempotencyKey, ReceivedAtUtc, CorrelationId.
- Preconditions: tenant/provider/capability resolved; provider signature is valid; idempotency key is provider-derived; raw payload retention policy is applied.
- Idempotency Rule: TenantId + Provider + Capability + IdempotencyKey can be processed once; duplicates acknowledge without duplicate side effects.
- State Transition: Webhook received -> processed, failed, or dead-lettered.
- Events Produced: IntegrationWebhookReceived, IntegrationWebhookFailed.
- Error Codes: `integration.signature_invalid`, `integration.webhook_already_processed`, `integration.payload_unsupported`, `tenant.context_required`.
- Side Effects / Integrations: normalized provider facts may trigger owner-module commands/events; provider DTOs stay in Infrastructure.
- Observability: preserve tenant, provider, capability, idempotency key, correlation id, retry/dead-letter state.

### GetTenantIntegrations
- Owning Context: Integrations
- Purpose: list tenant-owned provider configurations and capability state.
- Input Contract: TenantId, optional Provider filter, optional Capability filter.
- Tenant Scope Rule: query must filter by TenantId by default and never return another tenant's integration rows.
- Authorization Rule: caller has tenant integration read permission.
- Read Model Shape: provider, capability, status, enabled flag, last sync timestamp, last error summary, configuration state.
- Error Codes: `tenant.context_required`, `tenant.isolation_violation`, `auth.forbidden`.
- Performance Expectations: bounded tenant-scoped list; no credential fields in projection.

### GetIntegrationStatus
- Owning Context: Integrations
- Purpose: return connectivity, diagnostics, and capability status for one tenant provider capability.
- Input Contract: TenantId, Provider, Capability.
- Tenant Scope Rule: status must be resolved only from matching tenant integration records.
- Authorization Rule: caller has tenant integration read permission.
- Read Model Shape: provider, capability, connection status, last sync timestamp, last error diagnostics, capability enabled flag.
- Error Codes: `tenant.context_required`, `integration.configuration_not_found`, `auth.forbidden`.
- Performance Expectations: single tenant/provider/capability lookup; no credential fields in projection.

## Automation

### Commands
- TriggerWorkflow
- CompleteWorkflow
- FailWorkflow
- RetryWorkflow

### Queries
- GetWorkflowExecutionById
- GetWorkflowExecutions
- GetFailedWorkflowExecutions

### Typical errors
- `automation.workflow_not_found`
- `automation.execution_invalid_state`
- `automation.retry_limit_exceeded`

---

## Analytics

### Commands
- RefreshAnalyticsSnapshot
- RebuildMetricWindow

### Queries
- GetTenantDashboard
- GetBookingMetrics
- GetRevenueMetrics
- GetRetentionMetrics

### Typical errors
- `analytics.metric_not_available`
- `analytics.scope_invalid`

---

## Website / Public Experience

### Commands
- SubmitPublicLead
- StartPublicBookingFlow
- StartPublicOrderFlow

### Queries
- GetPublicSchedule
- GetPublicClassCatalog
- GetPublicPricing
- GetPublicProductCatalog

### Typical errors
- `public.content_not_found`
- `public.booking_unavailable`
- `public.order_unavailable`

---

## Place Characteristics

Trace: `TRC-MASTERY-MAP-001` · `TRC-PRACTITIONER-FIRST-001` · `TRC-DISC-DISCOVERY-001`. Bounded context: Platform; tenant-scoped.

### SetDisciplinesWelcomedCommand

```
SetDisciplinesWelcomedCommand(TenantId, IReadOnlyList<string> DisciplineNames, string Actor)
→ PlaceCharacteristicsDto
```

HTTP: `PUT /admin/place/disciplines` — requires auth; `TenantId` from claims.
Body: `{ "disciplines": ["Hatha Yoga", "Vinyasa"] }`
Errors: `place.discipline_unknown` (400) when any name is not in the taxonomy.

### SetPlaceAmenitiesCommand / GetPlaceAmenitiesQuery (#7664, D48, ADR-0027)

```
SetPlaceAmenitiesCommand(TenantId, IReadOnlyList<PlaceAmenityDto> Amenities, IReadOnlyList<OwnAmenityDto> OwnAmenities, string Actor)
→ PlaceAmenitiesDto
GetPlaceAmenitiesQuery(TenantId) → PlaceAmenitiesDto   (a tenant that never declared any reads as empty)
```

HTTP: `GET /admin/place/amenities`, `PUT /admin/place/amenities` — requires auth; `TenantId` from claims.
Body: `{ "amenities": [{ "key": "power.generator", "hours": 6 }], "own": [{ "text": "Чайна кімната", "group": "comfort" }] }`
Stored on `PlaceCharacteristics` (`amenities`, `own_amenities`, jsonb); the whole set is replaced. A system
amenity is a key of the catalogue (`ICatalogueReader`, kind Amenity) plus the detail its catalogue entry
names (hours, floor, choice, or the shelter's where/minutes/on-alarm); «своє» is a text of up to 30
characters, at most 10, with an optional group. Errors (400): `place.amenity_unknown`,
`place.amenity_duplicate`, `place.amenity_detail_mismatch`, `place.amenity_choice_unknown`,
`place.amenity_hours_invalid`, `place.amenity_floor_invalid`, `place.amenity_shelter_*`,
`place.own_amenity_*`, `place.own_amenities_limit`.

### GetPlaceCharacteristicsQuery

```
GetPlaceCharacteristicsQuery(TenantId)
→ PlaceCharacteristicsDto? (null if not yet set)
```

HTTP: `GET /admin/place/disciplines` — requires auth; `TenantId` from claims.
Returns: `{ "disciplines": ["Hatha Yoga"] }` or `{ "disciplines": [] }`.

### SearchSpacesByDisciplinesQuery

```
SearchSpacesByDisciplinesQuery(IReadOnlyList<string> DisciplineNames)
→ IReadOnlyList<SpaceSearchResultDto>
```

- **Purpose:** find studios (tenants) whose `DisciplinesWelcomed` overlaps with the requested discipline names; used by the Teacher "Find space" feed.
- **Input Contract:** `DisciplineNames` — one or more discipline names from the taxonomy; empty list returns empty result.
- **Output:** `SpaceSearchResultDto(TenantId, TenantName, TenantSlug, DisciplinesWelcomed)` — one entry per matching studio.
- **Tenant Scope Rule:** platform-scoped read (all tenants); no caller tenant filter. Results are read-only discovery data.
- **Error Codes:** none; empty list is a valid result.

---

## Practitioner / Discovery

Trace: `TRC-PRACTITIONER-FIRST-001` · `TRC-DISC-DISCOVERY-001`. Bounded context: Practitioner; platform-scoped read.

### SearchPractitionersQuery

- **Purpose:** full-text practitioner discovery for students and the public; returns only `Active` profiles.
- **Input Contract:** `DisciplineNames: IReadOnlyList<string>?` (comma-separated via HTTP), `ElementCluster: string?` (one of `Wood|Fire|Earth|Metal|Water`), `PageSize: int` (default 20), `PageOffset: int` (default 0).
- **Output:** `IReadOnlyList<PractitionerSearchResultReadModel>` — each item: `ProfileId`, `DisplayName`, `ProfileSlug`, `Disciplines` (`[{Name, Element}]`). No trust/balance fields.
- **Ranking:** discipline name match first; remaining criteria per DEC-035.
- **HTTP:** `GET /practitioners/search?disciplines=Yoga,Pilates&element=Earth&pageSize=20&pageOffset=0` — `404` when no results.
- **HTTP:** `GET /practitioners/by-discipline/{disciplineName}` — delegates to `GetPractitionersByDisciplineQuery`; `404` when no results.
- **Error Codes:** `practitioner.no_results`.

---

## Practitioner / Google Calendar Connection

Trace: `TRC-PRACTITIONER-CALENDAR-001` · `TRC-GOOGLE-CALENDAR-001` · `TRC-INTEGRATIONS-OWNERSHIP-001`. Bounded context: Practitioner; the `PractitionerIntegration` aggregate is **platform-scoped** (`IPlatformOwned`, no `TenantId` — google-calendar-blueprint.md Pattern B).

### Commands
- InitiatePractitionerOAuthCommand — find-or-create by `(PlatformActorId, Provider)`, transitions Disconnected/Connecting → Connecting. The cross-studio single-record invariant lives here: invoked from any studio context, resolves to the same row if one already exists for that actor+provider (backed by `PractitionerIntegrationConfiguration`'s unique index).
- HandlePractitionerOAuthCallbackCommand — validates the caller is trusted (CSRF-state check happens in the Web endpoint, not this handler — see its own remarks), exchanges the OAuth code for tokens via `IGoogleOAuthClient`, encrypts them via `ICredentialEncryptionService`, transitions Connecting → Connected on success / Connecting → Failed on denial or exchange failure.

### Queries
- None yet — `IPractitionerIntegrationRepository.FindAsync` is an internal Application-layer lookup, not an exposed query.

### Ports
- IGoogleOAuthClient (`Practitioner.Application.Ports`) — the code→token exchange adapter boundary (`GoogleOAuthClient`, Infrastructure). Distinct from Integrations module's `IGoogleCalendarAdapter` (#4410), which performs calendar.events CRUD, not OAuth.

### HTTP
- `GET /connect/practitioner-google-calendar/start` — authenticated (any actor with a `platform_actor_id` claim); redirects to Google's consent screen requesting `calendar.events` only (never the full `calendar` scope), `access_type=offline&prompt=consent` so a refresh token is issued even on a re-connect.
- `GET /connect/practitioner-google-calendar/callback` — cookie-based CSRF state check, then the command above.

### Error Codes
- `practitioner_integration.not_found` — callback with no matching Connecting row for the actor.
- `practitioner.google_oauth_exchange_rejected` / `_unreachable` / `_unparseable` — `GoogleOAuthClient`'s own adapter-boundary errors.

---

## Practitioner / Public Calendar Feed

Trace: `TRC-ICAL-FEED-001`. Bounded context: Practitioner; `PractitionerFeedToken` is **platform-scoped**
(`IPlatformOwned`, no `TenantId`) — the feed follows the practitioner across every studio, per
`docs/architecture/domain/integration-ownership-blueprint.md`. Domain shipped #4404 (`Issue`/`Reactivate`/
`Rotate`/`Disable` on the aggregate); the Application-layer wiring below shipped #4406.

### Commands
- EnablePractitionerFeedTokenCommand — first enable (`Issue`) or re-enable after Disable (`Reactivate`); the handler decides which based on whether a disabled row already exists.
- RegeneratePractitionerFeedTokenCommand — `Rotate`; the prior token stops resolving the instant this commits.
- DisablePractitionerFeedTokenCommand — idempotent soft-disable.

### Queries
- GetPractitionerFeedTokenForActorQuery — current status (`IsActive`, `SubscribeToken` while active, `IssuedAt`/`RotatedAt`); never returns a disabled token's prior value.

### Typical errors
- `practitioner_feed_token.already_active`
- `practitioner_feed_token.cannot_rotate_disabled`

---

## Practitioner / Trust Ledger

Trace: `TRC-TRUST-LEDGER-001` · `TRC-TRUST-MECH-SPEC-001`. Bounded context: Practitioner;
the `TrustLedger` aggregate is **platform-scoped** (`IPlatformOwned`, no `TenantId`).

### Commands
- OpenTrustLedgerCommand — idempotent ledger creation per platform actor.
- AppendActEntryCommand — **replaces RecordAct** (D3). Caller supplies no delta/multiplier.

### Queries
- GetTrustLedgerQuery — derived balance + entry count (self-only, invariant 7).
- GetTrustLedgerEntriesQuery — owner-only raw entry list (self-only, invariant 7).

### Events
- ActEntryAppended — **replaces ActRecorded**. Carries the owner's `TrustDelta` + `WeightConfigVersion`; no other party's `TrustSubjectRef` (privacy).
- ~~MilestoneReached~~ — removed (D1, RES-007/GAP-5): Щаблі gone, and a system-emitted transition violates invariant 3.

### AppendActEntryCommand

- **Owning Bounded Context:** Practitioner (platform-scoped `TrustLedger`).
- **Aggregate Root:** `TrustLedger` (method `AppendActEntry`).
- **Purpose:** append one immutable entry for a participant-recorded act.
- **Input Contract:** `actor: PlatformActorId`, `actType: TrustActType`, `signaller: TrustSubjectRef`, `subjects: IReadOnlyList<TrustSubjectRef>` (≥2 distinct, signaller ∈ subjects), `weightVersion: WeightConfigVersion`. The caller supplies **no** `baseDelta`/`multiplier`.
- **Preconditions:** ledger exists for `actor`; `base_delta(actType)` configured under `weightVersion`; signaller ∈ subjects; ≥2 distinct subjects.
- **Idempotency Rule:** none — append-only; each act is a distinct entry.
- **State Transition:** the handler resolves `base_delta` from governed config and forces neutral `M = 1.0`; the aggregate appends a `TrustLedgerEntry` and re-derives balance (floor 0).
- **Events Produced:** `ActEntryAppended`.
- **Error Codes:** `trust.ledger_not_found`, `trust.weight_not_configured_for_act`, `trust.signaller_must_be_participant`, `trust.shared_act_requires_two_participants`, `trust.multiplier_not_neutral`, `trust.subject_must_be_opaque`.
- **Side Effects / Integrations:** none. **No production endpoint maps this command in M6** — the ledger only *receives* acts; M7 emits them (blueprint §1). The handler is reachable from tests until that wiring lands.
- **Observability:** `ActEntryAppended` carries `WeightConfigVersion` for audit/forward-only pricing; no PII (opaque subject refs).

### Retired
- `RecordActCommand` / `TrustLedger.RecordAct(...)` — caller-supplied `baseDelta`/`multiplier` (D3); replaced by `AppendActEntryCommand`.
- `ActRecorded` event → `ActEntryAppended`.

---

## Relationships / Session Interest

Trace: `TRC-INTEREST-001` (#6226, #6231, #6232). Bounded context: Relationships. The `SessionInterestRequest`
aggregate is **platform-scoped** (`IPlatformOwned`, no `TenantId`): a student tells a practitioner «I'd like a
session at this time», and no slot needs to exist. Every command and query is scoped to the acting
`PlatformActorId`, which is the platform-scoped equivalent of tenant isolation.

### Commands
- RequestSessionInterestCommand — the student asks a practitioner for one day/time, in a chosen format (individual or group), optionally naming a discipline (D52-X29, #11658).
- AcknowledgeSessionInterestCommand — the addressed practitioner acknowledges an Open request.
- DeclineSessionInterestCommand — the addressed practitioner declines an Open request.
- WithdrawSessionInterestCommand — the requesting student withdraws an Open request.
- LinkSessionInterestToSessionCommand — the addressed practitioner links the saved session to an Acknowledged request (#6794).

### Queries
- GetPractitionerOpenInterestRequestsQuery — the practitioner's Open requests, soonest window first. Each `SessionInterestRequestDto` carries the `Format` the student chose (#6768).
- GetStudentInterestRequestsQuery — the student's own requests of every status, newest first. Same DTO, same `Format`.
- GetSpaceDemandQuery — demand for a space as aggregates from `AggregateDisclosure.MinimumGroupSize` (3) people, without names (DEC-270, INV-PRIV-003, #7464): open requests naming the space (`StudioHintId`) by weekday + hour in the space's zone and format, and interest in disciplines among the space's students (`ISpaceActiveLinkedStudents`, implemented by CRM: clients with a linked account, DEC-032, status `Active`, not erased; any discipline they declared **except confidential ones** — psychological-support and post-injury, D49-D12, `DisciplineTaxonomyEntry.Confidential` — which are never counted until the privacy review #7672). Counted in SQL over Relationships' own tables (`GROUP BY … HAVING`), read-only — no new event or aggregate. Read by the space's owner and administrators through `ISpaceAuthority` (`relationships.space_demand_forbidden` otherwise); a teacher reads only their own requests through `GetPractitionerOpenInterestRequestsQuery`.

### RequestSessionInterestCommand

- **Owning Bounded Context:** Relationships.
- **Aggregate Root:** `SessionInterestRequest` (factory `Request`).
- **Input Contract:** `studentId: PlatformActorId`, `practitionerId: PlatformActorId`, `windowStartsAt: DateTimeOffset`, `format: SessionFormat` (`Individual` \| `Group`, #6768 — a plain value about the session, stored as a string; it says nothing about the addressee, so a later "propose a teacher to a studio" can add one without reshaping it; a request stored before the field existed reads as `SessionInterestRequest.DefaultFormat`), `note: string?`, `studioHint: TenantId?` (a reference, not ownership), `discipline: string?` (D52-X29, #11658 — the «Що» of the request: a discipline catalogue key, ADR-0027; optional, and a request stored before the field existed has none).
- **Preconditions, checked in this order:**
  1. The target holds a practitioner profile that is not deleted. Draft and Suspended still count; a soft-deleted profile does not. This is asked through `IPractitionerExistenceProbe` (BuildingBlocks), which the Practitioner module implements, so Relationships takes no module reference.
  2. The practitioner has not blocked the student (`FollowBlock`, practitioner → student).
  3. No Open request exists for the same (student, practitioner, window) (INV-REL-008).
  4. The student has fewer than `MaxOpenRequestsPerPractitioner` = **3** Open requests to this practitioner (INV-REL-010).
  5. The aggregate's own rules: the window is strictly in the future (INV-REL-009), the student is not the practitioner, and the trimmed note is at most 500 characters.
  6. A given discipline is an entry of the discipline taxonomy (`IDisciplineTaxonomyReader`, matched without case) and is stored under the catalogue's own spelling of its key, so a later grouping by it (#7464) never splits one discipline in two. It runs after checks 1–2 (so it reveals nothing about a block) and before checks 3–4.
- **Refusal parity (owner decision, 2026-09-25):** checks 1 and 2 raise the **same** code, so a blocked student cannot tell a block from "not a practitioner".
- **Window normalisation:** the window is converted to UTC and truncated to microseconds, the precision `timestamptz` stores. Without this, the dedup check could never match a stored duplicate.
- **Idempotency Rule:** none. A repeat is refused as a duplicate while the first request is Open.
- **Race:** the dedup check is check-then-act. A partial unique index `ux_session_interest_requests_open_window` on (student, practitioner, window) `WHERE status = 'Open'` refuses the loser of a race. The repository translates that one index's violation into the same `relationships.duplicate_interest_request`.
- **Events Produced:** `SessionInterestRequested`.
- **Error Codes:** `relationships.interest_request_unavailable`, `relationships.duplicate_interest_request`, `relationships.too_many_open_requests`, `relationships.window_already_past`, `relationships.self_request_forbidden`, `relationships.interest_note_too_long`, `relationships.interest_discipline_unknown`.

### Acknowledge / Decline / Withdraw

- **Who may act:** Acknowledge and Decline only the addressed practitioner. Withdraw only the requesting student.
- **Refusal:** anyone else, including the other party, gets `relationships.interest_request_not_found`. That is the same code as a missing id, so a guessed id reveals nothing.
- **State Transition:** Open → Acknowledged / Declined / Withdrawn. A request that is no longer Open raises `relationships.interest_request_not_open`.
- **Events Produced:** `SessionInterestAcknowledged` / `SessionInterestDeclined` / `SessionInterestWithdrawn`.

### LinkSessionInterestToSessionCommand

- **Owning Bounded Context:** Relationships.
- **Aggregate Root:** `SessionInterestRequest` (`LinkSession`).
- **Input Contract:** `practitionerId: PlatformActorId`, `requestId`, `sessionId: Guid` — the Scheduling slot the practitioner saved from the create form prefilled from the request. A bare `Guid`, so the aggregate stays `IPlatformOwned` and Relationships gains no reference to Scheduling; the `src/Web` hand-off composes the two (#6794).
- **Who may act:** only the addressed practitioner; anyone else, and a missing id, get `relationships.interest_request_not_found`.
- **Preconditions:** the request is Acknowledged (`relationships.interest_request_not_acknowledged`), has no session yet (`relationships.interest_request_already_linked`), and `sessionId` is not empty (`relationships.linked_session_required`).
- **Idempotency Rule:** none — a repeat is refused as already linked. The request's `xmin` token refuses the loser of a race.
- **Events Produced:** `SessionInterestLinked`.
- **Queries:** `SessionInterestRequestDto.LinkedSessionId` carries the link to both inboxes.

---

## Relationships / Collaboration Recommendations

Trace: `TRC-COLLAB-RECOMMEND-001` (#6771, #6775). Bounded context: Relationships. `CollaborationRecommendation` is
**platform-scoped** (`IPlatformOwned`, no `TenantId`): a student who follows both a studio and a practitioner
suggests that they collaborate. A recommendation is a signal — it never creates or alters a `StudioCollaboration`
and is never a trust signal (INV-REL-013).

### Commands
- RecommendCollaborationCommand — the recommender names a (studio, practitioner) pair and a direction.
- DismissCollaborationRecommendationCommand — the recipient dismisses an Open recommendation.
- ExpireCollaborationRecommendationsCommand — internal sweep: Open recommendations past 7 days. No actor.
- SupersedeCollaborationRecommendationsCommand — internal: closes every Open recommendation for a pair that became a live collaboration. No actor.

### Queries
- GetMyCollaborationRecommendationsQuery — the recommender's own recommendations of every status, newest first. The recipient has no list: notification only (#6771).
- GetRecommendationForRecipientQuery — the ONE recommendation a notification link names, for its recipient: the practitioner (StudioToPractitioner) or any host of the studio (PractitionerToStudio). Null — never an error — when it is missing, not addressed to the caller, no longer Open, or past `ExpiresAtUtc` before the sweep reached it; a stale or guessed id reveals nothing (#6780).

### RecommendCollaborationCommand

- **Owning Bounded Context:** Relationships.
- **Aggregate Root:** `CollaborationRecommendation` (factory `Recommend`).
- **Input Contract:** `recommenderId: PlatformActorId` (the authenticated principal, never a payload), `direction: RecommendationDirection`, `practitionerId: PlatformActorId`, `studioId: TenantId` (held as a `Guid`), `note: string?`.
- **Preconditions, checked in this order:**
  1. The recommender follows the studio AND the practitioner (`FollowEdge`), and the practitioner has not blocked them (`FollowBlock`, practitioner → recommender). All three failures raise ONE code, `relationships.recommendation_unavailable`, so a refusal reveals neither a block nor which ids exist.
  2. The pair has no live `StudioCollaboration`, asked through `IStudioCollaborationProbe` (BuildingBlocks), which answers None / Invited / Established. Established (Active/Paused) → `relationships.already_collaborating`. A pending Invited answers `relationships.recommendation_unavailable`, the SAME code as check 1: an unaccepted invitation is not public.
  3. No Open or Dismissed recommendation exists for (recommender, **direction**, studio, practitioner) — the block is per direction, because the recipients differ — `relationships.duplicate_recommendation` (INV-REL-011). A Dismissed row answers with the SAME code, so the dismissal is not disclosed.
  4. Fewer than `MaxOpenRecommendationsPerRecipient` = **3** Open ones from this recommender, in this direction, to this recipient — `relationships.too_many_open_recommendations` (INV-REL-012).
  5. The aggregate's own rules: the recommender is not the practitioner, and the trimmed note is at most 500 characters.
- **Idempotency Rule:** none. A repeat is refused as a duplicate.
- **Race:** check-then-act; `ux_collaboration_recommendations_open_or_dismissed` (partial unique on recommender, direction, studio, practitioner WHERE status IN (Open, Dismissed)) closes it, and the loser of the race gets the same `relationships.duplicate_recommendation` as the check (#6776).
- **Events Produced:** `CollaborationRecommended`.
- **Error Codes:** `relationships.recommendation_unavailable`, `relationships.already_collaborating`, `relationships.duplicate_recommendation`, `relationships.too_many_open_recommendations`, `relationships.self_recommendation_forbidden`, `relationships.recommendation_note_too_long`.

### Dismiss / Expire / Supersede

- **Who may dismiss:** only the recipient — the practitioner for `StudioToPractitioner`, any host of the studio (`IStudioHostProbe`) for `PractitionerToStudio`; a studio dismissal applies to the studio as a whole. Anyone else, including the recommender, gets `relationships.recommendation_not_found`, the same code as a missing id.
- **State Transition:** Open → Dismissed / Expired / Superseded. Anything that is no longer Open raises `relationships.recommendation_not_open`; Expire before the 7 days have run raises `relationships.recommendation_not_yet_expirable`.
- **Events Produced:** `CollaborationRecommendationDismissed` / `CollaborationRecommendationExpired` / `CollaborationRecommendationSuperseded`.
- **Who runs the internal ones (#6776):** Expire by `CollaborationRecommendationExpiryWorker` (hourly, committed per row). Supersede by two Web-layer outbox handlers on `CollaborationInvited` and `CollaborationActivated` — Relationships cannot reference Practitioner, so the composition root subscribes. Both commit per row through `TrySaveConcurrentlyAsync`, so a row two writers race to close raises its event once (xmin row version).
- **Account erasure (#6776):** `AnonymiseCollaborationRecommendationsCommand` — internal, run by the Web-layer handler for `PrivacyRequestCompleted` of type `AccountDeletion`. It replaces the recommender with a fresh random id per row (never a shared placeholder: the dedup index is keyed on the recommender) and clears the note; the rows stay, because the recipient's history is not the erased person's to remove. Idempotent.

---

## First Vertical Slice Command/Query Set

For `Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Notification` prioritize:

### Commands
- CreateTenant
- CreateClient
- CreateScheduleSlot
- RequestBooking
- ConfirmBooking
- SealActOccurrence
- RequestNotification

### Queries
- GetTenantSchedule
- GetClientBookings
- GetAttendanceByClass

### Required validation focus
- tenant isolation
- booking capacity
- membership validity checks
- stable error codes + localization at API/UI layer

## First Vertical Slice Command Contracts (Baseline)

### CreateTenant
- Owning Context: Platform / Tenancy
- Aggregate: Tenant
- Purpose: create tenant boundary with initial operational metadata.
- Preconditions: caller has platform onboarding permission; tenant slug/key is unique.
- State Transition: `Tenant: Draft (created)` and onboarding lifecycle started.
- Events Produced: `TenantCreated`
- Error Codes: `tenant.already_exists`, `tenant.settings_invalid`

### CreateClient
- Owning Context: CRM
- Aggregate: Client
- Purpose: create tenant-scoped client profile from lead or direct registration.
- Preconditions: tenant is active; caller has CRM write permission.
- State Transition: `Client: Created`
- Events Produced: `ClientCreated`
- Error Codes: `crm.client_not_found` (related lookup), `auth.forbidden`

### CreateScheduleSlotDraft
- Owning Context: Scheduling
- Aggregate: ScheduleSlot
- Purpose: the event wizard's «Чернетка» (#7306, DEC-204 item 7) — store a slot with only the organiser and a title; everything else is optional and is completed, and every invariant enforced, when booking is opened (`OpenBookingForSlot`).
- State Transition: `ScheduleSlot: (new) -> Draft`; later `Draft -> BookingOpen` through `OpenBookingForSlot`, which now takes the hall's capacity and name from the hall repository for a slot born as a draft.
- Events Produced: none. `ScheduleCreated` follows at `OpenBookingForSlot`, once. `Format` / `MeetingLink` are optional: an online draft is born online (no hall; the link may come later and is required at open). `OpenBookingForSlot` runs, for a draft, the Pro gate on an online class, the discipline taxonomy and the hall / instructor overlap checks of the create path (#7860).
- Error Codes: `schedule.slot_title_required`, `schedule.slot_title_too_long`, `schedule.slot_owner_required`, `schedule.hall_requires_tenant`, `schedule.hall_not_found`, `schedule.slot_invalid_time_range` (a half-given range counts), `schedule.capacity_invalid`, `schedule.price_negative`. See INV-SCH-014.

### ConfirmScheduleImportAsDrafts
- Owning Context: Scheduling
- Aggregate: ScheduleSlot (through `CreateScheduleSlotDraft`)
- Purpose: the result of a schedule import is N drafts, never classes in the schedule (DEC-251, D21-I1, #7430). Each ready row is one `CreateScheduleSlotDraftCommand`; rows are created independently, so a row refused (a hall deleted since the parse) or a storage failure on one row is reported against that row and the rest are still created.
- State Transition: `ScheduleSlot: (new) -> Draft`, one per row
- Events Produced: none (see `CreateScheduleSlotDraft`)
- Error Codes: the row's own — `schedule.hall_not_found`, … — or `schedule.import.row_not_created` for a failure the domain did not name.
- The batch: `ScheduleImportBatch` (Application; a session value, not an aggregate) gives every parsed row a status `Ok | Error(reason, field) | Skipped` (D21-I2/I3). The import stops at the first row in `Error` (`NextToResolve`); the host corrects it (`ParseScheduleImportHandler.ParseRowAsync` re-parses the corrected line, `Correct`), resolves an unknown leader to an instructor (`ResolveLeader`; the name as written travels in `ScheduleImportRowIssue.UnknownLeaderName`, `schedule.import.leader_unknown`, DEC-254) or skips it (`Skip`). A skipped row is kept with its reason; corrected later it re-enters the batch as `Ok`; still wrong, it stays skipped with the new reason. A first line that looks like column titles is a skipped row with `schedule.import.row_is_header`, not a vanished one. `IsReadyToConfirm` is true when no row is in `Error`; a row refused when the drafts are created goes back to `Error` (`Apply`). The old `ConfirmScheduleImport` (slots directly) stays until the sheet #7433 replaces it.

### CreateScheduleSlot
- Owning Context: Scheduling
- Aggregate: ClassSchedule / Slot
- Purpose: create class slot with capacity/time/instructor constraints.
- Preconditions: instructor and schedule rules allow slot placement.
- State Transition: `ScheduleSlot: Draft -> Published` (when opened)
- Events Produced: `ScheduleCreated`, `BookingOpened` (if immediately open)
- Error Codes: `schedule.slot_conflict`, `schedule.instructor_unavailable`, `schedule.slot_owner_required`
  (DEC-109 — a venue-less/tenant-less slot must name a practitioner owner), `schedule.hall_requires_tenant`
  (a `HallId` was given with no `TenantId`), `schedule.venueless_slot_requires_practitioner_owner` (a
  tenant-less slot's owner must be `Practitioner`, never `Studio`),
  `schedule.individual_capacity_must_be_one` (INV-SCH-006 — an `Individual` slot has one seat),
  `schedule.by_invitation_requires_individual` (INV-SCH-007 — `ByInvitation` is only for an `Individual` slot)
  `schedule.online_link_required` / `schedule.meeting_link_requires_online` / `schedule.online_class_has_no_venue` /
  `schedule.meeting_link_invalid` / `schedule.meeting_link_too_long` (INV-SCH-008..010 — online classes, #6978, DEC-163),
  `platform.quota_exceeded.online_classes` (#7341, DEC-222 — an online create is gated FIRST, on the slot's OWNER: the studio when
  a tenant is named, the practitioner otherwise, never the caller; a subject without Pro may hold `OnlineClassesPerWeek`
  online classes in a Monday–Sunday week of the start, in the studio's zone, counting the owner's non-cancelled online
  classes — a Draft counts; Pro has no limit; existing classes and bookings stay when a plan lapses), and `platform.pro_required`
  only when no quota query is wired (fails closed).
  Online branch (`Format = Online`): no space is resolved, a named `HallId` is refused
  (`schedule.online_class_has_no_venue`), the owner is the studio (a host lease is hall-scoped), and only a named
  instructor can still double-book (`schedule.instructor_unavailable`).
- `OpenSlotForBooking` (#7905, DEC-362 B-6): a studio opens a slot of its own by `TenantId`; a PRACTITIONER opens their own — a draft with no studio, or one placed in a leased hall — by `RequestingActorId` with no tenant (the slot's practitioner owner is checked; a stranger and a missing slot are the same `schedule.slot_not_found`). An online draft is counted against its OWNER's weekly online quota through `IPlanQuotaQuery` by the owner's plan (the person's for a practitioner, the studio's for a studio; Pro none), the draft itself left out of the count (it is already in it); this replaced the old studio-Pro gate on opening. A draft with a planned rented hall (#11695, below) first takes it: the lease is checked for the class as it stands now (`schedule.no_lease_for_hall`), the draft is placed, every other check is made for that hall, and nothing is saved unless the class opens.
- `PlaceDraftInLeasedHall` (#7904, DEC-362 B-5): a practitioner places their own venue-less draft in a studio's hall they rent. The OWNER stays the person (`SlotOwner.Practitioner`); only the venue becomes the studio (`ScheduleSlot.PlaceInLeasedHall`: an unopened, in-person, practitioner-owned draft with no place yet; the same placement again is a no-op, another is `schedule.draft_already_placed`). The lease is read from Scheduling's own projection of Leasing's grants and must cover the class (live, this studio and hall or every hall, and the whole class when the draft has a time) — otherwise `schedule.no_lease_for_hall` and nothing changes; the hall must be the studio's (`schedule.hall_not_found`); someone else's draft and a missing slot are the same `schedule.slot_not_found`. The studio then sees only the hall's occupancy (D18), and the class opens as the practitioner's through `OpenSlotForBooking` (B-6).
- A draft's planned rented hall (#11695): `CreateScheduleSlotDraft` takes `RentedHall` (studio + hall) for a practitioner's own in-person draft and REMEMBERS it without placing the draft (`ScheduleSlot.PlanLeasedHall`), so the studio sees nothing of the draft. Only that the hall is the studio's is checked (`schedule.hall_not_found`); the lease is asked when the class is opened. Placing the draft, or giving it an address (`SetSlotPlace`), forgets the plan.
- `MoveSlotOnline` (#7384, DEC-236 item 3 — the narrow exception to INV-SCH-011): an in-person class of the caller's becomes online as a part of cancelling its hall rental. Authorised by the slot's OWNER (the practitioner, or the studio); a stranger and a missing slot are the same `schedule.slot_not_found`. The link and the owner's weekly online quota (`platform.quota_exceeded.online_classes`, counted for the week of the start; Pro has none) are checked BEFORE anything is written. `ScheduleSlot.MoveOnline` clears the hall, address and GPS point, keeps TenantId and Owner, refuses a cancelled (`schedule.class_cancelled`) or started (`schedule.slot_already_started`) class and a class already online with another link (`schedule.class_already_online`), and raises `ScheduleUpdated` with `Format = Online` (never the link). A repeat with the same link is a no-op, not counted against the quota again. The move is recorded as `MovedOnlineAtUtc` on the slot (and in `ScheduleSlotDto`, never with the link) so Booking can tell a booking made before it from one made after (#7385).
- Public schedule reads (#7407, DEC-238 items 8 and 11, DEC-236 item 4): `GetPublicClassCalendarQuery`, `GetAvailableSlotsQuery` and `GetPublicOpenSlotsQuery` list a slot only when `ScheduleSlot.IsListedPublicly` — not by invitation (#6765), `IncludeInPublicFeed` on, and not `IsNotInHall`. `IsNotInHall` («онлайн · не в залі») is derived, not stored: the slot is owned by a practitioner (a renter inside the landlord's tenant), its format is Online and it carries `MovedOnlineAtUtc`; a studio's own online class is never marked. The read goes by the landlord's `TenantId`, so a renter's class held in a hall of the space is listed with no extra join. The host's «Розклад» keeps the slot and reads the mark as `ScheduleSlotDto.NotInHall`; the hall is free again in «День залу» and «Знайти зал».
- `CancelBookingMovedOnline` (#7385, DEC-236 item 5 — Booking): a student leaves a class that was moved online after they booked it, outside the participant window. The caller hands over the slot's start and `MovedOnlineAtUtc` (`null` = never moved); the aggregate refuses a class never moved (`booking.class_not_moved_online`), a booking made after the move (`booking.booked_after_class_moved_online`), an unconfirmed booking (`booking.invalid_transition`) and a class that has started (`booking.class_already_started`), and raises the ordinary `BookingCancelled` under the reason `moved_online` — so the full refund (`PaymentRefundOwedOnBookingCancellationHandler` asks nothing of the reason) and the freed seat follow the existing paths. Idempotent.
- `CreateSlotSeries` also takes `Format` + `MeetingLink` (DEC-163 slice 5): the same quota (#7341), asked ONCE for the whole series
  on the series' owner for EVERY week its occurrences touch, before anything is written (a series is refused when any one week is over); an online series names no hall (`schedule.online_class_has_no_venue`), every
  occurrence is an online `Series` slot carrying the one link, and only a named instructor is checked for a clash.
- `UpdateScheduleSlot` and `CancelSlot` by the OWNER (#6523; rented hall #11698, D52-X46): with no `TenantId` and a `RequestingActorId`, the slot's practitioner owner edits or cancels their own class — one with no studio, or one held in a rented hall; a stranger, a studio's own class and a missing slot are the same `schedule.slot_not_found`. A class in a rented hall keeps its hall (or takes another of the same studio); when its time or hall MOVES, the lease must cover it (`schedule.no_lease_for_hall`), the hall must be free and not closed by a later rental; an edit that moves nothing asks no lease. Cancelling leaves the rental as it is.
- `GetSlotForEdit` by the OWNER (#6523; rented hall #11698): with no `TenantId` and a `RequestingActorId`, the slot's practitioner owner reads their own class for editing — with no studio or in a rented hall; anyone else gets the answer of a missing slot. `SlotEditDto.RentedStudioId` / `RentedHallId` name the rented hall the class is held in or its draft plans.
- `UpdateScheduleSlot` also takes `Format` (checked only — `schedule.format_locked` when it differs, INV-SCH-011) and
  `MeetingLink` (null = keep; equal to the current link = no-op, so a finished class's typo fix still saves).

### GetOnlineJoinLink
- Owning Context: Web composition (`OnlineJoinClient`, `FlowOS.Web.Booking`) over Scheduling and Booking/CRM — #6978, DEC-163, slice 4.
- Purpose: the ONE guarded read through which an online class's meeting link leaves the system.
- Why in Web: "is this person enrolled" is Booking's fact and the class is Scheduling's; neither may reference the other, so the host composes them per operation in a fresh scope (ADR-0014).
- Answers (`OnlineJoinResult`): `Revealed` (+ link) · `NotYetOpen` (+ when it opens) · `Closed` · `NotAvailable`. `NotAvailable` is ONE answer for no such class, not online, not your class and not enrolled — a distinct answer per reason would tell a stranger which ids are online and who is enrolled.
- Who sees the link: a CONFIRMED participant (a CRM client linked to the actor, across tenants, or a venue-less booking keyed by the actor) from 30 minutes before the start until 2 hours after the end; the practitioner owner and the slot's instructor with no window. Never on a cancelled class. A cancelled booking revokes access on the next read (state is read, not cached).
- Not Pro-gated: a host whose Pro lapsed still serves classes that exist (DEC-163).
- Guard: `MeetingLinkLeakGuardTests` allowlists `OnlineJoinResult` as the only reader shape that carries the link.

### SetSlotMeetingLink
- Owning Context: Scheduling
- Aggregate: ScheduleSlot
- Purpose: repair an online class's room link (#6978, DEC-163) until the class ends (INV-SCH-012).
- Preconditions: slot is online and not cancelled; a tenant-scoped caller is authorised upstream, a venue-less
  slot's caller must be its practitioner owner (anything else answers `schedule.slot_not_found`).
- Pro: NOT gated — a host whose Pro lapsed can still repair a class that exists; only creating new ones is gated.
- Events Produced: `SlotMeetingLinkChanged` (no link in it); silent when the link is unchanged.
- Error Codes: `schedule.slot_not_found`, `schedule.meeting_link_requires_online`, `schedule.meeting_link_invalid`,
  `schedule.meeting_link_too_long`, `schedule.slot_already_ended`, `schedule.class_cancelled`

### PauseSlot / ResumeSlot
- Owning Context: Scheduling
- Aggregate: ScheduleSlot
- Purpose: #7309 / DEC-182 item 3, DEC-192 F2 — the host stops a class by hand (`Pause`, with the time it goes on) and puts it back (`Resume`). No reason is asked.
- Preconditions: Pause — the slot is `BookingOpen` (not a draft, not cancelled, not already paused), has not ended, and the resume time is in the future. Resume — the slot is `Paused`. A tenant-scoped caller is authorised upstream and the lookup is scoped to the tenant; a venue-less slot's caller must be its practitioner owner (anything else answers `schedule.slot_not_found`).
- State Transition: `BookingOpen -> Paused (ResumeAtUtc set) -> BookingOpen (ResumeAtUtc cleared)`; `Paused -> Cancelled` is the ordinary cancel.
- Events Produced: `ClassPaused` (with the resume time), `ClassResumed`. Resume time passing raises nothing: it is a promise shown to people, not a timer.
- Error Codes: `schedule.slot_not_found`, `schedule.class_cancelled`, `schedule.slot_not_open_for_pause`, `schedule.slot_already_paused`, `schedule.slot_already_ended`, `schedule.resume_time_in_past`, `schedule.slot_not_paused`

### EnterSlotAlarm / EndSlotAlarm
- Owning Context: Scheduling
- Aggregate: ScheduleSlot
- Purpose: #7347 / DEC-229 item 5 — the system (the alarm source, a later task) holds a class and lets it go. No person calls these.
- Preconditions: EnterAlarm — the slot is `BookingOpen` or `Paused` (a draft or a cancelled class is refused) and has not ended; a class already in `Alarm` is a no-op. EndAlarm — the slot is in `Alarm`. The lookup is scoped to the tenant; a slot of another tenant, or one with no studio, answers `schedule.slot_not_found`.
- State Transition: `BookingOpen -> Alarm (AlarmSinceUtc set) -> BookingOpen (AlarmSinceUtc cleared)`; over a pause: `Paused -> Alarm (ResumeAtUtc kept) -> Paused`; `Alarm -> Cancelled` is the ordinary cancel.
- Events Produced: `ClassAlarmEntered`, `ClassAlarmEnded`.
- Error Codes: `schedule.slot_not_found`, `schedule.class_cancelled`, `schedule.slot_not_open_for_alarm`, `schedule.slot_already_ended`, `schedule.slot_not_in_alarm`

### HoldOccurrenceForAlarm / ReleaseOccurrenceFromAlarm
- Owning Context: Attendance
- Aggregate: ActOccurrence
- Purpose: #7347 / DEC-229 item 6 — the class's alarm began / ended; the occurrence stops counting the timeout while held and adds the held time to its grace on release.
- Preconditions: none that can fail — an occurrence that does not exist yet, one that is sealed or abandoned, a second hold and a second release are all quiet no-ops. The lookup is by slot and tenant (a studio-less class has a null tenant).
- State Transition: `AlarmHeldSinceUtc` set on hold; on release `AlarmLastReleasedAtUtc` is recorded, `AlarmHeldTotal` grows by the part of the hold after `ExpectedEndAt`, and the hold is cleared. The status does not change.
- Events Produced: none. Called by the composition root's two outbox handlers on `ClassAlarmEntered` / `ClassAlarmEnded`; a user cannot reach them.
- Error Codes: `act.occurrence_conflict` (retried; another writer committed the same occurrence first)

### RequestBooking
- Owning Context: Booking
- Aggregate: Booking
- Purpose: request reservation for class slot.
- Preconditions: tenant active; slot open; client eligible.
- State Transition: `Booking: Requested` (or waitlisted alternative)
- Events Produced: `BookingCreated` or `WaitlistEntryCreated`
- Error Codes: `booking.class_is_full`, `booking.membership_invalid`, `tenant.suspended`

### JoinWaitlist
- Owning Context: Booking
- Aggregate: WaitlistEntry
- Purpose: add a client to the queue for a full class slot.
- Preconditions: tenant active; slot is at capacity; **slot is not an `Individual` session** (#6767 — one seat, no queue; the host resolves `SlotIsIndividual` from the slot's own `EventType` via `SlotStartLookup`, never from a request); client has no active booking or queued waitlist entry for the slot.
- State Transition: `WaitlistEntry: (none) -> Queued`
- Events Produced: `WaitlistEntryCreated`
- Error Codes: `booking.duplicate_waitlist_entry`, `booking.slot_not_at_capacity`, `booking.waitlist_not_offered_for_individual`, `tenant.suspended`

### LeaveWaitlist
- Owning Context: Booking
- Aggregate: WaitlistEntry
- Purpose: remove a queued waitlist entry when requested by the client or an authorized operator.
- Preconditions: waitlist entry exists in the tenant and is queued.
- State Transition: `WaitlistEntry: Queued -> Removed`
- Events Produced: none
- Error Codes: `booking.waitlist_entry_not_found`, `booking.invalid_waitlist_transition`

### PromoteFromWaitlist
- Owning Context: Booking
- Aggregate: WaitlistEntry
- Purpose: promote the first eligible queued client when slot capacity becomes available.
- Preconditions: capacity is available; waitlist entry is queued; membership eligibility is valid at promotion time; **the class has not begun** (the command carries the slot's start).
- State Transition: `WaitlistEntry: Queued -> Promoted`; the offer is held by a **floating window** (#7676, DEC-356 item 2): up to 2 hours, not past 30 minutes before the start; when the class is 2 hours away or less, 30 minutes — never past the start (`WaitlistEntry.WindowFor`). On expiry the seat goes to the next in the queue; with nobody left it is open to all.
- Events Produced: `WaitlistPromoted` (carries `PromotionExpiresAtUtc`, the time in «Місце тримаємо до …»)
- Error Codes: `booking.invalid_waitlist_transition`, `booking.class_already_started`, `membership.expired`, `membership.frozen`

### AcceptWaitlistPromotion
- Owning Context: Booking
- Aggregate: WaitlistEntry
- Purpose: the promoted client takes the held seat (the «Взяти місце» action, D14-S1); the booking itself is created by the ordinary booking path (#7322).
- Preconditions: entry exists in the tenant and is `Promoted`; the offer window has not run out (checked against the clock even if the expiry job has not yet run).
- State Transition: `WaitlistEntry: Promoted -> Accepted`; `PromotedForBookingId` is kept (the seat is answered and taken), so a redelivered cancellation promotes nobody and expiry is impossible afterwards.
- Events Produced: `WaitlistPromotionAccepted` (tenant, entry, client, slot)
- Error Codes: `booking.waitlist_entry_not_found`, `booking.invalid_waitlist_transition`, `booking.promotion_expired`

### DeclineWaitlistPromotion
- Owning Context: Booking
- Aggregate: WaitlistEntry
- Purpose: the promoted client refuses the held seat (#7322).
- Preconditions: entry exists in the tenant and is `Promoted`.
- State Transition: `WaitlistEntry: Promoted -> Removed` (`RemovalReasonCode = promotion_declined`); `PromotedForBookingId` is released so the seat can be offered again. Returns the freed seat; offering it on is composed in the Web layer, as for expiry.
- Events Produced: `WaitlistPromotionDeclined` (tenant, entry, client, slot, freed booking)
- Error Codes: `booking.waitlist_entry_not_found`, `booking.invalid_waitlist_transition`

### SetBookingStudentNote
- Owning Context: Booking
- Aggregate: Booking
- Purpose: the student writes, changes or clears the note the LEADER of the class reads (DEC-355 item 11, #7675). Not the CRM `Client.PrivateNote`.
- Preconditions: the booking is the caller's own (else `booking.not_found` — not forbidden); not cancelled; the text, trimmed, is at most 500 characters.
- State Transition: `Booking.StudentNote` set / cleared (no status change); an unchanged text raises nothing.
- Events Produced: `BookingStudentNoteSet` — carries `HasNote` on the wire and the text **in memory only** (`[JsonIgnore]`), so the personal-data export reads it and the outbox log never holds it.
- Error Codes: `booking.not_found`, `booking.student_note_not_allowed`, `booking.student_note_too_long`
- Erasure: `EraseStudentNotesHandler` — on `ClientDataErased` (a studio client) and on `PrivacyRequestCompleted/AccountDeletion` (a venue-less booking's actor).

### GetSlotStudentNotes
- Owning Context: Booking
- Purpose: the notes students left on one class — for its leader only; Booking cannot tell who leads, so `BookingStudentNoteClient` (Web) resolves that (owning practitioner or linked studio instructor) and returns nothing otherwise. The note is on no DTO the space or another student reads.
- Preconditions: caller is the leader (enforced in Web).
- Result: `SlotStudentNoteDto(BookingId, ClientId, Note)` for non-cancelled bookings with a note.

### ConfirmBooking
- Owning Context: Booking
- Aggregate: Booking
- Purpose: confirm reservation after eligibility/constraints pass.
- Preconditions: booking exists in confirmable state.
- State Transition: `Booking: Requested -> Confirmed`
- Events Produced: `BookingConfirmed`
- Error Codes: `booking.invalid_transition`, `booking.class_is_full`

### SealActOccurrence
- Owning Context: Attendance
- Aggregate: ActOccurrence
- Purpose: Host-initiated seal of a class occurrence — freezes recorded attendance parts and
  triggers membership visit consumption for each present, booked client (supersedes the
  attendance-marking command removed unused in #5767; see
  `docs/architecture/domain/act-and-presence-blueprint.md` §8).
- Preconditions: occurrence exists; no part is still `Pending` (`act.cannot_seal_with_pending_parts`).
- State Transition: `ActOccurrence: Open -> Sealed`
- Events Produced: `OccurrenceSealed`, per-edge `TrustEdgeEligibilityRaised`, legacy `AttendanceMarked` (republished)
- Error Codes: `act.cannot_seal_with_pending_parts`, `act.occurrence_not_found`

### RequestNotification
- Owning Context: Notifications
- Aggregate: NotificationRequest
- Purpose: register delivery intent from business event trigger.
- Preconditions: the recipient reference parses; the recipient's preference, the studio's default and the platform floor allow the channel (a Transactional type is always allowed); no identical request is still waiting.
- State Transition: `Notification: Requested -> Sent | Failed | Undeliverable` (`Undeliverable` is terminal; an in-app request is `Sent` at creation; there is no `Prepared` state)
- Events Produced: `NotificationRequested`, `NotificationSent`, `NotificationFailed`, `NotificationUndeliverable`
- Error Codes: `notification.channel_not_configured`, `notification.duplicate_request`, `notification.invalid_recipient_ref`, `notification.studio_less_requires_actor_recipient`

### Core Slice Queries

#### GetTenantSchedule
- Purpose: tenant-scoped schedule visibility for selected period.
- Tenant Rule: must always filter by `TenantId`.
- Errors: `auth.forbidden`, `public.content_not_found` (public mode)

#### GetClientBookings
- Purpose: return client booking timeline and active reservations.
- Tenant Rule: client and booking must belong to request tenant.
- Errors: `crm.client_not_found`, `auth.forbidden`

#### GetAttendanceByClass
- Purpose: list attendance outcomes for a class slot/session.
- Tenant Rule: class and attendance rows scoped by tenant.
- Errors: `schedule.slot_not_found`, `auth.forbidden`

---

## Membership Consumption Contracts (TRC-007)

### ConsumeVisit
- Owning Context: Memberships
- Aggregate: Membership
- Purpose: consume one entitlement visit for a present attendance record.
- Input Contract:
  - `TenantId` (required)
  - `ClientId` (required)
  - `MembershipId` (required)
  - `AttendanceId` (required)
  - `OccurredAtUtc` (required)
- Preconditions:
  - membership exists and belongs to tenant/client.
  - membership is active and not frozen/expired.
  - attendance exists, belongs to tenant/client, and status is `Present`.
- Idempotency Rule:
  - key is `TenantId + AttendanceId + MembershipId`.
  - duplicate key returns success without additional visit decrement or duplicate event.
- State Transition:
  - decrement remaining visits by exactly 1 when first processed.
- Events Produced:
  - `VisitConsumed` (once per idempotency key).
- Error Codes:
  - `membership.not_found`
  - `membership.expired`
  - `membership.frozen`
  - `membership.visits_exhausted`
  - `tenant.mismatch_scope`
- Side Effects / Integrations:
  - none required in first slice.
- Observability:
  - require correlation id and persist `AttendanceId` as business correlation key.

### GetActiveMembershipForClient
- Owning Context: Memberships
- Purpose: resolve the single active membership that can be used for booking/attendance consumption.
- Input Contract:
  - `TenantId` (required)
  - `ClientId` (required)
  - `AsOfUtc` (optional; defaults to current UTC)
- Tenant Scope Rule:
  - tenant-scoped only; cross-tenant lookup forbidden.
- Authorization Rule:
  - caller must have memberships read permission in tenant scope.
- Read Model Shape:
  - membership identity, status, validity period, remaining visits.
- Error Codes:
  - `membership.not_found`
  - `auth.forbidden`

### GetMembershipUsage
- Owning Context: Memberships
- Purpose: return consumption ledger summary for a membership.
- Input Contract:
  - `TenantId` (required)
  - `MembershipId` (required)
- Tenant Scope Rule:
  - membership and usage rows must match request tenant.
- Authorization Rule:
  - caller must have memberships read permission in tenant scope.
- Read Model Shape:
  - total visits, consumed visits, remaining visits, recent consumption entries (with attendance correlation ids).
- Error Codes:
  - `membership.not_found`
  - `auth.forbidden`

## Platform — operator Pro (DEC-415, #10646)

### Commands
- GrantProByOperator(Subject, Reason, ValidForPeriods?, Operator) — creates the subject's subscription (Pro, Active, full comp) or brings an existing one to Active with the comp; refused with `platform.subscription.already_granted` when it is already Active and comped; `platform.subscription.reason_required` below 10 characters; audit `platform.subscriptions.pro_grant`
- SuspendProByOperator(Subject, Reason, Operator) — Trialing / Active / PastDue → Suspended, data and comp kept; `platform.subscription.not_found`, `platform.subscription.invalid_transition`; audit `platform.subscriptions.pro_suspend`
- A payment never lifts that suspension (DEC-415, #12386): `StartSubscriptionPurchase` and `ConfirmSubscriptionInvoiceSettlement` are refused with `platform.subscription.suspended_by_operator`; a paid billing callback is recorded as `SubscriptionPaymentUnapplied`. Only `GrantProByOperator` clears it
