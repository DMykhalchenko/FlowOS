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
- EnableIntegrationWebhook
- DisableIntegrationWebhook
- ProcessIncomingIntegrationPayload
- SyncIntegrationData

### Queries
- GetIntegrationConfig
- GetIntegrationStatus
- GetIntegrationSyncHistory

### Typical errors
- `integration.configuration_invalid`
- `integration.signature_invalid`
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
