# Aggregates

Trace ID: TRC-AGGREGATES-001


## Purpose

Define aggregate boundaries and business invariants for FlowOS before implementation.

Scope is pragmatic DDD for a modular monolith with tenant-aware behavior.

## Global Aggregate Rules

- Aggregate protects business invariants.
- Aggregate boundaries stay small and transaction-safe.
- Cross-aggregate coordination uses events, not direct state mutation.
- Tenant-owned aggregates require `TenantId`.
- Domain events are immutable facts in past tense.
- Expected business failures return typed errors.
- User-facing localization is not done in domain layer.

---

## Platform / Tenancy

### Aggregate: Tenant
- Purpose: represent tenant lifecycle and operational state.
- Invariants:
  - tenant identity is unique
  - tenant status transition is valid (`Draft -> Active -> Suspended/Archived`)
  - tenant activation requires minimal required settings
  - the address is one value (D52-P8): `StreetAddress`, `AddressLocality`, an optional `AddressNote` — the short clarification shown after the street, «вул. Сагайдачного, 12 · 2 поверх», at most `MaxAddressNoteLength` (60) characters, plain text, blank clears it (`tenant.address_note_too_long` beyond that) — and the pin `Coordinates` change together through `ChangeAddress` (command `ChangeStudioAddress`); a pin without street text is refused (`tenant.coordinates_require_address`, INV-TEN-005). `UpdateStudioSettings` never touches the note, so an edit that does not know it cannot wipe it
  - a space has a `PremisesKind` (descriptive only: studio / hall / classroom / coworking / office) and an `OperatingMode` (`Rental = 0`, `OwnSchedule = 1`, `Both = 2`; the mode decides which hours are offered for rent); both are defined values, default Studio and Rental, persisted by ordinal (DEC-229 item 1)
- Typical behaviors:
  - create tenant
  - activate tenant
  - suspend tenant
  - configure tenant settings scope
  - set the premises profile (kind and operating mode — `SetPremisesProfile`)
- Domain events:
  - TenantCreated
  - TenantActivated
  - TenantSettingsConfigured
  - TenantSuspended

### Aggregate: SpaceMember (DEC-257, #7435)
- Purpose: one person's access to one space — its **owner**, or an **administrator** the owner invited. A space has one owner and any number of administrators.
- Scope: tenant-owned (`ITenantOwned`). The person is a `PlatformActorId` (the account's own id).
- Invariants:
  - one row per person per space; one `Owner` row per space (a partial unique index is the floor)
  - an invited administrator (`Invited`) grants nothing; only an `Active` row opens a gate
  - the owner cannot be removed (`space_member.owner_cannot_be_removed`); an owner cannot invite themselves (`space_member.cannot_invite_self`)
  - `Role` and `Status` are persisted as strings; the row carries an `xmin` row version (ADR-0029): an accept racing a removal cannot both win
- Behaviors: `CreateOwner`, `InviteAdministrator`, `Accept` (idempotent), `EnsureRemovable`.
- Commands (Platform.Application): `InviteSpaceAdministrator`, `AcceptSpaceInvitation`, `RemoveSpaceAdministrator`. Inviting and removing are the owner's (`space.owner_only`); the invitee must have an account (found by email, `space_member.person_not_found`) and no other home space (`space_member.person_has_own_space` — `FlowOSUser.TenantId` is set once). Accepting gives the account the `Host` role and the space as its home tenant in the same save, and rotates its security stamp; removing takes both back.
- Domain events: none (the change is read by `ISpaceAuthority` / `ISpaceOwnership`, never subscribed to).
- Mapping of existing Host accounts (migration `AddSpaceMembers`): a tenant with exactly **one** Host account gets that account as its `Owner` row (the creator of the tenant is the owner). A tenant with several Hosts (seeds, fixtures) gets none, and `SpaceAuthority` reads a space with no `Owner` row as «every Host of it is the owner», so nobody loses an area they held.

### Aggregate: TenantBranding
- Purpose: manage tenant's visual identity configuration and enforce WCAG compliance before activation.
- Scope: tenant-scoped (owns TenantId).
- Invariants:
  - primary colour must pass WCAG AA contrast against white (#ffffff) and near-black (#1a1a1a) before activation
  - tenant colours must not redefine semantic feedback tokens (error, warning, success)
  - logo variants (light/dark) must both be provided before branding can be activated
- Behaviors:
  - draft branding configuration
  - validate colour contrast (domain service — not infrastructure)
  - activate branding
  - revert to platform defaults
- Domain events:
  - TenantBrandingDrafted
  - TenantBrandingActivated
  - TenantBrandingReverted

### Aggregate: PrivacyRequest
- Purpose: a tracked, auditable record that an authenticated user requested an export or deletion of their own account data (#2144, minimal GDPR self-service MVP). Fulfillment is manual/ops-side in this pass — the aggregate only records the request, it does not compile exports or anonymize data.
- Scope: platform-scoped (`IPlatformOwned`, owns `PlatformActorId`) — a user's account spans tenants, so this is deliberately not tenant-owned. Distinct from CRM's tenant-scoped, host-initiated `Client.Erase()` (`EraseClientDataCommand`) — opposite direction, do not conflate.
- Invariants:
  - INV-PRIV-001: at most one `Requested`-status request per `(ActorId, RequestType)` pair at a time
  - never carries or exposes personal data beyond the opaque `ActorId`, `RequestType`, and timestamps — it is a compliance audit record, not a payload container
  - read-self-only: no query path returns another actor's `PrivacyRequest` rows
- Typical behaviors:
  - request a data export
  - request account deletion
- Domain events:
  - DataExportRequested
  - AccountDeletionRequested

### Aggregate: DataExportPackage
- Purpose: the machine-assembled answer to a `DataExport` request — what was built, where it was stored, and the expiring link it was handed over through (#4539). This is the mechanism that replaces the manual fulfillment `PrivacyRequest` above was shipped with; the operator path remains as the fallback whenever assembly or delivery fails.
- Scope: platform-scoped (`IPlatformOwned`, owns `PlatformActorId`), for the same reason `PrivacyRequest` is (DEC-011 (only its InstructorAssignment part is DEC-031's)) — the dossier spans every tenant the actor takes part in, so no tenant owns it. Only the READ crosses tenants; ownership does not.
- Deliberately holds no reference to `PrivacyRequest`: the two are joined by events over the outbox, which is what keeps the manual admin path working unchanged when the automated one fails.
- Invariants:
  - INV-PRIV-002: a package cannot be marked Delivered before it has been built — there is nothing to deliver, and the event raised on delivery is what completes the `PrivacyRequest`
  - INV-PRIV-003: a delivery link cannot be consumed once expired or exhausted; enforced in the aggregate, not only at the download endpoint (ADR-0011 §3)
  - at most one package per `PrivacyRequestId` — handler check plus a DB unique index as the hard backstop, the same shape INV-PRIV-001 uses
  - a link that never passed through `DataExportDeliveryLink.Issue` cannot be attached to a package
- Delivery link: 7 days, 5 uses — owner rulings recorded on #4539, held as constants on the value object rather than in configuration, so that changing a compliance-relevant window is a reviewed diff.
- Typical behaviors:
  - begin assembly, build with the stored archive and its link
  - record that the link was delivered (the notification transport accepted it — not that the person opened it)
  - consume the link on download
  - fail, naming the module that did not answer, leaving the request open for the operator
- Domain events:
  - DataExportPackageBuilt
  - DataExportPackageDelivered
  - DataExportLinkConsumed
  - DataExportPackageFailed

---

## Teacher

### Aggregate: TeacherProfile
- Purpose: portable professional identity — persists independently of any studio relationship.
- Scope: platform-scoped. Does NOT implement ITenantOwned. See DEC-011.
- Invariants:
  - slug is globally unique across the platform
  - a TeacherProfile must be bound to exactly one UserAccount (1:1)
  - profile cannot be deleted while any StudioCollaboration is Active
- Behaviors:
  - create profile (bound to user)
  - update bio / specialties / avatar
  - publish profile (make publicly discoverable)
  - unpublish profile
- Domain events:
  - TeacherProfileCreated
  - TeacherProfilePublished
  - TeacherProfileUpdated

### Aggregate: StudioCollaboration
- Purpose: manage the working relationship between a TeacherProfile and a Tenant.
- Scope: references both TeacherProfileId (platform-scoped) and TenantId (tenant-scoped). Stored in Teacher context, indexed by both.
- Invariants:
  - one active collaboration per Teacher+Tenant pair at a time
  - only an Active collaboration permits the teacher to be assigned as Instructor in that tenant's scheduling
  - collaboration cannot transition to Active without tenant-side acceptance
- State machine: `Invited → Active → Paused → Ended`
- Behaviors:
  - invite teacher to studio
  - accept/decline invitation
  - pause / resume collaboration
  - end collaboration
- Domain events:
  - StudioCollaborationInvited
  - StudioCollaborationStarted
  - StudioCollaborationPaused
  - StudioCollaborationEnded

### Aggregate: InstructorInvitation
- Purpose: invite a person WITHOUT an account to become the account behind a `StudioInstructor` placeholder, by a phone number (DEC-258 D23-L3 / D23-K6, #7437). `StudioCollaboration` designates a placeholder only for a person who already has a practitioner profile; this is the other door.
- Scope: tenant-owned (`ITenantOwned`). Carries the placeholder's id as an opaque `Guid` (Practitioner cannot reference Scheduling), the canonical phone (`AccountPhoneKey`), the placeholder's name at issue time, a 256-bit URL-safe token and an expiry (14 days).
- Invariants:
  - the phone must be a valid `AccountPhoneKey`; the target and the name are required
  - only a `Pending`, unexpired invitation can be accepted; an accepted invitation can be neither revoked nor repeated
  - a repeat replaces the token, so a link already sent stops working
  - at most one open (not accepted) invitation per placeholder per tenant — a repeat reuses the row
- State machine: `Pending → Accepted | Revoked` (a revoked or lapsed one can be repeated back to `Pending`); expiry is read from the clock, never stored.
- Behaviors: issue · repeat (`Reissue`) · accept · revoke. Delivery is not part of the aggregate: `InviteInstructorByPhoneHandler` persists the invitation first and then asks `IInstructorInvitationDelivery` (Web, over `ISmsSender`); with no SMS key it returns the typed error `practitioner.instructor_invitation_sms_unavailable` together with the token, so the host can copy the link (D23-K6).
- Acceptance: `AcceptInstructorInvitationHandler` spends the invitation, creates a draft practitioner profile when the person has none, and opens and accepts a `StudioCollaboration` that carries `TargetStudioInstructorId`. The existing `CollaborationActivated` roster handler then links the account to the placeholder, so the classes it holds stay with the person (DEC-032, DEC-254 item 5).
- Domain events:
  - InstructorInvited
  - InstructorInvitationAccepted
  - InstructorInvitationRevoked

---

## CRM

### Aggregate: Lead
> **Status: planned — not implemented.** CRM has no `Lead` aggregate, command or event in `src/Modules/CRM` (audit AUD-CRM-007, `docs/audit/crm-audit.md`). Described here as design intent only.

- Purpose: manage lead progression until conversion/archive.
- Invariants:
  - lead can be converted once
  - invalid stage transitions are rejected
- Behaviors:
  - qualify lead
  - convert lead
  - archive lead
- Events:
  - LeadCreated
  - LeadQualified
  - LeadConverted

### Aggregate: Client
- Purpose: manage customer identity/profile in tenant context.
- Invariants:
  - client identity is unique within tenant rules
  - inactive/blocked status rules are enforced
- Behaviors:
  - create/update client
  - set activity status (inactivate / reactivate; Blocked refuses both) and block / unblock (a block is lifted only by Unblock, which returns the client to Active)
- Events:
  - ClientCreated
  - ClientUpdated
  - ClientInactivated
  - ClientReactivated
  - ClientBlocked
  - ClientUnblocked

---

## Scheduling

### Aggregate: StudioInstructor (#7436, DEC-258)
- Purpose: a leader of the space's classes; with no `LinkedActorId` an «інструктор» (a name and an optional phone), with one a «викладач» whose profile is the person's own (DEC-032).
- Invariants:
  - `UpdateDetails` edits name and phone of an **unlinked, unarchived** row only (`scheduling.instructor_linked_not_editable`, `scheduling.instructor_archived`); the phone is stored in the canonical `AccountPhoneKey` form (`scheduling.instructor_phone_invalid`)
  - `Archive` is an archive, not a delete: `IsArchived` removes the row from the roster and from the choice of a leader, the **phone is deleted**, the name stays so past classes keep it; refused for a linked row. The check «no future classes» is the application's (`ArchiveStudioInstructorHandler` → `InstructorHasFutureClassesException.Count`; the replacement is `ReplaceLeader`, DEC-255)
  - `Anonymise` replaces the name (and the avatar) with `—` at the person's request; only an archived row
  - hard delete (`MarkDeleted`, #4750) stays only for an unlinked row no slot references
  - `ShowOnPublicPage` (DEC-238 item 9, DEC-258; default **false**, `SetShowOnPublicPage`, cleared by `Archive`): the host's switch for «Викладачі» of `/s/{slug}`. The public read (`StudioPublicHomeClient`, #7406) lists a linked «викладач» (unless hidden everywhere, DEC-139) and an unlinked «інструктор» only when it is on — as a name, never a link, never the phone
- Events: StudioInstructorCreated, StudioInstructorUpdated, StudioInstructorArchived, StudioInstructorAnonymised, StudioInstructorDeleted, InstructorActorLinked / InstructorActorUnlinked. None carries the phone, so the event stream and the personal-data projection hold no second copy of it.
- Personal data (D23-K4): the phone is held on the row (`studio_instructors.phone`) while the instructor is active and is read for an export on request through `StudioInstructorDto.Phone`; the export of a person with no account has no `PlatformActorId` to file under (`PersonalDataSubject` is Client or Actor), so it is assembled for the request by the operator path, not by the projection.

### Aggregate: Schedule
- Purpose: own schedule slots and publication lifecycle.
- Invariants:
  - schedule slots do not violate tenant scheduling constraints
  - slot status transitions are valid; `Paused = 3` (#7309, DEC-182) is a `BookingOpen` class the host stopped by hand, with `ResumeAtUtc` (null in every other status). A paused class is not bookable, keeps its hall, bookings and place in every availability check, and is read by the teacher's feed and the detail reads (`ResumeAtUtc` on the DTOs); the student and public listings still list `BookingOpen` only, until the row state UI (#7315–#7317) says how a paused class reads there.
  - `OriginalStart` (#7307, DEC-201 D13-R5) — the start the attendees were first told: set once, by the first change of the time of a `BookingOpen` slot, and never overwritten by a later move; null on a slot that was never moved, and not set by edits of a `Draft` (nobody was told) or of a cancelled slot (the move is refused). Carried on `ScheduleUpdated` and read by the feed, event-detail and host-detail DTOs, which draw «Перенесено на …». Column `schedule_slots.original_start_utc`.
- Behaviors:
  - add/update/cancel slot
  - assign instructor
  - open booking for slot
- Events:
  - ScheduleCreated
  - ScheduleUpdated
  - InstructorAssigned
  - BookingOpened
  - ClassCancelled
  - ClassPaused / ClassResumed (#7309)
  - ClassAlarmEntered / ClassAlarmEnded (#7347)
  - ClassMovedPending (#7347, DEC-385)
- Value objects:
  - `MeetingLink` (BuildingBlocks `Online`) — an online class's validated https room URL on a slot
    (DEC-163). Shown only to a confirmed participant inside the join window and to host staff; never on
    a public DTO, feed or log (`MeetingLinkLeakGuardTests`). `MeetingLink.Provider` (DEC-232 item 2) is
    a **derived**, never-stored enum — Zoom / GoogleMeet / Teams / YouTube / Other — computed from the
    link's host, display only; it never accepts or refuses a link and FlowOS never fetches the link.
    The provider name reaches a viewer only through `OnlineJoinResult`, which carries it exactly when it
    carries the link (i.e. to an authorised viewer), never through the shared `ScheduleSlotDto`.
  - `SlotOwner` (DEC-094 rule 1) — WHO owns the slot and therefore takes its payment: `Studio(tenantId)` or
    `Practitioner(actorId)`, an opaque `(Kind, Guid)` (no cross-context FK). Distinct from the venue
    (`TenantId`/`HallId`): under hoteling the two differ. The entitlement gate reads the owner's
    subscription, never the venue's (DEC-094 rule 7).
  - `SlotOrganizer` (DEC-249 item 6, #7421) — WHO organises the slot, as the teacher chose it:
    `Self | OwnSpace | HostStudio(tenantId)`. Stored next to `SlotOwner` and strictly richer than it —
    `OwnSpace` and `HostStudio` both resolve to the same `Studio` owner, and only `HostStudio` is a hosting
    request (DEC-249 D21-K1). The organiser is authoritative: it decides the owner (`ResolveOwner`), the
    payment recipient and the Pro-limit subject. The `allowed` choices (own space; a studio with an **active**
    `StudioCollaboration`; an instructor without an account is never an organiser, DEC-254) are validated in
    the Web/Application composition — Scheduling cannot see those relations. `HostStudio` is **refused** at
    the create/draft doors in #7421 (`schedule.hosting_request_required`); the `SlotHostingRequest`
    confirmation lifecycle (DEC-249 D21-K1) will be the only producer of a `HostStudio`-organised slot — with
    one exception that is not a class: the teacher's DRAFT of a request (DEC-373), her own tenant-less slot draft
    whose organiser names the studio asked, never openable for booking and consumed when the request is sent. She may
    reopen and save it again (#8266 c, `ReviseHostingRequestDraft`): the content is replaced in place, the id, owner and studio
    asked stay, the format stays locked (INV-SCH-011), and it raises nothing; asking another studio is a new draft. A
    slot that predates #7421 derives its organiser from the owner (`Studio → OwnSpace`,
    `Practitioner → Self`), which the migration backfills. Never carried in a domain event (keeps the outbox
    ordinal-serialisation trap dormant).
  - `PaymentTerms` (DEC-250, #7423) — a slot-level pair: the payment `Timing` (`Prepay | OnSite`) and the
    trial offer (`TrialOfferKind {None, Free, Percent}` + a `TrialPercent` 1–99 for `Percent`). Never null —
    every slot carries `PaymentTerms.Default` (OnSite + None, the pre-#7423 behaviour the migration
    backfills). **Authority:** the `Timing` is authoritative only for a venue-less slot (`TenantId is null` —
    a class with no venue has no desk, DEC-250 K3); for a studio/venue slot the studio's Payments
    `PaymentTimingPolicy` governs and the slot's stored Timing is an unread default. The trial offer is
    always slot-authoritative (K2), and coexists with a studio's absolute `TenantTrialPolicy` (which «stays
    for the studio»). **Lock:** set freely at creation, refused after the first booking
    (`ScheduleSlot.SetPaymentTerms`, `schedule.payment_terms_locked`); the `hasBookings` fact is passed from
    the Web composition (Scheduling holds no booking state). A series copies the terms onto every occurrence.
    Persisted as strings + a smallint (no event carries it; Payments/Booking read it fresh off the slot, the
    same discipline `PriceKopecks` follows — the trial charge of #7424 reads `slot.PaymentTerms` in Web).

- **Parts (#7345, DEC-229 item 3).** `Parts` is the class as an ordered list of `SlotPart(Order, Discipline, LeaderId?, Minutes)` whose minutes add up to the `TimeRange`; part 0 is the slot's own `Discipline` / `InstructorId`. Empty means no parts were given and reads as that one part. Invariant: INV-SCH-017. Persisted as one jsonb list (`parts`).

### Aggregate: PractitionerAvailability
- Purpose: one practitioner's cross-studio Unavailable calendar (#4479, epic #4431 Feature 1) — gives
  Scheduling a first-class Availability concept #4401's pull-sync can write to.
- Tenancy: IPlatformOwned, not ITenantOwned — a stated design decision (see the aggregate's own header
  comment). A practitioner works across studios; non-overlap is enforced per PractitionerId across every
  tenant, which a tenant-scoped row could never do. Follows the precedent set by
  `PractitionerIntegration`/`PractitionerCalendarBusyBlock` (#4399/#4401), also IPlatformOwned.
- Invariants:
  - INV-SCH-003 — Unavailable ranges are individually valid and pairwise non-overlapping per practitioner
- Behaviors:
  - `ReplaceRangesInWindow` — window-replace (not append), mirrors
    `IPractitionerCalendarBusyBlockRepository.ReplaceWindowAsync`'s idempotent-under-repeated-pull-sync shape
- Events:
  - AvailabilityBlockRecorded
- Not yet wired to a caller (deliberate, per #4479's DoD) and adds no read surface — #4480 (booking-time
  enforcement) is the planned consumer.

---

## Booking

### Aggregate: Booking
- Purpose: reservation lifecycle for class slot.
- Invariants:
  - class capacity cannot be exceeded at confirmation point; on a HYBRID class (`ClassFormat.Hybrid`) only the hall's seats are counted — confirmed `InPerson` bookings (and held invitations) — and an `Online` booking is never refused for seats (INV-BKG-017, DEC-233 item 5, #7370)
  - a booking carries `AttendanceMode` (`InPerson = 0`, `Online = 1`, append-only, stored and serialised by ordinal): an in-person-only class fixes `InPerson`, an online-only class fixes `Online` (the other is `booking.attendance_mode_not_offered`), a hybrid class asks the person and refuses a booking that does not say (`booking.attendance_mode_required`); rows that predate it read `InPerson`
  - booking for suspended tenant is forbidden
  - cancellation rules are enforced
  - the subject and the tenant of a booking are two axes (DEC-119 as refined by DEC-276, #7480): a `Client` subject belongs to a slot the tenant owns; a `PlatformActor` subject belongs to a slot a practitioner owns, and carries the tenant of the place when the class is held in a studio's hall (none when it is venue-less). The studio gets no `Client` for the person and sees only a number
- Behaviors:
  - request booking (`Booking.Create`, a studio's own class, by a `Client`)
  - request a booking of a practitioner's class (`Booking.CreateForVenuelessEvent`, no tenant; `Booking.CreateForActorOnTenantSlot`, the hall's tenant) by the student's `PlatformActor`; one Web selector (`BookingRouteSelector`) says which route a slot takes, behind `Release.Booking.RouteByOwner` until the owner turns it on in production
  - claim a trial class (`trialRequested`; refused for a discipline the client already attends, `trial.not_eligible_for_discipline`) -> `TrialClassClaimed`
  - walk-in admission (`Booking.CreateForWalkIn`, #7328): the conductor admits a person to a class already under way — skips the start-time guard, the email/phone gates, public intake and the trial claim; undone by `CancelBecauseWalkInAdmissionFailed` only within 5 minutes of confirmation
  - invitation (DEC-394, #9279): the TEACHER invites a student to the teacher's OWN class (`Booking.InviteStudent` — the slot's owner is the teacher, the student is not an instructor of it, the deadline falls before the class) -> a `Requested` booking with `InvitedByActorId` and `InviteExpiresAtUtc`, event `BookingInvited` (not `BookingCreated`); the student alone answers — `AcceptInvitation` -> `Confirmed` (`BookingConfirmed`, source `TeacherInvitation`) or `DeclineInvitation` -> `Cancelled` (`BookingInvitationDeclined`); the teacher may `WithdrawInvitation`; the deadline lapses it (`ExpireInvitation`, the sweep `BookingInvitationExpiryWorker`). The seat is held while the invitation is open: capacity counts confirmed bookings plus open invitations. None of these raises `BookingCancelled` (refunds, waitlist offers); the teacher is told of a decline (`BookingInvitationDeclined`) and of a lapse (`BookingInvitationExpired`) by one quiet in-app row each in «Події» (Web `BookingInvitationDeclinedNotificationHandler` / `BookingInvitationExpiredNotificationHandler`, templates `booking.invitation_declined` / `booking.invitation_expired`, addressed to the teacher under the platform tenant, correlation key the booking) — a withdrawal is the teacher's own act and tells nobody
  - venue-less booking: the subject is the student's `PlatformActor` and there is no tenant (`CreateForVenuelessEvent`); only the slot's owner cancels it (`CancelAsSlotOwner`, #6311)
  - class moved online: a student who booked the in-person class before the move may leave outside the window (`CancelBecauseClassMovedOnline`, DEC-236 item 5, #7385), reason `moved_online`
  - class cancelled: each booking follows the class (`CancelBecauseClassCancelled`, reason `class_cancelled`, window-free)
  - change how the person attends (`ChangeAttendanceMode`, #7370, DEC-233 item 4): a confirmed booking of a hybrid class moves between the hall and online until the class starts — a seat of the hall is checked when moving to `InPerson` (`booking.class_is_full`), from the start on it is refused (`booking.attendance_mode_change_after_start`), a class that is not hybrid has nothing to choose (`booking.attendance_mode_fixed`) -> `BookingAttendanceModeChanged`; the command runs under the slot capacity lock like booking itself
  - online join (`MarkOnlineJoined`, #7368): a confirmed participant went in through FlowOS; only the first join raises `OnlineJoined`
  - student note (`SetStudentNote`, #7675): up to 500 characters, refused on a cancelled booking; the text stays out of the outbox -> `BookingStudentNoteSet`
  - account merge (`MoveSubjectToActor`, #6092): a `PlatformActor` subject moves onto the survivor -> `BookingSubjectReassignedOnMerge`
  - confirm booking
  - cancel booking
  - there is no completion step: `BookingStatus` is `Requested`, `Confirmed`, `Cancelled`; attendance is the Attendance context's record and the booking does not change state (AUD-BOOK-008)
- Events:
  - BookingCreated
  - BookingConfirmed
  - BookingAttendanceModeChanged
  - BookingCancelled
  - TrialClassClaimed
  - OnlineJoined
  - BookingStudentNoteSet
  - BookingSubjectReassignedOnMerge

### Aggregate: WaitlistEntry (or Waitlist)
- Purpose: queue overflow demand safely.
- Invariants:
  - one active waitlist entry per client-slot policy
  - one `Queued` entry per client and slot, and a distinct position per entry of a slot, enforced by the slot capacity lock in `JoinWaitlistHandler` and by unique indexes (`booking.duplicate_waitlist_entry`, INV-BKG-009, #8654)
  - the person who waits is a **subject**, `(SubjectKind, SubjectId)` as on `Booking`: a studio's CRM client, or — for a practitioner's class in a studio's hall — the person's `PlatformActor` under the hall's tenant, with no studio client (DEC-282 D28-T2, DEC-276, #8781). `ClientId` stays as the view every tenant-scoped reader uses and throws for an actor entry; the six events carry `SubjectKind` (default `Client`, so a payload written before it reads as a client's)
  - promotion order is first-in-first-out by `Position` (INV-BKG-005, DEC-002); there is no configurable rule
  - a client with an active booking for the slot does not join its queue (`booking.duplicate_active_booking`, INV-BKG-007, #8667)
  - promotion skips a queued client who holds an active booking for the slot, and a `Queued` entry is removed (`booked_directly`) when its client's booking is confirmed (INV-BKG-007, #8667)
- Behaviors:
  - add to waitlist
  - promote from waitlist
  - remove waitlist entry
  - accept a promotion (`Promoted -> Accepted`; the seat becomes the client's booking through the ordinary booking path; the seat key stays set — the seat is answered and taken) (#7322)
  - decline a promotion (`Promoted -> Removed`, reason `promotion_declined`; the seat key is released and the freed seat is handed on). Decided #7322: an explicit refusal is not a missed message, so unlike expiry (which returns the person to the queue at their position) the entry leaves the queue; FIFO still holds for everyone who stays (DEC-002)
- Events:
  - WaitlistEntryCreated
  - WaitlistEntryRemoved
  - WaitlistPromoted
  - WaitlistPromotionExpired
  - WaitlistPromotionAccepted
  - WaitlistPromotionDeclined

---

## Attendance

### Aggregate: AttendanceRecord — frozen, read-only legacy archive (DEC-145)
- Purpose: the binary present / no-show outcome of one booking. **No live model.** The live model of participation is `ActOccurrence` / `ParticipantPart` (below); `AttendanceRecord` has no production writer or reader and stays only as the entity and table that `AttendanceRecordEmptinessProbe` reads for the platform-admin Users page.
- Invariants:
  - marking is idempotent: marking a `Present` record `Present`, or a `NoShow` record `NoShow`, is a no-op that returns `false` and raises nothing (INV-ATT-001)
  - `Present` and `NoShow` are mutually exclusive terminal outcomes: marking the opposite outcome is refused with `attendance.invalid_state_transition` (INV-ATT-002)
- Behaviors (present in code, with no production caller):
  - `Create`, `MarkPresent`, `MarkNoShow`
  - there is no correct/remove behavior
- Events:
  - `AttendanceMarked` (raised by `MarkPresent` and `MarkNoShow`, with the resulting status)
  - `NoShowRecorded`, `AttendanceRemoved` and `AttendanceCorrected` do **not exist**: a no-show is an `AttendanceMarked` whose status is `NoShow`, and nothing removes or corrects a record

### Aggregate: ActOccurrence — scope (DEC-364, #7393)
- `INullableTenantOwned` (DEC-364, slice (b) of #7393, #7930): stored as `TenantIdOrNull`, unique per (slot, tenant) with the key `NULLS NOT DISTINCT`; the `TenantId` view throws for an occurrence with no tenant. Built so that an independent teacher's class (a slot with no tenant, #4952) can get an occurrence. Its events and consumers are null-aware (slices (c), (d1)), and since slice (d) `ClassLifecycleSweeper` opens one for a venue-less practitioner-owned slot, **behind the default-off release flag `Release.Attendance.StudioLessOccurrence`** (until it is flipped the slot is skipped as before): the host part is the teacher themself (Pending until confirmed), the teacher conducts, there is no studio host to resolve. A consumer that needs a tenant skips it — the timeout seals it without visit consumption or a closed notification, the unclosed reminder does not fire — and its attendance is never written into a tenant CRM (INV-REL-002). The migration that made the column nullable refuses to roll back while such a row exists. The records of presence are the occurrence's own parts; no `AttendanceRecord` is born from it (DEC-145, DEC-364 4a). The other behaviours of the aggregate are described in `docs/architecture/domain/act-and-presence-blueprint.md`.

### Aggregate: ActOccurrence — self-attestation from an online join (DEC-233, #7369)
- **DEC-163 item 9 is narrowed:** opening a link outside FlowOS still creates no presence evidence, but entering an online class THROUGH FlowOS is the participant's own word. Booking's `OnlineJoined` (#7368) is consumed by a Web `IOutboxEventHandler` that calls `ActOccurrence.TrySelfAttestFromOnlineJoin`: `SelfAttestedAt` is set and `PresenceEvidence` reads `SelfAttested`. There is no new `CommitKind` (it says where a part came from, not who says it was present).
- It is a consumer's entry point, so every refusal is `false`, never a throw: a sealed or abandoned occurrence, a subject with no expected part, a part that already has `SelfAttestedAt` (redelivery is idempotent), and a part the host recorded as absent (the host's word is not overridden by opening a link; `ConfirmOwnPresence` refuses the same part with `act.non_fulfilment_not_self_correctable`, INV-ACT-009). The host's switch overrides it afterwards and `PresenceDisputed` is raised as for any self-attestation.

---

## Memberships

### Aggregate: Membership
- Purpose: entitlement lifecycle and usage constraints.
- Invariants:
  - membership cannot be used outside validity window
  - consumed visits cannot exceed allowance
  - suspend/resume transitions follow the table below
  - a participant's own cancellation after the studio's window takes one visit from the membership the booking was paid from, once per booking, nothing from an unlimited one (INV-MEM-018, DEC-420)
  - a membership sold on a first-visit plan starts its term at the first consumed visit, no later than N days after purchase; issued with the widest window, fixed by the first visit, never by a job (INV-MEM-017, DEC-419)
  - a membership issued from a plan with a pause allowance can be paused only while some of it is left, and a resume moves `ValidUntil` later by the days actually paused, capped at what was left (INV-MEM-016, DEC-418); no allowance = the old behaviour
  - a visit is drawn once per attendance (`AttendanceId` alone is the dedupe key — the aggregate checks it, and the unique index on `attendance_id` backs it across memberships)
- Behaviors:
  - create (issue) a membership — it is born Active and raises `MembershipActivated`; it may carry `SourcePlanId` (#10946): the kind it was issued or bought from, a label for the kinds list's «N активних» and never a live link — the terms are copies, so changing or withdrawing the kind changes nothing here; null for a typed «Свій варіант», a reward, a free class and every membership stored before the column
  - update its admin-editable details (plan name, visit balance, unlimited flag, validity window)
  - suspend / resume a membership (the code's names for the freeze/unfreeze this entry used to describe)
  - consume visit
  - there is no cancel behaviour and no cancel event
- Events:
  - MembershipActivated
  - MembershipSuspended
  - MembershipResumed
  - MembershipExtended
  - VisitConsumed
- Status transitions (#8676; the code raises `MembershipSuspended` / `MembershipResumed`; there is no Expired status or event — expiry is derived from `ValidUntil`, DEC-382, #8655):

  | From → operation | Result | Event / error key |
  |---|---|---|
  | Active → `Suspend(reason)` | Suspended | `MembershipSuspended` |
  | Suspended → `Suspend` | no-op (idempotent) | — |
  | Suspended → `Resume(now)` | Active | `MembershipResumed` |
  | any status → `Extend(newValidUntil, now)`, new day later than `ValidUntil` | same status, `ValidUntil` moved | `MembershipExtended` |
  | any status → `Extend`, same or earlier day | refused, nothing changes | `membership.extension_not_later` |
  | Active → `Resume` | no-op (idempotent) | — |
  | Suspended → `TryConsumeVisit` | refused | `membership.frozen` |
  | Suspended → `UpdateDetails` | allowed, stays Suspended | — |
  | Suspended → `IsValidOn` | false; selectable again after `Resume` | — |
  | any status, day after `ValidUntil` → `IsValidOn` / `HasLapsedOn` | false / true | — |

  Expiry keeps running while suspended: suspension does not move `ValidUntil` and `Resume` does not extend it, so a membership resumed after its last valid day is Active by status and unusable by `IsValidOn`. `Extend` (#7601, «Продовжити») is how paused or spent days are given back: it moves only the end, keeps the status (a suspended membership stays suspended until `Resume`) and revives a lapsed one, since expiry is read from `ValidUntil`. Neither transition touches `RemainingVisits` or the consumed visits.

### Aggregate: MembershipPlan
- Purpose: the reusable, priced, sellable catalog entry a `Membership` is issued from — a template, not a live parent (implemented #3729; supersedes the never-implemented `MembershipType` sketch this entry described).
- Invariants:
  - a count-based plan grants at least one visit; an unlimited plan holds the count at 0 (INV-MEM-004)
  - validity is at least one day and at most ten years, counted inclusively from the first day (INV-MEM-005)
  - a sellable plan has a positive price, held here and never on the issued `Membership` (INV-MEM-006)
  - the name fits its column, measured after trimming (INV-MEM-007)
- Behaviors:
  - create/update the sellable terms
  - withdraw from sale / return to sale — deliberately non-cascading: memberships already issued keep their own copied terms
  - derive the validity window and initial visit balance a `Membership` is issued with
  - set its pause allowance (`PauseDaysAllowed`, `int?`: null = no rule, 0 = no pause, 1–365 days; DEC-418) with `SetPauseAllowance`, separate from the other terms so an edit form that does not know it cannot clear it; copied plan → purchase → membership like every term
  - set when the term starts (`FirstVisitStartWithinDays`, `int?`: null = the purchase day, 1–60 = the first visit but no later than N days after purchase; DEC-419) with `SetFirstVisitStart`; copied plan → purchase → membership
  - declare what the plan «діє на» (#7409, DEC-241) — `PlanScope`, a bit set {Group=1, Individual=2, Online=4, EventsAndWorkshops=8, Offsite=16} replacing the old flag (`CoversIndividualSessions` is now its Individual bit; the migration maps the flag to Group|Individual, everything else to Group). A scope applying to nothing is refused (`membership.plan_scope_invalid`). Booking compares it with the class's areas — type (class/series → Group, individual → Individual, masterclass → EventsAndWorkshops) plus Online by format — and ANY shared area covers (`PlanScopes.Covers`), so a plan that covered an online group class before still does; refusal is `membership.does_not_cover_class` (`…_individual_session` for an individual one). Offsite is stored and not applied until the class has a place (#7346). The areas are copied plan → `MembershipPurchase` → `Membership` like every term, and — the older text —  copied plan → `MembershipPurchase` → `Membership` at issue time like every other term, so a later edit never changes what is already held. Booking honours it (#6812): an individual session draws only a membership that covers them — `GetUsableMembershipsQuery.ForIndividualSession` filters the choice, and `MembershipValidationAdapter` refuses a non-covering one with `membership.does_not_cover_individual_session` as a backstop. Whether a slot is individual is resolved server-side from the slot (`SlotFormatLookup`), never reported by the caller.
- Events:
  - MembershipPlanCreated
  - MembershipPlanUpdated
  - MembershipPlanActivated
  - MembershipPlanDeactivated

### Aggregate: TeacherMembershipPlan / TeacherMembership
- Purpose: the package a TEACHER sells in their own name (#9266, DEC-417, owner 2026-11-01). A teacher with no space has no tenant (DEC-011), so these are not `MembershipPlan` / `Membership` (those stay `ITenantOwned`); both are `IPlatformOwned`, owned by the teacher's `PlatformActorId` (`ActorId`) and carrying no `TenantId`. `TeacherMembership.StudentId` is the student's `PlatformActorId`, not a CRM `Client`.
- Invariants:
  - the sellable terms are judged by the same guard as a studio plan (INV-MEM-004…007), so the two kinds cannot drift
  - a withdrawn plan is not sold (`membership.plan_not_offered`); the membership copies visits and window at sale and never the price
  - a teacher's package is redeemed only on a class the same teacher owns (`membership.teacher_package_other_owner`, INV-MEM-015); a repeat for one attendance is a no-op
  - a studio's packages and a teacher's never cross the owner boundary (DEC-276 G1): they are separate aggregates, so no query over one reaches the other
- Behaviors: create a plan; sell it to a student (`Sell`); redeem a visit on the owner's own class (`TryRedeemVisit`); withdraw / return a plan to sale
- Events: TeacherMembershipPlanCreated, TeacherMembershipSold, TeacherMembershipVisitRedeemed (each carries the teacher's `PlatformActorId`)

### Aggregate: TeacherMembershipGift
- Purpose: a gift of a teacher's plan (#12603, DEC-426 item 3): `MembershipGift`'s twin, `IPlatformOwned` by the teacher's `PlatformActorId`, activated into a `TeacherMembership`. Shares `GiftCode`, `GiftState`, the buyer's texts and the last day with the space's gift.
- Invariants: one activation per gift; a gift past its date is not activated; an activated gift is never expired or refunded; `Expire` and `Refund` are idempotent
- Behaviors: issue after payment (`Issue`); activate; expire; refund; follow an account merge
- Events: TeacherMembershipGiftIssued, TeacherMembershipGiftActivated, TeacherMembershipGiftExpired, TeacherMembershipGiftRefunded (none carries the code or the recipient's name)
- Not yet built: the sale and payment that issue it, `/gift/{Code}` for it, the expiry sweep, the teacher's list, account-deletion erasure (later layers of #12603)

### Aggregate: MembershipPurchase
- Purpose: one client's attempt to buy one `MembershipPlan` online, from request to completion or cancellation (#3733). A separate aggregate, not a state of `Membership` (owner ruling on #3642, 2026-08-06): a purchase that never completes leaves no membership behind, so an unpaid entitlement can never sit in the table the booking path reads.
- Invariants:
  - only a plan that is on sale can be bought: `Request` refuses an inactive plan with `membership.plan_not_available`
  - the plan's terms (name, visits, unlimited flag, validity days, price, individual-session coverage) are snapshotted at request time; a later edit or withdrawal of the plan never changes what this purchase charges or grants
  - status is `Requested` → `Completed` or `Cancelled`, both terminal; persisted by ordinal (`Requested = 1`, `Completed = 2`, `Cancelled = 3`), append-only
  - `Complete(membershipId)`: a repeat with the same membership id is a silent no-op; a different id is refused with `membership.purchase_already_completed` (two memberships for one payment); a cancelled purchase is refused with `membership.purchase_cancelled`
  - `Cancel(reasonCode)`: idempotent on a cancelled purchase; a completed one is refused with `membership.purchase_already_completed` (undoing it is a refund, in Payments)
- Behaviors:
  - request a purchase against a plan
  - complete it with the id of the `Membership` created through the ordinary `Membership.Create` factory
  - cancel it with a reason code
- Events:
  - MembershipPurchaseRequested
  - MembershipPurchaseCompleted
  - MembershipPurchaseCancelled

---

## Payments

### Aggregate: Payment
- Purpose: financial state machine for transaction lifecycle.
- Invariants:
  - invalid state transitions rejected
  - duplicate webhook processing is idempotent
  - payment domain type is explicit (Client->Studio vs Studio->Platform)
- Behaviors:
  - create payment intent
  - mark pending/succeeded/failed/refunded
  - reconcile state
- Events:
  - PaymentCreated
  - PaymentSucceeded
  - PaymentFailed
  - PaymentRefunded

### Aggregate: StoredPaymentMethod
- Status: **Design ratified (DEC-067), persistence not yet implemented** — tracked under #2296, gated on
  security/compliance sign-off. #2272 ships only a `HasStoredPaymentMethodsQuery` stub returning `false`.
- Purpose: reusable, opaque authorization credential reference (card-on-file) a student saves for reuse.
  Sibling to `Payment`, not a variant of it — never holds funds or raw card data (payment-patterns.md
  PRINCIPLE-001).
- Invariants:
  - raw PAN/CVV/full expiry never accepted or persisted — only a provider-opaque token + masked display
  - `ProviderToken` never exposed via queries, DTOs, logs, or domain events
  - scoped to exactly one `(TenantId, PaymentClientId)` pair
  - `Revoke` is idempotent — repeat revoke on an already-`Revoked` method is a safe no-op
- Behaviors:
  - save (from provider tokenization webhook/callback, post signature-validation)
  - revoke
- Events:
  - StoredPaymentMethodSaved
  - StoredPaymentMethodRevoked

### Aggregate: DiscountCoupon
- Purpose: a percent off the client's next paid single class, given by a studio's reward rule (#8074, DEC-455). Tenant-owned; held by a CRM client.
- State: `Percent`, `SourceGrantId`, `IssuedAt`, `ExpiresAt` (90 days after), `OrderId` (the order it was spent on), `ReleasedAt`.
- Invariants: INV-PAY-042
- Behaviors: issue, redeem (when the order of a class is created, in the same save), release (that order was voided), reclaim (a voided order was reopened by a late payment), move to the surviving client of a merge. Erasing the client deletes it.
- Events: none — nothing reacts to a coupon.

### Aggregate: TenantPaymentPolicy
- Purpose: one row per tenant holding the studio's payment settings (the tenant is its identity). An absent row reads as the defaults, so a studio that never touched a setting behaves as before.
- State: `TimingPolicy` (#2949, booking payment timing), `CashAccepted` (DEC-260 D23-K7, «приймаємо готівку», default **true**), `RefundDestination` (DEC-260 D23-K8, «Куди повертаємо», default `SameWay`; `Cash` — persisted by ordinal, append-only).
- Invariants:
  - `RefundDestination` is one of the defined values (`payment.refund_destination_invalid`)
  - a stored way is never invalidated by another setting: choosing `Cash` while cash is off is allowed, and the choice is resolved at refund time
- Behaviors (commands `SetCashAccepted`, `SetRefundDestination`; query `GetTenantPaymentSettings`):
  - `RefundWay.Resolve(chosen, cashAccepted, wholePayment)` — the chosen way is honoured, or the refund goes `SameWay` with a typed reason: `payment.refund_way_cash_not_accepted` (cash is off) or `payment.refund_way_cash_whole_payment_only` (a cash refund is one fact against the payment, so a part of it goes the way the charge came)
  - `RefundByChosenWayCommand` — «Повернути» of a refund-owed payment by that way. `Cash` records the attestation (`MarkRefundedManually`, reference `cash`, no provider call); `SameWay` is `SettleRefundCommand` unchanged (DEC-094 rule 1). A payment the host took by hand (`AcceptedAt` set on a `Charge` or `Cash` row, #11619) never went through a provider: under either setting it is recorded with `MarkRefundedManually` — reference `cash` when the cash way applies, else the way it was taken — only as a whole remainder (`payment.refund_amount_invalid` for a part). The result carries the way taken and the fallback reason, if any.
- Events: none (a setting, not a fact about money).

### Aggregate: Invoice
- Purpose: billing document state for payable obligations.
- Invariants:
  - invoice consistency with payable reference
- Behaviors:
  - issue invoice
  - mark settled/voided
- Events:
  - InvoiceIssued
  - InvoiceSettled

---

## Notifications

### Aggregate: NotificationRequest
- Purpose: track delivery intent and result safely.
- Scope: `INullableTenantOwned` (DEC-366) — a class with no studio has no tenant to send its reminder and closed-class email under. Stored as `TenantIdOrNull`; the `TenantId` view throws for a request with no tenant. A null tenant is legal only with an `actor:` recipient (slice d). **Built: the nullable tenant, the migration and both unique indexes `NULLS NOT DISTINCT` (#7955); the events and by-recipient readers (#7956); `Create` and `RequestNotificationCommand` accept a null tenant for an `actor:` recipient and refuse a `client:` one with `notification.studio_less_requires_actor_recipient`, and the delivery side (Mark commands, the e-mail, Telegram, Messenger and digest workers) handles one (#7957). The two producers — the unclosed-class reminder and the closed-class prompt — request one for a class with no studio, in the teacher's name (#7958), but only once a studio-less occurrence exists, which needs `Release.Attendance.StudioLessOccurrence` on.** A studio's Telegram and Messenger bindings need a studio, so a request with no studio on those channels is Undeliverable (`recipient_has_no_address`) — the platform Messenger bot excepted. The studio-scoped readers never return one — it is the recipient's.
- Invariants:
  - same business event should not produce unintended duplicate delivery
  - valid channel/template selection required
- Behaviors:
  - request notification
  - prepare payload
  - mark sent/failed/retried
  - scrub a subject (a CRM client was erased, #8685): the name becomes a dash, `Note` and the `SubjectClientId` marker go; the recipient stays
  - deleted after 12 months by the retention sweep (#8685)
  - anonymise (a deleted account, #8685): the recipient becomes `erased:<own id>`, the parameters and the provider correlator are cleared; a row whose delivery is still in flight is left alone; idempotent
- Events:
  - NotificationRequested
  - NotificationSent
  - NotificationFailed

### Aggregate: ActionItem
- Purpose: «Потребує дії» — a thing a person has to do (mark attendance, take a refund owed, take a freed seat); the source of the inbox's open actions.
- Scope: `INullableTenantOwned` (DEC-361) — a person with no studio has no tenant. Read by the recipient's refs, never by the reader's tenant claim.
- Invariants:
  - unique per (tenant, recipient, type, subject kind, subject id), also when the tenant is null (`NULLS NOT DISTINCT`)
  - the recipient is a person (`actor:`), the identity a studio holds for them (`client:`) or **the space** (`space:<tenantId>`, D24-Q9a): a studio-level item is one item for the space, shown on read to whoever the people-of-a-space contract names; a space item's tenant is the space (`action_item.space_recipient_tenant_mismatch`)
  - an item with no tenant goes only to an `actor:`: a `client:` recipient needs the studio that holds the client (`action_item.studio_less_requires_actor_recipient`, #8690, as DEC-366 for a notification request)
  - a recipient and a subject are required (`action_item.recipient_required`, `action_item.subject_required`)
  - resolving looks an item up by type, subject kind and subject id, **with no tenant**, by the owner's decision of 2026-12-15 (#8690): the subject id is a globally unique id of the thing the event is about, the callers are internal events that carry no studio of their own, and a studio-less person's item has none to give. A tenant parameter would change every caller and mean nothing for that person
  - the deadline is not before the moment the item becomes visible (`action_item.deadline_before_visible`)
  - a closed item never reopens: `Done` and `Expired` are terminal, closing twice changes nothing
  - for `RefundOwed` only, `VisibleFrom` is when the obligation arose, and a later obligation on the same payment replaces the closed item with a new one (#12322): the old row is removed, never reopened, and a redelivery of the same or an earlier obligation changes nothing. The same holds for the closing side (#12331): a return or a credit closes only an item whose obligation arose no later than the event itself, so a redelivered return of an earlier obligation leaves the later one open
- Behaviors:
  - create; resolve (the resolution event arrived); expire (the deadline passed); is visible at a moment (`VisibleFrom` reached and still open)
  - reassign the recipient — only the account merge does it: the retired account's items move to the survivor, and one the survivor already holds is removed instead (DEC-137 §4, DEC-388)
- Events: `ActionItemChanged` (#8467) — raised on open, resolve and expire (`Change` = `Opened`/`Resolved`/`Expired`), carrying the recipient ref and no data a screen could render. A Web outbox handler publishes the live signal of the same name (ADR-0026): to the person for an `actor:`/`client:` item, to the studio's tenant scope for a `space:` item.

### Aggregate: PushSubscription
- Purpose: a person's Web Push subscription for one device (#7454, DEC-264).
- Scope: `IPlatformOwned` — a `PlatformActorId`, never a tenant.
- Account merge: **dropped** for the retired account; the survivor's are untouched (DEC-137 §4, DEC-388).

---

### Aggregate: PlatformCountdownPreference
- Scope: `IPlatformOwned`, keyed by the person — no `TenantId` (DEC-234)
- One value: how long before a class «Актуальне» starts the countdown — off, 15, 30 or 60 minutes; 60 when unset (DEC-273). A display setting: it moves no action and no reminder
- Commands: set the threshold (writing the held value changes nothing)
- Events: PlatformCountdownPreferenceUpdated

## Conversations

Scope: **no marker** — a conversation has a person on one side and a person or a space on the other (ADR-0025, DEC-262 item 9, DEC-360). A space reads it by participant, never by a global query.

### Aggregate: Conversation
- Purpose: the thread between two parties and the read state of each; one per unordered pair, the pair stored in a canonical order.
- Parties: `ConversationParty = Person(PlatformActorId) | Space(TenantId)`; never a space with a space, never a party with itself.
- Invariants:
  - exactly two distinct parties, not space–space (`conversations.invalid_parties`)
  - a message is written by a party of the pair, as itself or — for a space — by a person on its behalf (`conversations.not_a_participant`)
  - no message without a basis for the right to write (`conversations.no_basis`); the basis is decided by the caller from the two kernel contracts, by the kinds of the parties
  - an erased participant makes the thread read-only, checked before the basis (`conversations.participant_deleted`, D24-Q7)
  - the read mark moves forward only; for a space it is one mark for the space (Q2)
  - each party may block the other side for itself (#14135, DEC-460): the other side's message is refused as `conversations.not_delivered`, the blocker's own as `conversations.blocked_by_you`, both after the basis; «Підтримка FlowOS» is not blocked (`conversations.support_cannot_be_blocked`)
- Behaviors:
  - start; send (returns the stored `Message`); mark read; block / unblock the other side; mark a participant erased
- Events:
  - ConversationStarted
  - ConversationRead

### Storage (schema `conversations`)
- A party is **one column**, `Kind:Id` (`Person:…` / `Space:…`), not a complex property: EF cannot index the members of a complex property, and «one conversation per unordered pair» is a **unique index on `(party_a, party_b)`** the model snapshot can see, with the pair stored in the canonical order.
- A first send that loses the race on that index throws `ConversationPairAlreadyExistsException` after discarding what the save was about to write — the pending rows **and the outbox rows the interceptor drained for them** — and the caller sends into the winner.
- `messages.text` is unbounded `text`; the limit lives in the domain. A page is «newest first, strictly older than a cursor `(sent_at, id)`»; the outbox event of a conversation carries no tenant (a marker-less aggregate, DEC-360).

### Aggregate: MessageReport
- Purpose: a complaint of a person about a message, or about the other side of a conversation (#14135, DEC-460). Scope: `IPlatformOwned` — it belongs to the person who sent it, also when they acted for a space.
- Invariants:
  - only a party complains (`conversations.not_a_participant`), only about the other side, never about its own message, a message of another conversation or «Підтримка FlowOS» (`conversations.report_invalid`)
  - a reason from the list (`conversations.report_reason_required`); details up to 1000 characters (`conversations.report_details_too_long`), written into the support thread and not kept here
  - it holds no copy of the message: an erased message is gone from the desk too
- It never changes and raises no event; the message it writes into the support thread does. Erasing the person deletes the complaints they sent; the export lists them.

### Aggregate: Message
- Purpose: one message, its own root because a thread is read a page at a time (A0 note, 4.1).
- Invariants:
  - **erasure (D24-Q7, D38-D1, #7845):** when its author's account is deleted, a message written on that person's OWN behalf is **redacted** — the text is removed (`IsRedacted`), the record stays: when, by whom (an account reference without a name), on behalf of whom. What a person wrote **for a space** is the space's and is not redacted; the thread of the deleted participant becomes read-only (`Conversation.MarkParticipantErased`)
  - immutable; text trimmed, not empty, at most 2000 characters (Unicode text elements) and 8000 UTF-16 units (`conversations.message_empty`, `conversations.message_too_long`, D24-Q8)
  - the author — always a person — is always stored; on behalf of a space it is whoever wrote for it (DEC-257, D24-I4)
  - **context (#7865, D24-C1, D24-Q3):** a message may carry what it is about — `MessageContext`, a `Kind` (a lower-case slug, at most 32 characters, `"class"` first) and an `Id`. The sender sets it (the class sheet, «Написати записаним»); Conversations **stores it and never resolves it** (it references only the kernel), and Web draws the card. A malformed kind or an empty id is `conversations.context_invalid`; an unknown kind is not this module's to refuse. Stored in two nullable columns, `context_kind` and `context_id`. It goes with the text when the message is redacted — the class a person wrote about is part of what they wrote
- Events:
  - MessageSent (names the people, never the body; carries personal data). Carries the `Context` too when there is one — not text, optional and trailing, so an event written before the field existed deserialises with none


### Aggregate: UserMessageTemplate
- Purpose: a text a person or a space keeps to start a message from — a DRAFT: choosing one puts its text in the input field to be edited and sent as an ordinary message; it never sends anything (D24-C3, DEC-262 item 12, DEC-363).
- Scope: **no marker** — the owner is a `ConversationParty` (`Person` or `Space`), as a conversation's parties are. A space's templates are what its owner and administrators see; every read and write is by owner.
- Invariants:
  - an owner, a title and a body; the title trimmed, not empty, at most 60 signs (`conversations.template_title_empty`, `conversations.template_title_too_long`)
  - the body is what a message may be — trimmed, not empty, at most 2000 characters and 8000 UTF-16 units (`conversations.message_empty`, `conversations.message_too_long`) — so a draft can always be sent as it stands
  - a substitution is `{{key}}` with `key` one of `name`, `space`, `class`, `time`; any other is refused when SAVED (`conversations.template_substitution_unknown`); double braces that are not a token are plain text
  - **reading does not re-validate:** a stored body is read as it was saved (`TemplateBody.FromStored`), so a key that later leaves the list never makes a template unreadable; only create and edit validate
  - a title is unique per owner, compared without case (`conversations.template_title_taken`; the database's unique `(owner, title_key)` index is the last word); an owner keeps at most 50 (`conversations.template_limit_reached`)
  - a template of another owner is not found (`conversations.template_not_found`) — the same answer as a missing one
  - **erasure (D24-Q7):** a deleted account deletes the templates it owned; a space's stay
- Behaviors: create; edit (title and body together; a failed edit changes nothing); delete; fill (substitutions the context knows are put in, an unknown one stays as written)
- Events: none — nothing subscribes to a draft being saved.

### Storage (schema `conversations`, table `user_message_templates`)
- The owner is **one column**, `Kind:Id`, as a conversation's party is (`PartyColumn`); the unique index `ux_user_message_templates_owner_title` is on `(owner, title_key)`, `title_key` being the lower-cased title. `body` is unbounded `text`; the limits live in the domain.

---

## Commerce

### Aggregate: Order
- Purpose: commerce purchase lifecycle.
- Invariants:
  - order totals and state transitions remain consistent
  - paid state only after valid payment confirmation
- Behaviors:
  - create order
  - mark paid
  - cancel order
  - fulfill order
- Events:
  - OrderCreated
  - OrderPaid
  - OrderCancelled
  - OrderIssued (Shop, #7334: a confirmed order is handed over once; `Product.LowStockThreshold` flags «running low» on the read, `IsLowStock`)
  - OrderFulfilled

### Aggregate: GiftCertificate
- Purpose: issue/redeem/expire value certificate.
- Invariants:
  - certificate cannot be redeemed after expiry
  - double redemption prevented
- Behaviors:
  - issue certificate
  - redeem certificate
  - expire certificate
- Events:
  - GiftCertificateIssued
  - GiftCertificateRedeemed
  - GiftCertificateExpired

---

## Gamification

### Aggregate: ChallengeProgress
- Purpose: track challenge completion progress.
- Invariants:
  - progress cannot exceed defined completion logic without transition
- Behaviors:
  - update progress
  - complete challenge
- Events:
  - ChallengeCompleted

### Aggregate: ClientAchievement
- Purpose: achievement unlock lifecycle.
- Invariants:
  - achievement unlock is unique per client-achievement key — since DEC-154, per (tenant, subject kind, subject id, type), where the subject is a CRM client or a platform actor and the tenant is present iff it is a client
- Behaviors:
  - unlock achievement
- Events:
  - AchievementUnlocked

### Aggregate: RewardGrant
- Purpose: grant benefits tied to achievement/challenge logic.
- Invariants:
  - reward grant is idempotent per qualifying business fact — since DEC-154, per (tenant, subject kind, subject id, source)
  - a grant is the redemption of a priced reward OR the outcome of an owner's rule, never both and never neither (#7397)
  - a rule's grant is never taken back (only an active enrollment can be withdrawn, and the badge is given at completion — DEC-369 addendum)
- Behaviors:
  - grant reward
  - grant a badge from a rule
- Events:
  - RewardGranted
  - RuleRewardGranted

### Aggregate: RewardRule
- Purpose: an owner's rule «за що → що» — a trigger, a threshold, and what it gives (#7397, DEC-248, DEC-369).
- Scope: `INullableTenantOwned` with a `RewardOwner` (Studio | Practitioner); the tenant is derived from the owner.
- Invariants:
  - only the owner creates, edits or deactivates it; another owner's rule is «not found»
  - the trigger is one an owner may choose and one something evaluates; a trust signal is never a trigger
  - the kind is one the owner's kind may give (a teacher with no studio: points and badges)
  - the threshold and value fit the trigger and the kind; a badge rule carries its badge and nothing else does
  - the trigger and the kind never change after creation
- Behaviors:
  - create
  - update (threshold, value, badge)
  - deactivate (idempotent)
  - move owner on account merge (a teacher's rule only)
- Events:
  - RewardRuleCreated
  - RewardRuleUpdated
  - RewardRuleDeactivated

### Aggregate: AttendedVisit
- Purpose: one class a subject attended, as Gamification records it — what the counting triggers count («N attendances», and the streak
  of #7335) (#7398, DEC-248 item 8). Gamification's own state built from Attendance's events; it holds no part and no signal.
- Scope: `INullableTenantOwned` with a `RewardOwner` — the owner of the CLASS (the slot's owner, a teacher's class in a studio hall
  included); the tenant is derived from it, and the subject pairs with it (a studio's CRM client, a teacher's platform actor).
- Invariants:
  - one visit per (tenant, subject kind, subject id, `occurrence:<id>:<subject>`) — a NULLS NOT DISTINCT unique key
  - presence only: a Student who was Present at a sealed class; never the teacher or the host, never a trust signal (RES-007)
  - a presence corrected away voids the visit and a correction back reinstates it; a void counts for nothing, and what a rule already
    gave is never taken back
- Behaviors:
  - record
  - void / reinstate (idempotent; row version `xmin`, ADR-0029)
  - move subject / move owner on account merge (a platform actor only)
- Events: none — the visit is a projection of Attendance's own events, and those are what the data export describes.

---

## Leasing

### Aggregate: RentCharge
- Purpose: the obligation a teacher owes a studio for hall time; FlowOS RECORDS it and never moves the money (DEC-096).
- Invariants:
  - one charge per occurrence (`OccurrenceRef`), held by a unique index; an amount of zero is no charge
  - `Due` is left once: Settled (by the landlord), Waived, or Cancelled
  - the late-cancellation mark does not change the status: a charge cancelled late stays Due, carries `LateCancelledAt` and `LateCancellationReasonCode`, and the mark survives Settle and Waive (D18-LC, DEC-237, #7387)
- Behaviors:
  - record (per class, `slot-<id>`, under a proposed lease) · record for a rental (`rental-<requestId>`, once, at confirmation, for the price snapshot) · settle · waive · cancel · mark late-cancelled
- Events:
  - RentChargeRecorded, RentChargeSettled, RentChargeWaived, RentChargeCancelled, RentChargeLateCancelled

### Aggregate: HallRentalRequest
- Purpose: a teacher asks for a window of a studio's hall; the studio confirms, declines, or the hall's terms confirm it (#7337, DEC-228 item 1).
- Invariants:
  - `Pending → Confirmed / Declined / Cancelled`; Cancelled from Pending or Confirmed; anything ended is final
  - a window that has begun can be neither requested nor confirmed; the lease's six-month horizon applies at the door
  - the request is made only inside the terms' «Години для оренди» (`RentalHours`, per weekday, read on the studio's clock; a window across midnight is not covered; a studio with no hours offers nothing) — otherwise `hall_rental.window_outside_rentable_hours` (DEC-362 B-2)
  - confirming records the price snapshot and the lease it created; no other CONFIRMED request of the hall overlaps the window (decisions about one hall are serialised)
- Events:
  - HallRentalRequested, HallRentalConfirmed, HallRentalDeclined, HallRentalCancelled

---

## Learning Paths

### Aggregate: LearningPath
- Purpose: a plan of steps a teacher or a studio offers; students are enrolled into it (DEC-146, DEC-246).
- Invariants:
  - owned by a studio or by a teacher as a person (`INullableTenantOwned`); a slug is unique per owner
  - `Form` is `PathForm {Steps, Levels, Hours}` (D20-L1, DEC-246), set at creation and **fixed from the first enrolment** — `ChangeForm` after `FirstEnrolledAt` is refused with `learning_path.form_locked`; `Enrollment.Enrol` stamps `FirstEnrolledAt` on the plan, and the plan's `xmin` row version makes a form change and a first enrolment unable to both commit (ADR-0029; the loser's command runs again on the winner's state)
  - what a form carries is validated in `PathFormSpec`: Levels — 2 to 12 distinct names of at most 60 characters, ordered; Hours — a goal of 1 to 60 000 minutes; Steps — nothing. A plan from before the form existed is `Steps`
  - published only with at least one step
  - a step binds to a discipline (`DisciplineKey`, #7392) and, optionally, to a recurring series (`PathStep.SeriesId`, D52-J4, DEC-246 item 3): `SetStepSeries` binds or unbinds it, an empty id is refused with `learning_path.step_series_invalid`, and the discipline stays beside it so unbinding falls back to closing by the discipline. A step with a series is closed only by a class of that series (the class's `RecurrenceGroupId`; when set it is the whole rule — a class of the same discipline outside the series does not close it, `StepSeriesTests`); a step with no series still closes by its discipline; one class closes at most one step in one plan and a redelivery closes nothing. Completed steps stay completed when the binding changes
- Events:
  - LearningPathCreated, LearningPathPublished, LearningPathUnpublished, LearningPathArchived, LearningPathStepAdded, LearningPathStepRemoved, LearningPathStepsReordered, LearningPathOwnerMovedOnMerge

### Aggregate: Enrollment
- Purpose: one student's progress through one plan; carries a snapshot of the plan's owner and form, which cannot go stale because both are fixed once an enrolment exists.
- Invariants:
  - `Active → Completed / Withdrawn`; completes when every required step is done
  - **levels** (Levels plans): `LevelIndex` starts at 0 and the teacher raises it with `RaiseLevel(to)` — the target must exist on the plan (`enrollment.level_out_of_range`) and be above the current one (`enrollment.level_not_higher`), so levels only go up and the first is the floor; refused on a plan that has no levels (`enrollment.path_form_not_levels`)
  - **completion** (DEC-444): an enrolment completes when every required step is done and, on an Hours plan, `HoursMinutes` has reached `HoursGoalMinutes` (a snapshot taken at enrolment, like `Form`); the check runs when a step is completed and when hours are recorded. Enrolments completed before the rule stay completed
  - **hours** (Hours plans): `RecordHours(occurrence, minutes)` adds the minutes of one attended class — 1 to 1 440 (`enrollment.hours_minutes_out_of_range`), once per occurrence (a redelivery returns false and adds nothing); the total `HoursMinutes` is the sum of `HoursEntry` rows keyed by (enrolment, occurrence), so two classes recorded together both land and a repeated one is refused by the key; refused on a plan that does not count hours (`enrollment.path_form_not_hours`)
  - `RaiseLevel` needs an `Active` enrolment; `RecordHours` refuses only a `Withdrawn` one (`enrollment.not_active`) — a `Completed` enrolment keeps counting hours past the goal
- Events:
  - StudentEnrolled, StepCompleted, EnrollmentCompleted, EnrollmentWithdrawn, EnrollmentMovedOnMerge. `RaiseLevel` and `RecordHours` raise none yet: nothing consumes a level or an hour — add the event with its first consumer.

---

## Automation

### Aggregate: WorkflowExecution
- Purpose: track automation execution outcome.
- Invariants:
  - workflow execution state machine is consistent
  - retried execution retains correlation identity
- Behaviors:
  - trigger workflow
  - complete workflow
  - fail workflow
- Events:
  - WorkflowTriggered
  - WorkflowCompleted
  - WorkflowFailed

---

## Relationships

This file lists one aggregate of the module so far; the others (`StudentProfile`, `TeacherStudentEdge`, `FollowEdge`, `CollaborationRecommendation` …) are described in `invariants.md` (INV-REL-*) and `.tmp/flowos/diagrams/modules/Relationships.mmd`.

### Aggregate: ContactRequest
- Purpose: a space or a teacher asks a person who keeps their contact closed to open it («Попросити контакти», DEC-422, D52-V3, #11042).
- Scope: platform-scoped, `IPlatformOwned` — the person asked owns it (`ActorId`). The asker is a `ContactAskerRef` (Space or Teacher, a Guid), never a `TenantId`. No tenant filter protects a read by the asker, so the Web layer proves the right to ask and to read.
- Invariants:
  - the same asker may not ask the same person again until 30 days after the latest decline (INV-REL-015, enforced by the handler through `EnsureMayAsk`)
  - one open request at most per asker and person (partial unique index, persistence layer)
  - nobody asks themselves; the reason is at most 500 characters
  - an answer is legal only from Open; «Відкрити» needs at least one channel
  - an open request nobody answered in 30 days (`ExpiresAfter`) expires; there is no withdrawal (owner, D52-X7a)
- State machine: `Open → Opened | Declined | Expired`
- Behaviors:
  - ask (with an optional reason)
  - open (the person chooses the channels)
  - decline («Не зараз»)
  - expire (the sweep, after 30 days without an answer; no answer time is recorded, no waiting time follows)
  - anonymise the requester when their account is erased
- Domain events:
  - ContactAsked
  - ContactAskOpened
  - ContactAskDeclined
  - ContactAskExpired

## Cross-Aggregate Policies

- Do not share internal entity state directly across contexts.
- Use published events/contracts for cross-context reactions.
- Keep payment aggregates separate from membership entitlement aggregates.
- Keep booking and attendance aggregates separate.
- Keep commerce order aggregate separate from payment processor logic.

## Tenant and Audit Requirements

- Tenant-owned aggregates must include tenant context in events.
- Critical transitions should be auditable with actor/time/correlation context.

## Open Questions for Refinement

- Booking capacity invariant ownership split: Scheduling vs Booking final authority.
- Waitlist promotion rule standardization per tenant.
- Membership freeze/cancel and refund coupling policy.
- Gift certificate partial redemption behavior model.
- WorkflowExecution granularity across Hangfire vs n8n orchestration.
