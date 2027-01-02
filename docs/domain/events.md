# Domain Events Catalog

Trace ID: TRC-DOMAIN-EVENTS-001


Purpose: classify and document key events by bounded context.

Event rules:
- Facts in past tense.
- Immutable.
- Include `TenantId` where applicable.
- No localized text payloads.
- No unnecessary internal aggregate state leakage.

## Platform

### TenantCreated
- Classification: Platform Event
- Description: New tenant boundary established.
- Producer Context: Platform / Tenancy
- Consumer Contexts: Identity & Access, CRM, Scheduling, Payments, others
- Required Data: TenantId, TenantKey/Slug, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: deduplicate by TenantId + creation sequence

### TenantActivated
- Classification: Platform Event
- Description: Tenant moved to active operational state.
- Producer Context: Platform / Tenancy
- Consumer Contexts: Identity & Access, Scheduling, Payments, Notifications
- Required Data: TenantId, ActivatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: ignore repeated activation with same effective state

### TenantSettingsConfigured
- Classification: Platform Event
- Description: Required tenant configuration set updated.
- Producer Context: Platform / Tenancy
- Consumer Contexts: Payments, Notifications, Integrations
- Required Data: TenantId, SettingsScope, ChangedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: versioned settings change token

### DataExportRequested
- Classification: Platform Event
- Description: An authenticated user requested an export of their own account data (#2144). Since #4619 this event is what STARTS fulfillment: the dossier is assembled from the personal-data projection, stored, and a delivery link is minted and sent. The platform administrators are still alerted on the same event, because the manual path remains the fallback whenever the automated one fails.
- Producer Context: Platform / Privacy
- Consumer Contexts: Web composition — `DataExportRequestedNotificationHandler` (admin alert, #3883) and `BeginDataExportPackageAssemblyHandler` (assembly + handover, #4619)
- Required Data: PlatformActorId (ActorId), PrivacyRequestId, RequestedAtUtc
- Tenant Requirements: none — platform-scoped, no TenantId (a user's account spans tenants)
- Idempotency Considerations: INV-PRIV-001 prevents a second `Requested` row per (ActorId, RequestType), so this event cannot fire twice for the same open request — but the OUTBOX delivers at least once, so the assembling consumer checks for an existing package before it assembles anything, and a unique index on `privacy_request_id` is the backstop

### DataExportPackageBuilt
- Classification: Platform Event
- Description: A dossier was assembled, stored under an opaque key, and a delivery link was minted for it (#4617).
- Producer Context: Platform / Privacy (`DataExportPackage`)
- Consumer Contexts: none — deliberately. The link's TOKEN is minted inside `Build`, returned once to its caller and never carried on this event or exposed by any read surface, so a consumer of this event could not address the link it announces. The message carrying the link is sent by the handler that built the package.
- Required Data: PlatformActorId (ActorId), DataExportPackageId, PrivacyRequestId, ArtifactReference, BuiltAtUtc
- Tenant Requirements: none — platform-scoped; the dossier spans every tenant the actor takes part in
- Idempotency Considerations: `Build` refuses a second call outright — a second archive would orphan the first while a live link still addressed it

### DataExportPackageDelivered
- Classification: Platform Event
- Description: The notification carrying the link was accepted by its transport, which per the owner ruling on #4539 is what "delivered" means — not that the person opened it (#4617).
- Producer Context: Platform / Privacy (`DataExportPackage`)
- Consumer Contexts: Web composition — `CompletePrivacyRequestOnPackageDeliveryHandler` (#4619), which completes the `PrivacyRequest` with `resolvedBy = system:data-export` and the untokenised portal link as its artefact reference
- Required Data: PlatformActorId (ActorId), DataExportPackageId, PrivacyRequestId, ArtifactReference, DeliveredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: `RecordDelivered` is a no-op on a repeat, and `PrivacyRequest.Complete` refuses a second resolution (`privacy.request_already_resolved`), which the consumer swallows — an operator who finished the same request by hand keeps their record

### DataExportPackageFailed
- Classification: Platform Event
- Description: Assembly, storage, or delivery did not work, and the request goes back to a human (#4617).
- Producer Context: Platform / Privacy (`DataExportPackage`)
- Consumer Contexts: none — and the absence is the mechanism. This aggregate cannot reach `PrivacyRequest`, so a failed package leaves the request untouched, open, and in the operator queue with a reason naming what went wrong.
- Required Data: PlatformActorId (ActorId), DataExportPackageId, PrivacyRequestId, Reason, FailedAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: `Fail` is a no-op on a repeat and on an already-Delivered package, so a late failure cannot un-discharge an obligation that was met

### DataExportLinkConsumed
- Classification: Platform Event
- Description: The delivery link was presented and one of its uses spent — the access audit trail (#4617).
- Producer Context: Platform / Privacy (`DataExportPackage`)
- Consumer Contexts: none yet
- Required Data: PlatformActorId (ActorId), DataExportPackageId, PrivacyRequestId, UseCount, ConsumedAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: the use count is held by an `xmin` optimistic-concurrency token, so two simultaneous downloads cannot both write the same successor

### ReleaseNotePublished
- Classification: Platform Event
- Description: A release window's changelog was published — the app found `docs/changelog/<YYYY>-W<WW>.md` in the deployed image that it had not published before and persisted a `ReleasePublication` (#6976, `docs/process/project-management/changelog.md`). A baseline run records existing windows silently and raises nothing.
- Producer Context: Platform / Releases (`ReleasePublication`)
- Consumer Contexts: Notifications (role-scoped in-app release note — `ReleaseNotePublishedNotificationHandler`, behind the default-off `Release.Delivery.ReleaseNotifications` flag, #6976); Platform / Feedback (the submitter "released" note, #6977 follow-up)
- Required Data: ReleasePublicationId, WindowId (`YYYY-Www`), Audiences (lower-case names: practitioner, studio, client), IssueNumbers (FlowOS issue numbers of the window), PublishedAtUtc
- Tenant Requirements: none — platform-global (`IPlatformGlobal`)
- Idempotency Considerations: `WindowId` is unique, so a window is published once however many times or on however many instances the app starts; consumers dedupe on WindowId

### AccountDeletionRequested
- Classification: Platform Event
- Description: An authenticated user requested deletion of their own account (#2144). No fulfillment happens on this event in this pass — recorded for audit/ops follow-up only.
- Producer Context: Platform / Privacy
- Consumer Contexts: none yet (ops-manual fulfillment; same deferred-notification note as DataExportRequested)
- Required Data: PlatformActorId (ActorId), PrivacyRequestId, RequestedAtUtc
- Tenant Requirements: none — platform-scoped, no TenantId
- Idempotency Considerations: INV-PRIV-001 prevents a second `Requested` row per (ActorId, RequestType)

### PractitionerIntegrationConnected
- Classification: Platform Event
- Description: A practitioner completed OAuth for a personal external integration (e.g. Google Calendar); the credential is now stored encrypted (#4414).
- Producer Context: Practitioner (PractitionerIntegration aggregate)
- Consumer Contexts: none yet (Feature #4399's sync jobs, filed separately, will consume this once built)
- Required Data: PlatformActorId (ActorId), PractitionerIntegrationId, Provider, OccurredAt
- Tenant Requirements: none — platform-scoped, no TenantId; the connection follows the practitioner across every StudioCollaboration
- Idempotency Considerations: one PractitionerIntegration row per (ActorId, Provider), enforced by a database unique constraint — repeated OAuth completion for an already-Connected pair is rejected by the aggregate's state-machine guard, not by this event

### PractitionerIntegrationRevoked
- Classification: Platform Event
- Description: A practitioner's personal external integration was revoked, either by the practitioner or by GDPR erasure; the stored credential is cleared (#4414).
- Producer Context: Practitioner (PractitionerIntegration aggregate)
- Consumer Contexts: none yet (a future GDPR-erasure consumer for the credential-delete side, and Feature #4399's sync jobs to cancel in-flight syncs, are filed separately)
- Required Data: PlatformActorId (ActorId), PractitionerIntegrationId, Provider, OccurredAt
- Tenant Requirements: none — platform-scoped, no TenantId; no studio (even an active collaborator) has visibility into this event
- Idempotency Considerations: `Revoke()` is idempotent from `Disconnected` (a safe no-op), so a retried GDPR-erasure sweep cannot fire this event twice for the same integration

### PractitionerCalendarSyncCompleted
- Classification: Application Event (cycle-level, not an aggregate event)
- Description: One push-sync adapter-call attempt or one pull-sync run against a practitioner's personal Google Calendar completed (#4436). Summarizes the outcome — sessions pushed, busy blocks detected, conflicts detected — separate from `PractitionerIntegration`'s own state-transition events (`Connected`/`Degraded`/etc).
- Producer Context: Practitioner (push-sync outbox consumers from #4434, pull-sync scheduled job from #4435)
- Consumer Contexts: none yet — written to the outbox for future consumption (e.g. a practitioner-facing sync-status surface); not atomic with the `PractitionerCalendarSyncRecord`/`PractitionerCalendarBusyBlock` save it describes (accepted gap, no consumer depends on that today)
- Required Data: PlatformActorId (ActorId), PractitionerIntegrationId, SessionsPushed, BusyBlocksDetected, ConflictsDetected, OccurredAtUtc
- Tenant Requirements: none — platform-scoped, no TenantId; a sync cycle can span sessions across every studio the practitioner collaborates with
- Idempotency Considerations: none required — a cycle-outcome fact, not a state transition; a retried cycle simply produces another completed event for that cycle

### PractitionerCalendarSyncFailed
- Classification: Application Event (cycle-level, not an aggregate event)
- Description: One push-sync adapter-call attempt or one pull-sync run against a practitioner's personal Google Calendar failed (#4436).
- Producer Context: Practitioner (push-sync outbox consumers from #4434, pull-sync scheduled job from #4435)
- Consumer Contexts: none yet — written to the outbox for future consumption; see `PractitionerCalendarSyncCompleted` for the same non-atomicity note
- Required Data: PlatformActorId (ActorId), PractitionerIntegrationId, Reason, OccurredAtUtc
- Tenant Requirements: none — platform-scoped, no TenantId
- Idempotency Considerations: none required — a cycle-outcome fact; `Reason` is a diagnostic string, never the personal event content it may reference (privacy invariant, google-calendar-blueprint.md)

### DocumentSigningRequested
- Classification: Platform Event
- Description: A qualified-signature workflow was opened for one document — the one-time licence contract, or a recurring Акт приймання-передачі for a confirmed subscription invoice (#4507, #5354). Signing FOLLOWS payment and never gates it — access opens on payment; this event starts the paper-trail workflow afterward.
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate)
- Consumer Contexts: none yet — the outbox-consumer wiring off `SubscriptionInvoiceSettlementConfirmed` that would open a request per confirmed invoice is a separate, not-yet-filed follow-up (#5356)
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, SubscriptionSubject, DocumentKind (Kind), DocumentVersion, SubscriptionInvoiceId (InvoiceId, nullable), RequestedAt
- Tenant Requirements: none — marker-less, DEC-125; the subject may be a studio (TenantId) or a solo practitioner (PlatformActorId), so no bare TenantId is carried
- Idempotency Considerations: none enforced by the aggregate itself — `Request()` always creates a new row; a caller that must not double-request for the same (SubscriptionId, Kind, InvoiceId) enforces that at the application layer

### SigningSessionStarted
- Classification: Platform Event
- Description: A signer chose their qualified-signature instrument (Дія.Підпис or a file-based КЕП) and the request moved from `Pending` to `AwaitingSignature` (#5356).
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate, via `StartSigningSessionHandler`)
- Consumer Contexts: none yet
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, SignatureProvider (Provider), At
- Tenant Requirements: none — marker-less, DEC-125
- Idempotency Considerations: `BeginSigningSession` refuses outside `Pending`, so this cannot fire twice for the same request

### DocumentSigned
- Classification: Platform Event
- Description: A submitted artefact's qualified signature was verified against the chosen provider — DiiaSignature via integration.diia.gov.ua, or FileKey via CAdES/PAdES signature and certificate-chain validation — and the request is now `Signed` (#5356). This is the paper trail the feature exists to produce; nothing upstream of it (access, billing) depends on this event firing.
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate, via `SubmitSignedArtifactHandler` and `ISignatureVerificationService`)
- Consumer Contexts: none yet — the studio subscription-screen UI visibility for signing status is a separate, not-yet-filed follow-up (#5356)
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, SubscriptionSubject, DocumentKind (Kind), SubscriptionInvoiceId (InvoiceId, nullable), SignatureProvider (Provider), CertificateSubject, SignedAt
- Tenant Requirements: none — marker-less, DEC-125
- Idempotency Considerations: `RecordSignatureVerified` refuses outside `AwaitingSignature`, so a resubmitted artefact for an already-`Signed` request cannot fire this twice; INV-SIGN-001 is the invariant this event evidences

### SignatureVerificationFailed
- Classification: Platform Event
- Description: A submitted artefact failed signature or certificate-chain verification (#5356). The request moves to `VerificationFailed`, a terminal state — the signer must open a new request to retry, matching how `Cancel`/`Expire` are also terminal.
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate, via `SubmitSignedArtifactHandler`)
- Consumer Contexts: none yet
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, Reason, At
- Tenant Requirements: none — marker-less, DEC-125
- Idempotency Considerations: `RecordVerificationFailed` refuses outside `AwaitingSignature`; `Reason` is a diagnostic string from the verification port, never the artefact's own content

### SigningRequestExpired
- Classification: Platform Event
- Description: A `Pending` or `AwaitingSignature` request reached its expiry time without a verified signature (#5356).
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate)
- Consumer Contexts: none yet — no sweep drives `Expire()` in this pass; the aggregate method exists ahead of its caller, matching `RecordSignatureVerified`/`RecordVerificationFailed`'s own history in #5354
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, At
- Tenant Requirements: none — marker-less, DEC-125
- Idempotency Considerations: `Expire` refuses before `ExpiresAt` and outside `Pending`/`AwaitingSignature`, so a retried sweep cannot fire this twice

### SigningRequestCancelled
- Classification: Platform Event
- Description: A request was cancelled before it reached a terminal state (#5356).
- Producer Context: Platform / Subscriptions (`DocumentSigningRequest` aggregate)
- Consumer Contexts: none yet
- Required Data: DocumentSigningRequestId (RequestId), SubscriptionId, Reason, At
- Tenant Requirements: none — marker-less, DEC-125
- Idempotency Considerations: `Cancel` refuses once `Signed`/`Expired`/already `Cancelled`, so this cannot fire twice for the same request

## CRM

> **Status: planned — not implemented.** CRM has no `Lead` aggregate, command or event in `src/Modules/CRM` (audit AUD-CRM-007, `docs/audit/crm-audit.md`). Described here as design intent only.

### LeadCreated
- Classification: Domain Event
- Description: New lead entered CRM.
- Producer Context: CRM
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, LeadId, Source, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by external source id or LeadId

### LeadQualified
- Classification: Domain Event
- Description: Lead moved to qualified status.
- Producer Context: CRM
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, LeadId, QualifiedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: apply once per qualification transition

### LeadConverted
- Classification: Integration Event
- Description: Lead conversion completed and linked to client.
- Producer Context: CRM
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, LeadId, ClientId, ConvertedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: one conversion per lead identity

### ClientCreated
- Classification: Domain Event
- Description: Client profile established.
- Producer Context: CRM
- Consumer Contexts: Booking, Memberships, Notifications, Analytics
- Required Data: TenantId, ClientId, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by canonical client key

## Scheduling

### ScheduleCreated
- Classification: Domain Event
- Description: New schedule or schedule scope created.
- Producer Context: Scheduling
- Consumer Contexts: Booking, Analytics; Integrations (Google Calendar sync, #4397 tree — not yet wired); Leasing (rent raiser, #4647)
- Required Data: TenantId, ScheduleSlotId, OccurredAtUtc, Capacity, Title, StartUtc, EndUtc, Location, HallId, Owner
- Class parts (#7345, DEC-229 item 3): also carries `Parts` (`SlotPart(Order, Discipline, LeaderId?, Minutes)` list; null in rows written before it existed). A class given no parts carries the one part its discipline and leader describe, so a consumer never branches on "has parts". Additive: consumers that ignore it are unchanged.
- Online classes (#6978, DEC-163): also carries `Format` (`ClassFormat`, by ordinal on the outbox wire; absent in rows written before it existed → `InPerson`). It NEVER carries the meeting link — a consumer that needs it re-reads through the guarded join-link query.
- Tenant Requirements: TenantId nullable (DEC-109) — null for a venue-less (street/outdoor/pop-up,
  DEC-107) slot, alongside a null `HallId`; non-null for every studio-hosted slot as before. A
  consumer must treat a null `TenantId` as this legitimate case, not malformed data.
- Idempotency Considerations: idempotent by ScheduleId/version
- Location-resolution mechanism (#4409): `Location` is a display string, resolved by the Application-layer
  command handler (`CreateScheduleSlotHandler`/`CreateSlotSeriesHandler`) that already loads the `Hall`
  aggregate for the `hallCapacity` invariant, and passed into `ScheduleSlot.Create` as a plain string —
  never a `HallId`. This is **not** a cross-module resolution: `Hall` is Scheduling's own aggregate, so
  the event never reaches outside its own module's boundary either way. The retired `RecurringSchedule` template (DEC-168) was the one caller that resolved no Hall. **Known gap:** `ScheduleSlot.UpdateTimeRange`/`UpdateDetails` raise no domain
  event today, so a rescheduled or relocated session does not update a calendar-sync subscriber — accepted
  as out of scope for #4409, flagged for whoever builds the outbox consumer.
- Why `HallId` is carried ALONGSIDE `Location` (#4647): they answer different questions. `Location` is a
  display string for a calendar entry; the rent raiser has to find the `LeasedHostGrant` that authorised
  this creation, and a grant may be scoped to ONE hall — a name cannot answer that, and two halls may
  share one. Additive in the same shape and for the same reason as `Location` itself: the consumer would
  otherwise need a follow-up query into another module's write model.
- Rent raiser (#4647, DEC-094 rule 5): `RentChargeOnScheduleCreatedHandler` (Web) records one `RentCharge`
  against the LANDLORD tenant when `Owner.Kind` is `Practitioner` and a live grant covers
  `(TenantId, Owner.Id, HallId)` at **`OccurredAtUtc`** — the moment `CreateScheduleSlotHandler` itself
  read to decide the slot was the practitioner's, so both reach the same grant, and a redelivery reaches
  the same one as the first delivery. The rate is copied from the grant (DEC-098); a rate of zero records
  nothing at all, because a free lease is not a forgiven one (DEC-096). Idempotent on the occurrence ref
  `slot-<guid>`, held by `RecordRentChargeHandler`'s read and by a unique index beneath it.
  `Owner.Kind` crosses the outbox wire as an **ordinal** — see `SlotOwnerKind`'s own note.

### ScheduleUpdated
- Classification: Domain Event
- Description: Existing schedule changed.
- Producer Context: Scheduling
- Consumer Contexts: Booking, Notifications, Analytics; Integrations (calendar sync, #4438); Telegram
  (studio group announcement, #4530)
- Required Data: TenantId, ScheduleSlotId, OccurredAtUtc, Title, StartUtc, EndUtc, Location, Owner
- Class parts (#7345): also carries `Parts`, as `ScheduleCreated` does (the current list, null in rows written before it existed).
- Online classes (#6978): also carries `Format`, never the meeting link.
- Tenant Requirements: TenantId nullable (DEC-109) — same venue-less case as `ScheduleCreated`.
- Idempotency Considerations: use monotonic version
- Individual sessions (#6763, TRC-INDIVIDUAL-001): neither `ScheduleCreated` nor `ScheduleUpdated` carries
  `EventType` or `ByInvitation`. A consumer that must treat an individual or by-invitation slot differently
  reads the slot — the Telegram announcement consumer does exactly that and suppresses a by-invitation slot
  (INV-SCH-007). Do not add a consumer that announces or syndicates a slot without that read.
- The field list above was `ScheduleId, ChangeSetVersion, UpdatedAtUtc` until #4543 — none of the three
  had ever existed on the record. Corrected here rather than in a separate pass because #4543 edits this
  same contract line, and a list that is wrong about what an event carries cannot be trusted about the
  one field being added to it.

### SlotMeetingLinkChanged
- Classification: Domain Event
- Description: #6978 / DEC-163 — the host changed an online class's meeting link (repair of a dead room, until the class ends).
- Producer Context: Scheduling
- Consumer Contexts: none yet; a later slice may notify enrolled participants.
- Required Data: TenantId, ScheduleSlotId, OccurredAtUtc — **deliberately no link**: events are persisted as JSON in the outbox and consumed by calendar sync and announcements; a consumer re-reads through the guarded join-link query.
- Tenant Requirements: TenantId nullable (DEC-109), as `ScheduleCreated`.
- Idempotency Considerations: raised only when the link actually changes; resubmitting the same link is silent.

### Ownership on Scheduling events (DEC-094 rule 1, #4543)
The three events above carry an `Owner` — a `SlotOwner(Kind, Id)` naming either the studio (its
`TenantId`) or a practitioner (their `PlatformActorId`). It exists so a consumer never infers the earner
from `TenantId`, which is exactly the collapse DEC-094 names: the tenant says WHERE the class happens,
the owner says WHO it belongs to, and under hoteling those are different parties. No consumer reads it
yet — settlement (#4544) and the entitlement gate (#4545) are separate children of epic #4542.

**One deliberate limit:** an outbox row written before this deploy deserialises with
`Owner = default(SlotOwner)` (an empty Guid), because the field did not exist when the row was written.
No consumer reads `Owner` today, so nothing observes it; the first consumer that does must treat an
unowned payload as a pre-#4543 row rather than as a slot with no owner — the aggregate cannot produce
the latter.

### InstructorAssigned
- Classification: Integration Event
- Description: Instructor assigned to schedule slot.
- Producer Context: Scheduling
- Consumer Contexts: Booking, Notifications
- Required Data: TenantId, SlotId, InstructorId, AssignedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: last-write-wins by slot version

### BookingOpened
- Classification: Integration Event
- Description: Slot opened for reservations.
- Producer Context: Scheduling
- Consumer Contexts: Booking, Website/Public Experience; Telegram (studio group announcement, #4530)
- Required Data: TenantId, SlotId, OpenAtUtc, Capacity
- Tenant Requirements: TenantId nullable (DEC-109) — same venue-less case as `ScheduleCreated`.
- Idempotency Considerations: repeat open events safe if state unchanged
- Why the studio-announcement consumer (#4530) hangs here and NOT on `ScheduleCreated`: `ScheduleSlot.Create`
  leaves the slot `Draft` and `OpenBooking()` is a separate step, so `ScheduleCreated` fires for classes the
  studio has not published — announcing one to a client group would offer a class nobody can book. This is
  the moment a class becomes actionable. On the ordinary create-open path both events are raised in the same
  `SaveChanges`, so consuming the later one loses nothing. `OpenBooking()` has no idempotence guard, so a
  second open on an already-open slot re-announces.

### ClassTermsChanged
- Classification: Domain Event
- Description: The TIME, PLACE or PRICE of a published class changed in one edit (#8129, owner 2026-10-20) — the three terms a booked person agreed to. Raised ONCE per edit by `ScheduleSlot.ConcludeEdit`, which the update handler calls after `UpdateTimeRange` / `UpdateDetails`; `Changed` is a `[Flags]` `ClassTermsChange` (Time = 1, Place = 2, Price = 4, append-only), and the event carries the previous and the new value of each. It exists because `ScheduleUpdated` cannot say what changed: it is a full snapshot, fires up to twice per edit (and from `MoveOnline`), carries no price or hall id, and its subscribers (Google Calendar, the studio announcement) share one outbox try with any new one — the same reason `ClassMovedOnline` is its own event.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `ClassTermsChangedNotificationHandler`, #8129 slice 3–4, behind `Release.Notifications.ClassTermsChanged` — on at staging, off in production until the owner has read the letter: every person holding a CONFIRMED booking made BEFORE the change is told once per channel, in-app and e-mail, e-mail mandatory; the price part is left out for a booking that does not pay the class price — a first class or a membership seat — so a price-only edit tells them nothing, #12057)
- Required Data: TenantId, SlotId, ChangeId, ChangedAtUtc, Changed, PreviousStartUtc/PreviousEndUtc, StartUtc/EndUtc, PreviousHallId/HallId, PreviousPriceKopecks/PriceKopecks
- Tenant Requirements: TenantId nullable like every class event (DEC-109): a venue-less class has no tenant, and its bookings are read cross-tenant by slot id in the consumer.
- `ChangeId` is minted in the aggregate and travels in the payload, so a replayed outbox message keeps it; the consumer's dedup key is `{bookingId}:{changeId}`. It carries **no link** (INV-SCH-012) and names no person.
- Silent (raises nothing, and the baseline is dropped) for: an edit that moved no term (title, capacity, description, discipline); a draft, a creation-pending or a cancelled slot; a class that has already begun; a `MoveOnline` (`ClassMovedOnline` owns that notice); a repeat `ConcludeEdit`. A booking's price is not touched by a price edit: it is fixed on its Payments Order at confirmation.

### ClassMovedOnline
- Classification: Domain Event
- Description: An in-person class became an online one — `ScheduleSlot.MoveOnline`, as part of cancelling the hall rental it sat in (#7384, #7389, DEC-236). The class keeps its owner, its tenant and its bookings; its hall, address and GPS point go. `ScheduleUpdated` (with `Format = Online`) is raised beside it, but nothing that reaches people consumes that one — this event exists for them (#7902).
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `ClassMovedOnlineNotificationHandler`, #7902 — every person holding a CONFIRMED booking made BEFORE the move is told once: the class is online, the way in shows on the class page from the join window, and they may leave before it starts)
- Required Data: TenantId, SlotId, MovedOnlineAtUtc
- Tenant Requirements: TenantId nullable like every class event (DEC-109), though a class that was in a hall has a venue and so a tenant; the consumer does nothing for an event with none.
- Carries **no link** (INV-SCH-012) — the architecture guard enforces it for every Scheduling event. The notice names none either.
- Raised once per move; a repeat with the same link is a no-op and raises nothing; a draft that is still being created raises nothing (nobody is booked into it).
- Idempotency Considerations: one notification per booking and channel, keyed on the booking id — a redelivery is refused as a duplicate by Notifications' own dedup and is not an error. A booking made after the move knew what it was (`RequestedAtUtc` at or after the event's moment) and is not told; a cancelled or unconfirmed one has nothing to be told about.
- Wording: the notice **promises no refund**. A booking paid by a membership has no money to return, and the consumer that restores its visit does not exist yet; the refund of a paid booking happens on the cancel path (#7385), not in this text.

### SlotLeaderReplaced
- Classification: Domain Event
- Description: The leader of a class that has not begun was replaced — `ScheduleSlot.ReplaceLeader` (#7427, DEC-255 D21-K9). Raised once per class, so a series replacement raises one per future occurrence it changed, each carrying that class's own `OriginalLeaderId`. `SlotInstructorAssigned` is raised beside it so the practitioner calendar sync follows the new leader.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SlotLeaderReplacedNotificationHandler` — every person holding a CONFIRMED booking made BEFORE the change is told once «Веде X · замість Y» and that they may leave before the class starts; Web `SlotLeaderReplacedActionItemHandler` — closes the host's «Потрібна заміна» for the class). Wallet pass update (DEC-275 D26-K10) is a declared dependency: no Wallet consumer exists yet, and this event is its trigger when one does.
- Required Data: TenantId, SlotId, OriginalLeaderId (who was FIRST assigned, kept across further replacements), PreviousLeaderId (who led until now), NewLeaderId, OccurredAtUtc
- Tenant Requirements: TenantId nullable like every class event (DEC-109); the consumers do nothing for a class with no studio, which has no roster to name the leaders from.
- Allowed only until the class starts and only for a class that has a leader (otherwise `AssignInstructor`). Free-cancel: a booking made before `ScheduleSlot.LeaderReplacedAtUtc` may be cancelled outside the window under the reason `leader_replaced` (`Booking.CancelBecauseLeaderReplaced`), the second member of the family «заняття змінено хостом» (DEC-255 D21-K10) beside `moved_online`.
- Idempotency Considerations: one notification per booking and channel, keyed on the booking id. A booking made at or after the event's moment knew who leads and is not told.

### SubstitutionRequested
- Classification: Domain Event
- Description: A host asked a TEACHER (a roster instructor linked to a platform actor) to take over a class or the rest of its series — `SubstitutionRequest.Request` (#7427, DEC-255 D21-S3). The class does not change until she accepts. An instructor without an account is assigned at once (`ReplaceLeaderHandler`) and has no request.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SubstitutionRequestedActionItemHandler` — «Марія просить замінити» in the asked teacher's «Потребує дії» with the response deadline; it also closes the host's «Потрібна заміна» for the class)
- Required Data: RequestId, TenantId, SlotId, Scope (`ThisClass` / `WholeSeries`), RequestedActorId, RequestedByActorId, ResponseDeadlineUtc, OccurredAt
- Tenant Requirements: tenant-owned by the studio; the asked teacher travels as a `PlatformActorId`, never a foreign key.
- One Pending request per class (`substitution.already_pending`). The deadline defaults to the class start and may be shorter, never later.

### SubstitutionAccepted
- Classification: Domain Event
- Description: The asked teacher accepted. The same unit of work changes the leader of the class — or of every following class of the series — through `ScheduleSlot.ReplaceLeader`, so the request is Accepted iff the leader changed.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SubstitutionAcceptedActionItemHandler` — closes her item)
- Required Data: RequestId, TenantId, SlotId, RequestedActorId, RequestedByActorId, OccurredAt
- Tenant Requirements: TenantId required.

### SubstitutionDeclined
- Classification: Domain Event
- Description: The asked teacher declined (DEC-255 D21-S4); the class stays with the host.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SubstitutionDeclinedActionItemHandler` — closes her item and opens the host's «Потрібна заміна» for the class: ask another, or cancel)
- Required Data: RequestId, TenantId, SlotId, RequestedActorId, RequestedByActorId, OccurredAt
- Tenant Requirements: TenantId required.

### SubstitutionExpired
- Classification: Domain Event
- Description: A Pending request passed its response deadline — driven by `SubstitutionRequestExpirySweeper` (DEC-255 D21-K11); idempotent, a request that is not Pending or not yet due raises nothing. A late answer is refused (`substitution.deadline_passed`) even before the sweeper runs.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SubstitutionExpiredActionItemHandler` — closes her item as expired and opens the host's «Потрібна заміна»)
- Required Data: RequestId, TenantId, SlotId, RequestedActorId, RequestedByActorId, OccurredAt
- Tenant Requirements: TenantId required; the sweeper is cross-tenant by design.

### SubstitutionCancelled
- Classification: Domain Event
- Description: The host withdrew a Pending request (to ask another teacher), or assigned an instructor to the same class meanwhile. Only the requester may cancel.
- Producer Context: Scheduling
- Consumer Contexts: Notifications (Web `SubstitutionCancelledActionItemHandler` — closes her item)
- Required Data: RequestId, TenantId, SlotId, RequestedActorId, OccurredAt
- Tenant Requirements: TenantId required.

### ClassCancelled
- Classification: Domain Event
- Description: Scheduled class cancelled.
- Producer Context: Scheduling
- Consumer Contexts: Booking, Notifications, Analytics; Integrations + Practitioner (calendar sync, #4412/#4434);
  Telegram (studio group announcement, #4530); Leasing (rent cancellation, #4647)
- Required Data: TenantId, SlotId, CancelledAtUtc, ReasonCode, WasBookingOpen
- Tenant Requirements: TenantId nullable (DEC-109) — same venue-less case as `ScheduleCreated`.
- Idempotency Considerations: cancellation processed once per slot version
- Carries no class facts (no `Title`, no `StartUtc`), unlike its `ScheduleCreated`/`ScheduleUpdated`
  siblings (#4409/#4438); a consumer that needs them composes the slot read in the Web layer (#1904/#2517).
- Rent cancellation (#4647, DEC-096; window added by #7338, DEC-228 item 4): `RentChargeOnClassCancelledHandler`
  (Web) cancels the occurrence's `RentCharge`, if it had one and the cancellation is EARLY — no later than the hall's
  `RentalTerms.FreeCancelHours` (24 when the studio set none) before the slot's start, the edge itself counting as
  early. The start is read from the slot, not carried here. A later cancellation leaves the charge Due: the room was
  held for the class. If the slot cannot be read the charge is cancelled as before, with a warning in the log.
  **Cancel, never Waive**: a waiver forgives a real debt and keeps what was given up visible. A charge
  that is already terminal (redelivery, or one the landlord has settled or waived) is left alone rather
  than transitioned again, which the aggregate would refuse and so would wedge the drain on that row.
- A class inside a RENTED WINDOW touches no rent charge (#7387, DEC-237): the window's charge is keyed `rental-<requestId>` and raised at
  `HallRentalConfirmed`, the class-level path looks for `slot-<id>`, and the lease a confirmation creates carries a zero per-class rate. The
  free-cancel rule for a rental runs on `HallRentalCancelled` (`RentChargeOnHallRentalCancelledHandler`): cancelled no later than the request's
  `FreeCancelHours` (a SNAPSHOT of the terms taken when the request was made, carried on the event — DEC-362 B-4) before the window → the charge is Cancelled; later → it stays Due and is marked late (`RentChargeLateCancelled`); a
  cancellation by the LANDLORD always cancels the charge; withdrawing an unanswered request touches nothing. A class cancelled under a per-class lease in a studio with NO `RentalTerms` has no window
  (DEC-362 B-1): its charge is cancelled at any hour — the domain carries no default.
- A creator of a debt checks that its subject is still live (#12371): the outbox retries a failed row after the rows behind it, so a
  cancellation can be handled before the creation. For a booking or a shop order already cancelled the order is provisioned and voided; a
  cancelled class or hall rental raises no charge when the cancellation was free, and a late one keeps it (a rental's is marked late).
- «Приєднатися» is the PARTICIPANT's item (#7376, D17-O2): `BookingConfirmed` on an ONLINE class opens `ActionItemType.JoinOnline` (Web `JoinOnlineOnBookingConfirmedActionItemHandler`;
  subject = the slot, recipient = the booker's own ref — a CRM client ref for a studio booking, the person's ref for a class with no studio), `VisibleFrom` = start − 15 min
  (the −30 min window of the link in the domain is unchanged; 15 is only when the row appears) and the deadline = the end of the class, so `ActionItemExpiryWorker` closes it.
  `BookingCancelled` closes that recipient's item (`JoinOnlineOnBookingCancelledActionItemHandler`) — a class cancelled cancels its bookings, so it closes the item too.
  An in-person class, a cancelled or ended one and a missing slot open nothing. **Hybrid opens nothing yet:** which participants chose the room is `AttendanceMode` (DEC-233 item 5), not built.
  The host's and instructor's «Відкрити» is a separate slice. Nothing renders the list yet — the surface is #7311.
- A hall rental request is the HOST's item (#7360, D18-H1): `HallRentalRequested` opens `ActionItemType.HallRentalRequest` for the space (subject = the request,
  Web `HallRentalRequestedActionItemHandler`) **only while the request is still Pending** — under Auto confirmation the request is confirmed in the same unit of
  work, so the host is shown nothing. The deadline is the start of the window (`HallRentalRequest.Confirm` refuses a window that has begun, so a request nobody
  answered by then can no longer be confirmed; `ActionItemExpiryWorker` closes it as expired). `HallRentalConfirmed`, `HallRentalDeclined` and `HallRentalCancelled`
  each close it as Done (`HallRentalRequest{Confirmed,Declined,Cancelled}ActionItemHandler`); closing an item that is closed or was never opened changes nothing.
- `WasBookingOpen` (#4530) is the one fact a follow-up query CANNOT recover, which is why it is on the
  event rather than left to the consumer: `Cancel()` overwrites `Status`, so afterwards nothing
  distinguishes a cancelled DRAFT — a class the studio never published — from a cancelled open one.
  Announcing the former to a studio's client group tells a room about a class it was never told existed,
  and `SlotDetail`'s «Скасувати» key is offered on a draft today.

### AvailabilityBlockRecorded
- Classification: Domain Event
- Description: A practitioner's Unavailable time range was recorded into Scheduling's Availability concept
  (`PractitionerAvailability.ReplaceRangesInWindow`), via `UpdateAvailabilityBlocksCommand` (#4479, epic
  #4431 Feature 1). Not yet wired to a caller — the intended producer-side trigger is #4401's pull-sync,
  via the cross-epic follow-up Task named in #4431's plan (not yet filed as its own issue).
- Producer Context: Scheduling
- Consumer Contexts: Scheduling (booking-time enforcement, #4480 — not yet built)
- Required Data: PractitionerId (PlatformActorId), StartUtc, EndUtc, OccurredAtUtc
- Tenant Requirements: **No TenantId** — `PractitionerAvailability` is IPlatformOwned, not ITenantOwned
  (see its own header comment): an Unavailable range applies across every studio the practitioner works
  with, not to one. Deliberate deviation from the tenant-owned-event convention, matching
  `PractitionerIntegrationConnected`/`PractitionerIntegrationRevoked` (also platform-scoped events).
- Idempotency Considerations: raised once per range on `ReplaceRangesInWindow`; a repeated pull-sync of the
  same window is itself idempotent at the aggregate level (unchanged ranges replace themselves), but each
  call still raises a fresh event per range in the call's `freshRanges` — a consumer must be idempotent on
  (PractitionerId, StartUtc, EndUtc), not rely on the event stream deduping redelivery.

## Booking

### BookingCreated
- Classification: Domain Event
- Description: Reservation record created.
- Producer Context: Booking
- Consumer Contexts: Attendance, Notifications, Analytics
- Required Data: TenantId, BookingId, ClientId, SlotId, CreatedAtUtc
- Optional Data (#7328): `Source` (`SelfService` | `WalkIn`, serialised by name; absent on an older payload and read as `SelfService`). A fact the aggregate states, not a switch for one consumer: `WalkIn` means the conductor admitted a person who came without a booking, on a class that may be under way. What a listener does with it is the listener's — Notifications sends no «you are booked» for a `WalkIn` (the person is standing at the desk); the payment confirmation (D42-C2) is a different handler and still goes out.
- Optional Data (#7370): `AttendanceMode` (`InPerson = 0` | `Online = 1`, by ordinal like the stored column; absent on an older payload and read as `InPerson`).
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by BookingId or unique booking key
- Cross-module addressing (#3648/#3645): Booking must not reference Scheduling, so the event does not carry instructor/studio identity directly. A consumer that needs to address the studio side (`BookingHostNotifiedNotificationHandler`) resolves it at handler time by joining the event's own `SlotId` against `ScheduleSlot.InstructorId` → `StudioInstructor.LinkedActorId`, falling back to `ITenantHostResolver` (DEC-032). `SlotId` already present on `BookingCreated`/`BookingCancelled` is the only join key this pattern needs — do not extend the payload with a foreign module's identity space to solve a new addressing need; resolve it by query instead.

### BookingConfirmed
- Classification: Integration Event
- Description: Booking confirmed and active.
- Producer Context: Booking
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, BookingId, ConfirmedAtUtc
- Optional Data (#7370): `AttendanceMode` (by ordinal; absent on an older payload and read as `InPerson`) — how the person attends, so a consumer of a hybrid class's booking knows the hall from the room.
- Tenant Requirements: TenantId required
- Idempotency Considerations: confirm transition applied once

### BookingAttendanceModeChanged
- Classification: Domain Event
- Description: The person moved between the hall and the online room of a hybrid class before it started (#7370, DEC-233 item 4).
- Producer Context: Booking
- Consumer Contexts: none yet (the hall's day and the host's roster read the booking)
- Required Data: TenantId (null for a venue-less booking), BookingId, Subject, SlotId, From, To (`AttendanceMode`, by ordinal), OccurredAtUtc
- Tenant Requirements: TenantId as the booking's own
- Idempotency Considerations: a change to the mode the booking already has raises nothing

### BookingCancelled
- Classification: Domain Event
- Description: Reservation cancelled.
- Producer Context: Booking
- Consumer Contexts: Attendance, Notifications, Analytics; Booking (waitlist promotion, #2559);
  Payments (refund obligation); Telegram (studio group announcement of a FREED SEAT, #4596 — the only
  event that says a place opened up, which is why OpenPlaceAvailable hangs here and not on any
  Scheduling event; announced only when the class was full and the seat was not offered to the queue)
- Required Data: TenantId, BookingId, CancelledAtUtc, ReasonCode; `WithoutRefund` (#7474, additive, default false)
- `ReasonCode` is a system code only (INV-BKG-008, #8669): text a person typed travels as `ReasonText` — in memory, `[JsonIgnore]`, so it is in the personal-data export and not in the outbox payload, which carries `other`.
- `WithoutRefund = true`: the participant cancelled after the cancellation window (DEC-274 item 2). The payment is kept — the refund handler records no `RefundOwed` obligation (an order nothing ever settled is still voided) — and the seat is offered to the queue as for any cancellation. The reason code stays the participant's own.
- Reason `walk_in_admission_failed` (#7328): the compensation for a walk-in admission whose presence mark was refused after its booking was made. It tells no one — the participant and host notifications, the waitlist offer and the studio's «a place is open» announcement all skip it; the refund handler needs no skip (no payment exists yet, so the order is simply voided). Like `class_cancelled` it is window-free; unlike it, it answers only for a fresh `Source = WalkIn` booking.
- Reason codes with a consumer-visible meaning: `class_cancelled` (the host cancelled the class and each booking followed it, #6591) and `moved_online` (the student left a class that was moved online after they booked it, outside the participant window, #7385 / DEC-236 item 5 — the money is owed back in full like for any cancellation)
- Tenant Requirements: TenantId required
- Idempotency Considerations: cancellation idempotent per booking

### OnlineJoined
- Classification: Domain Event
- Description: A confirmed participant joined an online (or hybrid) class THROUGH FlowOS — the dock key ran the join command before the browser opened the link, so the platform learns the person went in (#7368, DEC-232 item 3, DEC-233).
- Producer Context: Booking (raised by `Booking.MarkOnlineJoined`; the window check −30 min … +2 h and the host/participant distinction are composed in Web via `OnlineJoinDecision`, not re-checked in the aggregate)
- Consumer Contexts: Attendance (self-attested presence, #7369 — `SelfAttestOnOnlineJoinedHandler` in Web, an `IOutboxEventHandler` that calls `ActOccurrence.TrySelfAttestFromOnlineJoin`; it sets `SelfAttestedAt`, so the evidence reads `SelfAttested`, with no new `CommitKind`, and it skips without a throw a sealed or abandoned occurrence, a participant with no expected part, a redelivery, and a part the host recorded as absent); the host room «у кімнаті» counter (#7376)
- Required Data: TenantId (nullable — null for a venue-less/studio-less class), BookingId, Subject (the participant ref: Client-id or PlatformActor-id), SlotId, JoinedAtUtc
- NO meeting link: the link is never printed, sent, or carried in this event (DEC-163 item 4). A dedicated leak-guard test (`BookingOnlineJoinTests`) asserts the record carries no `MeetingLink` — the assembly-wide `MeetingLinkLeakGuardTests` scans only Scheduling + Web, so a Booking-module event is outside its reach.
- Tenant Requirements: nullable (`Booking` is `INullableTenantOwned`)
- Idempotency Considerations: raised at most once per (participant, slot) — `Booking.OnlineJoinedAtUtc` guards the first join only, so an at-least-once redelivery and a double-tap are both no-ops; the Attendance consumer is idempotent on its own (a part that already carries `SelfAttestedAt` is left alone)
- Narrows DEC-163 item 9 (DEC-233): entering through FlowOS is a presence evidence of the kind «self-attested»; opening a link outside FlowOS still creates none.

### TrialClassClaimed
- Classification: Domain Event
- Description: A booking was created as a trial — free (#3249) or discounted (#3643).
- Producer Context: Booking (raised by `Booking.Create` when `trialRequested`; `CreateForVenuelessEvent` never raises it)
- Consumer Contexts: none registered — the claim is recorded; a trust «first touch» still seals through the attendance pipeline
- Required Data: TenantId (nullable shape, always set today), BookingId, Subject, SlotId, OccurredAtUtc, IsDiscountedTrial (audit-only here — the field that drives billing is on `BookingConfirmed`)
- Tenant Requirements: TenantId required today
- Idempotency Considerations: raised once, at the request of the booking

### BookingStudentNoteSet
- Classification: Domain Event
- Description: The student wrote, changed or cleared the note the leader of the class reads (#7675).
- Producer Context: Booking (`Booking.SetStudentNote`)
- Consumer Contexts: Privacy export and erasure
- Required Data: TenantId (nullable), BookingId, Subject, SlotId, OccurredAtUtc, HasNote; the text itself is `[JsonIgnore]` — in memory only, so the personal-data export reads it and the outbox log never holds it (INV-BKG-008, INV-BKG-015)
- Tenant Requirements: nullable (`Booking` is `INullableTenantOwned`)
- Idempotency Considerations: setting the same text again raises nothing

### BookingSubjectReassignedOnMerge
- Classification: Domain Event
- Description: A venue-less (`PlatformActor`-subject) booking's subject moved onto the surviving account in an operator-initiated account merge (#6092, DEC-137 §4/§6).
- Producer Context: Booking (`Booking.MoveSubjectToActor`)
- Consumer Contexts: none — the merge orchestrator calls the Booking step directly
- Required Data: BookingId, SurvivorActorId, RetiredActorId, OccurredAtUtc (carries no tenant)
- Tenant Requirements: none — a platform-actor subject
- Idempotency Considerations: a `Client`-subject booking is never moved (`booking.subject_not_platform_actor`)

### WaitlistEntryCreated
- Classification: Domain Event
- Description: Waitlist entry created for a full schedule slot.
- Producer Context: Booking
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, WaitlistEntryId, ClientId, SlotId, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by WaitlistEntryId

### WaitlistEntryRemoved
- Classification: Domain Event
- Description: A queued waitlist entry left the queue without being offered the seat (the client left, or the class went away). An offered seat that is declined or expires has its own events.
- Producer Context: Booking
- Consumer Contexts: Scheduling (the person · occurrence read model, DEC-377)
- Required Data: TenantId, WaitlistEntryId, ClientId, SlotId, ReasonCode, OccurredAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: `WaitlistEntry.Remove` is allowed only from `Queued`, so it is raised at most once per entry; the consumer re-reads the entry and acts on its status

### WaitlistPromoted
- Classification: Domain Event
- Description: Waitlist entry promoted after capacity became available.
- Producer Context: Booking
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, WaitlistEntryId, ClientId, SlotId, PromotedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: promote transition applied once per waitlist entry

## Attendance

### AttendanceMarked
- Classification: Domain Event
- Description: Presence recorded for client.
- Producer Context: Attendance
- Consumer Contexts: Memberships, Gamification, Notifications, Analytics
- Required Data: TenantId, AttendanceId, ClientId, SlotId, MarkedAtUtc, Status
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by AttendanceId + status revision

### VisitDrawFailed
- Classification: Domain Event
- Description: A present student's visit was not drawn from their membership when the class sealed (#8656, AUD-MEMB-005). The seal is already durable and nothing retries the draw, so this is the seller's durable trace of a visit they are owed. `TeachersAbonement` marks a draw from the class owner's own abonement, sold by a teacher (#14057). ReasonCode is the dot-namespaced error the draw threw (`membership.expired`, ...) or `attendance.visit_draw_failed`.
- Producer Context: Attendance (`ActOccurrence.RecordVisitDrawFailed`, recorded by both seal handlers)
- Consumer Contexts: Notifications (`VisitDrawFailedHostAlertHandler` — an email to the studio's host, or, for a teacher's own abonement, to the teacher who owns the class)
- Required Data: TenantId (null for a class with no studio, DEC-364), OccurrenceId, SlotId, AttendanceId, MembershipId, ReasonCode, OccurredAtUtc, TeachersAbonement
- Tenant Requirements: TenantId required for a studio's abonement; null for a teacher's own abonement at a class with no studio. The teacher's alert carries no tenant even in a rented hall (D50-E6)
- Idempotency Considerations: the alert is keyed on AttendanceId, so a redelivery does not send twice

### ParticipantRemovedAfterSeal
- Classification: Domain Event
- Description: The conductor or the studio owner removed a walk-in added by mistake from the roster of a sealed class, inside its 48-hour correction window (DEC-390, INV-ACT-015, #9161). The part is deleted; nothing in the trust ledger is compensated, because a part that could be removed had moved no trust.
- Producer Context: Attendance (`ActOccurrence.RemoveWalkInPartAfterSeal`)
- Consumer Contexts: none by outbox. The person is told by `RosterCorrectionNotificationAdapter` from the application handler (best-effort email to their own account, only for a class that is already closed).
- Required Data: OccurrenceId, TenantId (null for a class with no studio, DEC-364), Subject, RemovedBy, OccurredAtUtc
- Tenant Requirements: TenantId required for a studio class; null for a studio-less one
- Idempotency Considerations: a second removal finds no part and is refused (`act.no_expected_part_for_subject`), so the event is raised once

### OccurrencePresenceCorrected
- Classification: Domain Event
- Description: The conductor or the studio owner flipped a student's presence on a sealed class — Present to NotFulfilled or back — inside the correction window (DEC-390, INV-ACT-015, #9161). A flip to Present also raises `ParticipantMarkedPresent` and the trust-edge eligibilities of a non-dormant part, which the web client composes into the ledger as the seal does (#4378).
- Producer Context: Attendance (`ActOccurrence.HostResolvePresenceAfterSeal`; `AddWalkInAfterSeal` raises it only when it flips an existing part — a brand-new walk-in raises `ParticipantMarkedPresent` alone)
- Consumer Contexts: none by outbox. The added person is told by `RosterCorrectionNotificationAdapter`; a visit is drawn through `ISealedVisitConsumptionPort` for a studio class.
- Required Data: OccurrenceId, TenantId (nullable), Role, Subject, By, Was, Now, OccurredAtUtc
- Tenant Requirements: TenantId required for a studio class; null for a studio-less one
- Idempotency Considerations: setting the state a part already has raises nothing


### TeacherPartMoved
- Classification: Domain Event
- Description: The host moved the Teacher part of an open class to the person who actually leads it (DEC-255 D21-K9, #7428). The conductor moves with it; presence, the trust signal and `DisciplineMastery` go to the new leader, and the first leader is kept as `ActOccurrence.OriginalLeader`.
- Producer Context: Attendance (`ActOccurrence.MoveTeacherPart`)
- Consumer Contexts: none yet — the sheet «Заміна викладача» on an open class (#7432) is the first caller of the command
- Required Data: OccurrenceId, SlotId, TenantId (nullable), From (null when the class had no teacher part), To, MovedBy, OccurredAtUtc
- Tenant Requirements: TenantId required for a studio class; null for a studio-less one
- Idempotency Considerations: moving to the person who already leads raises nothing; a sealed class refuses the command

### Attendance events that were designed and do not exist
`AttendanceRemoved`, `NoShowRecorded` and `AttendanceCorrected` were drafted for a live, correctable `AttendanceRecord`. `AttendanceRecord` is a frozen read-only archive (DEC-145) and no code defines or raises any of the three: a no-show is an `AttendanceMarked` whose status is `NoShow`, and nothing removes or corrects a record. The live participation events are those of `ActOccurrence` (`ActOccurrenceOpened`, `ParticipantMarkedPresent`, `PartNotFulfilled`, `OccurrenceSealed`).

### VisitConsumed
- Classification: Integration Event
- Description: Entitlement usage consumed due to attendance.
- Producer Context: Memberships (or Attendance->Memberships command result)
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, MembershipId, AttendanceId, BookingId, RemainingVisitsAfter, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe key is `AttendanceId` alone — `Membership.TryConsumeVisit` returns false for an attendance it already holds, and the unique index on `attendance_id` refuses the same attendance on any membership (an attendance id is a globally unique Guid, so the key needs no tenant or membership part)

## Relationships

Platform-scoped (`IPlatformOwned`): these events carry no TenantId. `StudioHintId` is an optional
reference to a studio the student named — a reference, not ownership (ADR-0016). TRC-INTEREST-001.

### ContactAsked
- Classification: Domain Event
- Description: A space or a teacher asked a person who keeps their contact closed to open it («Попросити контакти», DEC-422, D52-V3, #11042).
- Producer Context: Relationships (`ContactRequest`)
- Consumer Contexts: Notifications — `ContactAskedActionItemHandler` (Web, #11042) opens a `ContactAsk` item in the person's «Потребує дії» (`actor:<PlatformActorId>`; tenant = the space for a space asker, none for a teacher; no deadline; unique per request, so a redelivery opens no second one)
- Required Data: ContactRequestId, StudentId (the person asked), Asker (`ContactAskerRef`: Space or Teacher and a Guid), RequestedBy, Reason (optional, at most 500 characters), OccurredAtUtc
- Tenant Requirements: none — platform-scoped, the person owns it (`IPlatformOwned`); the asking space is a Guid inside `ContactAskerRef`, never a `TenantId`
- Idempotency Considerations: dedupe by ContactRequestId

### ContactAskOpened
- Classification: Domain Event
- Description: The person answered «Відкрити» and chose the channels to open (flags only, never the contact). The asker is not told which.
- Producer Context: Relationships (`ContactRequest`)
- Consumer Contexts: Notifications — `ContactAskOpenedActionItemHandler` (Web, #11042) closes the request's item as Done. The person's switches are turned on by `OpenContactRequestHandler` in the same commit (DEC-422 item 6), not by a consumer of this event
- Required Data: ContactRequestId, StudentId, Asker, OpensPhone, OpensEmail, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ContactRequestId

### ContactAskDeclined
- Classification: Domain Event
- Description: The person answered «Не зараз». The same asker may not ask the same person again for 30 days from this moment (INV-REL-015).
- Producer Context: Relationships (`ContactRequest`)
- Consumer Contexts: Notifications — `ContactAskDeclinedActionItemHandler` (Web, #11042) closes the request's item as Done
- Required Data: ContactRequestId, StudentId, Asker, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ContactRequestId

### ContactAskExpired
- Classification: Domain Event
- Description: An ask nobody answered for 30 days lapsed (DEC-422 item 10, owner D52-X7a). The person's row leaves «Потребує дії»; the asker reads «запит без відповіді» and may ask again at once — no waiting time, unlike a decline.
- Producer Context: Relationships (`ContactRequest`, by `ExpireContactRequestsHandler`, run hourly by `ContactRequestExpiryWorker`)
- Consumer Contexts: Notifications — `ContactAskExpiredActionItemHandler` (Web, #11042) closes the request's item as Expired
- Required Data: ContactRequestId, StudentId, Asker, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ContactRequestId; an expired request is not found by the sweep again

### StudentContactOfferMade
- Classification: Domain Event
- Description: The one-time offer to show the contact to the person's teachers was made (DEC-422 item 7, D52-V4, D52-X7b). Raised by `OfferContactOnceHandler`, run every 30 minutes by `ContactOfferWorker` behind `Release.Account.ContactOfferOnce`, for a profile created before the DEC-391 migration whose phone and e-mail are both closed to teachers and that was never offered.
- Producer Context: Relationships (`StudentProfile`)
- Consumer Contexts: Notifications — `ContactOfferMadeActionItemHandler` (Web, #11042) opens the `ContactOffer` item for the person, with no space, about their profile
- Required Data: ActorId, ProfileId, OccurredAt (no contact value)
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: the aggregate offers once (`ContactOffer` is no longer null); the item is unique per subject, so a redelivery opens nothing

### StudentContactOfferExpired
- Classification: Domain Event
- Description: The one-time offer was not answered for 30 days (D52-X7c) and counts as declined: the state is Declined, so it is never made again. Raised by `ExpireContactOffersHandler`, run by `ContactOfferWorker` behind `Release.Account.ContactOfferOnce`.
- Producer Context: Relationships (`StudentProfile`)
- Consumer Contexts: Notifications — `ContactOfferExpiredActionItemHandler` (Web) closes the item as Expired (lapsed)
- Required Data: ActorId, ProfileId, OccurredAt
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ProfileId; a Declined profile is not found by the sweep again

### StudentContactOfferDeclined
- Classification: Domain Event
- Description: The person answered «Не зараз»: the offer is never made again.
- Producer Context: Relationships (`StudentProfile`)
- Consumer Contexts: Notifications — `ContactOfferDeclinedActionItemHandler` (Web) closes the item as Expired by the person («відкладено», board ActualContact)
- Required Data: ActorId, ProfileId, OccurredAt
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ProfileId

### StudentContactOfferOpened
- Classification: Domain Event
- Description: The person answered «Показати» and chose the channels to show to TEACHERS (flags only, never the contact). The spaces' switches are not touched (D52-X7b).
- Producer Context: Relationships (`StudentProfile`)
- Consumer Contexts: Notifications — `ContactOfferOpenedActionItemHandler` (Web) closes the item as Done
- Required Data: ActorId, ProfileId, OpensPhone, OpensEmail, OccurredAt
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by ProfileId

### SessionInterestRequested
- Classification: Domain Event
- Description: A student asked a practitioner for a session at a specific future day/time, in a chosen format (individual or group, #6768); no slot needs to exist.
- Producer Context: Relationships
- Consumer Contexts: Notifications — `SessionInterestRequestedNotificationHandler` (Web, #6233) writes an InApp notification to the practitioner (`actor:<PlatformActorId>`, filed under `TenantId.Platform`); `SessionInterestEmailFallbackSweeper` adds one Email only if that notification is still unread and the request still `Open`
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, Window, Format (`SessionFormat`: `Individual` \| `Group`), Note (optional), StudioHintId (optional), OccurredAtUtc, Discipline (optional catalogue key, D52-X29, #11658)
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: dedupe by SessionInterestRequestId

### SessionInterestAcknowledged
- Classification: Domain Event
- Description: The practitioner acknowledged an Open request. Acknowledging creates nothing; the session that answers it is linked afterwards (`SessionInterestLinked`).
- Producer Context: Relationships
- Consumer Contexts: Notifications — `SessionInterestAcknowledgedNotificationHandler` (Web, #6796) writes an InApp notification to the student (`actor:<PlatformActorId>`, filed under `TenantId.Platform`, template `interest.acknowledged`); no Email fallback — an answered request has nothing left to chase
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — every transition is legal only from Open

### SessionInterestLinked
- Classification: Domain Event
- Description: The practitioner saved the session that answers an Acknowledged request, and it was linked to the request (#6794).
- Producer Context: Relationships
- Consumer Contexts: none yet (the student's notification is #6796)
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, SessionId (a bare `Guid` — the Scheduling slot; Relationships holds no reference to Scheduling), OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — a request is linked at most once (INV-REL-014)

### SessionInterestDeclined
- Classification: Domain Event
- Description: The practitioner declined an Open request.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — every transition is legal only from Open

### SessionInterestWithdrawn
- Classification: Domain Event
- Description: The student withdrew their own Open request.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — every transition is legal only from Open

### SessionInterestExpired
- Classification: Domain Event
- Description: The requested window arrived while the request was still Open.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: SessionInterestRequestId, StudentId, PractitionerId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once; refused before the window arrives

### CollaborationRecommended
- Classification: Domain Event
- Description: A student who follows both a studio and a practitioner recommended that they collaborate. A signal only — it creates nothing in Practitioner.
- Producer Context: Relationships
- Consumer Contexts: Notifications — `CollaborationRecommendedNotificationHandler` (Web, #6777) writes an InApp notification (`collaboration.recommended`, correlation key = RecommendationId): to the practitioner (`actor:<PlatformActorId>`, filed under `TenantId.Platform`) for `StudioToPractitioner`, or to EVERY Host of the studio (filed under the studio's tenant) for `PractitionerToStudio`; `CollaborationRecommendationEmailFallbackSweeper` adds one Email per recipient only if their InApp notification is still unread and the recommendation still `Open`, and only where an address resolves
- Required Data: RecommendationId, RecommenderId (a `PlatformActorId`, never a name snapshot — the name is resolved at render time), Direction, PractitionerId, StudioId (a `Guid` reference), Note (optional), OccurredAtUtc
- Tenant Requirements: none — platform-scoped (`IPlatformOwned`); the studio is a reference, not ownership
- Idempotency Considerations: dedupe by RecommendationId

### CollaborationRecommendationDismissed
- Classification: Domain Event
- Description: The recipient (the practitioner, or any host of the studio) dismissed an Open recommendation. The Dismissed row is the permanent per-recommender block.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: RecommendationId, RecommenderId, Direction, PractitionerId, StudioId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — every transition is legal only from Open

### CollaborationRecommendationExpired
- Classification: Domain Event
- Description: An Open recommendation lapsed after `OpenLifetime` (7 days) without an answer.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: RecommendationId, RecommenderId, Direction, PractitionerId, StudioId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — legal only from Open, and only once the lifetime has run

### CollaborationRecommendationSuperseded
- Classification: Domain Event
- Description: The studio and the practitioner became a live collaboration by some route; the Open recommendation about that pair was closed.
- Producer Context: Relationships
- Consumer Contexts: none yet
- Required Data: RecommendationId, RecommenderId, Direction, PractitionerId, StudioId, OccurredAtUtc
- Tenant Requirements: none — platform-scoped
- Idempotency Considerations: raised once — legal only from Open

## Memberships

### MembershipActivated
- Classification: Domain Event
- Description: A membership was issued (`Membership.Create`) and is Active. There is no separate «created» event: issuing and activating are one step, so this is the first event of every membership.
- Producer Context: Memberships
- Consumer Contexts: Booking, Notifications, Analytics
- Required Data: TenantId, MembershipId, ClientId, PlanName, InitialVisits, ValidFrom, ValidUntil, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once, by the factory, at issue time

### MembershipSuspended
- Classification: Domain Event
- Description: An Active membership was suspended (`Membership.Suspend`); it can no longer be selected or consume visits until `Resume`. Suspending an already Suspended membership is a no-op and raises nothing.
- Producer Context: Memberships
- Consumer Contexts: Booking, Notifications, Analytics
- Required Data: TenantId, MembershipId, ReasonCode, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per Active → Suspended transition

### MembershipResumed
- Classification: Domain Event
- Description: A suspended membership became Active again (`Membership.Resume`, #8676). Raised only on the Suspended → Active transition; resuming an Active membership is a no-op and raises nothing. The validity window is not moved and the visit balance is not touched.
- Producer Context: Memberships
- Consumer Contexts: none yet
- Required Data: TenantId, MembershipId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: a repeated resume is a no-op, so the event is raised once per Suspended → Active transition

### MembershipExtended
- Classification: Domain Event
- Description: The last valid day of a membership was moved later (`Membership.Extend`, #7601). Raised in any status; the status, the start and the visit balance are untouched. An extension to the same or an earlier day is refused with `membership.extension_not_later` and raises nothing.
- Producer Context: Memberships
- Consumer Contexts: none yet
- Required Data: TenantId, MembershipId, PreviousValidUntil, NewValidUntil, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: a repeat of the same date is refused, so the event is raised once per actual move

### MembershipPurchaseRequested
- Classification: Domain Event
- Description: A client asked to buy a `MembershipPlan` online (#3733). The purchase attempt exists; no membership does yet.
- Producer Context: Memberships
- Consumer Contexts: Payments (#3736 raises the order), Analytics
- Required Data: TenantId, PurchaseId, ClientId, PlanId, PlanName, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: unique purchase identity
- Notes: carries the full **snapshot** of the plan's terms, not the plan id alone. A consumer must charge and grant what this event says, never what the live plan says now — the plan can be re-priced or withdrawn between the request and the payment landing.

### MembershipPurchaseCompleted
- Classification: Domain Event
- Description: Payment succeeded and the membership was issued (#3733). Carries the id of the membership created through the ordinary `Membership.Create` factory.
- Producer Context: Memberships
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, PurchaseId, ClientId, MembershipId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: emitted once per purchase. A redelivery completing with the **same** membership id is a silent no-op; a **different** id is refused (`membership.purchase_already_completed`) because it means two memberships were created for one payment.

### MembershipPurchaseCancelled
- Classification: Domain Event
- Description: The purchase attempt was abandoned — payment failed, expired, or the client walked away (#3733). Terminal; no membership was created.
- Producer Context: Memberships
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, PurchaseId, ClientId, ReasonCode, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: cancellation idempotent per purchase; refused on an already-completed purchase (undoing that is a refund, in Payments)

## Payments

### PaymentCreated
- Classification: Domain Event
- Description: Payment intent initiated.
- Producer Context: Payments
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, PaymentId, PaymentDomainType, Amount, Currency, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by payment reference

### PaymentSucceeded
- Classification: Integration Event
- Description: Payment settled successfully.
- Producer Context: Payments
- Consumer Contexts: Memberships, Commerce, Analytics, Notifications
- Required Data: TenantId, PaymentId, PaymentDomainType, RelatedBusinessId, SucceededAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: exactly-once effect via payment status versioning

### PaymentFailed
- Classification: Integration Event
- Description: Payment attempt failed.
- Producer Context: Payments
- Consumer Contexts: none directly (#6426) — a membership purchase's cancellation, like a booking's seat
  release, now waits for `PaymentAbandonmentLapsed` rather than this event. Commerce/Notifications/Analytics
  read it for their own funnel/alerting purposes, not to move a subject toward a consistent state.
- Required Data: TenantId, PaymentId, FailureCode, FailedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by provider event id + payment id

### PaymentAccepted
- Classification: Domain Event
- Description: Host confirmed an offline payment receipt (cash, POS, or manual online). Transitions payment from Pending to Accepted without provider settlement.
- Producer Context: Payments
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, PaymentId, OrderId, Method, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — Accept is allowed only once (Pending only)

### PaymentRefunded
- Classification: Integration Event
- Description: Payment refunded (fully). Permitted from Completed (provider-settled), Accepted (offline-confirmed), or RefundOwed status. Reason is mandatory.
- Producer Context: Payments
- Consumer Contexts: none (#3913 — audited; corrected from a stale "Memberships, Commerce, Analytics, Notifications" claim that matched no registered `IOutboxEventHandler`). Justified absence: this is a host- and client-facing bookkeeping fact read directly off the `Payment` row/DTO, not something a consumer reacts to — the host detail sheet (`PaymentDetail.razor`) reads `RefundedAt` straight off the queried feed row, and the client receipt page (`BookingPage.razor`) reads `PaymentStatus.Refunded` the same way. No backlog item asks for a push notification on this event; see `docs/patterns/payment-patterns.md` → *Refund lifecycle*.
- Required Data: TenantId, PaymentId, OrderId, Reason, RefundedAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — refund is allowed only once

### PaymentRefundOwed
- Classification: Domain Event
- Description: The host now owes money back on a settled payment — recorded, never provider-called (DEC-069, #3419 scope). Raised by booking cancellation, order voidance, or a membership-purchase cancellation settling after its order was voided; reason is a closed set (`RefundOwedReason`).
- Producer Context: Payments
- Consumer Contexts: none (#3913 — audited). Justified absence, same reasoning as `PaymentRefunded`: `PaymentDetail.razor` reads `RefundOwedAt` directly off the queried row and gates the host's own "settle" action on `Status == RefundOwed` (`IsRefundOwed`, #3444) — the obligation is discovered by the host viewing the row, not pushed to them.
- Required Data: TenantId, PaymentId, OrderId, Reason, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — `MarkRefundOwed` returns early once already `RefundOwed`, so at-least-once redelivery of whatever triggers it raises no second event

### PaymentRefundedManually
- Classification: Domain Event
- Description: A host attested a refund happened via the provider's own back-office dashboard, out of band from `IRefundProvider` (DEC-069-A, #3419 ruling #5). Carries actor identity and a provider transaction reference so the attestation is auditable and distinguishable from a real `IRefundProvider` confirmation.
- Producer Context: Payments
- Consumer Contexts: none (#3913 — audited). Justified absence, same read path as `PaymentRefunded`: it sets the same `RefundedAt`/`RefundReason` fields `PaymentDetail.razor` already reads, distinguished only by `RefundSourceKind` in reports that need to tell a provider-confirmed refund from a manually-attested one.
- Required Data: TenantId, PaymentId, OrderId, Reason, ActorId, ProviderTransactionReference, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — same guard as `PaymentRefunded` (Completed/Accepted/RefundOwed only)

### PaymentRefundConfirmed
- Classification: Domain Event
- Description: The provider confirmed a refund-attempt row's money moved (DEC-069-A, #3419). Raised on the Refund-kind row itself, never on the charge row it reverses — the charge row's own transition to `Refunded` is a separate event (`PaymentRefunded`) on a separate row.
- Producer Context: Payments
- Consumer Contexts: none (#3913 — audited). Justified absence, but for a DIFFERENT reason than the other four: this event is a reversal attempt's own outcome, not a subject-funding fact — nothing needs to react to it, because `PaymentRefunded` (raised on the original charge row in the same command) is the event that actually matters to a subject. Delivered to the host synchronously anyway, as the return value of the settle command (`SettleRefundCommand` → `HostPaymentClient.SettleRefundAsync`), not via the outbox.
- Required Data: TenantId, PaymentId, ProviderOrderRef, RefundOfPaymentId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: guarded by `IsSettleable` — a non-settleable row throws rather than re-raising

### PaymentRefundRejected
- Classification: Domain Event
- Description: The provider explicitly rejected a refund attempt (never for a timeout or an ambiguous response — DEC-069-A ruling #6 keeps an ambiguous attempt `Pending` for the reconciliation worker). The original charge row is untouched: it stays `RefundOwed` so a host can retry.
- Producer Context: Payments
- Consumer Contexts: none (#3913 — audited). Justified absence: because the original charge row deliberately stays `RefundOwed` on rejection (by construction, so a host can retry), the same `RefundOwedAt` read path that surfaces `PaymentRefundOwed` already re-surfaces this outcome — the host sees "still owed" and retries, whether the attempt failed once or was never tried. This holds whether the rejection came from the host's own synchronous settle action (return value, no outbox involved) or from `ReconcileStuckRefundsCommand`'s background sweep (no synchronous caller, but the row's read state is unchanged from what a fresh RefundOwed already displays).
- Required Data: TenantId, PaymentId, ProviderOrderRef, RefundOfPaymentId, FailureCode, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: guarded by `IsSettleable` — a non-settleable row throws rather than re-raising

### PaymentRefundUnconfirmed
- Classification: Domain Event
- Description: A refund attempt the provider could not confirm for the time the studio configured (`Payments:Refunds:UnconfirmedAfterHours`, 24 h by default; LiqPay answers «unknown» to most) is flagged for the host, and the status sweep stops asking about it (#10937 layer 7, owner 22.11). Raised on the Refund-kind row itself; the row stays `Pending` and keeps the order's refund slot, because the money may already have left, and the original charge stays `RefundOwed`. The host then chooses «Повернення пройшло» (`PaymentRefundConfirmed`, attested by a person) or «Не пройшло» (`PaymentRefundRejected`, code `refund.host_reported_not_made`).
- Producer Context: Payments
- Consumer Contexts: none. Justified absence: the host's «Потребує дії» row for the owed refund already exists and is only re-read as «повернення не підтверджено» (`RefundUnconfirmedAt` on the attempt, `ActionItemsClient`), so nothing needs to react to the flag itself; the two outcomes above close the row through the existing handlers.
- Required Data: TenantId, PaymentId, OrderId, RefundOfPaymentId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: `MarkRefundUnconfirmed` is idempotent and keeps the first flag's time, so a repeat sweep raises no second event

### PaymentRefundBankReturnedMore
- Classification: Domain Event
- Description: The bank reports a refund of more than the attempt asked (D52-X73 п. 1, #12415; monobank Tap to Phone). Raised on the Refund-kind row the first time the recorded figure passes the asked one, on an open attempt or on one already closed as never opened (#12438); nothing settles.
- Producer Context: Payments
- Consumer Contexts: Notifications (`PaymentRefundOverpaidNotificationHandler`): one in-app row for the payee, «Банк повернув 350 ₴ замість 300 ₴»; no e-mail, no push.
- Required Data: TenantId, PaymentId (the attempt), AskedKopecks, ReturnedKopecks, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per attempt; a redelivery collides on the notification's correlation key (the attempt)

### PaymentExpired
- Classification: Domain Event
- Description: A payment stayed Pending past the expiry TTL with no callback, and is presumed abandoned (#3417, INV-PAY-016). Not a statement that the charge failed — the provider was never heard from. A late callback still settles the row, so a consumer must not treat this as final.
- Producer Context: Payments
- Consumer Contexts: Booking (`ReleaseSeatOnPaymentExpiryHandler` — #3639, the seat goes back to the class under tenant policy Required + ReleaseOnExpiry)
- Required Data: TenantId, PaymentId, OrderId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — `Expire` is idempotent and keeps the first expiry's timestamp, so a repeat sweep raises no second event

### PaymentAbandonmentLapsed
- Classification: Domain Event
- Description: A REFUSED attempt's grace window ran out and nothing settled its order (#3832, owner ruling on #3845). Distinct from `PaymentExpired` on purpose: the row is still `Failed` and keeps its `FailureCode`, because the host's money view must go on saying the bank refused the card rather than that the client drifted off. Distinct from `PaymentFailed` in TIMING, which is the ruling: a refusal is not abandonment — the client is usually reaching for a second card — so the seat (or whatever else the money was for) is held until this event, not released on the refusal. Nothing in Payments knows what the money was for; that is the consumer's business.
- Producer Context: Payments
- Consumer Contexts: Booking (`ReleaseSeatOnAbandonmentLapseHandler` — the seat goes back to the class, under tenant policy Required + ReleaseOnExpiry); Memberships (`MembershipPurchaseOnAbandonmentLapsedHandler` — #6426, the purchase is cancelled and its order voided only once the grace window ran out with no successful retry)
- Required Data: TenantId, PaymentId, OrderId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — `LapseAfterFailure` records `FailureLapsedAt` and returns early on a repeat, so an at-least-once sweep raises no second event

### PosChargeInitiated
- Classification: Domain Event
- Description: An in-person terminal charge was handed to the bank's terminal app and its operation handle recorded on the Payment (#2872). **Rail-neutral** (#6407): the same event for PrivatBank «Термінал» and monobank Tap-to-Phone — the rail is the payment's `PaymentProvider`, never a separate event type. A handle in flight is not money received; nothing may be fulfilled on this event.
- Producer Context: Payments
- Consumer Contexts: none — analytics funnel dimension only (`PaymentsFunnelDimensionExtractor`)
- Required Data: TenantId, PaymentId, OrderId, OccurredAt (the operation handle is deliberately not carried)
- Tenant Requirements: TenantId required
- Idempotency Considerations: `InitiatePosCharge` refuses a second handle on the same row (`payment.pos_charge_already_initiated`); a retry is a new attempt row, not a re-raise

### PosChargeCompleted
- Classification: Domain Event
- Description: The bank confirmed the in-person charge; the order may now be fulfilled. Rail-neutral (#6407). What counts as confirmation is per rail: PrivatBank's `check.php`, and for monobank Tap-to-Phone **only** its authenticated status read asked with the studio's own token — a callback is a trigger, never evidence (INV-PAY-023, #6408). An amount that differs from the payment's still completes and is flagged `PaymentRefundOwed(amount_mismatch)` in the same commit.
- Producer Context: Payments
- Consumer Contexts: Memberships (`MembershipOnPosChargeCompletedHandler`); Payments/Web (`WalkInOwnPaymentOnPosChargeCompletedHandler`, `OverSettledOrderOnPosChargeCompletedHandler`, `PosChargeCompletedOnVoidedOrderHandler`); Notifications (`PosChargeCompletedHostNotificationHandler`)
- Required Data: TenantId, PaymentId, OrderId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — `MarkPosChargeCompleted` returns early once the row is not settleable, so a repeated status read or a replayed callback raises no second event

### PosChargeFailed
- Classification: Domain Event
- Description: The bank reported the in-person charge did not succeed (declined, cancelled at the terminal, or monobank's `rejected` / `failed` / `*_not_completed`). Rail-neutral (#6407); for monobank Tap-to-Phone decided by the same authenticated read as completion (INV-PAY-023). Carries a code only — never a card detail or a raw bank message body.
- Producer Context: Payments
- Consumer Contexts: none directly (#6426) — a membership purchase's cancellation, like a booking's seat release, now waits for `PaymentAbandonmentLapsed` rather than this event.
- Required Data: TenantId, PaymentId, OrderId, FailureCode, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by PaymentId — same settleable guard as completion

### PosRefundInitiated
- Classification: Domain Event
- Description: A monobank Tap-to-Phone **refund attempt** was handed to the bank's terminal app (`paymentType=refund` deeplink, keyed on the original charge's `rrn`) and its operation handle recorded on the attempt row (#6425). Deliberately its own event, not `PosChargeInitiated` reused — money is moving OUT on this row, not in, and a feed/report reading the charge-directional event on a Refund row would misreport the direction.
- Producer Context: Payments
- Consumer Contexts: none — same analytics-only shape as `PosChargeInitiated`
- Required Data: TenantId, PaymentId, OrderId, OccurredAt (the operation handle is deliberately not carried)
- Tenant Requirements: TenantId required
- Idempotency Considerations: `InitiatePosRefund` refuses a second handle on the same row (`payment.pos_charge_already_initiated`); a retry is a new attempt row, not a re-raise

### OrderCreated
- Classification: Domain Event
- Note: the **Payments** order (ADR-0017). Commerce raises a same-named event for its own aggregate below; the two are different concepts and are dispatched by full type name, so they never collide at runtime.
- Description: An order exists — what is owed, for whom, and the opaque subject reference it stands for ("booking-<guid>") (#3442, ADR-0017). Raised before any settlement row against it; an order with no settlement yet is a real state, not an error.
- Producer Context: Payments
- Consumer Contexts: Notifications (Web `OrderCreatedPaymentAwaitingActionItemHandler`, #7329 — a booking order that owes money opens the studio's «оплата очікується» item, `ActionItemType.PaymentAwaiting`, addressed to the space and carrying `PayByUtc` as its deadline; a membership, a shop order and a free class raise nothing)
- Note: the item is CLOSED by `PaymentCompleted` / `PaymentAccepted` only when the order is then settled (a deposit leaves it open), and as an informational Expired row by `OrderVoided` (the obligation is gone - a cancelled booking, which is also what releasing the seat on a lapsed attempt does). `PaymentExpired` deliberately does NOT close it: it is an event of one ATTEMPT (a refund attempt expires too), while the item is a fact of the ORDER, and the debt stands until the order is settled or voided (the seat-release on a lapse is what voids it; the held-seat policies were removed, DEC-387). The booking is read from the payment's provider order reference (`booking-<guid>`, with a `:retry:` suffix stripped), because Payments names no booking.
- Required Data: TenantId, OrderId, ClientId, SubjectRef, AmountDueKopecks, Description, OccurredAt
- Optional Data: PayByUtc (#7323, INV-PAY-025) — the pay-by deadline for a booking order under `Required` timing; null otherwise. The booking and its slot are reached through `SubjectRef` (`BookingPaymentOrderId`), not carried, because Payments names neither module.
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by OrderId — an order is created once, and a repeat provisioning of the same subject reference returns the existing order instead of creating a second one

### OrderSubjectRepointed
- Classification: Domain Event
- Description: The order now stands for a different subject — a rescheduled booking is the case that motivates it (#3443). The previous reference stays on the order, so the trail back to the money is not lost; the order itself does not move, and the provider-facing reference on its settlement rows is never rewritten (DEC-070).
- Producer Context: Payments
- Consumer Contexts: none yet
- Required Data: TenantId, OrderId, PreviousSubjectRef, SubjectRef, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: repointing to the subject the order already stands for is a no-op and raises nothing, so at-least-once delivery of whatever triggers it cannot grow the list

### OrderAbandonedWithoutAttempt
- Classification: Domain Event
- Description: An order's window ran out with **no settlement row ever created against it** (#3988) — not a failed attempt, not an expired one, but an attempt that never began. The one abandonment no `Payment`-row predicate can see: `ExpireStalePaymentsCommand` and `LapseFailedPaymentsCommand` are both `.Where(p => …)` over Payments, and there is no row here for either to be true of. Raised by `Order.LapseWithoutAttempt` from `LapseUnattemptedOrdersCommand`'s sweep, which anti-joins Orders against Payments instead. It **announces and does not void**: what an unattempted order means depends on what it is for, and Payments must not know (ADR-0004).
- Producer Context: Payments
- Consumer Contexts: Memberships (`MembershipPurchaseOnOrderUnattemptedHandler` — #3988, a purchase with no money is nothing and is cancelled); Booking (`ReleaseSeatOnOrderUnattemptedHandler` — #5566, the seat goes back to the class under tenant policy Required + ReleaseOnExpiry, and is left standing under Off/Optional because an unpaid booking is a legal state there)
- Required Data: TenantId, OrderId, SubjectRef, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by OrderId — `LapseWithoutAttempt` records `AttemptLapsedAt` and returns early on a repeat, so the 15-minute sweep raises no second event. That marker is a **one-way door**: a subject whose prefix is not in the sweep's announced set is never announced at all, and a row marked before its subscriber existed stays invisible to it (#4000 cleared exactly that residue by data migration).
- Note: the sweep is **scoped** to subject prefixes that have a subscriber, supplied from `Program.cs` (#3991). Adding a consumer here means adding its prefix there in the same change — `UnattemptedSweepScopeCoversEverySubscriberTests` fails the build otherwise.

### PaymentReminderRequested
- Classification: Domain Event
- Description: The host asked for ONE reminder to the payer of an order that is still owed (#7329, A7 — the manual «Нагадати»). Raised by `Order.RequestReminder` from `RemindToPayHandler`; it announces the request and does not send anything or move money. The order records `LastReminderRequestedAt`, which is what limits the next request to one per `Order.ReminderInterval` (24 h).
- Producer Context: Payments
- Consumer Contexts: Notifications (Web `PaymentReminderRequestedHandler`, #7329): turns it into the email `payment.client_payment_reminder` to the payer, resolving who that is from `ClientId` (a CRM client or a platform actor), with the amount still owed and a link to the class; nothing is sent for a booking that is gone or no longer confirmed, or for a subject that is not a booking. Its correlation key is the order and the instant of the request, so a redelivery is refused as a duplicate and a reminder a day later is a new message
- Required Data: TenantId, OrderId, ClientId, SubjectRef, OutstandingKopecks, RequestedBy, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: none needed beyond the order's own mark — a repeat inside the interval is refused (`payment.reminder_too_soon`), so a replay of the command raises nothing.
- Note: `RequestedBy` is the host, kept for audit; the payer's name and the amount's wording are the subscriber's.

### StoredPaymentMethodSaved
- Status: **Target — not yet raised in code.** Design ratified in DEC-067; implementation tracked under #2296.
- Classification: Domain Event
- Description: Student's payment credential tokenized and saved for reuse (opaque provider token + masked display only — never raw card data).
- Producer Context: Payments
- Consumer Contexts: Notifications (future — new-card-added alert, see DEC-067)
- Required Data: TenantId, StoredPaymentMethodId, ClientId, Provider, MaskedCardDisplay, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe at command level by TenantId + Provider + ProviderToken

### StoredPaymentMethodRevoked
- Status: **Target — not yet raised in code.** Design ratified in DEC-067; implementation tracked under #2296.
- Classification: Domain Event
- Description: Student revoked a saved payment method.
- Producer Context: Payments
- Consumer Contexts: Notifications (future)
- Required Data: TenantId, StoredPaymentMethodId, ClientId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: fires once per Active→Revoked transition only; repeat revoke raises nothing

### PaymentProviderConnected
- Status: Raised in code (domain — #2344). Persistence/dispatch pending #2345.
- Classification: Domain Event
- Description: A tenant connected (or reconnected after a prior disconnect) its own monobank/LiqPay merchant credential, replacing reliance on the platform-wide fallback token for that provider. TRC-014.
- Producer Context: Payments
- Consumer Contexts: none yet (candidate future: Notifications — "payment provider connected" confirmation)
- Required Data: TenantId, PaymentProviderConnectionId, Provider, ConnectedByUserId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per Connect/Reconnect transition; never carries the credential

### PaymentProviderCredentialRotated
- Status: Raised in code (domain — #2344). Persistence/dispatch pending #2345.
- Classification: Domain Event
- Description: A tenant rotated its provider credential (e.g. after a token leak or scheduled rotation). CredentialVersion increments on every rotation.
- Producer Context: Payments
- Consumer Contexts: none yet
- Required Data: TenantId, PaymentProviderConnectionId, Provider, CredentialVersion, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per successful rotation; never carries the credential

### PayoutDestinationUpdated
- Status: Raised in code (domain — #2344). Persistence/dispatch pending #2345.
- Classification: Domain Event
- Description: A tenant updated the masked payout-destination display for a connected provider. Payload deliberately excludes the masked display itself — no unnecessary internal aggregate state leakage; a subscriber reads the new value back via the query, not the event.
- Producer Context: Payments
- Consumer Contexts: none yet
- Required Data: TenantId, PaymentProviderConnectionId, Provider, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per successful update

### PaymentProviderDisconnected
- Status: Raised in code (domain — #2344). Persistence/dispatch pending #2345; pending-payment guard pending #2346 (INV-PAY-012).
- Classification: Domain Event
- Description: A tenant disconnected a provider connection. Idempotent at the aggregate level (INV-PAY-014) — a repeat disconnect raises nothing.
- Producer Context: Payments
- Consumer Contexts: none yet
- Required Data: TenantId, PaymentProviderConnectionId, Provider, OccurredAt, ReasonCode (optional)
- Tenant Requirements: TenantId required
- Idempotency Considerations: fires once per Connected→Disconnected transition only; repeat disconnect raises nothing

## Notifications

### NotificationRequested
- Classification: Domain Event
- Description: Notification intent created from business trigger.
- Producer Context: Notifications
- Consumer Contexts: Automation, Integrations, Analytics
- Required Data: TenantId, NotificationId, Channel, TemplateKey, RecipientRef, RequestedAtUtc
- Tenant Requirements: TenantId required, except a request with no studio (null, DEC-366)
- Idempotency Considerations: dedupe by business correlation id + channel

### NotificationSent
- Classification: Integration Event
- Description: Notification delivered successfully.
- Producer Context: Notifications
- Consumer Contexts: Analytics, CRM (timeline)
- Required Data: TenantId, NotificationId, Channel, DeliveredAtUtc, ProviderMessageId
- Tenant Requirements: TenantId required
- Idempotency Considerations: provider delivery receipt dedupe

### NotificationFailed
- Classification: Integration Event
- Description: Notification delivery failed.
- Producer Context: Notifications
- Consumer Contexts: Automation, Analytics, CRM (timeline)
- Required Data: TenantId, NotificationId, Channel, FailureCode, FailedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by attempt id

### NotificationUndeliverable
- Classification: Domain Event
- Description: The request has no address on its channel and will never be retried (terminal, INV-NTF-003).
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: TenantId (null for a request with no studio), NotificationId, Channel, FailureCode, OccurredAtUtc, AttemptKey
- Tenant Requirements: TenantId null for a request or person with no studio (DEC-361, DEC-366)
- Idempotency Considerations: attempt key

### ActionItemChanged
- Classification: Domain Event
- Description: An action item of a recipient was opened, resolved or expired (`ActionItemChange`: Opened, Resolved, Expired); the signal behind the live «Потребує дії» list.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: TenantId (null for a person with no studio), ActionItemId, RecipientRef, Change, OccurredAtUtc
- Tenant Requirements: TenantId null for a request or person with no studio (DEC-361, DEC-366)
- Idempotency Considerations: item id and change

### PushSubscriptionRegistered
- Classification: Domain Event
- Description: A device registered a Web Push endpoint for a person.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: SubscriptionId, ActorId, RegisteredAtUtc
- Tenant Requirements: platform-scoped: carries an actor, never a TenantId
- Idempotency Considerations: endpoint is unique

### NotificationPreferenceUpdated
- Classification: Domain Event
- Description: A person set a preference for a notification type and channel inside a studio.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: TenantId, PreferenceId, RecipientId, NotificationType, Channel, IsEnabled
- Tenant Requirements: TenantId required
- Idempotency Considerations: last write wins

### PlatformNotificationPreferenceUpdated
- Classification: Domain Event
- Description: A person set a preference for a notification type and channel on the platform level (no studio).
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: ActorId, PreferenceId, NotificationType, Channel, IsEnabled
- Tenant Requirements: platform-scoped: carries an actor, never a TenantId
- Idempotency Considerations: last write wins

### PlatformQuietHoursUpdated
- Classification: Domain Event
- Description: A person changed their quiet hours.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: ActorId, IsEnabled, Start, End, TimeZoneId
- Tenant Requirements: platform-scoped: carries an actor, never a TenantId
- Idempotency Considerations: last write wins

### PlatformCountdownPreferenceUpdated
- Classification: Domain Event
- Description: A person changed their countdown threshold.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: ActorId, Threshold
- Tenant Requirements: platform-scoped: carries an actor, never a TenantId
- Idempotency Considerations: last write wins

### PlatformDigestPreferenceUpdated
- Classification: Domain Event
- Description: A person changed the cadence of their digest.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: ActorId, Cadence
- Tenant Requirements: platform-scoped: carries an actor, never a TenantId
- Idempotency Considerations: last write wins

### TenantNotificationDefaultsUpdated
- Classification: Domain Event
- Description: A studio changed which channels are on by default.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: TenantId, OperationalEnabled, EmailEnabledByDefault, TelegramEnabledByDefault
- Tenant Requirements: TenantId required
- Idempotency Considerations: last write wins

### TenantDefaultQuietHoursUpdated
- Classification: Domain Event
- Description: A studio changed its default quiet hours.
- Producer Context: Notifications
- Consumer Contexts: none registered (the outbox marks it handled with no subscriber)
- Required Data: TenantId, Enabled, Start, End, TimeZoneId
- Tenant Requirements: TenantId required
- Idempotency Considerations: last write wins

Note (#8688): `NotificationRequested`, `NotificationSent` and `NotificationFailed` carry a nullable `TenantId` too — null for a request with no studio (DEC-366). «Consumer Contexts: none registered» is the state of the outbox census at the time of writing and goes stale; the census command is in `domain-event-outbox.md`.

## Commerce

### OrderCreated
- Classification: Domain Event
- Description: Commerce order created.
- Producer Context: Commerce
- Consumer Contexts: Payments, Analytics, Notifications
- Required Data: TenantId, OrderId, ClientId, TotalAmount, Currency, CreatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by order id/client cart snapshot key

### OrderPaid
- Classification: Integration Event
- Description: Order marked paid after settlement.
- Producer Context: Commerce (triggered by Payments)
- Consumer Contexts: Notifications, Analytics, Fulfillment processes
- Required Data: TenantId, OrderId, PaymentId, PaidAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: paid transition once per order version

### OrderCancelled
- Classification: Domain Event
- Description: Order cancelled.
- Producer Context: Commerce
- Consumer Contexts: Payments, Notifications, Analytics
- Required Data: TenantId, OrderId, CancelledAtUtc, ReasonCode
- Tenant Requirements: TenantId required
- Idempotency Considerations: cancellation idempotent per order

### OrderConfirmed
- Classification: Domain Event
- Description: A shop order that waited for payment was confirmed: nothing is left owing on its Payments order (#9392, ADR-0017). An order is placed Pending (DEC-445); one still Pending three days later is cancelled by the hourly `ShopOrderPaymentLapseWorker`, which raises `OrderCancelled`; an order with part of its price already in is left for the space. A waiting order whose debt the host dismisses («Скасувати борг») is cancelled at once by `ShopOrderCancelOnDebtDismissedHandler`, the consumer of `OrderVoided` with reason `host.dismissed`.
- Producer Context: Shop (`Order.Confirm`, from the `ShopOrderConfirmOn…Handler` settlement consumers and the desk's «Отримати і видати»)
- Consumer Contexts: none yet
- Required Data: TenantId, OrderId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: only a `Pending` order moves; a redelivery or a cancelled order raises nothing

### OrderIssued
- Classification: Domain Event
- Description: The goods of a confirmed order were handed to the buyer («Видати», D30-K6, DEC-287). `OrderStatus.Issued = 4`, appended at the end of the persisted enum.
- Producer Context: Shop (`Order.Issue`)
- Consumer Contexts: none yet (the Payments settle-then-issue step is #7514)
- Required Data: TenantId, OrderId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: issuing once — a second `Issue` is refused (`shop.order_already_issued`), a cancelled order is not issuable (`shop.order_not_issuable`)

### OrderFulfilled
- Classification: Integration Event
- Description: Order fulfillment completed.
- Producer Context: Commerce
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, OrderId, FulfilledAtUtc, FulfillmentType
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by fulfillment reference

### GiftCertificateIssued
- Classification: Domain Event
- Description: Gift certificate created and issued.
- Producer Context: Commerce
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, GiftCertificateId, Value, Currency, IssuedAtUtc, ExpiryUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by gift certificate code/reference

### GiftCertificateRedeemed
- Classification: Integration Event
- Description: Gift certificate redeemed in business flow.
- Producer Context: Commerce
- Consumer Contexts: Payments, Analytics, Notifications
- Required Data: TenantId, GiftCertificateId, RedeemedAtUtc, RedeemedAmount, RelatedBusinessId
- Tenant Requirements: TenantId required
- Idempotency Considerations: redemption operation with monotonic remaining balance version

### GiftCertificateExpired
- Classification: Domain Event
- Description: Gift certificate expired unused/partially used.
- Producer Context: Commerce
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, GiftCertificateId, ExpiredAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: expiry emitted once per certificate lifecycle

## Gamification

### AchievementUnlocked
- Classification: Domain Event
- Description: A subject (a CRM client, or a platform actor on a teacher's plan) reached achievement criteria.
- Producer Context: Gamification
- Consumer Contexts: Notifications, Analytics, CRM timeline
- Required Data: TenantId (null for a platform-actor subject), Subject (Kind, Id), AchievementId, UnlockedAtUtc
- Tenant Requirements: TenantId present iff the subject is a Client (DEC-154); a platform actor has no tenant (DEC-011)
- Idempotency Considerations: dedupe by (tenant, subject kind, subject id, achievement type); the event describes itself in a platform actor's data export (DEC-137)

### RewardGranted
- Classification: Integration Event
- Description: Reward allocated to a subject (a CRM client, or a platform actor on a teacher's plan).
- Producer Context: Gamification
- Consumer Contexts: Notifications, Analytics, Commerce/Memberships (if applicable)
- Required Data: TenantId (null for a platform-actor subject), Subject (Kind, Id), RewardId, GrantedAtUtc, RewardType, RewardValue
- Tenant Requirements: TenantId present iff the subject is a Client (DEC-154); a platform actor has no tenant (DEC-011)
- Idempotency Considerations: dedupe by reward grant id and by (tenant, subject kind, subject id, source); the event describes itself in a platform actor's data export (DEC-137)

### RuleRewardGranted
- Classification: Domain Event
- Description: A badge was given because an owner's reward rule fired (#7397). Not `RewardGranted`: that event's contract is a priced reward and the points it cost, and the data export reads it by that shape.
- Producer Context: Gamification
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId (null for a platform-actor subject), Subject (Kind, Id), GrantId, RuleId, BadgeName, GrantedAtUtc
- Tenant Requirements: TenantId present iff the subject is a Client (DEC-154); a platform actor has no tenant (DEC-011)
- Idempotency Considerations: dedupe by (tenant, subject kind, subject id, source), where the source names the fact and the rule (`<fact>@<ruleId>`); describes itself in a platform actor's data export (DEC-137)

### RuleFreeClassGranted
- Classification: Domain Event
- Description: A free class was given to a studio's client because the studio's reward rule fired (#7400, DEC-248 item 6). Raised by `RewardGrant.GrantFreeClassFromRule`; `Visits` is the rule's value.
- Producer Context: Gamification
- Consumer Contexts: Memberships (Web `FreeClassMembershipOnRewardRuleGrantedHandler` — makes one membership of `Visits` visits, 90 days, covering individual sessions; consumed and restored by the existing booking path)
- Required Data: TenantId, Subject (Kind = Client, Id), GrantId, RuleId, Visits, OccurredAt
- Tenant Requirements: TenantId always present — a free class is a studio's, and a teacher without a studio gets none (DEC-248 item 6)
- Idempotency Considerations: the grant is deduped by (tenant, subject, source); the membership by the grant id (stored in `source_booking_id`, unique per tenant), so a redelivery makes no second one

### RuleDiscountGranted
- Classification: Domain Event
- Description: A discount was given to a studio's client because the studio's reward rule fired (#8074, DEC-455). Raised by `RewardGrant.GrantDiscountFromRule`; `Percent` is the rule's value.
- Producer Context: Gamification
- Consumer Contexts: Payments (Web `DiscountCouponOnRewardRuleGrantedHandler` — makes one `DiscountCoupon` of `Percent`, 90 days); Notifications (Web `RewardDiscountGrantedNotificationHandler`, after it — one in-app row for the client with the coupon's last day, #13818)
- Required Data: TenantId, Subject (Kind = Client, Id), GrantId, RuleId, Percent, OccurredAt
- Tenant Requirements: TenantId always present — a teacher without a studio gives no discount (DEC-248 item 6)
- Idempotency Considerations: the grant is deduped by (tenant, subject, source); the coupon by the grant id (unique per tenant), so a redelivery makes no second one

### RewardRuleCreated / RewardRuleUpdated / RewardRuleDeactivated
- Classification: Domain Event
- Description: An owner created, edited or switched off a reward rule (#7397).
- Producer Context: Gamification
- Consumer Contexts: Analytics
- Required Data: TenantId (null for a teacher's rule), Owner (Kind, Id), RuleId, Trigger, Kind, OccurredAtUtc
- Tenant Requirements: TenantId present iff the owner is a studio (DEC-248 D20-R4); a teacher with no studio has no tenant (DEC-011)
- Idempotency Considerations: deactivating a rule that is already off raises nothing; a teacher's rule events describe themselves in their data export (DEC-137)

### ChallengeCompleted
- Classification: Domain Event
- Description: Client completed challenge conditions.
- Producer Context: Gamification
- Consumer Contexts: Notifications, Analytics
- Required Data: TenantId, ClientId, ChallengeId, CompletedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by client-challenge key

## Integrations

### ExternalProviderConnected
- Classification: Domain Event
- Description: Tenant external provider capability was connected and credentials were stored securely.
- Producer Context: Integrations
- Consumer Contexts: Operations, Analytics
- Required Data: TenantId, Provider, Capability, ConnectedByUserId, ConnectedAtUtc, ScopesGranted
- Tenant Requirements: TenantId required
- Idempotency Considerations: one active connection per TenantId + Provider + Capability

### ExternalProviderDisconnected
- Classification: Domain Event
- Description: Tenant external provider capability was disconnected without necessarily revoking historical audit records.
- Producer Context: Integrations
- Consumer Contexts: Operations, Analytics
- Required Data: TenantId, Provider, Capability, DisconnectedAtUtc, ReasonCode
- Tenant Requirements: TenantId required
- Idempotency Considerations: repeated disconnect is a safe no-op once inactive

### ExternalCredentialStored
- Classification: Domain Event
- Description: Provider credentials were stored for a tenant integration after connection.
- Producer Context: Integrations
- Consumer Contexts: Operations, Security Audit
- Required Data: TenantId, AccountId, Provider, Capability, OccurredAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by AccountId + initial credential version

### ExternalCredentialRotated
- Classification: Domain Event
- Description: Provider credential reference was rotated after token refresh.
- Producer Context: Integrations
- Consumer Contexts: Operations, Security Audit
- Required Data: TenantId, AccountId, Provider, Capability, NewVersion, OccurredAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by AccountId + NewVersion

### ExternalCredentialRevoked
- Classification: Domain Event
- Description: Provider credential references were revoked and cleared for a tenant integration.
- Producer Context: Integrations
- Consumer Contexts: Operations, Security Audit
- Required Data: TenantId, AccountId, Provider, Capability, RevokedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: repeated revoke is a safe no-op once revoked

### ExternalTokenRefreshed
- Classification: Domain Event
- Description: Provider access credential was refreshed and stored as a new credential version.
- Producer Context: Integrations
- Consumer Contexts: Operations, Security Audit
- Required Data: TenantId, Provider, Capability, CredentialVersion, RefreshedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by AccountId + CredentialVersion

### ExternalProviderAuthFailed
- Classification: Domain Event
- Description: Provider authentication or token refresh failed for a tenant integration.
- Producer Context: Integrations
- Consumer Contexts: Operations, Notifications (internal alerts if introduced)
- Required Data: TenantId, Provider, Capability, ErrorCode, FailedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: repeated failures may be logged as separate attempts with correlation id

### IntegrationWebhookReceived
- Classification: Integration Event
- Description: Authenticated provider webhook payload was accepted for processing.
- Producer Context: Integrations
- Consumer Contexts: Owner modules reached through normalized commands/events
- Required Data: TenantId, Provider, Capability, IdempotencyKey, ReceivedAtUtc, CorrelationId
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by TenantId + Provider + Capability + IdempotencyKey

### IntegrationWebhookFailed
- Classification: Integration Event
- Description: Provider webhook processing failed after tenant/provider resolution.
- Producer Context: Integrations
- Consumer Contexts: Operations, Notifications (internal alerts if introduced)
- Required Data: TenantId, Provider, Capability, IdempotencyKey, ErrorCode, FailedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: failure records preserve idempotency key for replay/diagnostics

### IntegrationSyncCompleted
- Classification: Integration Event
- Description: Provider synchronization completed for a tenant capability.
- Producer Context: Integrations
- Consumer Contexts: Analytics, Operations
- Required Data: TenantId, Provider, Capability, SyncWindow, CompletedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by TenantId + Provider + Capability + SyncWindow

### IntegrationSyncFailed
- Classification: Integration Event
- Description: Provider synchronization failed for a tenant capability.
- Producer Context: Integrations
- Consumer Contexts: Operations, Notifications (internal alerts if introduced)
- Required Data: TenantId, Provider, Capability, SyncWindow, ErrorCode, FailedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: repeated failures may be logged per attempt and correlated by SyncWindow

### IntegrationSettingsUpdated
- Classification: Domain Event
- Description: Tenant integration settings or mapping rules changed without exposing credentials.
- Producer Context: Integrations
- Consumer Contexts: Operations, Analytics
- Required Data: TenantId, Provider, Capability, ChangedFields, UpdatedByUserId, UpdatedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by settings revision/change token

### TenantIntegrationActivated / TenantIntegrationDeactivated
- Classification: Domain Event
- Description: `TenantIntegration.Activate`/`Deactivate` state transitions (#4407).
- Producer Context: Integrations
- Consumer Contexts: Operations (admin status surfacing)
- Required Data: TenantIntegrationId, TenantId, Provider, Capability, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: aggregate-versioned; not replayed independently

### TenantIntegrationErrorRecorded
- Classification: Domain Event
- Description: `TenantIntegration.RecordError` — the connection itself is broken (#4407).
- Producer Context: Integrations
- Consumer Contexts: Operations
- Required Data: TenantIntegrationId, TenantId, Provider, Capability, ErrorMessage, OccurredAt
- Tenant Requirements: TenantId required

### TenantIntegrationDegraded / TenantIntegrationRecovered
- Classification: Domain Event
- Description: `TenantIntegration.MarkDegraded`/`MarkRecovered` (#4407, `IntegrationStatus.Degraded`). The
  connection itself is fine; the most recent capability-level sync attempt (e.g. one calendar-event write)
  failed and is retrying asynchronously — distinct from `TenantIntegrationErrorRecorded`, which means the
  connection is broken. `IsEnabled` stays `true` throughout Degraded, so a dependent session publish is
  never blocked.
- Producer Context: Integrations
- Consumer Contexts: Operations (admin "sync paused — reconnect" badge)
- Required Data: TenantIntegrationId, TenantId, Provider, Capability, Reason (Degraded only), OccurredAt
- Tenant Requirements: TenantId required

### TenantIntegrationSyncCompleted / TenantIntegrationSyncFailed
- Classification: Domain Event
- Description: Per-item sync outcome for one capability-level unit of work (e.g. one Google Calendar
  event for one session) — introduced for #4397 Pattern A calendar sync (#4407). **Distinct granularity
  from `IntegrationSyncCompleted`/`IntegrationSyncFailed` above**, which describe a batch/window sync and
  have no implementation in code; do not conflate the two pairs when adding a consumer.
- Producer Context: Integrations
- Consumer Contexts: Operations, Analytics
- Required Data: TenantIntegrationId, TenantId, Provider, Capability, SessionId, ExternalItemId (Completed
  only) / ErrorMessage (Failed only), OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by TenantId + SessionId + ExternalItemId (Completed) or by
  TenantId + SessionId + attempt count (Failed, see `TenantCalendarSyncRecord.AttemptCount`, #4408)

### TenantIntegrationViewed
- Classification: Audit Event
- Description: Tenant admin viewed integration status/diagnostics.
- Producer Context: Integrations
- Consumer Contexts: Operations, Analytics
- Required Data: TenantId, Provider, Capability, ViewedAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: audit event; repeated views are valid separate facts

### TenantIntegrationDisabled
- Classification: Domain Event
- Description: Tenant admin disabled/revoked an integration capability.
- Producer Context: Integrations
- Consumer Contexts: Operations, Notifications (internal alerts if introduced)
- Required Data: TenantId, Provider, Capability, DisabledAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: repeated disable/revoke commands are safe once the capability is inactive

## Learning Paths

### StudentEnrolled
- Classification: Domain Event
- Description: A student was enrolled into a learning path.
- Producer Context: Learning Paths
- Consumer Contexts: Gamification (points award), Notifications, Analytics
- Required Data: TenantId, EnrollmentId, LearningPathId, ClientId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by EnrollmentId; re-enrolment after withdrawal creates a new EnrollmentId

### StepCompleted
- Classification: Domain Event
- Description: A student completed a step within their enrollment.
- Producer Context: Learning Paths
- Consumer Contexts: Gamification (points award), Analytics
- Required Data: TenantId, EnrollmentId, LearningPathId, ClientId, StepId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: completing the same step twice is idempotent — the event is raised only on first completion

### EnrollmentCompleted
- Classification: Domain Event
- Description: A student completed all required steps in a learning path.
- Producer Context: Learning Paths
- Consumer Contexts: Gamification (bonus points), Notifications, Analytics, Certificates
- Required Data: TenantId, EnrollmentId, LearningPathId, ClientId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: raised once per enrollment; dedupe by EnrollmentId

### EnrollmentWithdrawn
- Classification: Domain Event
- Description: A student withdrew from a learning path enrollment.
- Producer Context: Learning Paths
- Consumer Contexts: Analytics, Notifications
- Required Data: TenantId, EnrollmentId, LearningPathId, ClientId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: withdrawal is terminal; a new enrollment creates a distinct EnrollmentId

### LearningPathOwnerMovedOnMerge
- Classification: Domain Event
- Description: A teacher-owned plan moved onto the surviving account of a DEC-137 merge (#6305).
- Producer Context: Learning Paths
- Consumer Contexts: none yet
- Required Data: PathId, SurvivorActorId, RetiredActorId, Slug (re-slugged on a collision), OccurredAt
- Tenant Requirements: none — a teacher plan has no tenant (DEC-146 (item 5 is DEC-154's))
- Idempotency Considerations: the merge step reads the retired actor's plans fresh, so a redelivered merge finds none and raises nothing

### EnrollmentMovedOnMerge
- Classification: Domain Event
- Description: An enrolment's platform-actor references (teacher-plan owner snapshot, actor subject) moved onto the surviving account of a DEC-137 merge (#6305).
- Producer Context: Learning Paths
- Consumer Contexts: none yet
- Required Data: EnrollmentId, LearningPathId, PlanOwner, Subject (both after the move), SurvivorActorId, RetiredActorId, OccurredAt
- Tenant Requirements: none — only teacher-plan owners and actor subjects move, and neither carries a tenant
- Idempotency Considerations: as LearningPathOwnerMovedOnMerge

## Automation

### WorkflowTriggered
- Classification: Integration Event
- Description: Automation workflow execution started from trigger.
- Producer Context: Automation
- Consumer Contexts: Notifications, CRM, Analytics, Integrations
- Required Data: TenantId, WorkflowExecutionId, WorkflowId, TriggerSource, TriggeredAtUtc
- Tenant Requirements: TenantId required
- Idempotency Considerations: trigger correlation id dedupe

### WorkflowCompleted
- Classification: Integration Event
- Description: Automation workflow execution finished successfully.
- Producer Context: Automation
- Consumer Contexts: Analytics, CRM/Notifications (for status traceability)
- Required Data: TenantId, WorkflowExecutionId, CompletedAtUtc, OutcomeCode
- Tenant Requirements: TenantId required
- Idempotency Considerations: completion emitted once per execution id

### WorkflowFailed
- Classification: Integration Event
- Description: Automation workflow execution failed.
- Producer Context: Automation
- Consumer Contexts: Analytics, Notifications (internal alerts), Operations
- Required Data: TenantId, WorkflowExecutionId, FailedAtUtc, FailureCode
- Tenant Requirements: TenantId required
- Idempotency Considerations: dedupe by execution id + failure stage

## ContentHub

### ContentPageCreated
- Classification: Domain Event
- Description: A new content page was created in Draft status.
- Producer Context: ContentHub
- Consumer Contexts: Analytics, Search indexing
- Required Data: TenantId, ContentPageId, Slug, Title, CreatedAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: deduplicate by ContentPageId

### ContentPagePublished
- Classification: Domain Event
- Description: A content page was moved to Published status and made publicly accessible.
- Producer Context: ContentHub
- Consumer Contexts: Public site rendering, Analytics, Notifications
- Required Data: TenantId, ContentPageId, Slug, PublishedAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: deduplicate by ContentPageId + PublishedAt

### ContentPageUnpublished
- Classification: Domain Event
- Description: A published content page was returned to Draft.
- Producer Context: ContentHub
- Consumer Contexts: Public site cache invalidation, Analytics
- Required Data: TenantId, ContentPageId, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: deduplicate by ContentPageId + event sequence

### ContentPageContentUpdated
- Classification: Domain Event
- Description: Title or block content of a content page was changed. Payload carries the updated block list.
- Producer Context: ContentHub
- Consumer Contexts: Search indexing, Public site cache invalidation
- Required Data: TenantId, ContentPageId, UpdatedAt, Blocks (ordered list of BlockId + BlockType)
- Tenant Requirements: TenantId required
- Idempotency Considerations: version/UpdatedAt monotonically increasing

### ContentPageSlugChanged
- Classification: Domain Event
- Description: The URL slug of a content page was changed.
- Producer Context: ContentHub
- Consumer Contexts: SEO redirect table, Search indexing
- Required Data: TenantId, ContentPageId, OldSlug, NewSlug, OccurredAt
- Tenant Requirements: TenantId required
- Idempotency Considerations: deduplicate by ContentPageId + OldSlug + NewSlug
