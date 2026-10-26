# Domain Workflows

Trace ID: TRC-DOMAIN-WORKFLOWS-001


Purpose: describe business behavior and state transitions before aggregates, schemas, APIs, or UI design.

## 1. Tenant Onboarding Lifecycle

### Purpose
Enable a new studio to become an active tenant with minimum operational setup.

### Actors
- PlatformAdmin
- StudioOwner

### Preconditions
- StudioOwner identity exists.
- Platform allows new onboarding.

### Trigger
- Studio registration request is accepted.

### Happy Path
1. Studio registration is submitted.
2. Tenant is created.
3. Branding is configured.
4. Membership baseline is configured.
5. Schedule baseline is configured.
6. Payment provider setup is completed.
7. Studio is activated.

### Alternative Paths
- Branding setup postponed; tenant remains in setup state.
- Payment provider setup deferred; tenant can run limited non-payment operations.

### Failure Cases
- Duplicate studio registration.
- Required legal/business data missing.
- Payment provider verification fails.

### State Changes
- `StudioRegistration: Requested -> Approved`
- `Tenant: Draft -> Configuring -> Active`

### Domain Events Produced
- TenantCreated
- TenantSettingsConfigured
- TenantActivated

### External Integrations Involved
- LiqPay (setup validation)

### Open Questions
- Which setup steps are mandatory for activation vs optional post-activation?

---

## 2. Lead Lifecycle

> **Status: planned — not implemented.** CRM has no `Lead` aggregate, command or event in `src/Modules/CRM` (audit AUD-CRM-007, `docs/audit/crm-audit.md`). Described here as design intent only.

### Purpose
Move potential customers through qualification to client conversion.

### Actors
- Receptionist
- StudioAdmin

### Preconditions
- Tenant CRM is active.

### Trigger
- New lead is captured manually or via integration.

### Happy Path
1. Lead is created.
2. Lead is qualified.
3. Lead is converted.
4. Client profile is created.

### Alternative Paths
- Lead is archived as not relevant/no response.

### Failure Cases
- Duplicate lead conflict.
- Missing contact permission/consent.

### State Changes
- `Lead: New -> Qualified -> Converted`
- `Client: Created`

### Domain Events Produced
- LeadCreated
- LeadQualified
- LeadConverted
- ClientCreated

### External Integrations Involved
- Meta/Telegram/Website forms (lead source)

### Open Questions
- What qualification criteria are universal vs tenant-specific?

---

## 3. Client Lifecycle

### Purpose
Track client progression from registration to engagement outcomes.

### Actors
- Client
- Receptionist
- StudioAdmin
- Instructor

### Preconditions
- Client profile exists.

### Trigger
- Client registration or conversion from lead.

### Happy Path
1. Client is created.
2. Membership is purchased and activated.
3. Class is booked.
4. Attendance is marked.
5. Reward is granted based on rules.

### Alternative Paths
- Client becomes inactive after prolonged inactivity.

### Failure Cases
- Membership purchase fails.
- Booking blocked by schedule or entitlement constraints.

### State Changes
- `Client: Active -> Inactive (alternative)`
- linked lifecycle states in Membership/Booking/Attendance

### Domain Events Produced
- ClientCreated
- MembershipActivated
- BookingCreated
- AttendanceMarked
- RewardGranted

### External Integrations Involved
- LiqPay (membership payment)

### Open Questions
- Exact inactivity threshold and reactivation behavior.

---

## 4. Scheduling Lifecycle

### Purpose
Publish and maintain bookable class slots.

### Actors
- StudioAdmin
- Instructor

### Preconditions
- Class type and instructor availability exist.

### Trigger
- New class planning period or schedule adjustment request.

### Happy Path
1. Class template is created.
2. Schedule slot is created.
3. Instructor is assigned.
4. Booking is opened.

### Alternative Paths
- Schedule changed (time/capacity/instructor).
- Class cancelled.

### Failure Cases
- Instructor conflict.
- Invalid slot constraints.

### State Changes
- `ScheduleSlot: Draft -> Published -> Changed/Cancelled`

### Domain Events Produced
- ScheduleCreated
- ScheduleUpdated
- InstructorAssigned
- BookingOpened
- ClassCancelled

### External Integrations Involved
- None required.

### Open Questions
- How close to start time schedule changes are allowed.

---

## 5. Booking Lifecycle

### Purpose
Handle reservation lifecycle from request to completion.

### Actors
- Client
- Receptionist
- StudioAdmin

### Preconditions
- Slot is open.
- Client is eligible.
- Tenant is active.

### Trigger
- Booking request submitted.

### Happy Path
1. Booking is requested.
2. Booking is confirmed.
3. Reminder is sent.
4. Attendance is marked.
5. Booking is completed.

### Alternative Paths
- Booking cancelled.
- Waitlist entry created when capacity is full.

### Failure Cases
- Class full.
- Membership invalid.
- Tenant suspended.

### State Changes
- `Booking: Requested -> Confirmed -> Completed`
- Alternative: `WaitlistEntry: (none) -> Queued -> Promoted` or `Booking: Confirmed -> Cancelled`

### Domain Events Produced
- BookingCreated
- BookingConfirmed
- BookingCancelled
- WaitlistEntryCreated
- WaitlistPromoted
- BookingCompleted

### External Integrations Involved
- Notification channels (for reminders)

### Open Questions
- Waitlist promotion policy and cancellation window defaults.

---

## 6. Attendance Lifecycle

### Purpose
Record actual participation and trigger downstream business effects.

### Actors
- Instructor
- Receptionist

### Preconditions
- Class session occurred.
- Client is expected or admitted.

### Trigger
- Check-in/attendance action.

### Happy Path
1. Client checks in.
2. Attendance is recorded.
3. Visit is consumed.
4. Gamification is evaluated.

### Alternative Paths
- No-show recorded.

### Failure Cases
- Attendance already marked.
- Attendance correction not permitted by policy.

### State Changes
- `Attendance: Pending -> Present`
- Alternative: `Pending -> NoShow`

### Domain Events Produced
- AttendanceMarked
- AttendanceRemoved
- VisitConsumed
- NoShowRecorded

### External Integrations Involved
- None required.

### Open Questions
- No-show penalty and late check-in policy.

---

## 7. Membership Lifecycle

### Purpose
Manage entitlement lifecycle and consumption.

### Actors
- Client
- Receptionist
- StudioAdmin

### Preconditions
- Membership offer/type exists.

### Trigger
- Membership purchase request.

### Happy Path
1. Membership is purchased.
2. Payment succeeds.
3. Membership is activated.
4. Visits are consumed over time.
5. Membership expires.

### Alternative Paths
- Membership frozen.
- Membership cancelled.

### Failure Cases
- Payment failed.
- Activation blocked by policy mismatch.

### State Changes
- `Membership: Created -> Activated -> Expired`
- Alternative: `Activated -> Frozen -> Activated` or `Activated -> Cancelled`

### Domain Events Produced
- MembershipCreated
- MembershipActivated
- MembershipFrozen
- MembershipExpired
- MembershipCancelled

### External Integrations Involved
- LiqPay

### Open Questions
- Freeze quota/rules and cancellation/refund policy coupling.

### Membership Consumption Workflow (TRC-007)

Purpose: consume one membership visit after confirmed attendance in the first vertical slice.

Actors:
- Instructor
- Receptionist
- System

Preconditions:
- Attendance is marked `Present` for a tenant-owned class session.
- Client belongs to the same tenant as attendance and class session.
- An active membership exists for the client in the same tenant scope.

Trigger:
- `ConsumeVisit` command is invoked with attendance correlation data after attendance marking.

Happy Path:
1. Attendance is validated as present and tenant-owned.
2. Active membership is resolved using `GetActiveMembershipForClient`.
3. Idempotency key (`TenantId + AttendanceId + MembershipId`) is checked.
4. One visit is consumed and membership usage is updated.
5. `VisitConsumed` event is produced once.

Alternative Paths:
- If the same idempotency key already exists, command returns success with no additional usage mutation.

Failure Cases:
- No active membership for the client.
- Membership is frozen, expired, or exhausted.
- Attendance record is missing or is not `Present`.
- Tenant mismatch between attendance, client, and membership.

State Changes:
- `MembershipUsage: RemainingVisits -> RemainingVisits - 1`
- No other membership state transition is required for successful consumption.

Domain Events Produced:
- VisitConsumed

External Integrations Involved:
- None required.

Rules:
- Attendance Correlation: a visit can only be consumed when the command references the concrete `AttendanceId` that produced the check-in outcome.
- Idempotency: repeated processing of the same `TenantId + AttendanceId + MembershipId` must not decrement visits more than once.
- Tenant Ownership: attendance, class session, client, and membership must share the same `TenantId`.

---

## 8. Payment Lifecycle

### Purpose
Process financial settlements reliably and audibly.

### Actors
- Client
- StudioAdmin
- PlatformAdmin
- Payment Provider

### Preconditions
- Payment intent created from membership/order/billing action.

### Trigger
- Checkout/payment initiation.

### Happy Path
1. Payment is created.
2. Payment enters pending state.
3. Payment succeeds.

### Alternative Paths
- Payment fails.
- Payment refunded.

### Failure Cases
- Callback signature invalid.
- Reconciliation mismatch.

### State Changes
- `Payment: Created -> Pending -> Succeeded`
- Alternative: `Pending -> Failed` or `Succeeded -> Refunded`

### Domain Events Produced
- PaymentCreated
- PaymentSucceeded
- PaymentFailed
- PaymentRefunded

### External Integrations Involved
- LiqPay

### Open Questions
- Unified refund policy across studio payments and platform billing.

### Domain Separation Note
- Studio client payments and platform subscription payments remain separate payment domains.

---

## 9. Notification Lifecycle

### Purpose
Deliver timely communications from business events.

### Actors
- System
- StudioAdmin (configuration)

### Preconditions
- Notification channel configured.
- Recipient contact policy allows delivery.

### Trigger
- Business event requiring communication.

### Happy Path
1. Business event occurs.
2. Notification is requested.
3. Notification content is prepared.
4. Notification is delivered.

### Alternative Paths
- Delivery failed and is retried/escalated.

### Failure Cases
- Channel unavailable.
- Recipient contact data invalid.

### State Changes
- `Notification: Requested -> Prepared -> Sent`
- Alternative: `Prepared -> Failed`

### Domain Events Produced
- NotificationRequested
- NotificationSent
- NotificationFailed

### External Integrations Involved
- Telegram
- Email
- Messenger

### Open Questions
- Per-channel quiet hours and retry policy defaults.

---

## 10. Commerce Lifecycle

### Purpose
Execute mini-shop order flow from cart to fulfillment.

### Actors
- Client
- Receptionist
- StudioAdmin

### Preconditions
- Product catalog available.

### Trigger
- Client adds product to cart and proceeds to checkout.

### Happy Path
1. Product added to cart.
2. Order created.
3. Payment succeeds.
4. Order marked paid.
5. Order fulfilled.

### Alternative Paths
- Order cancelled.

### Failure Cases
- Inventory unavailable.
- Payment failed.

### State Changes
- `Order: Created -> Paid -> Fulfilled`
- Alternative: `Created -> Cancelled`

### Domain Events Produced
- OrderCreated
- OrderPaid
- OrderCancelled
- OrderFulfilled

### External Integrations Involved
- LiqPay

### Open Questions
- Reservation policy for inventory at cart/order stages.

---

## 11. Gift Certificate Lifecycle

### Purpose
Manage gift certificate issuance, redemption, and expiration.

### Actors
- Client
- Receptionist
- StudioAdmin

### Preconditions
- Gift certificate offering exists.

### Trigger
- Gift certificate purchase.

### Happy Path
1. Gift certificate purchased.
2. Gift certificate issued.
3. Gift certificate redeemed.

### Alternative Paths
- Gift certificate expires before redemption.

### Failure Cases
- Double redemption attempt.
- Invalid/expired certificate code.

### State Changes
- `GiftCertificate: Purchased -> Issued -> Redeemed`
- Alternative: `Issued -> Expired`

### Domain Events Produced
- GiftCertificateIssued
- GiftCertificateRedeemed
- GiftCertificateExpired

### External Integrations Involved
- LiqPay (if paid online)

### Open Questions
- Partial redemption and remaining balance behavior.

---

## 12. Gamification Lifecycle

### Purpose
Convert participation behavior into achievements and rewards.

### Actors
- System
- Client

### Preconditions
- Gamification rules configured.

### Trigger
- Attendance or other qualifying business event.

### Happy Path
1. Attendance marked.
2. Rules evaluated.
3. Achievement unlocked.
4. Reward granted.

### Alternative Paths
- Challenge completed without immediate reward.

### Failure Cases
- Duplicate evaluation causing duplicate reward attempt.

### State Changes
- `ChallengeProgress: InProgress -> Completed`
- `ClientAchievement: Locked -> Unlocked`

### Domain Events Produced
- AchievementUnlocked
- RewardGranted
- ChallengeCompleted

### External Integrations Involved
- None required.

### Open Questions
- Reward stacking and anti-abuse limits.

---

## 13. Automation Lifecycle

### Purpose
Run orchestrated workflows from business triggers and record outcomes.

### Actors
- System
- StudioAdmin (workflow owner)

### Preconditions
- Workflow definition active.

### Trigger
- Business event occurs.

### Happy Path
1. Business event occurs.
2. Workflow triggered.
3. Automation executed.
4. Outcome recorded.

### Alternative Paths
- Manual retry or escalation workflow path.

### Failure Cases
- External service unavailable.
- Workflow step timeout.

### State Changes
- `WorkflowExecution: Triggered -> Running -> Completed`
- Alternative: `Running -> Failed`

### Domain Events Produced
- WorkflowTriggered
- WorkflowCompleted
- WorkflowFailed

### External Integrations Involved
- Hangfire
- n8n

### Open Questions
- Ownership model for cross-tenant workflow templates.
