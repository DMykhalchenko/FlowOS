# FlowOS Architecture Baseline

Trace ID: TRC-ARCH-001

## Purpose

This document defines the initial architecture baseline for FlowOS before solution initialization.

FlowOS starts as a single-studio system but must evolve safely into a multi-tenant SaaS product.

## Architecture Style

Use modular monolith as the default architecture.

Do not introduce microservices unless explicitly approved.

## Target Repository Layout

```text
src/
  BuildingBlocks/
  Modules/
    Attendance/
    Booking/
    ContentHub/
    CRM/
    Gamification/
    Integrations/
    LearningPaths/
    Memberships/
    Notifications/
    Payments/
    Platform/
    Practitioner/
    Relationships/
    Scheduling/
    Shop/
    Telegram/
  Infrastructure/
  Web/

tests/
docs/
deploy/
```

## Module Ownership

Each module owns:

- domain model
- application use cases
- persistence implementation
- module contracts (integration events, public DTO contracts)
- module web endpoints/UI surface

Do not place business rules in controllers, pages, or UI components.

## Cross-Module Communication

Default integration mechanism is events.

Example event chain:

```text
AttendanceMarked
  -> GamificationHandler
  -> AchievementUnlocked
  -> RewardGranted
  -> NotificationRequested
```

Avoid direct service-to-service coupling across unrelated modules.

## Multi-Tenancy Model

Initial tenancy model:

```text
Shared PostgreSQL database + TenantId isolation
```

Rules:

- every tenant-owned aggregate includes `TenantId`
- tenant-owned queries are tenant-scoped by default
- cross-tenant access is denied by default

## Security Boundaries

Identity and authorization:

- ASP.NET Core Identity
- OpenIddict

Authentication capabilities:

- local registration and login (email/phone + password)
- external registration and login via social providers
- account linking between local and social identities where applicable

Identity and authorization are two orthogonal dimensions (see `authorization-model.md`,
TRC-AUTHZ-001, for the full model):

- **Facet identity** (Student/Teacher/Host) is trust-bearing and self-activated, not an
  authorization grant. A person may hold multiple facets at once (e.g. a teacher who also
  runs a studio holds both the Teacher and Host facets).
- **Platform authorization roles** (PlatformOwner/PlatformAdmin/BillingAdmin/SupportAdmin)
  grant cross-tenant or platform-scoped operational rights and carry no trust.
- There are no tenant-scoped authorization roles. The legacy "Studio roles" (StudioOwner,
  StudioAdmin, Instructor, Receptionist, Client) are dissolved — see `authorization-model.md`.

## Background Processing and Automation

Use:

- Hangfire for reliable internal jobs
- n8n for external orchestration and integration workflows

Core transactional logic remains in FlowOS modules.

## User Reminders and Engagement

FlowOS must include a reminders and user-interaction system from early stages.

Required capabilities:

- class reminders
- booking/membership/payment status reminders
- post-visit engagement messages
- event-driven notification triggers from core modules

Supported delivery channels may include website, email, and social/messaging integrations.

## Internal Credit Unit

FlowOS should support an internal value unit (credits/points) for classes, rewards, and shop interactions.

Rules:

- internal credits are separate from real-money payment domains
- credit balance and transactions must be auditable
- credits are tenant-scoped and cannot cross tenant boundaries

## API and Mobile Readiness

Design API-first from day one:

- REST/JSON APIs
- OpenAPI contracts
- token + refresh token support

This keeps PWA and native app options open later.
