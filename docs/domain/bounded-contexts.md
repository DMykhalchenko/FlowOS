# Bounded Contexts

Trace ID: TRC-BOUNDED-CONTEXTS-001


## Platform / Tenancy
- Purpose: tenant lifecycle, tenant isolation, tenant configuration, and tenant visual identity.
- Core responsibilities: TenantId boundaries, tenant status/settings, plan and feature toggles, TenantBranding with WCAG validation.
- Main concepts: Platform, Tenant, Studio, TenantSettings, TenantBranding.
- Owned entities: Tenant, TenantSettings, TenantFeatureState, TenantBranding.
- External dependencies: Identity & Access, Analytics.
- Events published: TenantCreated, TenantUpdated, TenantSuspended, TenantBrandingActivated.
- Events consumed: PlatformBillingStatusChanged (if introduced).
- Entitlement contracts (BuildingBlocks, callable from any module without referencing Platform): `IProEntitlementQuery` — is this studio / practitioner entitled to Pro (#3179); and `IPlanQuotaQuery.LimitAsync(subject, QuotaKind)` (#7340, DEC-221 item 3, DEC-231) — the COUNT limit a plan puts on a countable thing, `QuotaKind { RentableHalls, OnlineClassesPerWeek }`. A subject entitled to Pro has no limit (`null`); anyone else gets the base limit from configuration (`Platform:PlanQuotas`, defaults 1 and 1; the online unit is a week, Monday to Sunday in the owner's zone, D17-Q1). Platform returns the limit only and keeps no counter: the consumer owns what is counted (Leasing its `IsRentable` halls, Scheduling its online slots) and compares. The quota is derived from `IProEntitlementQuery`, so it can never disagree with the Pro gate. The consumers raise `platform.quota_exceeded.rentable_halls` / `platform.quota_exceeded.online_classes`.
- Must not own: CRM leads/clients, booking/attendance logic, TeacherProfile.

## Teacher
- Purpose: portable professional identity for movement teachers across studios.
- Core responsibilities: TeacherProfile lifecycle, StudioCollaboration management, TeacherPublicPage configuration.
- Main concepts: TeacherProfile, StudioCollaboration, TeacherPublicPage.
- Owned entities: TeacherProfile, StudioCollaboration, TeacherPublicPage.
- Scope: platform-scoped — no TenantId on TeacherProfile. StudioCollaboration references both TeacherProfileId and TenantId.
- External dependencies: Identity & Access (User → TeacherProfile binding), Website / Public Experience.
- Events published: TeacherProfileCreated, TeacherProfileUpdated, StudioCollaborationStarted, StudioCollaborationEnded.
- Events consumed: TenantCreated (to resolve collaboration invites).
- Must not own: class scheduling, bookings, payments, or client CRM records.
- Architectural note: TeacherProfile does not implement ITenantOwned. See DEC-011 for the platform-scoped aggregate decision.

## Relationships
- Purpose: platform-scoped teacher↔student directed graph + thin Student facet (M7).
- Core responsibilities: relationship edge lifecycle (establish/sever per side), channel-right grant/revocation, StudentProfile facet.
- Main concepts: TeacherStudentRelationship (two independent directed edges), StudentProfile, channel-right, SessionInterestRequest, CollaborationRecommendation.
- Owned entities: TeacherStudentRelationship (or two single-edge aggregates — see blueprint §13.3), StudentProfile, SessionInterestRequest, CollaborationRecommendation (`IPlatformOwned`; the studio is a `Guid`, never a Practitioner type).
- Scope: platform-scoped — IPlatformOwned, no TenantId. Edge endpoints are registered PlatformActorIds only.
- External dependencies: Identity & Access (User → PlatformActorId), Notifications (delivery via INotificationChannel); `ISpaceAuthority` (kernel contract) for the space-demand read, and a read-only SQL join to `crm.clients` (linked, `Active` clients) for the interest in disciplines by space (#7464, DEC-270) — no module reference.
- Events published: StudentProfileProvisioned, StudentEdgeEstablished/Severed, TeacherEdgeEstablished/Severed, RelationshipChannelRevoked, CollaborationRecommended/Dismissed/Expired/Superseded.
- Events consumed: none mandatory (M7); CollaborationInvited and CollaborationActivated supersede a pair's Open recommendations (#6776).
- Must not own: trust ledger (Practitioner/platform), slots/bookings (tenant), contact data (channel-right only — Article II), a StudioCollaboration (a recommendation never creates or activates one), a trust signal — a recommendation is never one (INV-REL-013, TRC-COLLAB-RECOMMEND-001).
- Architectural note: RES-009 (stored not derived); edge ≠ ledger (severing never rewrites trust history). See TRC-TEACHER-STUDENT-REL-001, DEC-033.

## Identity & Access
- Purpose: authentication, authorization, role/claim boundaries.
- Core responsibilities: local/social auth, role policies, token flows.
- Main concepts: User, Role, Permission, Session.
- Owned entities: UserAccount, RoleAssignment, ExternalLoginBinding.
- External dependencies: OpenIddict, social auth providers.
- Events published: UserRegistered, UserRoleChanged, UserLocked.
- Events consumed: TenantCreated (provision default roles).
- Must not own: client profile lifecycle, bookings, payments.

## CRM
- Purpose: client/lead relationship management.
- Core responsibilities: lead funnel, client profile, engagement notes.
- Main concepts: Lead, Client, Segment, ContactPreference.
- Owned entities: Lead, ClientProfile, ClientTag.
- External dependencies: Integrations, Notifications.
- Events published: LeadCreated, LeadConvertedToClient, ClientUpdated.
- Events consumed: BookingCreated, PaymentSucceeded (for timeline enrichment).
- Must not own: tenant management, auth credentials.

## Scheduling
- Purpose: class planning and schedule publication.
- Core responsibilities: class types, schedules, slot capacity setup, instructor roster, recurrence.
- Main concepts: Class Type, Class, Schedule, Schedule Slot, StudioInstructor (roster).
- Owned entities: ClassType, Schedule, ScheduleSlot, StudioInstructor (DEC-031).
- Scope: tenant-scoped. StudioInstructor carries LinkedActorId : PlatformActorId? (nullable scalar join key, not an FK — set on practitioner consent, DEC-032).
- External dependencies: none mandatory.
- Events published: ClassScheduled, ScheduleSlotUpdated, SlotCapacityChanged, StudioInstructorAdded/Linked, SlotInstructorChanged.
- Events consumed: InstructorAvailabilityUpdated (if introduced).
- Must not own: booking reservations, attendance states, or platform identity (PractitionerProfile).

## Booking
- Purpose: reservation lifecycle for schedule slots.
- Core responsibilities: create/cancel booking, booking constraints.
- Main concepts: Booking, BookingPolicy, WaitlistEntry.
- Owned entities: Booking, WaitlistEntry.
- External dependencies: Scheduling, Memberships.
- Events published: BookingCreated, BookingCancelled, WaitlistPromoted.
- Events consumed: ClassScheduled, SlotCapacityChanged. Membership validity is asked of Memberships through the synchronous `IMembershipValidationPort`, not consumed as an event.
- Must not own: attendance marking.

## Attendance
- Purpose: actual participation tracking + act/occurrence proof-of-participation (M7).
- Core responsibilities: mark/check attendance, attendance status corrections; open/seal an ActOccurrence over a slot's pre-signed contract; run IPresenceProof; record per-role presence and non-fulfilment; raise nature-matched trust-edge eligibility on seal (DEC-039).
- Main concepts: Attendance, AttendanceStatus, ActOccurrence, ParticipantPart, ActRole (Host/Teacher/Student), PresenceKey, IPresenceProof.
- Owned entities: AttendanceRecord (legacy semantics superseded by ActOccurrence — DEC-040), ActOccurrence (root) + ParticipantPart.
- Scope: tenant-scoped — ITenantOwned. ParticipantPart.Subject is an opaque TrustSubjectRef (DEC-029), never a tenant-linked or person-joinable key.
- External dependencies: Booking, Scheduling; Relationships (read-only edge-eligibility lookup); Practitioner/M6 ledger (via TrustSignalIssued only).
- Events published: AttendanceMarked, AttendanceCorrected; ActOccurrenceOpened, ParticipantMarkedPresent, PartNotFulfilled, OccurrenceSealed, TrustEdgeEligibilityRaised, TrustSignalIssued.
- Events consumed: BookingCreated, BookingCancelled, ClassScheduled.
- Must not own: booking reservation rules; the trust ledger (Practitioner/platform); relationship edges (Relationships); slot lifecycle (Scheduling).
- Architectural note: occurrence ≠ trust-movement (presence-key is not a quality verdict — DEC-044); no student↔student edge (anti-gaming, DEC-042); edge ≠ occurrence ≠ ledger. The occurrence (tenant) reaches the M6 ledger (platform) only via TrustSignalIssued carrying opaque IDs, no TenantId. See TRC-ACT-PRESENCE-001, ADR-0012, DEC-039..044.

## Memberships
- Purpose: entitlement and usage rules.
- Core responsibilities: membership issue (activation), suspend/resume, visit usage; expiry is derived from the validity window, never a stored status or event (DEC-382).
- Main concepts: Membership, Membership Plan, Visit Package.
- Owned entities: Membership, MembershipPlan, VisitPackage, MembershipUsage.
- External dependencies: Payments.
- Events published: MembershipActivated, MembershipSuspended, MembershipResumed, VisitConsumed.
- Events consumed: PaymentSucceeded (membership purchase/renewal).
- Must not own: payment transaction state machine.

## Payments
- Purpose: financial transaction lifecycle.
- Core responsibilities: checkout, webhook validation, reconciliation, refunds.
- Main concepts: Payment, Invoice, PaymentAttempt, Refund.
- Owned entities: PaymentTransaction, Invoice, RefundRecord.
- External dependencies: LiqPay.
- Events published: PaymentSucceeded, PaymentFailed, RefundCompleted.
- Events consumed: MembershipPurchaseRequested, OrderPaymentRequested.
- Must not own: membership entitlement logic or commerce order fulfillment.

## Notifications
- Purpose: communication intent and delivery orchestration.
- Core responsibilities: reminder scheduling, templating, delivery tracking.
- Main concepts: Notification, NotificationTemplate, DeliveryChannel.
- Owned entities: NotificationRequest, NotificationDelivery.
- External dependencies: Integrations, Automation.
- Events published: NotificationRequested, NotificationSent, NotificationFailed.
- Events consumed: BookingCreated, AttendanceMarked, CRM events.
- Must not own: source business rules for booking/membership/payment.

## Gamification
- Purpose: engagement rules and recognition.
- Core responsibilities: achievement detection, reward grants, challenge progress.
- Main concepts: Achievement, Reward, Challenge.
- Owned entities: AchievementDefinition, ClientAchievement, RewardGrant, ChallengeProgress.
- External dependencies: Attendance, Booking.
- Events published: AchievementUnlocked, RewardGranted, ChallengeCompleted.
- Events consumed: AttendanceMarked, BookingCreated, ReferralRegistered (if added).
- Must not own: booking or attendance transaction logic.

## Commerce
- Purpose: mini shop catalog and order lifecycle.
- Core responsibilities: products, cart, orders, fulfillment status.
- Main concepts: Product, Order, Gift Certificate.
- Owned entities: Product, ProductVariant, Cart, Order, OrderItem, GiftCertificate.
- External dependencies: Payments.
- Events published: OrderCreated, OrderPaid, GiftCertificateRedeemed.
- Events consumed: PaymentSucceeded, PaymentFailed.
- Must not own: payment processor logic.

## Integrations
- Purpose: external platform connectivity.
- Core responsibilities: provider connectors, webhook normalization, mapping policies.
- Main concepts: Integration, WebhookSubscription, ProviderMapping.
- Owned entities: IntegrationConfig, WebhookEndpoint, ProviderMappingRule.
- External dependencies: Meta, Telegram, Google, others.
- Events published: ExternalLeadReceived, IntegrationSyncCompleted, IntegrationSyncFailed.
- Events consumed: CRM/Notifications domain events needing external propagation.
- Must not own: CRM core model or notification business policies.

## Automation
- Purpose: orchestrated workflows across contexts.
- Core responsibilities: workflow execution, automation triggers, retries/escalation.
- Main concepts: Automation Workflow, Trigger, Action.
- Owned entities: WorkflowDefinition, WorkflowExecution.
- External dependencies: Hangfire, n8n.
- Events published: WorkflowStarted, WorkflowCompleted, WorkflowFailed.
- Events consumed: Notifications/CRM/Analytics triggers.
- Must not own: core transactional invariants.

## Analytics
- Purpose: reporting and insights.
- Core responsibilities: KPI aggregation, dashboards, trend views.
- Main concepts: Metric, KPI, ReportSnapshot.
- Owned entities: AnalyticsSnapshot, MetricDefinition.
- External dependencies: optional BI stack.
- Events published: none required initially (read model focused).
- Events consumed: booking/payment/attendance/crm events.
- Must not own: source transactional entities.

## Website / Public Experience
- Purpose: public-facing branded experience and conversion entry points.
- Core responsibilities: content presentation, SEO/GEO, public flows to commands.
- Main concepts: PublicPage, LandingSection, CTA.
- Owned entities: own LandingSection/CTA composition. Authored content pages are owned by Content Hub (below), which Website renders.
- External dependencies: Booking, Memberships, Commerce APIs; Content Hub (published-page read).
- Events published: PublicLeadSubmitted (if form capture), CTAInteractionTracked.
- Events consumed: none mandatory.
- Must not own: booking/membership/commerce business logic; content authoring lifecycle (Content Hub).

## Content Hub
- Purpose: authored content pages with a publish lifecycle — both studio (tenant-scoped) and practitioner portable brand (platform-scoped).
- Core responsibilities: authoring, draft→published lifecycle, public read for rendering.
- Main concepts: ContentPage (tenant), PlatformContentPage (platform), ContentBlock (shared block model), Slug, Status (Draft/Published/Archived).
- Owned entities:
  - `ContentPage` (aggregate root) — `ITenantOwned`, `ContentHubDbContext`. Public route: `/pages/{slug}` (DEC-049).
  - `PlatformContentPage` (aggregate root) — `IPlatformOwned`, `ContentHubPlatformDbContext`, keyed by `PlatformActorId`. Public route: `/p/{actor-slug}/pages/{slug}` (DEC-049, ADR-0013).
- Scope: `ContentPage` is tenant-scoped (`TenantId`); `PlatformContentPage` is platform-scoped (no `TenantId`).
- External dependencies: Media capability (image/gallery blocks via `MediaRef`); consumed by Website for rendering (both scopes).
- Events published: ContentPagePublished/Unpublished/Archived (tenant); PlatformContentPagePublished/Unpublished/Archived (platform).
- Events consumed: none mandatory.
- Must not own: public routing/host resolution and HTML rendering (Website); landing-section composition (Website); practitioner infrastructure or trust ledger (Practitioner module).
- Blueprint: `architecture/domain/content-hub-blueprint.md` (TRC-CONTENT-HUB-001, TRC-ARCH-CONTENTHUB-V2-001). ADR: `docs/adr/0013-contenthub-v2-platform-scope.md`.

## Learning Paths
- Purpose: studio-published curricula that students enrol in and progress through.
- Core responsibilities: curriculum authoring, enrolment, per-student progress, completion.
- Main concepts: LearningPath, PathStep, Enrolment, StepProgress.
- Owned entities: LearningPath (aggregate), Enrolment (aggregate). Tenant-scoped (`ITenantOwned`) today; DEC-146 (item 5 is DEC-154's) moves both to `INullableTenantOwned` with a studio-or-teacher `PlanOwner`.
- External dependencies: Content Hub (lessons by ContentPageId), Scheduling (class types), CRM (student ClientId), Memberships (optional entitlement check) — all via query contracts.
- Events published: StudentEnrolled, StepCompleted, EnrollmentCompleted, EnrollmentWithdrawn (+ path lifecycle).
- Events consumed: none mandatory.
- Must not own: content authoring (Content Hub); gamification points/achievements (Gamification consumes its events).
- Blueprint: `architecture/domain/content-hub-blueprint.md` (TRC-CONTENT-HUB-001).

## Leasing
- Status: **built, with no surface** (DEC-096/DEC-098). `src/Modules/Leasing/` holds `RentCharge` (#4625) and `HostLease` (#4626), both wired into `Web` with the `leasing` schema. A granted lease already changes what gets written: `HostLeaseActivated`/`HostLeaseEnded` project into a Scheduling-local `LeasedHostGrant` read model, and `CreateScheduleSlotHandler` consults it, so a practitioner creating a class under a live grant gets `SlotOwner.Practitioner` instead of the studio (DEC-094 rule 2). The ending is recorded as a **tombstone** (`EndedAtUtc`), never a delete (#4652): `OutboxDrainer` continues past a failed message, so an activation that threw once and was retried after its own ending had drained used to re-create the grant with no event left that could remove it again — an ended lease kept authorising creation and kept raising rent until `EffectiveToUtc`. An ended row authorises nothing at any instant, and `ILeasedHostGrantRepository` has no `Remove` at all. A rented occurrence now also OWES: #4647 wired `RentChargeOnScheduleCreatedHandler` (one `RentCharge` at the grant's rate, none for a studio-owned class and none for a rate of zero) and `RentChargeOnClassCancelledHandler` (a cancelled occurrence never happened, so its charge is cancelled). What is still missing is reachable UI — #4646 (offer and accept a lease) and #4642 (see and settle rent charges).
- Purpose: the teacher↔studio commercial relationship under hoteling (DEC-094) — a venue grants a teacher the right to hold events in its hall and own them, in exchange for a fixed charge per occurrence.
- Core responsibilities: the create-authorisation grant and its time bound (`HostLease`, DEC-098), and the rent obligation that arises under it (`RentCharge`, DEC-096). FlowOS **records** the obligation and never moves the money (DEC-094 rules 5/6).
- Main concepts: RentCharge, RentPayer (subject VO: Studio | Practitioner), HostLease (the grant DEC-098 decided), RentalTerms (#7338, DEC-228: what a studio asks for a hall by the hour), HallRentalRequest (#7337, DEC-228 item 1: a teacher asks for a window of a hall — the UI says «Забронювати»).
- Owned entities: RentCharge, HostLease, RentalTerms and HallRentalRequest (aggregates). `HallRentalRequest` is `Pending → Confirmed / Declined / Cancelled`, `ITenantOwned` on the landlord with the requester a `PlatformActorId`. Confirming it (by the studio, or at once under `Auto` terms) re-checks the window, prices it from the terms in force at that moment (a snapshot, never repriced), and creates an ordinary `HostLease` for the window (`HostLease.GrantForRental`: active at once, hall-scoped, at a zero per-class rate, because the window is billed once as a charge on the window, #7387/DEC-237) — `HostLeaseStatus` is not extended, and the Scheduling projection, the slot-creation authorisation and the draft of a class (#7306) are reused. A window is refused when the studio's own classes fill it or another CONFIRMED request overlaps it (strict: abutting windows are fine); cancelling a confirmed rental ends its lease. The hall's opening hours are not checked: the model has no such notion yet. The studio's own classes are asked of Scheduling through the port `IHallWindowAvailability`, answered in Web. `RentalTerms` is hourly only (**the rules live once, on the studio's row; a hall's row carries only its two prices and whether it is for rent — DEC-381; `RentalTerms.Compose` puts a hall's prices over the studio's rules, and the studio's row never makes a hall rentable — a hall without a row of its own is not for rent**): hour price, evening price from «Вечір з» (default 17:00, the hall's local clock), Manual/Auto confirmation, `FreeCancelHours` (default 24), `OwnScheduleWins` (DEC-380: off = a confirmed rental closes its window to the studio's own classes, refused with `schedule.window_rented` — Scheduling asks through the port `IHallRentalClosure`, answered in Web), `MinimumMinutes` (the host's shortest rental, a whole number of 30-minute steps, DEC-379: a request shorter is refused `hall_rental.window_below_minimum`, a row from before it keeps one step), «Безкоштовно для» (a list of teacher actor ids) and `IsRentable`; keyed by the landlord's TenantId and an optional opaque HallId — a row without a hall is the studio's default, a row with one overrides it for that hall. The terms are read, never copied onto a charge, by two Web handlers: a class cancelled no later than `FreeCancelHours` before its start cancels its charge, a later cancellation leaves it Due; a listed teacher's charge is raised and Waived. Pricing a window (`RentalTerms.PriceOf`) is used by HallRentalRequest's confirmation. **The rentable-halls quota (#7342, DEC-221 item 3):** `SetRentalTerms` refuses a change that would ADD rentable halls past `IPlanQuotaQuery.LimitAsync(studio, RentableHalls)` (`platform.quota_exceeded.rentable_halls`); `null` (Pro) is no limit. Leasing owns the count — the studio's halls (asked of Scheduling through the port `IStudioHallDirectory`, since the default row makes every hall without a row of its own rentable) whose applicable terms say `IsRentable`. Turning a hall off frees its slot; an edit that adds none is never refused, so a studio that fell over its limit when a subscription lapsed can still change a price or switch a hall off. `RentableSince` (set when `IsRentable` turns on, kept across edits, cleared when off) is what keeps the halls offered FIRST when a lowered limit no longer covers them all. A named hall must be one of the studio's (`schedule.hall_not_found`). A lowered limit (a lapsed subscription) stops new use and keeps what exists: the halls kept are the first `limit` rentable ones by `RentableSince`, a hall beyond them takes no new `HallRentalRequest` and no confirmation of a Pending one (`platform.quota_exceeded.rentable_halls`), and a request already Confirmed is untouched with its lease. Scheduling additionally keeps its OWN `LeasedHostGrant` projection of the live grants — a read model, not a second source of truth: Leasing owns the grant, its consent and its lifecycle. Tenant-scoped (`ITenantOwned`) on the **landlord's** TenantId — the studio is the party owed / granting the space.
- Scope: `RentCharge.RentPayer` is carried as an opaque `(Kind, Id)` subject, never a foreign key — a practitioner is a platform actor with no tenant (DEC-011). Structurally identical to `SlotOwner`, `ConnectionOwner` and `SubscriptionSubject`, deliberately. `HostLease.GranteeActorId` is a plain `PlatformActorId`, not generalised the same way — the venue side is always the tenant, so there is only one real shape for the other party (DEC-098). `RentCharge.LeaseId` references `HostLease` directly (same-module FK, not an opaque ref) — DEC-098 decided the lease *carries* the rate a charge copies at the point it is raised.
- External dependencies: none at project level. Like every module it references `BuildingBlocks` alone; `RentCharge`'s occurrence is an opaque ref (`slot-<guid>`), and any composition with Scheduling or Payments happens in `Web` — including the `HostLease`-authorises-`SlotOwner` link, projected into a Scheduling-local read model via the outbox rather than a synchronous cross-module read (DEC-098, mirroring the existing `PractitionerAvailability` precedent).
- Events published: RentChargeRecorded (built as `Recorded`, not the `Raised` this line first named — the aggregate's factory is `RentCharge.Record`, matching DEC-096's own "an obligation the platform records"), RentChargeSettled, RentChargeWaived, RentChargeCancelled; RentalTermsSet (no consumer yet); HallRentalRequested, HallRentalConfirmed, HallRentalDeclined, HallRentalCancelled (no consumer yet — the host's «Підтвердити оренду» ActionItem and the teacher's notification are the follow-up Web handlers); HostLeaseProposed, HostLeaseActivated, HostLeaseDeclined, HostLeaseWithdrawn, HostLeaseEnded. `HostLeaseActivated` and `HostLeaseEnded` have consumers (the Scheduling projection, in `Web`); the rest have none yet.
- Events consumed: none mandatory.
- Must not own: the calendar (Scheduling owns the slot and the hall); the settlement ledger (Payments owns ADR-0017's Order/SettlementLine, should rent ever settle online); the practitioner's identity, the ongoing collaboration relationship, or the `Space` trust edge (Practitioner — DEC-094 rule 4 leaves that edge untouched, and DEC-098 keeps `HostLease` uncoupled from `StudioCollaboration` by design).
- Decision: `DEC-096`, `DEC-098`. Related: DEC-094 (hoteling), DEC-095/ADR-0019 (the subject-VO precedent), DEC-032 (consent direction — the studio proposes a lease, the practitioner accepts), ADR-0017 (the ledger it does not duplicate).

## Boundary Rules
- Do not merge Payments with Memberships.
- Do not merge Commerce with Payments.
- Do not merge Booking with Attendance.
- Do not treat Telegram as the main UX context.
- Do not treat Website as the owner of business logic.
- Do not put tenant management inside CRM.
- Do not expose internal entities across contexts directly.
- Do not let Website own the content authoring lifecycle — Content Hub owns ContentPage; Website renders.
- Do not merge Learning Paths with Content Hub — authoring vs. enrolment/progress are distinct contexts.
- Do not merge Leasing with Payments — what is owed for hall time is an obligation between two parties FlowOS merely records; Payments owns money that actually moves on a rail (DEC-096).
