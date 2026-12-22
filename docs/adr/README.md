# Architecture Decision Records (ADR)

## Purpose

This folder captures significant architecture decisions for FlowOS in a durable, reviewable format.
ADRs explain why a decision was made, what alternatives were considered, and when the decision should be revisited.

## Numbering Convention

- Use zero-padded, sequential numbers: `0001`, `0002`, `0003`, ...
- File name format: `NNNN-short-kebab-case-title.md`
- Example: `0001-adopt-modular-monolith.md`
- Never renumber published ADRs.

## Status Values

- `Proposed`: Decision is drafted and awaiting acceptance.
- `Accepted`: Decision is approved and is the active baseline.
- `Superseded`: Decision is replaced by a newer ADR.
- `Deprecated`: Decision is no longer recommended and should not be used for new work.

## Required Sections

Each ADR must include:

1. Context
2. Decision
3. Considered Options
4. Consequences
5. Rollback / Revisit Criteria
6. Related Documents

## Index

| ADR | Title | Status |
|-----|-------|--------|
| [0001](0001-adopt-modular-monolith.md) | Adopt Modular Monolith | Accepted |
| [0002](0002-use-shared-postgresql-with-tenantid-isolation.md) | Use Shared PostgreSQL with TenantId Isolation | Accepted |
| [0003](0003-use-wolverine-for-application-messaging.md) | Use Wolverine for Application Messaging | Superseded by [0015](0015-domain-events-as-the-feed-backbone.md) |
| [0004](0004-define-module-boundary-and-contract-model.md) | Define Module Boundary and Contract Model | Accepted |
| [0005](0005-telegram-channel-adapter-architecture.md) | Telegram Channel Adapter Architecture | Accepted |
| [0006](0006-scenario-and-blueprint-visualization-strategy.md) | Scenario and Blueprint Visualization Strategy | Accepted (Structurizr-DSL clause superseded by [0018](0018-derived-mermaid-diagrams-supersede-structurizr-dsl.md)) |
| [0008](0008-cloud-hosting-and-cloudflare-edge.md) | Cloud Hosting and Cloudflare Edge | Accepted |
| [0007](0007-test-data-and-environment-strategy.md) | Test Data and Environment Strategy | Accepted |
| [0009](0009-hosting-region-and-ua-bank-integration.md) | Hosting Region & Ukrainian Bank Integration (Privat / Mono) | Proposed |
| [0010](0010-relationships-platform-context.md) | Relationships Platform Context (Teacher↔Student Graph) | Accepted |
| [0011](0011-media-storage-and-serving.md) | Media Storage and Serving | Accepted |
| [0012](0012-act-and-presence-proof.md) | Act & Proof-of-Participation | Accepted |
| [0013](0013-contenthub-v2-platform-scope.md) | ContentHub v2 — Dual-Scope Content Architecture | Accepted |
| [0014](0014-web-client-scope-isolation-for-circuit-scoped-dbcontext.md) | Web-Client Scope Isolation for the Circuit-Scoped DbContext Hazard | Accepted |
| [0015](0015-domain-events-as-the-feed-backbone.md) | Domain Events Are the Feed's Backbone — Transactional Outbox | Accepted |
| [0016](0016-what-can-be-followed.md) | What Can Be Followed — the Studio-Follow Leg | Accepted |
| [0017](0017-order-and-settlement-ledger-in-payments.md) | An Order Carries a Ledger of Settlements | Accepted |
| [0018](0018-derived-mermaid-diagrams-supersede-structurizr-dsl.md) | Derived Mermaid Diagrams Supersede the Structurizr-DSL Clause of ADR-0006 | Accepted |
| [0019](0019-payment-connection-belongs-to-a-subject-not-a-tenant.md) | A Payment Provider Connection Belongs to a Subject, Not to a Tenant | Accepted |
| [0020](0020-platform-billing-selects-its-acquirer-by-configuration.md) | Platform Billing Selects Its Acquirer by Configuration | Accepted |
| [0021](0021-third-party-apps-via-public-api-and-webhooks.md) | Third-Party Apps Run Outside the Process — Public API + Webhooks (Model A) | Accepted |
| [0022](0022-operator-audit-trail-and-the-audited-cross-tenant-read-path.md) | Operator Audit Trail and the Audited Cross-Tenant Read Path | Accepted |
| [0023](0023-release-flags-on-configuration-not-microsoft-featuremanagement.md) | Release Flags Built on `IConfiguration` and a Typed Registry, Not `Microsoft.FeatureManagement` | Accepted |
| [0024](0024-embeddable-booking-widget-is-a-framed-flowos-page.md) | The Embeddable Booking Widget Is a Framed FlowOS Page Behind a Thin Loader | Accepted |
| [0025](0025-conversations-module-and-ownership.md) | Conversations Is a New Module; a Conversation Is Owned by Its Participants, Not by a Tenant | Accepted |
| [0026](0026-live-signals-and-listen-notify-backplane.md) | Live Signals Are Data-Free and Carried by an In-Process Broker with a PostgreSQL LISTEN/NOTIFY Backplane | Accepted |
| [0027](0027-one-reference-catalogue-of-system-entries.md) | One Reference Catalogue of System Entries — Disciplines and Space Amenities Read Through the Same Contract | Proposed |
| [0028](0028-public-api-and-install-consent-protocol.md) | Public API and Install/Consent Protocol — Opaque Hashed Tokens, Authorization Code + PKCE, Derived Per-Pair Webhook Secrets, Per-(Tenant,App) Rate Limits | Accepted |
| [0029](0029-one-concurrency-mechanism-per-kind-of-invariant.md) | One Concurrency Mechanism per Kind of Invariant — Constraint, Advisory Lock, Row Version; No Pessimistic Row Lock | Proposed |
| [0030](0030-wallet-passes-for-bookings.md) | Wallet Passes for Bookings — Google Wallet First, Then Apple; One Platform Issuer per Platform; the Pass Is Best-Effort, the Reminder Stays the Notification | Proposed |
| [0031](0031-offline-snapshot-of-own-data-in-indexeddb.md) | An Offline Snapshot of the Person's Own Schedule — a Narrow Read Model in IndexedDB, Off by Default, Keyed by Actor, Short-Lived | Accepted |
| [0032](0032-first-party-sign-in-and-transport-for-the-native-shell.md) | First-Party Sign-In and Transport for the Native Shell — a Public Client with Authorization Code + PKCE, Opaque Rotating Tokens Held by a Device Session Owned by the Person, Revoked by the Security Stamp That Already Ends a Web Session | Proposed |
| [0033](0033-ui-host-boundary-razor-class-library-and-web-contracts.md) | The UI/Host Boundary — the UI Moves to a Razor Class Library, the Clients Become Interfaces in `FlowOS.Web.Contracts`, and Contracts May Reference Module Domain/Application but Never Infrastructure | Proposed |
| [0034](0034-partner-request-bot-in-its-own-private-repository.md) | The Partner Request Bot Lives in Its Own Private Repository — a Request Is a Row in the Ops Daemon's Store, Reaches the Board Only Through a Person's Triage, and the Partner Works Through Buttons | Proposed |
