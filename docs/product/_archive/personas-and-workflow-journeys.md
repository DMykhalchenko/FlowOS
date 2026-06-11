<!-- STATUS: ARCHIVED — studio-centric persona model (StudioOwner/StudioAdmin/Receptionist/Instructor/Client org-actor model). Superseded by personas-human-first.md (TRC-PERSONAS-HF-001) — human-first facet model (Practitioner/Studio/Student as facets of one person). Do not use for new design or implementation work. -->

# User Personas and Workflow Journeys

Trace IDs: TRC-UX-JOURNEYS-001
Status: SUPERSEDED by personas-human-first.md (TRC-PERSONAS-HF-001).
Related: #326

## Purpose

Define the primary FlowOS users and the cross-channel journeys that should guide future UX, information architecture, page, and component decisions.

FlowOS must be designed around studio outcomes and repeated daily work, not around database tables or module names.

## Product Surface Model

| Surface | Primary users | Purpose |
|---|---|---|
| Public website | Prospect, Client | Discover the studio, understand offers, book or contact. |
| Client area | Client | Manage bookings, memberships, payments, rewards, orders, and notifications. |
| Admin area | StudioOwner, StudioAdmin, Receptionist, Instructor | Operate the studio: clients, schedule, attendance, memberships, payments, analytics, settings. |
| Telegram Bot / Mini App | Client, Receptionist, Instructor | Lightweight reminders, booking links, membership/payment status, support, and selected quick actions. |
| Platform admin | PlatformOwner, PlatformAdmin, SupportAdmin, BillingAdmin | Manage SaaS tenants, support, platform billing, and operational health. |

Telegram is a channel adapter, not the primary UX. Web UI remains the canonical product experience for full workflows.

## Core Personas

### StudioOwner

Owns business outcomes, revenue, brand, and operating policy.

Goals:
- Launch the studio presence quickly.
- Understand sales, attendance, retention, and payment health.
- Keep staff workflows consistent.
- Configure branding, memberships, schedules, and integrations without technical support.

Primary surfaces:
- Admin dashboard
- Analytics
- Settings
- Public website preview
- Billing and platform account pages

Expected outcomes:
- Knows whether the studio is healthy today.
- Can identify what needs attention before revenue or client experience suffers.
- Can delegate daily work without losing governance over policy.

### StudioAdmin

Runs daily operations and maintains system configuration.

Goals:
- Keep schedules, classes, instructors, memberships, and products accurate.
- Resolve operational exceptions before they affect clients.
- Monitor payment, booking, notification, and integration status.
- Maintain tenant-managed content such as gallery, landing content, and offer descriptions.

Primary surfaces:
- Admin dashboard
- Schedule
- Classes
- Instructors
- Memberships
- Products
- Orders
- Payments
- Settings
- Media gallery management

Expected outcomes:
- Can move from overview to action with minimal navigation.
- Can see tenant-scoped data only for the current studio.
- Can complete configuration and exception handling without hidden technical steps.

### Receptionist

Handles front desk tasks and client-facing operational work.

Goals:
- Register leads and clients quickly.
- Book, cancel, reschedule, and check membership eligibility.
- Help clients complete payments.
- Resolve routine issues during busy studio periods.

Primary surfaces:
- CRM
- Schedule
- Bookings
- Attendance
- Memberships
- Payments
- Notifications

Expected outcomes:
- Can complete high-frequency workflows in a few clear steps.
- Can recover from common mistakes such as duplicate clients, invalid membership, or failed payment.
- Has clear next actions instead of raw validation errors.

### Instructor

Prepares for and runs class sessions.

Goals:
- See today's sessions and expected participants.
- Mark attendance and no-shows quickly.
- Understand relevant client notes without exposing unnecessary private data.
- Trigger downstream visit consumption and engagement events through normal attendance flow.

Primary surfaces:
- Instructor schedule
- Attendance
- Class session detail
- Telegram quick reminders or links where enabled

Expected outcomes:
- Can complete attendance work on a mobile device.
- Does not need admin-level navigation for class execution.
- Can distinguish present, no-show, late, and correction states.

### Client

Books classes, manages membership/payment status, and stays engaged with the studio.

Goals:
- Discover classes, instructors, pricing, and studio location.
- Book, cancel, or reschedule classes.
- Buy or renew memberships.
- Pay securely and understand payment status.
- Receive helpful reminders and engagement feedback.

Primary surfaces:
- Public website
- Booking flow
- Client area
- Payment result
- Telegram Bot / Mini App where enabled

Expected outcomes:
- Can complete booking and payment from mobile.
- Understands current membership eligibility before booking.
- Receives reminders and recovery prompts that are useful, not noisy.

### PlatformAdmin

Supports SaaS operations across tenants.

Goals:
- Provision and support tenants.
- Monitor tenant health, onboarding status, billing state, and operational issues.
- Assist support cases without crossing tenant boundaries.

Primary surfaces:
- Platform admin
- Tenant support view
- Billing/admin operations
- Observability and audit views

Expected outcomes:
- Can inspect platform state without mutating tenant business data accidentally.
- Can diagnose tenant setup issues with traceable, auditable actions.
- Keeps platform billing separate from studio client payments.

## Onboarding Journeys

### Studio Setup Journey

Primary persona: StudioOwner

Supporting personas: StudioAdmin, PlatformAdmin

Happy path:
1. Studio registration is accepted.
2. Tenant is created in setup state.
3. StudioOwner signs in.
4. Branding baseline is configured.
5. Business profile, location, contacts, and legal details are completed.
6. Membership offers are configured.
7. Class types, instructors, and schedule baseline are created.
8. Payment provider setup is completed or explicitly deferred.
9. Public website preview is reviewed.
10. Tenant is activated.

Web UI path:
- Platform onboarding
- Admin settings
- Branding setup
- Memberships
- Classes and schedule
- Payment settings
- Public website preview

Telegram path:
- Optional activation notification or setup reminder only.
- Telegram must not replace setup workflows.

Recovery paths:
- Missing required business data keeps the tenant in setup state.
- Payment provider setup failure shows a clear remediation step and allows limited non-payment operations where policy permits.
- Branding can be postponed when minimum tenant identity is available.

Expected outcome:
- Studio can operate a minimal public booking and admin workflow without support intervention.

### Client First Booking Journey

Primary persona: Client

Supporting personas: Receptionist

Happy path:
1. Client discovers the studio on the public website or through a shared link.
2. Client views class information, schedule, instructor, and pricing context.
3. Client selects a class.
4. Client signs in, registers, or continues through an allowed guest path.
5. FlowOS checks membership eligibility or prompts purchase.
6. Booking is confirmed.
7. Reminder is sent.
8. Client attends and attendance is marked.
9. Visit is consumed and engagement outcome is evaluated.

Web UI path:
- Landing or class page
- Schedule
- Booking
- Auth/account step
- Membership or payment step
- Booking confirmation
- Client area booking detail

Telegram path:
- Receive reminder.
- Open booking link or Mini App detail.
- Confirm/cancel where enabled.
- Request support through a safe handoff path.

Recovery paths:
- Class full: offer waitlist or alternatives.
- Invalid membership: show renewal or purchase action.
- Payment failed: preserve booking intent where policy permits and show retry.
- Tenant suspended or inactive: block action with support-safe messaging.

Expected outcome:
- Client knows what happened, what is booked, and what action is required next.

### Staff Invitation Journey

Primary persona: StudioOwner

Supporting personas: StudioAdmin, Instructor, Receptionist

Happy path:
1. StudioOwner or StudioAdmin invites staff member.
2. Role is selected from bounded studio roles.
3. Staff member accepts invitation.
4. User lands on role-appropriate start page.
5. Permissions and navigation match assigned role.

Web UI path:
- Admin settings
- Users/team
- Invite staff
- Role assignment
- First sign-in

Telegram path:
- Optional notification link only after web identity is established.

Recovery paths:
- Expired invitation can be resent.
- Wrong role can be corrected by authorized admin.
- Duplicate account is resolved through account-linking flow.

Expected outcome:
- Staff member starts with the right permissions and no cross-tenant access.

## Daily Operational Workflows

### Morning Operations Review

Primary persona: StudioAdmin

Happy path:
1. Open dashboard.
2. Review today's classes, booking load, instructor coverage, payment exceptions, and urgent notifications.
3. Resolve schedule gaps or capacity issues.
4. Confirm any pending payment or membership tasks.

Web UI path:
- Dashboard
- Schedule
- Payments
- Memberships
- Notifications

Telegram path:
- Optional daily digest for urgent items only.

Expected outcome:
- StudioAdmin knows the operational risks for today before classes start.

### Front Desk Booking Support

Primary persona: Receptionist

Happy path:
1. Search for client or create a client from a lead.
2. Open schedule and select class.
3. Check membership eligibility.
4. Confirm booking or guide payment.
5. Send confirmation/reminder through configured channels.

Web UI path:
- CRM
- Client profile
- Schedule
- Booking
- Memberships
- Payments

Telegram path:
- Send booking/payment link where enabled.
- Client receives confirmation/reminder.

Recovery paths:
- Duplicate client: show merge/escalation path.
- No active membership: show purchase/renew action.
- Payment pending: show status and retry action.
- Booking conflict: show alternative classes.

Expected outcome:
- Receptionist can resolve a client request while the client is present.

### Class Attendance

Primary persona: Instructor

Supporting persona: Receptionist

Happy path:
1. Open today's class session.
2. Review expected participants.
3. Mark present/no-show.
4. Submit attendance.
5. FlowOS consumes membership visits and evaluates engagement outcomes.

Web UI path:
- Instructor schedule
- Class session
- Attendance list

Telegram path:
- Optional quick link to class session.
- Optional reminder before class.

Recovery paths:
- Late check-in follows tenant policy.
- Attendance correction requires permission and audit trail.
- Missing active membership is flagged for Receptionist/Admin follow-up.

Expected outcome:
- Attendance is accurate, auditable, and usable by membership and gamification flows.

### End-of-Day Review

Primary persona: StudioOwner

Supporting persona: StudioAdmin

Happy path:
1. Review attendance, bookings, no-shows, payments, and new leads.
2. Identify unresolved exceptions.
3. Review high-level revenue and engagement indicators.
4. Assign follow-up actions where needed.

Web UI path:
- Dashboard
- Analytics
- Attendance
- Payments
- CRM

Telegram path:
- Optional summary notification for critical unresolved items.

Expected outcome:
- StudioOwner has a concise business picture without manually reconciling modules.

## Cross-Channel Workflows

### Reminder and Actionable Notification

Primary persona: Client

Happy path:
1. Business event requires notification.
2. Notification is prepared with tenant branding and locale.
3. Preferred channel is selected.
4. Client receives reminder.
5. Client opens a link to complete the action in Web UI or Mini App.

Rules:
- Telegram reminders must include tenant context and must not expose secrets or raw internal identifiers.
- Notification tone must be clear, helpful, and non-spammy.
- Web UI remains the full recovery path when the action is complex.

Expected outcome:
- Client can act from the reminder without losing context.

### Telegram Lightweight Booking Support

Primary persona: Client

Happy path:
1. Client opens Telegram reminder or starts bot interaction.
2. Tenant and Telegram identity binding are resolved.
3. Client sees upcoming booking or a booking link.
4. Client confirms, cancels, or opens full web flow where required.

Rules:
- Telegram handlers call application-layer commands/queries only.
- Tenant identity must be resolved before tenant-scoped data is shown.
- Payment callbacks are handled by backend payment integration, not Telegram.

Expected outcome:
- Telegram reduces friction for simple actions without becoming a parallel product.

### Public Website to CRM Lead

Primary persona: Prospect

Supporting persona: Receptionist

Happy path:
1. Prospect submits contact, trial, or booking interest form.
2. Lead is captured with source attribution.
3. Receptionist qualifies lead.
4. Lead converts to client when appropriate.

Web UI path:
- Landing
- Classes/prices/contact
- Lead or booking form
- CRM lead detail

Recovery paths:
- Duplicate lead is detected.
- Missing consent blocks marketing follow-up.
- Invalid contact data shows clear correction.

Expected outcome:
- Public interest becomes trackable CRM work without losing consent or source context.

## Exception and Recovery Workflows

| Scenario | Primary persona | Recovery requirement |
|---|---|---|
| Class full | Client, Receptionist | Offer waitlist or alternative classes; do not dead-end the booking flow. |
| Payment failed | Client, Receptionist | Preserve intent where policy permits; show retry and support options. |
| Membership invalid | Client, Receptionist | Explain reason and offer renewal, purchase, or staff-assisted path. |
| Duplicate client/lead | Receptionist, StudioAdmin | Surface possible match and provide controlled merge/escalation path. |
| Attendance correction | Instructor, StudioAdmin | Require permission, reason, and audit trail. |
| Tenant suspended | Client, Staff | Block tenant-scoped operations and show support-safe messaging. |
| Telegram identity not linked | Client | Provide account-linking path; do not expose tenant data. |
| Integration unavailable | StudioAdmin | Show degraded state, retry status, and last successful sync/action. |

## Future Page and Component Implications

The following future IA/design work should derive from these journeys:

- Role-specific dashboards for StudioOwner, StudioAdmin, Receptionist, Instructor, and PlatformAdmin.
- Mobile-first class session and attendance screens.
- Booking flow that supports eligibility, payment, waitlist, and cancellation recovery.
- Client area cards for upcoming booking, membership status, payment status, rewards, and notifications.
- Admin exception queues for payments, duplicates, attendance corrections, and integrations.
- Tenant-branded notification templates and action links.
- Public website lead capture connected to CRM source attribution.

## Readiness Notes for Follow-Up Work

- #325 Information architecture should map navigation by persona and workflow frequency.
- #324 Design system should prioritize repeated operational controls before decorative layouts.
- #320 Web UI documentation should include journey-derived page requirements.
- #322 Telegram UX should cover only lightweight channel journeys and explicit web handoffs.
- #323 Cross-channel/auth experience should use these personas for tenant and identity boundary decisions.
