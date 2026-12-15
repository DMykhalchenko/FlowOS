# Traceability Matrix

## Purpose

Provide end-to-end traceability across domain design, delivery planning, and quality assurance.

Primary chain:

`Workflow -> Invariants -> Commands/Queries -> Events -> Tests -> Milestones`

## How to Use

- During planning: ensure every workflow maps to implementation and tests.
- During implementation: link PR/issue to matrix row IDs.
- During release: verify milestone closure against matrix coverage.

## Matrix Columns

- Trace ID
- Workflow
- Invariants
- Commands / Queries
- Events
- Test Focus
- Milestone
- Notes

---

## Core Matrix

### TRC-001
- Workflow: Tenant Onboarding Lifecycle
- Invariants: INV-TEN-001, INV-TEN-002, INV-TEN-003, INV-X-001
- Commands / Queries: CreateTenant, ActivateTenant, ConfigureTenantSettings, GetTenantSettings
- Events: TenantCreated, TenantSettingsConfigured, TenantActivated
- Test Focus: tenant uniqueness, valid activation transition, tenant scope enforcement
- Milestone: M0 Foundation
- Notes: blocks all tenant-owned module rollout

### TRC-002
> **Status: planned — not implemented.** CRM has no `Lead` aggregate, command or event in `src/Modules/CRM` (audit AUD-CRM-007, `docs/audit/crm-audit.md`). Described here as design intent only.

- Workflow: Lead Lifecycle
- Invariants: INV-CRM-001, INV-CRM-002, INV-X-001
- Commands / Queries: CreateLead, QualifyLead, ConvertLeadToClient, SearchLeads, SearchClients
- Events: LeadCreated, LeadQualified, LeadConverted, ClientCreated
- Test Focus: one-time conversion, tenant-scoped lead/client visibility
- Milestone: M4 CRM
- Notes: integration ingestion should map via ACL

### TRC-003
- Workflow: Client Lifecycle
- Invariants: INV-CRM-002, INV-MEM-001, INV-X-001
- Commands / Queries: UpdateClientProfile, CreateMembership, RequestBooking, MarkAttendance
- Events: ClientCreated, MembershipActivated, BookingCreated, AttendanceMarked, RewardGranted
- Test Focus: progression validity, inactive client edge cases
- Milestone: M1 Core Domain Slice (partial), M2 Memberships, M9 Gamification
- Notes: spans multiple milestones by design

### TRC-004
- Workflow: Scheduling Lifecycle
- Invariants: INV-SCH-001, INV-SCH-002, INV-SCH-006, INV-SCH-007 (readers application-enforced), INV-X-001
- Commands / Queries: CreateSchedule, CreateScheduleSlot, AssignInstructorToSlot, OpenBookingForSlot, GetSchedule
- Events: ScheduleCreated, ScheduleUpdated, InstructorAssigned, BookingOpened, ClassCancelled
- Test Focus: slot validity, cancellation/open booking consistency
- Milestone: M1 Core Domain Slice
- Notes: foundational for booking flows

### TRC-005
- Workflow: Booking Lifecycle
- Invariants: INV-BKG-001..010, INV-TEN-002, INV-X-001, INV-X-003
- Commands / Queries: RequestBooking, ConfirmBooking, CancelBooking, JoinWaitlist, LeaveWaitlist, PromoteFromWaitlist, GetClientBookings, GetClientWaitlistEntry, GetWaitlistPosition
- Events: BookingCreated, BookingConfirmed, BookingCancelled, WaitlistEntryCreated, WaitlistPromoted
- Test Focus: capacity, cancellation window, waitlist promotion, tenant isolation
- Milestone: M1 Core Domain Slice
- Notes: primary MVP risk area

### TRC-006
- Workflow: Attendance Lifecycle
- Invariants: INV-ATT-001, INV-ATT-002, INV-MEM-003, INV-X-001
- Commands / Queries: MarkAttendance, RecordNoShow, RemoveAttendance, GetAttendanceByClass
- Events: AttendanceMarked, NoShowRecorded, AttendanceRemoved, VisitConsumed
- Test Focus: attendance idempotency, visit consumption rules
- Milestone: M1 Core Domain Slice, M2 Memberships
- Notes: drives gamification and retention analytics

### TRC-007
- Workflow: Membership Usage (Attendance-Driven Visit Consumption)
- Invariants: INV-MEM-001..003, INV-PAY-001, INV-X-001, INV-X-003
- Commands / Queries: ConsumeVisit, GetActiveMembershipForClient, GetMembershipUsage
- Events: AttendanceMarked → VisitConsumed (chain trigger), VisitConsumed → NotificationRequested (downstream signal)
- Test Focus: consumption idempotency per attendance, negative-balance prevention, tenant isolation, `AttendanceMarked → VisitConsumed → NotificationRequested` event chain
- Milestone: M1 Core Domain Slice (membership usage subset), M2 Memberships
- Notes: Membership usage sits between Attendance and Notification in the first vertical slice chain. `AttendanceMarked` is the trigger; `VisitConsumed` is the signal downstream consumers (Notifications, Gamification, Analytics) react to.

### TRC-008
- Workflow: Payment Lifecycle
- Invariants: INV-PAY-001..004, INV-X-004
- Commands / Queries: CreatePayment, ValidatePaymentWebhook, MarkPaymentSucceeded, MarkPaymentFailed, ReconcilePaymentStatus
- Events: PaymentCreated, PaymentSucceeded, PaymentFailed, PaymentRefunded
- Test Focus: signature validation, idempotency, out-of-order callbacks, reconciliation
- Milestone: M3 Payments
- Notes: split client payments vs platform billing. Pre-implementation shape — the shipped `Payment`
  aggregate's real command/event vocabulary is `TRC-DOM-PAYMENTS-001` below (#6088).

### TRC-009
- Workflow: Notification Lifecycle
- Invariants: INV-NTF-001 … INV-NTF-011, INV-X-002
- Commands / Queries: RequestNotification, MarkNotificationSent, MarkNotificationFailed, MarkNotificationUndeliverable, ListFailedNotificationsForOperator
- Events: NotificationRequested, NotificationSent, NotificationFailed, NotificationUndeliverable
- Test Focus: deduplication, localization, retry safety
- Milestone: M1 Core Domain Slice (baseline), M7 Automation
- Notes: channel availability is tenant-configurable. First concrete cross-module trigger (#1965): a confirmed booking calls RequestNotification from `EventDetailClient.RegisterAsync` (Web composition layer, direct-composition pattern per PractitionerScheduleClient/#1904, mirrors CollaborationClient.InviteAsync/#2325) — `booking.confirmed`, Telegram channel, `client:<guid>` RecipientRef. Establishes the pattern for future triggers (payment received, new student, etc.) to copy directly.

### TRC-010
- Workflow: Commerce Lifecycle
- Invariants: INV-COM-001, INV-COM-002, INV-X-001
- Commands / Queries: CreateOrder, MarkOrderPaid, FulfillOrder, CancelOrder, GetOrderById
- Events: OrderCreated, OrderPaid, OrderCancelled, OrderFulfilled
- Test Focus: payment-order consistency, fulfillment transitions
- Milestone: M8 Commerce / Mini Shop
- Notes: Payments does not own order state. Pre-implementation shape — the shipped `Order`/`Payment`
  aggregates (ADR-0017) live entirely in Payments, not a separate Commerce workflow; see
  `TRC-DOM-PAYMENTS-001` below for their real command/event vocabulary.

### TRC-DOM-PAYMENTS-001
- Workflow: Order and Settlement Ledger (ADR-0017) — the obligation/settlement model actually shipped,
  as opposed to TRC-008/TRC-010's pre-implementation shapes above. A `Payments.Order` (what is owed) is
  provisioned per subject via `OrderProvisioner.EnsureAsync`, keyed by an opaque subject-reference string
  each funding module owns (`BookingPaymentOrderId`, `MembershipPurchaseOrderId`,
  `ShopOrderPaymentOrderId`, #6088). A `Payment` is one settlement row against it; paid-state is derived
  (`Order.OutstandingKopecks`/`IsSettled`), never stored.
- Invariants: INV-PAY-017 (derived paid-state), the subject-ref append-only trail (ADR-0017), the
  ordinal-enum discipline does NOT apply to `Order`/`Payment` status (persisted as strings)
- Commands / Queries: `OrderProvisioner.EnsureAsync`/`FindAsync`, `Order.Void`, `Order.RepointSubject`,
  `Payment.MarkCompleted`/`MarkFailed`/`MarkRefundOwed`/`MarkCompletedByMonobankAfterFailure`,
  `GetOutstandingOrdersInWindowQuery`
- Events: `OrderCreated`, `OrderVoided`, `OrderSubjectRepointed`, `PaymentCompleted`, `PaymentAccepted`,
  `PaymentFailed`, `PaymentExpired`, `PaymentAbandonmentLapsed`, `PaymentRefundOwed`, `PaymentRefunded`,
  `PaymentRefundedManually`, `PaymentRefundConfirmed`, `PaymentRefundRejected`, `PosRefundInitiated` — the
  full terminal-outcome set censused by `PaymentOutcomeConsumerCensusTests`
- Test Focus: per-subject provisioning idempotency under at-least-once outbox delivery, tenant isolation,
  the terminal-outcome consumer census (every (event, subject) cell covered or classified), voided-order
  race handling
- Milestone: M3 Payments, M5 Practitioner Platform (Shop subject added by #6088)
- Notes: three subjects fund an `Order` today — Booking, Membership, Shop (#6088, closing #3911's audit
  gap). **In-person terminal rails (#6359):** `InitiatePosCharge` (rail-neutral and retryable since #6407),
  `MarkPosChargeCompleted`/`MarkPosChargeFailed` (events `PosChargeInitiated`/`PosChargeCompleted`/`PosChargeFailed`,
  provider-neutral — the rail is on the row), `StartMonobankTerminalCharge` and `ConfirmTerminalCharge`, which
  settles a monobank Tap-to-Phone payment only on monobank's authenticated status read (INV-PAY-023, #6408).
  **T2P refund (#6425):** `InitiatePosRefund`/`PosRefundInitiated`, `StartMonobankTerminalRefund` and
  `ConfirmMonobankTerminalRefund`, settling the same way (INV-PAY-024) but on the refund attempt's OWN
  status, never the original charge's — the existing `MarkRefundConfirmed`/`MarkRefundRejected` (DEC-069-A)
  are reused as-is since they were already provider/rail-neutral. `PaymentOutcomeConsumerCensusTests` is the
  machine-derived guard keeping this row honest as new subjects or terminal transitions are added; its own
  committed artifact (`payment-outcome-consumer-census.generated.json`) is the per-cell detail this summary
  row does not restate.

### TRC-011
- Workflow: Gift Certificate Lifecycle
- Invariants: INV-COM-003, INV-COM-004
- Commands / Queries: IssueGiftCertificate, RedeemGiftCertificate, ExpireGiftCertificate, GetGiftCertificateByCode
- Events: GiftCertificateIssued, GiftCertificateRedeemed, GiftCertificateExpired
- Test Focus: expiry and double-spend prevention
- Milestone: M8 Commerce / Mini Shop
- Notes: DEC-004 impacts final behavior

### TRC-012
- Workflow: Gamification Lifecycle
- Invariants: INV-GAM-001, INV-GAM-002
- Commands / Queries: EvaluateGamificationRules, UnlockAchievement, GrantReward, CompleteChallenge
- Events: AchievementUnlocked, RewardGranted, ChallengeCompleted
- Test Focus: idempotent unlock/grant, rule evaluation consistency
- Milestone: M9 Gamification
- Notes: triggered primarily from attendance/booking events

### TRC-013
- Workflow: Automation Lifecycle
- Invariants: INV-AUTO-001, INV-AUTO-002, INV-X-003
- Commands / Queries: TriggerWorkflow, CompleteWorkflow, FailWorkflow, RetryWorkflow, GetWorkflowExecutions
- Events: WorkflowTriggered, WorkflowCompleted, WorkflowFailed
- Test Focus: workflow state machine, retry safety, tenant context propagation
- Milestone: M7 Automation
- Notes: must not own core transactional invariants

### TRC-014
- Workflow: Payment Provider Connection Lifecycle
- Invariants: INV-PAY-009, INV-PAY-010, INV-PAY-011, INV-PAY-012, INV-PAY-013, INV-PAY-014, INV-PAY-015
- Commands / Queries: ConnectPaymentProviderCommand, RotatePaymentProviderCredentialCommand, UpdatePayoutDestinationCommand, DisconnectPaymentProviderCommand, GetPaymentProviderConnectionsQuery
- Events: PaymentProviderConnected, PaymentProviderCredentialRotated, PayoutDestinationUpdated, PaymentProviderDisconnected
- Test Focus: one-Connected-per-provider, credential never exposed in plaintext, idempotent disconnect, tenant isolation, disconnect/rotate blocked while a Pending Payment exists
- Milestone: M5 - Practitioner Platform
- Notes: replaces the single platform-wide Monobank:Token/LiqPay:PrivateKey config with a per-tenant "bring your own credential" connection (#2141); strictly separate from platform billing (INV-PAY-004). Decomposed into #2344 (domain, done) → #2345 (persistence/commands) → #2346 (credential-resolution infra) → #2347 (settings UI).

### TRC-015
- Workflow: Card-on-File Tokenization (StoredPaymentMethod)
- Invariants: INV-PAY-005, INV-PAY-006, INV-PAY-007, INV-PAY-008
- Commands / Queries: SaveStoredPaymentMethodCommand, RevokeStoredPaymentMethodCommand, GetStoredPaymentMethodsByClientQuery
- Events: StoredPaymentMethodSaved, StoredPaymentMethodRevoked
- Test Focus: idempotent double-revoke, tenant+client scoping (never TenantId alone), ProviderToken never exposed in a DTO/log/event, webhook signature validated before state change
- Milestone: no-milestone — build-out gated on DEC-067's two prerequisites (security/compliance sign-off, #2303; a "save a card" UI entry point, #2304); reassess once both clear
- Notes: sibling aggregate to Payment, ratified in DEC-067 (`docs/domain/decision-log.md`). Decomposed into #2305 (domain) → #2306 (persistence) → #2307 (save/webhook wiring) + #2308 (revoke) → #2309 (query, replaces #2272's hardcoded gate). Parent Feature #2296.

### TRC-016
- Workflow: Self-Service Privacy Request (GDPR MVP) + Automated Data-Export Assembly and Delivery
- Invariants: INV-PRIV-001, INV-PRIV-002, INV-PRIV-003
- Commands / Queries: RequestDataExportCommand, RequestAccountDeletionCommand, GetMyPrivacyRequestsQuery, ResolvePrivacyRequestCommand, BuildDataExportPackageCommand, RecordDataExportPackageDeliveredCommand, ConsumeDataExportLinkCommand, FailDataExportPackageCommand, GetDataExportPackageByIdQuery
- Events: DataExportRequested, AccountDeletionRequested, DataExportPackageBuilt, DataExportPackageDelivered, DataExportLinkConsumed, DataExportPackageFailed
- Test Focus: at most one pending request per (ActorId, RequestType), self-only read scope, no PII beyond ActorId/RequestType/timestamps on the `PrivacyRequest` aggregate or its events; a `DataExportPackage` cannot reach Delivered before Built (INV-PRIV-002); its delivery link refuses consumption once expired or exhausted, enforced in the aggregate and not only at the download endpoint (INV-PRIV-003); at most one package per `PrivacyRequestId` (handler check + DB unique index)
- Milestone: M5 - Practitioner Platform (request-only MVP) / M4 - SaaS Hardening (automated assembly and delivery)
- Notes: #2144 shipped the request-only MVP; #4533 made `PrivacyRequest.Complete()` on a `DataExport` request refuse without an `ArtifactReference`, so the manual fulfilment path (an operator pastes a delivery link at `/platform/privacy-requests`) could no longer be marked done with nothing produced. **The automated path (Epic #4538 / Feature #4539) is now shipped, not deferred** — `#4619` made `DataExportRequested` assemble a dossier across every tenant the actor takes part in (via an actor-keyed projection fed by the transactional outbox, ADR-0015 — not cross-tenant module queries; see the owner ruling on #4539), store it, and hand the actor a delivery link. The link is good for 7 days and 5 uses (owner rulings, constants on `DataExportDeliveryLink`, not configuration — a compliance-relevant window change is a reviewed diff). Completion is triggered by the notification transport accepting the message carrying the link — "sent", not "opened" — because gating on consumption would leave every un-clicked request open forever; a send the transport rejects for good calls `Fail()` instead, and the manual admin queue stays the fallback whenever assembly or delivery does not complete. The public copy's 30-day delivery promise is met with room to spare by the automated path (7-day link window) and, for the manual fallback, is what the operator queue's overdue marker (`docs/architecture/data-retention.md`) measures against — an earlier day-21 escalation ahead of that deadline is designed but not yet built (#4621). Retention/cleanup of an expired package's stored archive is a recorded, accepted gap (same shape as ADR-0011's `MediaAsset` GC gap) — see `docs/architecture/privacy-and-compliance.md` § Deferred Controls; the sweep itself is #4666. Platform-scoped (`IPlatformOwned`), not tenant-owned — distinct from CRM's tenant-scoped, host-initiated `Client.Erase()` flow. `PrivacySettingsBody` reachable from all three settings rings (`/me/settings`, `/practitioner/settings`, `/admin/settings`).

### TRC-017
- Workflow: Membership Purchase Lifecycle (online, client-initiated)
- Invariants: INV-MEM-004, INV-MEM-005, INV-MEM-006, INV-MEM-007
- Commands / Queries: CreateMembershipPlanCommand, UpdateMembershipPlanCommand, SetMembershipPlanActiveCommand, GetMembershipPlansQuery
- Events: MembershipPlanCreated, MembershipPlanUpdated, MembershipPlanActivated, MembershipPlanDeactivated
- Test Focus: inclusive validity arithmetic (a 1-day plan ends on its first day) verified by handing the plan's own window to `Membership.Create`, not by restating the rule; `ValidityDays` never defaulted, and bounded above so an absurd duration is refused where it is authored rather than throwing at every later purchase; deactivation and re-pricing do not cascade to memberships already issued; edit re-runs the create invariants and emits nothing when rejected; price never copied onto the issued membership
- Milestone: M5 - Practitioner Platform
- Notes: catalog half of Feature #3642 (клиент не может купить абонемент онлайн), delivered by #3729. Stays in Memberships rather than Shop — Shop is physical goods (variants, inventory, studio pickup; `docs/domain/shop.md`), and a membership is an entitlement, not stock. **Named `MembershipPlan`, superseding the never-implemented `MembershipType` sketch** that `aggregates.md` / `first-vertical-slice.md` / `bounded-contexts.md` / `events.md` carried — "plan" is the word the whole #3642 decomposition and the customer-facing surfaces use, so the docs were reconciled to the code rather than the reverse. Purchase chain continues in #3733 (MembershipPurchase aggregate) → #3736/#3737 (order + payment-completed handlers) → #3731/#3740/#3741 (admin, public list, client purchase page). Handlers are deliberately NOT registered in DI here: their callers arrive with those UI issues, per the `OrphanedHandlerGuard` rule (#2559/#3096).

### TRC-ACT-PRESENCE-001
- Workflow: Act & Proof-of-Participation (ActOccurrence roster, presence, trust-edge eligibility)
- Invariants: INV-ACT-001, INV-ACT-002, INV-ACT-003, INV-ATT-001, INV-ATT-002
- Commands / Queries: OpenActOccurrenceCommand, RecordTeacherPresentCommand, RecordStudentPresentCommand, RecordPartNotFulfilledCommand, RemoveWalkInPartCommand, SealActOccurrenceCommand, TimeoutSealActOccurrenceCommand, IssueTrustSignalCommand, SelfAttestAfterSealCommand, JoinBySelfAttestCommand, CorroborateWalkInAfterSealCommand
- Events: ActOccurrenceOpened, ParticipantMarkedPresent, PartNotFulfilled, WalkInPartRemoved, OccurrenceClosing, OccurrenceSealed, OccurrenceAbandoned, VisitDrawFailed, PresenceDisputed, TrustEdgeEligibilityRaised, TrustSignalIssued, AttendanceMarked
- Test Focus: presence-key assembly (DEC-043, host + at least one other present); pending-part guard on seal (DEC-059); the DEC-057 surrogate path — a tenant-local `TrustSubjectRef.From(TenantId, ClientId)` walk-in still assembles presence, raises and receives no trust-edge eligibility, and is refused by `IssueTrustSignal` (`act.subject_not_platform_registered`); reflection-window self-attestation/corroboration (#3088/#3254); anti-gaming dormancy for a self-attested-only or uncorroborated-walk-in pair (#3089)
- Milestone: M7 - Acts & Proof of Participation
- Notes: the ADR-0012 aggregate (`ActOccurrence`/`ParticipantPart`), superseding the pre-ADR-0012 shape TRC-006 documents (`AttendanceRecord`-only marking). `docs/architecture/domain/act-and-presence-blueprint.md` already carries this Trace ID (`docs/trace-map.md`); this row is what makes that reference real. Added alongside Feature #6124 (DEC-057), which is also the first thing to populate INV-ACT-001..003 — zero invariant rows existed for `ActOccurrence`/`ParticipantPart` before it.

### TRC-INTEREST-001
- Workflow: Student → practitioner session-interest request (a day/time, with no slot required), with notification delivery
- Invariants: INV-REL-008 (application-enforced), INV-REL-009, INV-REL-010 (application-enforced)
- Commands / Queries: RequestSessionInterestCommand, AcknowledgeSessionInterestCommand, DeclineSessionInterestCommand, WithdrawSessionInterestCommand, GetPractitionerOpenInterestRequestsQuery, GetStudentInterestRequestsQuery (all #6232), LinkSessionInterestToSessionCommand (#6794)
- Events: SessionInterestRequested, SessionInterestAcknowledged, SessionInterestDeclined, SessionInterestWithdrawn, SessionInterestExpired, SessionInterestLinked (#6794)
- Test Focus: past/present window refused; self-request refused; each transition legal only from Open; Expire refused before the window arrives; `PlatformScopeInvariantTests` sees the aggregate (no TenantId-typed member — the studio hint is a Guid reference); dedup refused by the check AND by the partial index when the check is bypassed; spam cap at 3; a `FollowBlock` and a non-practitioner target refused with one identical code; a non-owner cannot acknowledge/decline/withdraw; each query returns only the acting actor's rows (#6232 — `SessionInterestRequestHandlerTests`, `SessionInterestRequestPersistenceTests`); the chosen format reaches the aggregate, the event and the stored string, and a row written before the column existed reads as the default (#6768); a session links only to an Acknowledged request, once, and only the addressed practitioner may link it (`SessionInterestRequestTests`, `SessionInterestRequestHandlerTests`, `SessionInterestRequestPersistenceTests` — #6794)
- Milestone: M5 - Practitioner Platform
- Notes: Feature #6226. `SessionInterestRequest` is `IPlatformOwned`, shaped like `FollowEdge` rather than `WaitlistEntry`: no slot has to exist, and a practitioner may teach at several studios (DEC-031). The domain slice is #6231; persistence and commands/queries are #6232; delivery to the practitioner is #6233 (InApp on the event, Email only as a delayed fallback while the InApp notification is unread and the request is Open; template `interest.requested`, no `TargetRoute` until the inbox #6227 has a route) and expiry is #6234. The practitioner check crosses into the Practitioner module only through `IPractitionerExistenceProbe` (BuildingBlocks), so the module dependency graph gains no edge.

### TRC-INDIVIDUAL-001
- Workflow: An individual (one-to-one) session — a slot of one seat, optionally by invitation to one named student — and the path from a student's acknowledged session proposal to it
- Invariants: INV-SCH-006, INV-SCH-007, INV-REL-014
- Commands / Queries: CreateScheduleSlotCommand / UpdateScheduleSlotCommand (carry `Individual` and `ByInvitation`), LinkSessionInterestToSessionCommand (#6794)
- Events: ScheduleCreated, ScheduleUpdated (carry the type), SessionInterestAcknowledged, SessionInterestLinked
- Test Focus: capacity exactly 1 and never in a series (#6765); a by-invitation slot returned by no public reader, no iCal feed and no Telegram announcement (#6765); the create forms offer the type with a fixed one seat and an optional named student (#6766); detail sheets, feed rows and the calendar show one participant, no fill dots, no waitlist (#6767); the prefilled create form and the «Інтерес» row link (#6769); a session links only to an Acknowledged request, once (#6794); the student is told the proposal was accepted (#6796)
- Milestone: M5 - Practitioner Platform
- Notes: Feature #6763, Epic #6225, ratified by the owner 2026-10-01. The scheduling half of the proposal path whose request half is TRC-INTEREST-001. «Підтвердити» keeps its meaning — no handler creates a slot on its own (decision 2); the hand-off that saves the slot calls `LinkSessionInterestToSessionCommand` with a bare `Guid`, so Relationships holds no reference to Scheduling and `SessionInterestRequest` stays `IPlatformOwned`. A membership does not cover an individual session in this cut; plan-level coverage is a follow-up.

### TRC-COLLAB-RECOMMEND-001
- Workflow: A student who follows both a studio and a practitioner recommends that they collaborate, in either direction; the recipient is notified and may dismiss
- Invariants: INV-REL-011 (application-enforced), INV-REL-012 (application-enforced), INV-REL-013
- Commands / Queries: RecommendCollaborationCommand, DismissCollaborationRecommendationCommand, ExpireCollaborationRecommendationsCommand, SupersedeCollaborationRecommendationsCommand, GetMyCollaborationRecommendationsQuery (#6775), GetRecommendationForRecipientQuery (#6780)
- Events: CollaborationRecommended, CollaborationRecommendationDismissed, CollaborationRecommendationExpired, CollaborationRecommendationSuperseded
- Test Focus: follow both sides or one code for no follow / a block / no such target; dedup per (recommender, direction, studio, practitioner); a Dismissed row blocks that recommender and answers as a duplicate while another recommender is unaffected; cap of 3 per recipient; already-collaborating refused; Expire refused before 7 days; only the recipient (practitioner, or any studio host) can dismiss; nothing in Relationships can write a StudioCollaboration (`CollaborationRecommendationHandlerTests`, `CollaborationRecommendationTests`); persistence (#6776): the partial unique index refuses a duplicate Open row AND a re-recommendation after Dismiss when the application check is bypassed, Expired/Superseded free the pair, the expiry sweep closes only rows past 7 days and raises its event once, two writers racing to close one row raise one event, Supersede closes both directions of one pair and nothing else and is idempotent on redelivery, account erasure anonymises the recommender's rows (fresh id per row, note cleared, rows kept), the emptiness probe sees recommender and practitioner, and `IStudioCollaborationProbe` answers None/Invited/Established, and the real `RecommendCollaborationHandler` runs both directions through the outbox with one studio's pair never blocking another's (#6781) (`CollaborationRecommendationPersistenceTests`, `CollaborationRecommendationOutboxHandlerTests`)
- Milestone: M5 - Practitioner Platform
- Notes: Feature #6771, Epic #6225. `CollaborationRecommendation` is `IPlatformOwned` (studio held as a `Guid`, so `PlatformScopeInvariantTests` passes and no DEC or register row is needed). Domain/application slice #6775; persistence, the 7-day sweeper, the Supersede consumer and erasure anonymisation #6776 (the Supersede consumer reads CollaborationInvited AND CollaborationActivated — a pending invitation already answers a recommendation); notification #6777; canon #6778; UI #6779, #6780; closing docs/tests #6781. Privacy/audit governance of #6771 (recorded #6781): the recommender's name is shown to the recipient by owner decision and is resolved at render time (the event carries a `PlatformActorId`, never a name); account deletion anonymises the recommender's rows (#6776); the aggregate is `IPlatformOwned`, so tenant isolation is a property of the pair, covered by the cross-studio integration test. The collaboration check crosses into Practitioner only through `IStudioCollaborationProbe` (BuildingBlocks), so the module dependency graph gains no edge.

### TRC-INT-001
- Workflow: Provider Adapter Boundary and Registry
- Invariants: INV-INT-001, INV-INT-002, INV-X-001
- Commands / Queries: ConfigureIntegration, GetTenantIntegrations, GetIntegrationStatus
- Events: IntegrationSettingsUpdated
- Test Focus: provider/capability registry enforcement, tenant-scoped settings visibility, provider DTO anti-corruption boundary
- Milestone: M1 Core Operations MVP
- Notes: baseline for Meta, Google, Telegram, LiqPay/payment, messaging, and future provider adapters

### TRC-INT-002
- Workflow: External Credential Lifecycle
- Invariants: INV-INT-001, INV-INT-003, INV-INT-006, INV-X-004
- Commands / Queries: ConnectExternalProvider, DisconnectExternalProvider, RefreshExternalToken, GetIntegrationAuditLog
- Events: ExternalProviderConnected, ExternalCredentialStored, ExternalTokenRefreshed, ExternalCredentialRotated, ExternalProviderDisconnected, ExternalCredentialRevoked, ExternalProviderAuthFailed
- Test Focus: encrypted credential storage, no token/secret exposure, credential rotation/revocation audit, tenant isolation
- Milestone: M1 Core Operations MVP
- Notes: credential values stay inside Integrations Infrastructure; domain/events/audit expose metadata only

### TRC-INT-003
- Workflow: Provider Webhook Processing
- Invariants: INV-INT-001, INV-INT-004, INV-INT-005, INV-X-003
- Commands / Queries: ProcessIntegrationWebhook, GetIntegrationAuditLog
- Events: IntegrationWebhookReceived, IntegrationWebhookFailed, IntegrationSyncCompleted, IntegrationSyncFailed
- Test Focus: signature validation before mutation, provider-derived idempotency key, tenant context propagation, dead-letter/replay diagnostics
- Milestone: M1 Core Operations MVP
- Notes: covers Meta/Google/Telegram webhook-style providers and LiqPay/payment webhook safety through the integrations boundary

### TRC-INT-004
- Workflow: Tenant Admin Integration Visibility and Capability Management
- Invariants: INV-INT-001, INV-INT-002, INV-INT-003, INV-INT-006
- Commands / Queries: DisableTenantIntegration, GetTenantIntegrationAdminStatus, GetIntegrationStatus
- Events: TenantIntegrationViewed, TenantIntegrationDisabled, ExternalCredentialRevoked
- Test Focus: tenant-admin-only visibility, connection status, last sync timestamp, diagnostics, capability enablement, revoke workflow, no credential exposure
- Milestone: M1 Core Operations MVP
- Notes: tenant admins manage only their own integrations; platform/support access requires explicit elevated audit path

---

## First Vertical Slice Trace Set

Full chain: `Tenant → Client → Class/Schedule → Booking → Attendance → Membership usage → Notification`

Mandatory rows for M1 closure:

| Trace ID | Chain segment | Status |
| --- | --- | --- |
| TRC-001 | Tenant onboarding and activation | Required |
| TRC-003 | Client lifecycle (create, query, tenant-scoped identity) | Required |
| TRC-004 | Scheduling (slots, availability, booking-open state) | Required |
| TRC-005 | Booking lifecycle (create, confirm, cancel, capacity) | Required |
| TRC-006 | Attendance marking (present/no-show, idempotency) | Required |
| TRC-007 | Membership usage (AttendanceMarked → VisitConsumed chain) | Required |
| TRC-009 | Notification pipeline (VisitConsumed → NotificationRequested) | Required |

Release gate:
- All seven rows must have command/event/test coverage before closing M1 scope.
- Cross-row event chain `BookingCreated → BookingConfirmed → AttendanceMarked → VisitConsumed → NotificationRequested` must be covered by at least one integration test.
- Tenant isolation must be verified for every chain segment.

---

## Integration Trace Set

Provider and tenant integration baseline rows:

| Trace ID | Chain segment | Status |
| --- | --- | --- |
| TRC-INT-001 | Provider adapter registry and tenant settings | Required |
| TRC-INT-002 | Credential connection, refresh, revocation, and audit | Required |
| TRC-INT-003 | Webhook authentication, normalization, idempotency, and diagnostics | Required |
| TRC-INT-004 | Tenant admin status visibility and capability revoke workflow | Required |

Release gate:
- Commands, queries, events, and invariants for all four rows must remain aligned across `docs/domain/invariants.md`, `docs/domain/events.md`, and `docs/domain/commands-and-queries.md`.
- Integration read models must never expose access tokens, refresh tokens, provider secrets, credential references, or raw encrypted credential values.
- Tenant isolation must be verified for every provider configuration, credential, webhook, status, and audit query path.

---

## Governance Trace Set

Platform-level governance, architecture compliance, and delivery automation rows:

| Trace ID | Workflow | Issues |
| --- | --- | --- |
| TRC-GOV-001 | Governance Management Lifecycle | #121, #122, #126, #114, #118, #140 |
| TRC-GOV-002 | Architecture Governance Automation | #128, #133 |
| TRC-GOV-003 | Documentation Governance Automation | #130 |
| TRC-GOV-004 | Quality Gate Automation | #131, #141 |
| TRC-GOV-005 | AI-Assisted Planning and Delivery Automation | #132 |

### TRC-GOV-001
- Workflow: Governance Management Lifecycle
- Invariants: INV-GOV-001 (governance checks are tenant-scoped), INV-GOV-002 (all governance state changes produce auditable events)
- Commands / Queries: RunGovernanceCheck, GetGovernanceReport, GetGovernanceHistory, RecordGovernanceFinding, ResolveGovernanceFinding
- Events: GovernanceCheckStarted, GovernanceCheckCompleted, GovernanceFindingRecorded, GovernanceFindingResolved
- Test Focus: check idempotency, finding lifecycle transitions, audit trail completeness, tenant isolation
- Milestone: M4 SaaS Hardening, M5 Practitioner Platform
- Notes: foundation for all governance sub-checks; #121/#122 define the bounded context and domain model; #126 captures operating model docs; #114/#118 cover portfolio and delivery metrics; #140 covers traceability reporting

### TRC-GOV-002
- Workflow: Architecture Governance Automation
- Invariants: INV-GOV-002, INV-ARCH-001 (no cross-module direct references), INV-ARCH-002 (domain layer has no infrastructure dependencies)
- Commands / Queries: ValidateArchitectureCompliance, GetArchitectureViolations, ExportArchitectureReport
- Events: ArchitectureCheckStarted, ArchitectureCheckPassed, ArchitectureCheckFailed, ArchitectureViolationFound
- Test Focus: module boundary violations, layering violations, tenant invariant enforcement, CI gate integration
- Milestone: M4 SaaS Hardening, M5 Practitioner Platform
- Notes: implemented via `flowos-github` architecture compliance rules and xUnit architecture tests; #128 is the Feature, #133 implements expanded coverage

### TRC-GOV-003
- Workflow: Documentation Governance Automation
- Invariants: INV-GOV-002, INV-DOC-001 (docs must stay aligned with behaviour/contracts/policies)
- Commands / Queries: AuditDocumentationCoverage, GetDocumentationGaps, ExportDocumentationReport
- Events: DocumentationCheckStarted, DocumentationCheckCompleted, DocumentationGapFound
- Test Focus: coverage gap detection, policy alignment checks, report completeness
- Milestone: M5 Practitioner Platform
- Notes: #130 defines the feature scope; governance tooling drives automated gap reports

### TRC-GOV-004
- Workflow: Quality Gate Automation
- Invariants: INV-GOV-002, INV-QA-001 (quality gates must block release on critical failures)
- Commands / Queries: EvaluateReleaseQuality, EvaluateReleaseReadiness, GetQualityGateStatus, ExportQualityReport
- Events: QualityEvaluationStarted, QualityEvaluationCompleted, QualityGateBlocked, QualityGatePassed
- Test Focus: gate blocking on critical findings, release readiness verdict accuracy, report export format
- Milestone: M4 SaaS Hardening, M5 Practitioner Platform
- Notes: implemented as `flowos audit <number>` and `flowos drift`; #131 defines the feature; #141 defines the evaluation model

### TRC-GOV-005
- Workflow: AI-Assisted Planning and Delivery Automation
- Invariants: INV-GOV-002, INV-PLAN-001 (planning outputs must be deterministic given the same snapshot)
- Commands / Queries: GenerateIterationPlan, EvaluateIterationCandidates, ForecastDeliveryCapacity, AssignIteration
- Events: IterationPlanGenerated, IterationAssigned, CapacityForecastGenerated
- Test Focus: deterministic planning given fixed snapshot, capacity calculation accuracy, assignment idempotency
- Milestone: M5 Practitioner Platform
- Notes: implemented as `flowos-github iteration plan/assign` and `capacity forecast`; #132 defines the AI-assisted planning feature

---

## ContentHub v2 Trace Set

ContentHub v2 (Epic #1167): dual-scope authored content pages (tenant-scoped studio + platform-scoped teacher), block/section content model, and portable brand surface.

### TRC-CONTENT-HUB-001
- Workflow: Studio (tenant-scoped) ContentPage lifecycle — create, update, publish, unpublish, archive
- Invariants: INV-TEN-001, content.blocks_required, content.title_required, content.slug_invalid, content.slug_taken, content.invalid_status_transition
- Commands / Queries: CreateContentPage, UpdateContentPage, ChangeContentPageSlug, PublishContentPage, UnpublishContentPage, ArchiveContentPage, GetTenantContentPagesQuery, GetContentPageQuery, GetPublishedPageBySlugQuery
- Events: ContentPageCreated, ContentPageContentUpdated, ContentPageSlugChanged, ContentPagePublished, ContentPageUnpublished, ContentPageArchived
- Test Focus: tenant isolation, block-required guard on publish, status machine transitions, slug uniqueness per tenant
- Milestone: M5 Practitioner Platform
- Notes: `ContentPage` is `ITenantOwned`; block model (Feature #1214) replaces single `ContentBody` blob; public route `/pages/{slug}` (DEC-049); ADR-0013 §Q1

### TRC-ARCH-CONTENTHUB-V2-001
- Workflow: ContentHub v2 — dual-scope architecture: platform-scoped teacher content hub + block/section model
- Invariants: INV-TEN-001 (tenant scope: TenantId on ContentPage), PlatformScopeInvariantTests (platform scope: no TenantId on PlatformContentPage), content.blocks_required, content.invalid_status_transition, content.platform_actor_mismatch (authenticated actor must own the page — enforced by application auth check, not cross-module domain query)
- Commands / Queries: CreatePlatformContentPage, UpdatePlatformContentPage, PublishPlatformContentPage, UnpublishPlatformContentPage, ArchivePlatformContentPage, GetPublishedPlatformPageBySlugQuery, GetPlatformContentPagesQuery
- Events: PlatformContentPageCreated, PlatformContentPageContentUpdated, PlatformContentPagePublished, PlatformContentPageUnpublished, PlatformContentPageArchived
- Test Focus: platform scope — no TenantId column (PlatformScopeInvariantTests), cross-context boundary (no EF navigation between ContentHubPlatformDbContext and ContentHubDbContext), public route under /p/{actor-slug}/pages/{slug}, no Довіра/trust signal on any content surface (DEC-035/036/037 negative contract)
- Milestone: M5 Practitioner Platform
- Notes: `PlatformContentPage` is `IPlatformOwned` in `ContentHubPlatformDbContext`; ADR-0013 governs all five design decisions; DEC-045..049; depends on TRC-MEDIA-001 for image/gallery blocks (Feature #1219)

---

## DeveloperPlatform Trace Set

DeveloperPlatform (Epic #5032): third-party apps integrating via public API + domain-event webhooks,
Model A (ADR-0021). Family established here per the epic's own Trace Scope note — its blueprint
(`docs/architecture/domain/developer-platform-blueprint.md`) is the model these rows summarize; read
that doc for invariants and the full v1 event surface, not this table.

| Trace ID | Chain segment | Status |
| --- | --- | --- |
| TRC-DEVPLAT-001 | DeveloperAccount lifecycle (register, verify, two-tier suspend/reinstate) | Domain and persistence (#12827); no caller yet |
| TRC-DEVPLAT-002 | AppRegistration lifecycle (submit, review-gated/self-service publish, version, visibility) | Domain and persistence (#12827); no caller yet |
| TRC-DEVPLAT-003 | TenantAppInstallation lifecycle (install/consent, scope re-consent, uninstall, force-revoke) | Domain, persistence and suspension cascade (#12827); no install caller yet |
| TRC-DEVPLAT-004 | WebhookDelivery lifecycle (enqueue, delivery-time re-authorization, bounded retry, terminal state) | Built (#12827); sends nothing until a signing key is set; no studio screen |

### TRC-DEVPLAT-001
- Workflow: DeveloperAccount lifecycle
- Invariants: no `TenantId` (`IPlatformOwned`, DEC-114); suspension is two-tier (self vs. platform/abuse
  with human review) and never automated; suspension cascades same-commit to owned `AppRegistration`s
- Commands / Queries: RegisterDeveloperAccount, VerifyDeveloperAccount, SuspendDeveloperAccountSelf,
  SuspendDeveloperAccountForAbuse, ReinstateDeveloperAccount
- Events: DeveloperAccountRegistered, DeveloperAccountVerified, DeveloperAccountSuspended,
  DeveloperAccountReinstated
- Test Focus: platform-scope guard (no `TenantId`), suspension cascade reaches every owned app's
  installations, no automated suspension path exists
- Milestone: M10 - Developer Platform & Third-Party Apps
- Notes: epic child #7, indicative until sliced into Features/Tasks; see blueprint §1.1

### TRC-DEVPLAT-002
- Workflow: AppRegistration lifecycle
- Invariants: `IPlatformOwned` (DEC-114); scope-widening requires a new app version + explicit
  re-consent, never a silent grant; no payment-touching scope may ever be declared (DEC-094 rule 6)
- Commands / Queries: SubmitAppForReview, PublishAppVersionSelfService, ApproveAppSubmission,
  RejectAppSubmission, SetAppVisibility, DeprecateAppVersion
- Events: AppRegistrationSubmitted, AppVersionPublished, AppSubmissionApproved, AppSubmissionRejected,
  AppVisibilityChanged, AppVersionDeprecated
- Test Focus: both review-gated and self-service submission paths, scope-widening blocked without a new
  version, no payment scope reachable at any version
- Milestone: M10 - Developer Platform & Third-Party Apps
- Notes: epic child #8, indicative until sliced; `AppScopeSet` itself is designed in the epic child #5
  `authorization-model.md` extension, not here; see blueprint §1.2

### TRC-DEVPLAT-003
- Workflow: TenantAppInstallation lifecycle
- Invariants: `ITenantOwned`; consent is a strict subset of the app version's published scopes; webhook
  signing secret derived per (tenant,app); revocation synchronous in one transaction (invalidate tokens,
  tombstone, raise `TenantAppUninstalled` via outbox); every grant/revoke IS the audit trail
- Commands / Queries: InstallApp, GrantAppScopeConsent, UninstallApp, ForceRevokeInstallation
- Events: TenantAppInstalled, TenantAppScopeConsentGranted, TenantAppUninstalled, TenantAppForceRevoked
- Test Focus: consent never exceeds published scopes, per-(tenant,app) secret derivation, same-commit
  revocation, force-revoke reachable only from a suspension cascade (never user-facing)
- Milestone: M10 - Developer Platform & Third-Party Apps
- Notes: epic child #9, indicative until sliced; see blueprint §1.3

### TRC-DEVPLAT-004
- Workflow: WebhookDelivery lifecycle
- Invariants: bounded retry/backoff as an aggregate invariant; terminal `Failed` visible to the studio,
  never a silent drop; **authorization re-checked at delivery time, not only enqueue time** (open
  constraint, blueprint §4); SSRF guarding on the destination URL at both registration and delivery time
- Commands / Queries: EnqueueWebhookDelivery, RecordWebhookDeliveryAttempt, MarkWebhookDeliveryDelivered,
  MarkWebhookDeliveryFailed
- Events: WebhookDeliveryEnqueued, WebhookDeliveryAttempted, WebhookDeliveryDelivered,
  WebhookDeliveryFailed
- Test Focus: retry/backoff bound enforced, terminal Failed surfaced not dropped, delivery to a
  mid-flight-revoked installation refused, SSRF-guarded destinations rejected at both checkpoints
- Milestone: M10 - Developer Platform & Third-Party Apps
- Notes: epic child #10, indicative until sliced; the delivery-time re-authorization row is the
  blueprint's named open implementation constraint, not yet closed by any Feature/Task; see blueprint §4

---

## Governance

- Update this matrix when workflows/invariants/events/commands change.
- Link issue and PR references to relevant `Trace ID`.
- High-impact changes should trigger ADR review when trace chain is broken.
