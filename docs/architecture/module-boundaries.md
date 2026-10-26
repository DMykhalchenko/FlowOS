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

> **Identity & access is not a business module.** Authentication and authorization are provided by ASP.NET Core Identity + OpenIddict in `src/Web` (`Web/Security` authorization policies and the `AppFacet` role/facet model). There is no `Identity` module under `src/Modules`.

## CRM
- Owns: clients, client invitations, relationship metadata. Leads are planned, not implemented (`docs/audit/crm-audit.md` AUD-CRM-007).
- Publishes: ClientCreated and the other `Client*` events; LeadCreated and LeadConverted are planned.
- Consumes: integration lead ingestion events (planned).
- Must not own: tenant admin/auth credentials.

## Practitioner
- Owns: practitioner profiles, disciplines, host-facet activation/presence, act/collaboration entries, practitioner location.
- Publishes: PractitionerProfileCreated, PractitionerProfileActivated, HostFacetActivated, DisciplineRemoved.
- Consumes: tenant/identity provisioning signals.
- Must not own: booking/scheduling, student relationship edges.

## Relationships
- Owns: student profiles, teacher/student relationship edges, relationship channels, student discipline preferences.
- Publishes: StudentProfileProvisioned, StudentEdgeEstablished, TeacherEdgeEstablished, StudentEdgeSevered.
- Consumes: practitioner and profile signals.
- Must not own: practitioner profile lifecycle, booking rules.

## Conversations
- Owns: conversations (one per unordered pair of parties, a party being a person or a space) and their messages, the read state per party.
- Publishes: ConversationStarted, MessageSent (never the body), ConversationRead.
- Consumes: `PrivacyRequestCompleted` (an account deletion) through a Web outbox handler — the erasure of a participant (#7845); nothing else by event. The right to write is asked through two contracts declared in `BuildingBlocks` — `IPlatformWriteBasis` (implemented in Relationships) and `ITenantWriteBasis` (implemented in CRM); the module references `BuildingBlocks` only and never consumes the edge events (ADR-0025 item 3).
- Asks, through `ISpaceAuthority` (declared in `BuildingBlocks`), whether a person is the owner or an administrator of a space (DEC-257); the implementation lives in `Web` over today's Host accounts until «Доступи» exist (#7435).
- Must not own: the relationship edge, CRM clients, roles of a space, notifications and templates.

## LearningPaths
- Owns: learning paths, path steps, student enrollments.
- Publishes: LearningPathPublished, StudentEnrolled, EnrollmentWithdrawn.
- Consumes: discipline/profile references.
- Must not own: attendance/booking, discipline definitions.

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

## Shop
- Owns: products, cart/orders, order line items, order status.
- Publishes: ProductCreated, OrderPlaced, OrderCancelled.
- Consumes: payment outcome events.
- Must not own: payment processor logic.

## Integrations
- Owns: provider configs, webhook normalization, mapping.
- Publishes: ExternalLeadReceived, IntegrationSyncFailed.
- Consumes: outbound trigger events.
- Must not own: CRM core model or notification policies.

## DeveloperPlatform
- Owns: developer accounts, app registrations, tenant app installations, webhook deliveries (the four
  aggregates — see `docs/architecture/domain/developer-platform-blueprint.md` for the full model;
  epic child #3, #5037/PR #5177).
- Publishes: DeveloperAccountRegistered/Suspended, AppRegistrationSubmitted/Published,
  TenantAppInstalled/Uninstalled/ForceRevoked, WebhookDeliveryDelivered/Failed.
- Consumes: the v1 in-scope domain events from Scheduling, Booking, Memberships, Attendance, CRM, and
  Shop (blueprint §2) — **exclusively** via new `IOutboxEventHandler` registrations reading the
  transactional outbox (ADR-0015), never a direct project reference to any of those modules' internals.
- Must not own: Payments, the Trust ledger, ContentHub/LearningPaths, Relationships core, or
  Gamification — none of those modules' events reach a third-party app (blueprint §2's hard excludes).
- Must not: reference any other business module's Domain/Application/Infrastructure project directly;
  run third-party code in-process — third-party apps are entirely out-of-process, reached only through
  a public API and outbox-delivered webhooks (ADR-0021).
- Dependency direction: `FlowOS.Modules.DeveloperPlatform.Infrastructure` →
  `FlowOS.Modules.DeveloperPlatform.Application` → `FlowOS.Modules.DeveloperPlatform.Domain` +
  BuildingBlocks — the same shape as every other module. Consuming another module's events adds no new
  edge to the module-dependency graph: registering an `IOutboxEventHandler` is a BuildingBlocks-level
  contract, not a project reference to the event's owning module.
- See: `docs/architecture/domain/developer-platform-blueprint.md` (epic child #3, #5037/PR #5177),
  `docs/adr/0021-third-party-apps-via-public-api-and-webhooks.md` (epic child #2, #5035/PR #5173),
  DEC-114 (tenancy scoping of the four aggregates).

> **Automation and analytics are not modules today.** No `Automation` (workflow) or `Analytics` module exists under `src/Modules`; there is no `WorkflowTriggered` event owner. Read-side KPI/reporting is a cross-cutting projection concern, not a bounded context. Reintroduce as modules only if a genuine bounded context emerges.

## ContentHub
- Owns: content pages (tenant-level and platform-level), page slugs, publish/archive state.
- Publishes: ContentPagePublished, ContentPageArchived, PlatformContentPagePublished.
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
