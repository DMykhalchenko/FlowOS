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
- Invariants: INV-SCH-001, INV-SCH-002, INV-X-001
- Commands / Queries: CreateSchedule, CreateScheduleSlot, AssignInstructorToSlot, OpenBookingForSlot, GetSchedule
- Events: ScheduleCreated, ScheduleUpdated, InstructorAssigned, BookingOpened, ClassCancelled
- Test Focus: slot validity, cancellation/open booking consistency
- Milestone: M1 Core Domain Slice
- Notes: foundational for booking flows

### TRC-005
- Workflow: Booking Lifecycle
- Invariants: INV-BKG-001..005, INV-TEN-002, INV-X-001, INV-X-003
- Commands / Queries: RequestBooking, ConfirmBooking, CancelBooking, AddToWaitlist, CompleteBooking, GetClientBookings
- Events: BookingCreated, BookingConfirmed, BookingCancelled, BookingWaitlisted, BookingCompleted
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
- Notes: split client payments vs platform billing

### TRC-009
- Workflow: Notification Lifecycle
- Invariants: INV-NTF-001, INV-NTF-002, INV-X-002
- Commands / Queries: RequestNotification, PrepareNotification, MarkNotificationSent, RetryNotification, GetFailedNotifications
- Events: NotificationRequested, NotificationSent, NotificationFailed
- Test Focus: deduplication, localization, retry safety
- Milestone: M1 Core Domain Slice (baseline), M7 Automation
- Notes: channel availability is tenant-configurable

### TRC-010
- Workflow: Commerce Lifecycle
- Invariants: INV-COM-001, INV-COM-002, INV-X-001
- Commands / Queries: CreateOrder, MarkOrderPaid, FulfillOrder, CancelOrder, GetOrderById
- Events: OrderCreated, OrderPaid, OrderCancelled, OrderFulfilled
- Test Focus: payment-order consistency, fulfillment transitions
- Milestone: M8 Commerce / Mini Shop
- Notes: Payments does not own order state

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

## Governance

- Update this matrix when workflows/invariants/events/commands change.
- Link issue and PR references to relevant `Trace ID`.
- High-impact changes should trigger ADR review when trace chain is broken.
