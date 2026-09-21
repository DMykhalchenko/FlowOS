# Billing and Subscription UX

Trace IDs: TRC-BILLING-001
Related: #343

## Purpose

Define the studio→platform billing experience: subscription lifecycle, billing account, payment-provider boundaries, invoices, renewals/cancellations, failed-payment handling, and how subscription state activates entitlement. This document specifies UX and boundaries; the entitlement model it drives is owned by `docs/ui/blueprints/packaging-pricing-entitlement-ux.md` (#332), and the separation/reconciliation rules are authoritative in `docs/architecture/saas-readiness.md`.

## Scope Boundary — Two Payment Contexts

FlowOS has two **separate** payment contexts; this spec covers only the first.

| Context | This spec | Owner |
|---|---|---|
| **Studio → Platform** subscription billing | ✅ | this document |
| **Client → Studio** payments (bookings, memberships, shop) | ❌ out of scope | Payments module · `docs/patterns/payment-patterns.md` |

Per `saas-readiness.md` (Payments and Billing Separation): the two are isolated, modelled by separate payment contexts, and never commingled in UI or data.

## Billing Account

- One billing account per tenant, managed by the StudioOwner only (per the role table in `docs/ui/blueprints/settings-ux.md`); reached from Studio settings → Billing.
- Holds the current plan/add-ons, payment method, billing contact, and invoice history.
- Raw card data is never stored or rendered by FlowOS — the UI uses the provider's hosted/tokenized capture; only safe references (brand, last4, expiry) are shown.

## Subscription Lifecycle (UX)

States and the user-visible treatment, aligned with the entitlement states in #332:

| State | Entitlement | UX |
|---|---|---|
| Trialing | Trial capability set | Countdown + convert CTA (no auto-charge without confirmed method) |
| Active | Full plan | Normal; next renewal date shown |
| Past due | Full (grace) | Prominent banner + fix-payment CTA |
| Suspended | Read-only / core-only | Restore-billing CTA; data preserved, never deleted |
| Cancelled | Lapses at period end → core-only | Clear "active until <date>", reactivate CTA |

State transitions are server-authoritative and reconciled from provider webhooks with an auditable trail (saas-readiness); the UI reflects state, it does not infer it from a local payment result.

## Payment Provider Boundaries

- Provider-agnostic UX: capture happens in the provider's hosted/tokenized flow; FlowOS handles only the redirect/return and the resulting reference.
- The return state is refreshed from server/provider state, never guessed client-side (mirrors the mutation rules in `docs/ui/contracts/data-access-patterns.md`).
- Adding/replacing a payment method, and 3DS/SCA challenges, are delegated to the provider flow.

## Invoices & Receipts

- Every charge produces an invoice/receipt the StudioOwner can view and download (PDF) with line items, taxes, and plan/add-on detail.
- Invoice history is paginated and filterable; receipts are emailed via the notification pipeline (feature #334).

## Renewals & Cancellations

- Auto-renewal is the default for paid plans; the renewal date and amount are always visible before it occurs.
- Cancellation is self-service (StudioOwner), confirmed with a summary of what changes and when (end of period); no data is deleted on cancellation — capabilities lapse to core-only (ties to #332 downgrade/expired).

## Document Signing

Each confirmed subscription carries qualified-signature documents — a one-time licence contract and a recurring Акт per confirmed invoice (DEC-125, #4507). The UX rules:

- **The signature follows payment, it never gates it** (owner ruling 2026-09-05). A request that is merely waiting for a signature is shown calmly — no banner, no warning tone, and it never implies access is at risk. Only a signature that was submitted and rejected is warn-toned.
- The section appears **only when the subject has at least one signing request**; absence is not an error or an empty state.
- The signer signs with their own КЕП outside the product (file-key today; Дія.Підпис when its integration is approved) and uploads the resulting `.p7s`; the surface never sees the private key.
- The state shown is server-authoritative, exactly like the subscription: after an upload the row re-reads from the server, it does not flip locally.
- **The document is a fixed PDF**, rendered once when the request opens and pinned by its SHA-256; the signer downloads exactly those bytes (through the app, no public link) or reads the same text on the page, signs it in their CSK's application, and uploads the signed file. What they upload must be that document — anything else is a failed verification.
- **A rejected signature can be retried** on the same request, up to 5 attempts; after that the request is cancelled and resolved by hand.
- Surface, states and open questions: `docs/ui/components/SubscriptionSettingsBody/spec.md` → *Documents to sign*.

## Failed Payment Handling (Dunning)

- A failed charge moves the subscription to **past due** (full access during a defined grace window) with an in-app banner + email; the provider retries on its schedule.
- If retries exhaust, the subscription moves to **suspended** (read-only) with a restore CTA.
- Every dunning step is recorded; the user always has a one-tap path to fix the payment method.

## Entitlement Activation & Deactivation

- Subscription state is the source of activation: entering Active/Trialing activates the plan's capabilities; Suspended/Cancelled deactivates premium capabilities (resolved through capability flags per `docs/architecture/feature-flags.md`).
- Activation/deactivation is reflected without re-login where possible (entitlement refresh, per #332 upgrade UX).

## Tenant Suspension Rules

- Billing suspension restricts write/premium capabilities but never deletes tenant data and never blocks data export (GDPR; see `docs/ui/blueprints/privacy-consent-legal-ux.md`).
- In-progress client→studio payments are unaffected — they belong to the other payment context.

## Revenue Reporting Requirements

- Platform-level revenue/subscription metrics (MRR, active subscriptions, churn, dunning outcomes) are reporting concerns surfaced through the analytics/reporting capability (feature #347), kept separate from studio business reporting.
- All billing state transitions are auditable for reconciliation.

## Follow-Up Implementation Tasks

- Build the billing account + payment-method capture (hosted/tokenized) under Studio settings, StudioOwner-only.
- Implement subscription-state machine reconciled from provider webhooks (auditable transitions).
- Build invoice/receipt list + PDF, renewal/cancellation flows, and the dunning banners.
- Wire subscription state to the entitlement resolver (#332) and define platform revenue reporting (#347).

## References

- `docs/architecture/saas-readiness.md` (billing separation, reconciliation)
- `docs/architecture/feature-flags.md` (entitlement activation)
- `docs/patterns/payment-patterns.md` (client→studio context, for contrast)
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
