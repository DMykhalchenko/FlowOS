# AI Capability Strategy

Trace IDs: TRC-AI-001
Related: #344

## Purpose

Define the strategy for **product** AI capabilities in FlowOS — assistant, recommendations, scheduling assistance, and operational automation for studios and their clients. This is distinct from AI-assisted *engineering* (`docs/ai/*`). It establishes principles, experience, permissions, human-in-the-loop, auditability, and data boundaries before any AI feature is built.

## Principles

- **Opt-in & entitlement-gated:** AI features are off by default, enabled per tenant (`docs/ui/blueprints/settings-ux.md`) and gated by plan (`docs/ui/blueprints/packaging-pricing-entitlement-ux.md`).
- **Privacy-first data boundary:** tenant data is processed under the tenant's privacy obligations; it is never used to train shared/global models, never crosses tenant boundaries, and is minimized + scrubbed of unnecessary PII before leaving the trust boundary (`privacy-and-compliance.md`). Provider data-handling terms (no-retention/no-training) are required.
- **Human-in-the-loop:** AI proposes; humans decide. Consequential actions (money, bookings, messages to clients, data changes) are never executed autonomously — they require explicit user confirmation.
- **Auditable & explainable:** every AI suggestion and any action taken from it is logged (input scope, output, who accepted); outputs are presented as assistance, attributed as AI-generated.
- **Provider-agnostic:** the AI provider is configuration behind a contract (per `extensibility.md` provider model); no provider lock-in in domain code.

## AI Assistant Experience

- An in-app assistant answers questions and helps with tasks **scoped to what the requesting user is authorized to see** (role + tenant); it never surfaces data the user couldn't otherwise access.
- The assistant can draft and explain, but routes any state change back through the normal confirmed flow — it does not bypass authorization or validation.

## Recommendations

- Advisory only: retention nudges, fill-the-schedule suggestions, at-risk-client flags — surfaced as dismissible suggestions, never auto-applied; each can be acted on through the normal UI.

## Scheduling Assistance

- Suggests slots/optimizations (e.g. fill gaps, reduce conflicts); the practitioner reviews and confirms. Availability/booking invariants remain server-authoritative (`scheduling-booking-blueprint.md`).

## Operational Automation

- Drafts (messages, summaries, content) and routine batch suggestions are generated for human review; sending/publishing is a confirmed action subject to consent and notification rules (`notifications-ux.md`, `privacy-consent-legal-ux.md`).

## AI Permissions & Visibility

- AI operates with the requesting principal's permissions, never elevated; tenant isolation applies to all AI reads/writes.
- Which AI features exist and who can use them is role-gated (StudioOwner/Admin enable; usage per role) and visible in settings.

## Human-in-the-Loop Requirements

- A defined set of consequential actions always requires explicit human confirmation and is never auto-executed by AI: payments/refunds, creating/cancelling bookings, outbound client communications, deletions, role/permission changes.

## Auditability

- AI interactions (prompt scope, generated output, accepted/rejected, resulting action) are recorded in the audit trail (governance model) for support, compliance, and trust.

## Privacy & Data Boundary

- Processing personal data via AI requires the appropriate consent (`privacy-consent-legal-ux.md`); marketing/automation uses respect opt-out.
- Data sent to a provider is the minimum necessary; no secrets, tokens, or cross-tenant data; provider must offer no-retention/no-training terms; tenants can disable AI entirely.

## Follow-Up Implementation Tasks

- Define the AI provider contract (provider-agnostic) and the no-retention/no-training requirement.
- Build the permission-scoped assistant that routes state changes through confirmed flows.
- Build advisory recommendations + scheduling assistance with human confirmation.
- Add AI audit logging and tenant enable/disable + entitlement gating.

## References

- `docs/architecture/privacy-and-compliance.md`
- `docs/architecture/extensibility.md`
- `docs/architecture/feature-flags.md`
- `docs/architecture/governance-operating-model.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/notifications-ux.md`
