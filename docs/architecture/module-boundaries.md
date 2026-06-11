# Module Boundaries

Trace ID: TRC-MODULE-BOUNDARIES-001


## Global Rules

- Each module owns its data and domain behavior.
- Cross-module interaction via contracts/events.
- No direct internal entity sharing.
- No direct foreign-module table writes.
- No shared mutable entities across modules.
- Tenant-owned data is tenant-scoped by default and must carry `TenantId`.
- Persistence boundaries follow `docs/architecture/persistence-strategy.md`.

## Dependency Rules

- Allowed:
- Module Domain -> BuildingBlocks Domain
- Module Application -> Module Domain + BuildingBlocks
- Module Infrastructure -> Module Application/Domain + BuildingBlocks Infrastructure
- Web -> module application/composition endpoints

- Forbidden:
- Any module project -> other module internal projects
- Domain -> infrastructure libraries or infrastructure projects
- Web/UI -> domain business rules

## Platform / Tenancy
- Owns: Tenant lifecycle, tenant settings, feature states.
- Publishes: TenantCreated, TenantActivated, TenantSuspended.
- Consumes: platform billing status events.
- Must not own: CRM/booking/payments business logic.
- Uses shared tenant foundation contracts from BuildingBlocks (`TenantId`, tenant scope/context contracts, and guard patterns).

## Identity & Access
- Owns: User identity, roles, auth policies.
- Publishes: UserRegistered, UserRoleChanged.
- Consumes: TenantCreated.
- Must not own: client profile lifecycle.

## CRM
- Owns: Leads, clients, relationship metadata.
- Publishes: LeadCreated, LeadConverted, ClientCreated.
- Consumes: integration lead ingestion events.
- Must not own: tenant admin/auth credentials.

## Scheduling
- Owns: class types, schedules, slots.
- Publishes: ScheduleCreated, ScheduleUpdated, BookingOpened.
- Consumes: instructor availability updates.
- Must not own: bookings or attendance.

## Booking
- Owns: bookings, waitlist.
- Publishes: BookingCreated, BookingConfirmed, BookingCancelled.
- Consumes: slot changes, membership eligibility events.
- Must not own: attendance marking or membership state mutation.

## Attendance
- Owns: attendance records/no-show outcomes.
- Publishes: AttendanceMarked, AttendanceRemoved, NoShowRecorded.
- Consumes: booking events.
- Must not own: booking reservation rules.

## Memberships
- Owns: memberships, membership types, usage.
- Publishes: MembershipActivated, MembershipExpired, VisitConsumed.
- Consumes: PaymentSucceeded.
- Must not own: payment state machine.

## Payments
- Owns: payment lifecycle, invoice/refund state.
- Publishes: PaymentCreated, PaymentSucceeded, PaymentFailed, PaymentRefunded.
- Consumes: membership/order payment requests.
- Must not own: membership entitlements or order ownership.

## Notifications
- Owns: notification requests, delivery tracking, templates/channels mapping.
- Publishes: NotificationRequested, NotificationSent, NotificationFailed.
- Consumes: business trigger events.
- Must not own: source domain decisions.

## Gamification
- Owns: achievements/rewards/challenges progress.
- Publishes: AchievementUnlocked, RewardGranted, ChallengeCompleted.
- Consumes: attendance/booking behavior events.
- Must not own: booking/attendance transactions.

## Commerce
- Owns: products/cart/orders/gift certificates.
- Publishes: OrderCreated, OrderPaid, OrderFulfilled, GiftCertificateRedeemed.
- Consumes: payment outcome events.
- Must not own: payment processor logic.

## Integrations
- Owns: provider configs, webhook normalization, mapping.
- Publishes: ExternalLeadReceived, IntegrationSyncFailed.
- Consumes: outbound trigger events.
- Must not own: CRM core model or notification policies.

## Automation
- Owns: workflow definitions/executions.
- Publishes: WorkflowTriggered, WorkflowCompleted, WorkflowFailed.
- Consumes: trigger events from CRM/notifications/analytics.
- Must not own: core transactional invariants.

## Analytics
- Owns: read-side KPI aggregation/projections.
- Publishes: optional analytics summary events.
- Consumes: events from core modules.
- Must not own: source transactional state.

## Website / Public Experience
- Owns: presentation composition and public interaction entry points.
- Publishes: PublicLeadSubmitted (optional).
- Consumes: public read models.
- Must not own: business logic.

## Telegram (channel adapter)
- Owns: Telegram update dispatching, bot command/callback routing, tenant webhook endpoint registration, Telegram-scoped identity binding state.
- Publishes: none (Telegram is a delivery channel, not an event source).
- Consumes: FlowOS application commands/queries via public contracts; Notifications module via `INotificationSender`.
- Must not own: any business logic, booking rules, membership rules, or payment state.
- Must not: reference domain aggregates or repositories directly; call Bot API SDK from Application or Domain projects; perform cross-tenant lookups without explicit boundary validation.
- Dependency direction: `FlowOS.Modules.Telegram.Infrastructure` → `FlowOS.Modules.Telegram.Application` → FlowOS application contracts → FlowOS domain.
- See: `docs/adr/0005-telegram-channel-adapter-architecture.md`
