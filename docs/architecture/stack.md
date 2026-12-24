# FlowOS Technology Stack

Trace ID: TRC-STACK-001


# Purpose

This document defines the preferred technology stack for FlowOS.

FlowOS is a modular .NET-based platform for yoga studios, wellness studios, and similar service businesses.

The stack should support:

* custom website UI
* CRM
* booking
* memberships
* payments
* automation
* gamification
* mini shop
* analytics
* SaaS readiness
* future PWA/native mobile expansion (the Blazor Hybrid shell of the net11 milestone is approved, DEC-438; anything beyond it is not)

---

# Core Platform

## Runtime

Use:

```text
.NET 11
```

Reason:

* current release; standard-term support, ending 2028-11-14, the same day as .NET 10 LTS (DEC-440)
* modern ASP.NET Core stack
* suitable for long-lived SaaS/product development

## Web Framework

Use:

```text
ASP.NET Core
Blazor Web App
```

Reason:

* strong .NET integration
* shared domain/application contracts
* efficient internal/admin UI development
* good fit for custom branded website + admin platform

## UI Component Library

Use:

```text
Radzen Blazor
```

For:

* admin area — data grids, forms, date pickers, dropdowns, tabs, charts
* client area — forms and interactive controls

Do not use Radzen for:

* public website or landing pages (custom branded components only)
* any surface requiring unique brand motion or shape beyond token overrides

See `docs/ui/design-policy.md` for token override rules and wrapper component conventions.

---

# Database

Use:

```text
PostgreSQL
EF Core
Npgsql
```

Reason:

* reliable relational database
* strong JSONB support
* full-text search support
* good SaaS/multi-tenant fit
* excellent .NET support through Npgsql

Guidelines:

* use EF Core migrations
* use PostgreSQL-native features where useful
* prefer PostgreSQL full-text search before adding external search engines
* every tenant-owned entity must include `TenantId`
* for canonical persistence governance (module-owned persistence, `DbContext` per module, schema per module, module-local migrations, tenant-scoped queries, tenant context in jobs/events, audit fields, optimistic concurrency), see `docs/architecture/persistence-strategy.md`

---

# Architecture Style

Use:

```text
Modular Monolith
```

Do not start with microservices.

Reason:

* simpler deployment
* easier debugging
* lower operational cost
* better fit for early product stage
* still allows modular boundaries

Preferred structure:

```text
src/
  BuildingBlocks/
  Modules/          # the current 16 modules — see docs/architecture/solution-structure.md
  Infrastructure/
  Web/
```

The authoritative module roster and per-module boundaries live in `docs/architecture/solution-structure.md` and `docs/architecture/module-boundaries.md`; stack.md does not duplicate the list, to avoid drift.

---

# Messaging and Application Workflows

## Preferred

Use:

```text
the in-house transactional outbox (DomainEventOutboxInterceptor / OutboxDrainWorker)
```

For:

* event-driven workflows between modules
* durable, at-least-once delivery of domain events

Reason:

* an event exists iff its aggregate's commit did — the interceptor drains events inside the same
  `SaveChanges` transaction, so there are no lost or phantom events and no second store to keep
  consistent with the database
* no library, no transport, no broker to run or upgrade

**Request handling is NOT messaging here, and that is the part a mediator library would have taken
over.** Application command handlers execute use cases directly (pragmatic CQRS), with no
mediator-style dispatch anywhere in `src/`.

> This section named **Wolverine** until #4747, for mediator-style request handling, messaging and
> durable processing — all three. It was never adopted: `src/` has **zero** Wolverine references, and
> [ADR-0003](../adr/0003-use-wolverine-for-application-messaging.md) is superseded by
> [ADR-0015](../adr/0015-domain-events-as-the-feed-backbone.md). The full mechanism, and the census
> command for "who actually consumes this event?", are in
> [`domain-event-outbox.md`](domain-event-outbox.md). #4710 corrected the same claim in
> [`eventing.md`](eventing.md); this file was one of four it did not reach.

## Supporting

Use:

```text
Hangfire
```

For:

* recurring jobs
* delayed jobs
* background job dashboard
* reliable scheduled work

Examples:

* class reminders
* membership expiration
* payment reconciliation
* waitlist promotion
* retention messages

---

# Authentication and Authorization

Use:

```text
ASP.NET Core Identity
OpenIddict
```

Reason:

* native ASP.NET Core compatibility
* OAuth2/OpenID Connect support
* suitable for future API/mobile clients
* supports SaaS-ready identity model

Authentication baseline:

* support user registration and login with local credentials
* support user registration and login via social providers
* keep social auth provider configuration externalized (settings/options), not hardcoded

Role separation — two orthogonal dimensions, see `authorization-model.md` (TRC-AUTHZ-001):

Platform authorization roles (infra rights, no trust):

```text
PlatformOwner
PlatformAdmin
BillingAdmin
SupportAdmin
```

Facet identity (trust-bearing, self-activated, not an authorization grant — a person may
hold several at once):

```text
Student
Teacher (Practitioner)
Host
```

There are no tenant-scoped authorization roles. The legacy "Studio roles" (StudioOwner,
StudioAdmin, Instructor, Receptionist, Client) are dissolved.

---

# Validation

FluentValidation was evaluated and declined (data-handling utility libs discovery, epic #873,
rule #6 — minimum abstractions). Not referenced anywhere in `src/`.

Validation is domain-enforced: aggregates and value objects guard their own invariants
(constructor/method guard clauses raising `InvalidOperationException` with a dot-namespaced
message key, per AGENTS.md); the application layer does not bypass domain logic to
re-validate. No separate validation library.

---

# Mapping

Preferred:

```text
Manual mapping
Mapster where useful
```

Guideline:

* use manual mapping for important domain/application boundaries
* use Mapster for repetitive DTO mapping when it improves clarity
* do not hide complex business transformations inside mapping profiles

---

# API Documentation

Use:

```text
OpenAPI
Scalar
```

Reason:

* OpenAPI keeps backend mobile/API-ready
* Scalar can provide a modern API documentation UI
* useful for future external integrations and mobile clients

---

# Search Discoverability (SEO/GEO)

Baseline requirements:

* support technical SEO fundamentals (metadata, sitemap, canonical URLs, robots policy)
* support structured data for key public entities
* support local discoverability (location-aware content and profile consistency)
* keep content suitable for modern AI-driven discovery surfaces (GEO readiness)

---

# Observability

Use:

```text
.NET Aspire
OpenTelemetry
Grafana
Loki
Prometheus
```

Reason:

* Aspire improves local developer experience and service composition
* OpenTelemetry provides standard traces, metrics, and logs
* Grafana/Loki/Prometheus provide self-hosted observability

Use observability for:

* request tracing
* background jobs
* payment callbacks
* booking flows
* notification delivery
* integration failures

Health checks baseline:

* implement `liveness`, `readiness`, and dependency/deep checks
* verify critical dependencies (database, messaging, and enabled integrations)
* keep detailed dependency diagnostics on internal endpoints only

---

# Logging

Use:

```text
Serilog
```

Guidelines:

* structured logs only
* include tenant context where applicable
* include correlation/request IDs
* never log secrets, raw payment credentials, or sensitive tokens

---

# Deployment and Containers

Preferred:

```text
Podman
Podman Compose
```

Compatible:

```text
Docker
Docker Compose
```

Reason:

* daemonless
* rootless support
* OCI-compatible
* strong Linux/systemd integration
* suitable for self-hosted infrastructure

Guidelines:

* avoid Docker-only assumptions
* produce OCI-compatible images
* support Linux-first deployment
* consider systemd/Quadlet later for production hosting

---

# Edge and Security Layer

Use:

```text
Cloudflare
```

For:

* DNS
* SSL/TLS
* CDN
* WAF
* DDoS protection
* rate limiting
* bot protection
* analytics

Optional later:

```text
Cloudflare Tunnel
Cloudflare Turnstile
Cloudflare R2
Cloudflare Workers
```

Guideline:

* design deployment so public exposure can be minimized
* protect admin, auth, booking, webhook, and payment endpoints

---

# Automation

Use:

```text
n8n
```

For external/low-code workflows:

* marketing automation
* social workflows
* lead routing
* admin alerts
* AI automations
* integration glue

Guideline:

* do not put core transactional domain logic only in n8n
* use n8n as orchestration/integration layer, not as source of truth

---

# Payments

Primary provider:

```text
LiqPay
```

Reason:

* Ukrainian market fit
* PrivatBank ecosystem
* supports card/payment flows relevant to local users

Payment domains must stay separate:

```text
Client -> Studio payments
Studio -> Platform billing
```

Initial payment scope:

* checkout
* callback/webhook validation
* reconciliation
* payment status tracking
* refunds later

---

# Social and Messaging Integrations

Supported channels:

```text
Website
Instagram
Facebook
Messenger
Telegram
Google Business Profile
```

Important:

* Telegram is not the primary UX architecture
* the main UX is custom website UI + social-platform-native engagement

Telegram use cases:

* reminders
* support
* booking links
* payment links
* client identity binding

Meta use cases:

* pixel
* lead forms
* campaign attribution
* conversion tracking

Google use cases:

* Analytics
* Tag Manager
* Calendar sync
* Business Profile
* OAuth optional

---

# Feature Flags

Use:

```text
Microsoft.FeatureManagement
```

For:

* gamification
* shop
* AI assistant
* Google integration
* Meta integration
* advanced analytics
* beta tenant features

Reason:

* SaaS plans
* gradual rollout
* safer experimentation
* per-tenant feature control

---

# Audit

Audit should be a first-class technical concern.

Track:

* who
* what
* when
* before
* after
* tenant context

Important audited actions:

* booking changes
* membership changes
* payment state changes
* role changes
* integration settings changes
* tenant settings changes

---

# Media Storage

Use an abstraction:

```text
IMediaStorage
```

Initial implementation:

```text
LocalStorage
```

Future implementations:

```text
S3-compatible storage
Cloudflare R2
```

Use for:

* product images
* tenant logos
* instructor photos
* content images
* gallery photos/videos
* generated PDFs

---

# PDF / Documents

Use:

```text
QuestPDF
```

For:

* invoices
* gift certificates
* reports
* membership confirmations
* printable documents

---

# Search

Initial:

```text
PostgreSQL Full Text Search
```

Avoid initially:

```text
Elasticsearch
OpenSearch
Meilisearch
```

Reason:

* PostgreSQL is enough for early CRM/search needs
* fewer moving parts
* simpler deployment

---

# Mobile Readiness

Design API-first.

Support future:

```text
Responsive Web
PWA
Native App
```

Native candidates:

```text
.NET MAUI
Flutter
```

Backend requirements:

* REST/JSON APIs
* OpenAPI documentation
* token authentication
* refresh tokens
* deep links
* push notification abstraction later

---

# Not Approved By Default

Do not introduce without explicit approval:

* ABP
* Kubernetes
* microservices
* database-per-tenant
* Docker-only deployment
* Elasticsearch/OpenSearch
* full marketplace architecture
* native mobile app (the one exception is the Blazor Hybrid shell of the net11 milestone, DEC-438; another native codebase stays forbidden)
* heavy enterprise framework

---

# Current Stack Summary

```text
.NET 11
ASP.NET Core
Blazor Web App
Radzen Blazor
PostgreSQL
EF Core
Npgsql
Hangfire
OpenIddict
ASP.NET Core Identity
Mapster
OpenAPI
Scalar
.NET Aspire
OpenTelemetry
Serilog
Grafana
Loki
Prometheus
Microsoft.FeatureManagement
QuestPDF
Podman
Cloudflare
n8n
LiqPay
```
