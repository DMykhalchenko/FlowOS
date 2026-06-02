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

### Queries
- GetTenantById
- GetTenantSettings
- GetTenantFeatureState

### Typical errors
- `tenant.already_exists`
- `tenant.invalid_state_transition`
- `tenant.settings_invalid`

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

## Scheduling

### Commands
- CreateClassType
- CreateSchedule
- CreateScheduleSlot
- AssignInstructorToSlot
- UpdateScheduleSlot
- CancelClass
- OpenBookingForSlot

### Queries
- GetSchedule
- GetScheduleByDateRange
- GetSlotAvailability
- GetInstructorSchedule

### Typical errors
- `schedule.slot_conflict`
- `schedule.instructor_unavailable`
- `schedule.slot_not_found`

---

## Booking

### Commands
- RequestBooking
- ConfirmBooking
- CancelBooking
- AddToWaitlist
- PromoteWaitlistEntry
- CompleteBooking

### Queries
- GetBookingById
- GetClientBookings
- GetSlotBookings
- GetWaitlistBySlot

### Typical errors
- `booking.class_is_full`
- `booking.membership_invalid`
- `booking.cancellation_window_expired`
- `tenant.suspended`

---

## Attendance

### Commands
- MarkAttendance
- RecordNoShow
- RemoveAttendance

### Queries
- GetAttendanceByClass
- GetAttendanceByClient
- GetAttendanceByBooking

### Typical errors
- `attendance.already_marked`
- `attendance.record_not_found`
- `attendance.invalid_transition`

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
- `membership.invalid_state_transition`

---

## Payments

### Commands
- CreatePayment
- MarkPaymentPending
- MarkPaymentSucceeded
- MarkPaymentFailed
- MarkPaymentRefunded
- ReconcilePaymentStatus
- ValidatePaymentWebhook

### Queries
- GetPaymentById
- GetPaymentByReference
- GetPaymentHistoryByClient
- GetPlatformBillingPayments

### Typical errors
- `payment.already_processed`
- `payment.invalid_signature`
- `payment.invalid_transition`
- `payment.not_found`

---

## Notifications

### Commands
- RequestNotification
- PrepareNotification
- MarkNotificationSent
- MarkNotificationFailed
- RetryNotification

### Queries
- GetNotificationById
- GetNotificationsByRecipient
- GetFailedNotifications

### Typical errors
- `notification.channel_not_configured`
- `notification.template_not_found`
- `notification.delivery_failed`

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

### Queries
- GetClientAchievements
- GetClientRewards
- GetClientChallengeProgress

### Typical errors
- `gamification.achievement_already_unlocked`
- `gamification.reward_already_granted`
- `gamification.challenge_not_found`

---

## Integrations

### Commands
- ConfigureIntegration
- DisableTenantIntegration
- EnableIntegrationWebhook
- DisableIntegrationWebhook
- ProcessIncomingIntegrationPayload
- SyncIntegrationData

### Queries
- GetIntegrationConfig
- GetTenantIntegrationAdminStatus
- GetIntegrationStatus
- GetIntegrationSyncHistory

### Typical errors
- `integration.configuration_invalid`
- `integration.route_invalid`
- `integration.signature_invalid`
- `tenant.context_required`
- `integration.payload_unsupported`

---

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

## First Vertical Slice Command/Query Set

For `Tenant -> Client -> Class/Schedule -> Booking -> Attendance -> Notification` prioritize:

### Commands
- CreateTenant
- CreateClient
- CreateScheduleSlot
- RequestBooking
- ConfirmBooking
- MarkAttendance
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

### CreateScheduleSlot
- Owning Context: Scheduling
- Aggregate: ClassSchedule / Slot
- Purpose: create class slot with capacity/time/instructor constraints.
- Preconditions: instructor and schedule rules allow slot placement.
- State Transition: `ScheduleSlot: Draft -> Published` (when opened)
- Events Produced: `ScheduleCreated`, `BookingOpened` (if immediately open)
- Error Codes: `schedule.slot_conflict`, `schedule.instructor_unavailable`

### RequestBooking
- Owning Context: Booking
- Aggregate: Booking
- Purpose: request reservation for class slot.
- Preconditions: tenant active; slot open; client eligible.
- State Transition: `Booking: Requested` (or waitlisted alternative)
- Events Produced: `BookingCreated` or `BookingWaitlisted`
- Error Codes: `booking.class_is_full`, `booking.membership_invalid`, `tenant.suspended`

### ConfirmBooking
- Owning Context: Booking
- Aggregate: Booking
- Purpose: confirm reservation after eligibility/constraints pass.
- Preconditions: booking exists in confirmable state.
- State Transition: `Booking: Requested -> Confirmed`
- Events Produced: `BookingConfirmed`
- Error Codes: `booking.invalid_transition`, `booking.class_is_full`

### MarkAttendance
- Owning Context: Attendance
- Aggregate: AttendanceRecord
- Purpose: mark class attendance outcome for booked client.
- Preconditions: class session exists; booking is valid for attendance.
- State Transition: `Attendance: Pending -> Present` (or no-show via alternate command)
- Events Produced: `AttendanceMarked`, `VisitConsumed` (integration effect where applicable)
- Error Codes: `attendance.already_marked`, `attendance.invalid_transition`

### RequestNotification
- Owning Context: Notifications
- Aggregate: NotificationRequest
- Purpose: register delivery intent from business event trigger.
- Preconditions: channel configured; recipient policy allows delivery.
- State Transition: `Notification: Requested -> Prepared -> Sent/Failed`
- Events Produced: `NotificationRequested`, `NotificationSent`, `NotificationFailed`
- Error Codes: `notification.channel_not_configured`, `notification.template_not_found`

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
  - `attendance.record_not_found`
  - `attendance.invalid_status`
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
