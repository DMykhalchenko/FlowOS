# Read Models

Trace ID: TRC-READ-MODELS-001


## Purpose

Define query-side read models (projections/view models) needed for UI, dashboards, and reporting.

This document does not define table schemas or API implementation.

## Read Model Principles

- Optimized for reads and UX workflows.
- May combine data from multiple internal sources through safe contracts.
- Must remain tenant-scoped for tenant-owned views.
- Must not leak internal aggregate internals unnecessarily.
- Can be eventually consistent where business-acceptable.

---

## Platform / Tenancy

### TenantOverviewView
- Purpose: platform/admin tenant summary.
- Key fields: TenantId, Name, Status, Plan, CreatedAt, ActivatedAt.

### TenantSettingsView
- Purpose: settings management UI.
- Key fields: TenantId, BrandingSummary, LocaleDefaults, FeatureFlagsSummary, IntegrationStatusSummary.

---

## Identity & Access

### UserAccessView
- Purpose: user/role management.
- Key fields: UserId, TenantId, Roles, AuthProviders, Status.

### TenantUsersListView
- Purpose: staff list in tenant admin.
- Key fields: UserId, DisplayName, PrimaryRole, LastLoginAt, IsLocked.

---

## CRM

### LeadListView
- Purpose: lead pipeline list.
- Key fields: LeadId, TenantId, Name, Source, Stage, Owner, CreatedAt.

### ClientProfileView
- Purpose: client details page.
- Key fields: ClientId, TenantId, Contacts, Status, Tags, PreferredLanguage.

### ClientTimelineView
- Purpose: activity timeline.
- Key fields: Timestamp, EventType, Actor, Summary, CorrelationId.

---

## Scheduling

### PublicScheduleView
- Purpose: website schedule browsing.
- Key fields: SlotId, DateTime, ClassName, InstructorName, Capacity, AvailableSpots.

### AdminScheduleView
- Purpose: operations scheduling board.
- Key fields: SlotId, ScheduleId, ClassType, Instructor, Status, Capacity, BookedCount.

### InstructorScheduleView
- Purpose: instructor-specific agenda.
- Key fields: InstructorId, SlotId, DateTime, ClassName, AttendanceSummary.

---

## Booking

### BookingListView
- Purpose: admin booking list.
- Key fields: BookingId, TenantId, ClientName, SlotId, Status, CreatedAt.

### ClientBookingsView
- Purpose: client area bookings page.
- Key fields: BookingId, SlotDateTime, ClassName, Status, CancellationPolicyHint.

### WaitlistView
- Purpose: waitlist operations.
- Key fields: WaitlistEntryId, SlotId, ClientName, QueuePosition, RequestedAt.

---

## Attendance

### AttendanceRegisterView
- Purpose: attendance marking UI.
- Key fields: SlotId, ClientId, ClientName, BookingStatus, AttendanceStatus.

### AttendanceHistoryView
- Purpose: client attendance history.
- Key fields: AttendanceId, SlotDateTime, ClassName, Status, MarkedAt.

---

## Memberships

### MembershipStatusView
- Purpose: client membership visibility.
- Key fields: MembershipId, TypeName, State, ValidFrom, ValidTo, RemainingVisits.

### MembershipUsageView
- Purpose: usage analytics and client detail.
- Key fields: MembershipId, TotalVisits, ConsumedVisits, RemainingVisits, LastConsumedAt.

---

## Payments

### PaymentHistoryView
- Purpose: payment list for client/admin.
- Key fields: PaymentId, DomainType, Amount, Currency, Status, CreatedAt, SettledAt.

### PaymentReconciliationView
- Purpose: finance operations.
- Key fields: PaymentId, ProviderReference, InternalStatus, ProviderStatus, LastReconciledAt.

### PlatformBillingView
- Purpose: platform-side subscription oversight.
- Key fields: TenantId, BillingStatus, CurrentPeriod, LastPaymentStatus.

---

## Notifications

### NotificationQueueView
- Purpose: pending/failed delivery operations.
- Key fields: NotificationId, RecipientRef, Channel, Status, RetryCount, NextAttemptAt.

### NotificationHistoryView
- Purpose: communication history.
- Key fields: NotificationId, EventSource, Channel, Status, SentAt, FailureCode.

---

## Commerce

### ProductCatalogView
- Purpose: shop browsing.
- Key fields: ProductId, Name, Category, Price, Availability, MediaPreview.

### OrderSummaryView
- Purpose: order detail/list pages.
- Key fields: OrderId, ClientId, Total, Status, PaymentStatus, FulfillmentStatus, CreatedAt.

### GiftCertificateView
- Purpose: certificate lookup and management.
- Key fields: GiftCertificateId, CodeMasked, Value, RemainingValue, Status, ExpiryDate.

---

## Gamification

### ClientAchievementsView
- Purpose: client achievements page.
- Key fields: AchievementId, Name, UnlockedAt, Badge, ProgressHint.

### ClientRewardsView
- Purpose: reward inventory.
- Key fields: RewardId, Type, Value, State, GrantedAt, ExpiresAt.

### ChallengeProgressView
- Purpose: challenge tracking.
- Key fields: ChallengeId, Name, Progress, Target, State, CompletedAt.

---

## Automation

### WorkflowExecutionView
- Purpose: workflow run monitoring.
- Key fields: ExecutionId, WorkflowName, TriggerSource, State, StartedAt, CompletedAt, FailureCode.

---

## Analytics

### TenantDashboardView
- Purpose: unified KPI dashboard.
- Key fields: ActiveClients, BookingsCount, AttendanceRate, RevenueSummary, RetentionIndicator.

### RevenueTrendView
- Purpose: financial trends.
- Key fields: Period, ClientPaymentsTotal, PlatformBillingTotal, RefundTotal.

### EngagementTrendView
- Purpose: engagement trends.
- Key fields: Period, ClassesAttended, RewardsGranted, ChallengeCompletionRate.

---

## Website / Public Experience

### PublicLandingView
- Purpose: composed landing content.
- Key fields: HeroContent, Sections, CTAConfig, SEOFields.

### PublicPricingView
- Purpose: public pricing display.
- Key fields: MembershipOffers, IntroPackages, Notes, Currency.

---

## Content Hub

### ContentPageListView
- Purpose: admin drafts/published list (`/admin/content`).
- Key fields: ContentPageId, Slug, Title, Status, PublishedAt, UpdatedAt.

### PublicContentPageView
- Purpose: public page render (published-only).
- Key fields: Slug, Title, Body, Format, Seo, PublishedAt.

---

## Learning Paths

### LearningPathListView
- Purpose: admin authoring list.
- Key fields: LearningPathId, Slug, Title, Status, StepCount, PublishedAt.

### PublicLearningPathView
- Purpose: discoverable path detail (published-only).
- Key fields: Slug, Title, Steps, PublishedAt.

### StudentEnrollmentView
- Purpose: my-paths progress (authenticated, student-scoped).
- Key fields: EnrollmentId, LearningPathId, Title, Status, CompletedSteps, TotalSteps, EnrolledAt, CompletedAt.

---

## First Vertical Slice: Required Read Models

For `Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Notification` prioritize:

- TenantOverviewView
- ClientProfileView
- PublicScheduleView / AdminScheduleView
- ClientBookingsView
- AttendanceRegisterView
- NotificationQueueView

## Cross-Cutting Requirements

- Tenant scoping required for tenant-owned views.
- Role-aware field visibility (platform vs studio roles).
- Stable error code mapping for query failures.
- Localization applied at presentation layer.
- Observability: correlation identifiers available in operational views where needed.

## PersonOccurrenceRelation (DEC-377, #8294)

What one person is to one occurrence — leads it, is booked on it, is queued for it — worked out when the fact happens and stored, so «Календар», «Актуальне» and the detail read it with one query by person and period. Lives in Scheduling, `IPlatformOwned`, no tenant in the row. Written only by the outbox handlers in `src/Web/FlowOS.Web/Scheduling/` (the ones marked `IOccurrenceRelationEventHandler`), each of which re-reads the state its event speaks of. The relation through a space or a follow is an edge and a selection, never a row.

**Rebuild and check:** `OccurrenceRelationRebuilder` resets the table and replays the outbox log through those handlers; the check is the same run in a transaction that is rolled back, and reports what is missing, extra or changed. Started at boot by the setting `Scheduling:OccurrenceRelations:Rebuild` = `check` or `rebuild` (off when unset). A rebuild commits only when no handler failed.

On production the owner turns `rebuild` on at promotion; `check` may be left on. The web is one container (AGENTS.md → Production), so two runs cannot overlap today — **when there is more than one replica, a run must first take a lock**, or two replicas will delete and rebuild the same table at once.

## HiddenActor — the local hiding projection (DEC-139, #9975)

Who a module's public reads must not show, kept **inside each consuming module** and built from the outbox event `SubjectHidingChanged` (Platform). The module reads its own table; **no query goes into Platform**. Two modules keep one today, with the same shape:

| Module | Tables | Read by | Level it answers for |
|---|---|---|---|
| Practitioner | `practitioner.hidden_actors`, `practitioner.hiding_projection_state` | `/practitioners`, its search, the discipline rows, the Discover fallback, `/sitemap.xml` and IndexNow (through `ListPublicProfilesAsync`), the studio's content links | Catalogue and above (the catalogue lists), Everywhere (content links) |
| Scheduling | `scheduling.hidden_actors`, `scheduling.hiding_projection_state` | the public open-slots, class-calendar and available-slots reads, the direct class page, the event page, the teacher lists on `/s` | Everywhere |

- **Row:** `actor_id`, `level` (0 none, 1 Catalogue, 2 Everywhere — the numbers `HidingLevel` pins), `version`. `IPlatformOwned`: a person, no `TenantId`. A row at level 0 is **kept**, not deleted: its version is what stops an older, redelivered event from hiding a cleared person again.
- **Written** by one atomic, version-guarded upsert (`INSERT … ON CONFLICT … DO UPDATE … WHERE version < EXCLUDED.version`): a repeated or older event changes nothing, so redelivery and out-of-order arrival are safe (DEC-139 item 7). The consumers are `SubjectHidingChangedPractitionerHandler` and `SubjectHidingChangedSchedulingHandler` in `src/Web/FlowOS.Web/Hiding/` — the composition root, because a module may not reference a sibling; each declares its own payload, so neither module sees Platform's types.
- **Seeded** by `HidingProjectionSeeder`: at start, for every consumer not yet seeded, it replays the `SubjectHidingChanged` events of the outbox log in `Sequence` order and then marks that module's `hiding_projection_state` row. A hide recorded before a consumer existed therefore takes effect on the first start after it ships. A failed replay logs the outbox `Sequence` it stopped at and leaves that module not seeded; the others still seed.
- **Fail closed** (DEC-139 item 8): an actor with **no row** is visible; a projection that is **not seeded** treats **every** actor as hidden, so every public read that uses it returns nothing. `/health/deep` names the modules not seeded (`hiding-projections`).
- **Not every read of a person is a public list.** `GetByActorIdsAsync` (conversations, session interests, collaboration candidates, the leader invitation) resolves people a caller already knows and applies none of this; the public Discover fallback asks `GetPractitionersByActorIdsQuery(PublicOnly: true)` instead (#9974/#9975).
- **Guard:** `HiddenActorSurfaceGuardTests` — every file under `src` that decides «public» by `PractitionerStatus.Active` or `PractitionerProfile.IsLinkable` consults a projection or sits on a named list of decided files, with the reason. It is textual, and it only sees files that read the status.

