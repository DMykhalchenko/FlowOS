# Context Map

Trace ID: TRC-CONTEXT-MAP-001

Purpose: define inter-context relationships, contracts, and boundary-safe data exchange.

## Relationship notation
- Upstream -> Downstream
- Contract type: Published Language / Customer-Supplier / ACL / Shared Kernel

---

## Platform / Tenancy -> All Tenant-Owned Contexts
- Direction: Platform / Tenancy (upstream) -> tenant-owned contexts (downstream)
- Contract type: Published Language + Customer/Supplier
- Events exchanged: TenantCreated, TenantUpdated, TenantSuspended
- Data allowed across boundary: TenantId, tenant status, feature flags, tenant settings keys
- Data forbidden across boundary: CRM internals, booking/payment transactional internals

## Identity & Access -> All Secured Contexts
- Direction: Identity & Access (upstream) -> secured contexts (downstream)
- Contract type: Published Language
- Events exchanged: UserRoleChanged, UserLocked (optional), auth claims context
- Data allowed across boundary: UserId, role set, permission claims, tenant association
- Data forbidden across boundary: password hashes, token secrets, provider raw sensitive payloads

## Scheduling -> Booking
- Direction: Scheduling (upstream) -> Booking (downstream)
- Contract type: Customer/Supplier
- Events exchanged: ClassScheduled, SlotCapacityChanged
- Data allowed across boundary: SlotId, time window, capacity, class reference
- Data forbidden across boundary: scheduling internal planning metadata not needed for booking

## Booking -> Attendance
- Direction: Booking (upstream) -> Attendance (downstream)
- Contract type: Customer/Supplier
- Events exchanged: BookingCreated, BookingCancelled
- Data allowed across boundary: BookingId, ClientId, SlotId, booking status, TenantId
- Data forbidden across boundary: booking policy internals and waitlist ranking internals

## Memberships -> Booking
- Direction: Memberships (upstream entitlement decision) -> Booking (downstream consumer)
- Contract type: Published Language
- Events exchanged: MembershipActivated, MembershipExpired, MembershipUsageDebited
- Data allowed across boundary: entitlement state, remaining visits/limits, membership validity window
- Data forbidden across boundary: full membership billing history

## Payments -> Memberships
- Direction: Payments (upstream settlement fact) -> Memberships (downstream)
- Contract type: Published Language
- Events exchanged: PaymentSucceeded, PaymentFailed
- Data allowed across boundary: payment outcome, reference ids, paid product reference
- Data forbidden across boundary: processor-specific raw secrets/signatures

## Payments -> Commerce
- Direction: Payments (upstream settlement fact) -> Commerce (downstream)
- Contract type: Published Language
- Events exchanged: PaymentSucceeded, PaymentFailed, RefundCompleted
- Data allowed across boundary: order payment result, transaction reference, amount/currency status
- Data forbidden across boundary: payment provider secret material, payment risk internals

## Attendance -> Gamification
- Direction: Attendance (upstream behavior fact) -> Gamification (downstream)
- Contract type: Published Language
- Events exchanged: AttendanceMarked, AttendanceCorrected
- Data allowed across boundary: ClientId, SlotId, attendance status/timestamp, TenantId
- Data forbidden across boundary: attendance module internal correction workflow details

## CRM -> Notifications
- Direction: CRM (upstream trigger source) -> Notifications (downstream)
- Contract type: Published Language
- Events exchanged: LeadCreated, LeadConvertedToClient, ClientUpdated
- Status: `Lead*` events and `ClientUpdated` are planned, not implemented (AUD-CRM-007); CRM today publishes only `Client*` events.
- Data allowed across boundary: contact preferences, template variables, tenant-safe recipient identifiers
- Data forbidden across boundary: full CRM notes/history beyond notification need

## Integrations -> CRM
- Direction: Integrations (upstream external ingestion) -> CRM (downstream)
- Contract type: Anti-Corruption Layer
- Events exchanged: ExternalLeadReceived, ExternalContactUpdated
- Data allowed across boundary: normalized lead/contact payload, source metadata
- Data forbidden across boundary: raw provider schema leakage into CRM entities

## Automation -> Notifications / CRM / Analytics
- Direction: Automation (orchestrator upstream for workflow commands/events) -> target contexts
- Contract type: ACL + Published Language
- Events exchanged: WorkflowStarted, WorkflowCompleted, WorkflowFailed; context-specific triggers
- Data allowed across boundary: workflow correlation ids, normalized command payloads, tenant context
- Data forbidden across boundary: direct mutation of internal entities bypassing context APIs/contracts

## Website -> Booking / Memberships / Commerce
- Direction: Website (downstream consumer of domain APIs; upstream for user intent commands)
- Contract type: Customer/Supplier
- Events exchanged: command requests (CreateBooking, PurchaseMembership, CreateOrder), optional UX telemetry events
- Data allowed across boundary: DTO contracts, localized error codes/messages, public catalog/schedule view models
- Data forbidden across boundary: internal aggregate state, direct entity persistence access

---

## Shared Kernel policy
- Shared Kernel is discouraged by default.
- Allowed only for truly stable cross-context primitives (e.g., TenantId, strongly-typed identifiers, money/date value objects), and only via explicit `BuildingBlocks` contracts.
