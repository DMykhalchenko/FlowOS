# Security Baseline

Trace ID: TRC-SEC-BASELINE-001

## Purpose

Define minimum security requirements for FlowOS across application, infrastructure, and data handling layers.

## Core Requirements

- apply least-privilege access for users, services, and integrations
- keep secrets outside source code and rotate them periodically
- enforce HTTPS/TLS everywhere in non-local environments
- keep tenant boundaries enforced in access and data queries

## Authentication and Authorization

- use ASP.NET Core Identity + OpenIddict
- separate platform roles from studio roles
- protect admin and support operations with stronger controls
- require explicit elevation path for cross-tenant operations

## Data Protection and Privacy

- follow GDPR principles: lawful processing, minimization, retention controls
- mask or avoid sensitive data in logs and telemetry
- support delete/export workflows for personal data where required

## Integrations and Webhooks

- validate webhook signatures before state changes
- scope integration credentials per tenant where applicable
- apply rate limiting/WAF protections for public callback endpoints

## Audit and Incident Readiness

- critical business and security actions must be auditable
- audit records must be append-only and access-controlled
- keep trace/correlation identifiers for incident investigation

## Payment Credentials and Card-on-File Tokenization

Gates DEC-067 (`docs/domain/decision-log.md`) build-out of `StoredPaymentMethod` (#2296).

### Hard rules

- FlowOS never accepts, transmits, or stores raw PAN, CVV/CVC, or full card expiry on any surface.
- Card entry happens only on the provider's own hosted page (Monobank, LiqPay) — never a FlowOS-controlled form or field.
- The opaque `ProviderToken` returned by a provider is never exposed via query, DTO, domain event, log, or telemetry (INV-PAY-006, mirrors INV-INT-003).

### Evidence

- `MonobankApiClient.CreateInvoiceAsync` calls `POST api.monobank.ua/api/merchant/invoice/create` and returns `(InvoiceId, PageUrl)` — a hosted redirect. No card field ever reaches a FlowOS request.
- `grep -rniE "pan|cvv|cvc|cardNumber|card_number" src/Modules/Payments --include="*.cs"` returns zero matches for a raw card field (the only PAN mention in the module is a doc-comment on `PayoutDestination` stating a PAN must never be stored there).
- Enabling Monobank `saveCardData` or LiqPay `action: subscribe` changes what the provider *returns* to FlowOS (an opaque token) — it does not change *where* the card is entered, which remains the provider's hosted page in both cases.

### Residual risks accepted

- **Token theft implies charge capability** through our merchant account. Mitigated by at-rest encryption of `ProviderToken` and an append-only audit trail of Save/Revoke actions.
- **Webhook forgery implies an attacker-attached card.** Mitigated by signature validation before any state change (INV-PAY-002) plus rate limiting on the public callback endpoint.
- **Cross-tenant/cross-client leakage.** Mitigated by scoping every stored method to `(TenantId, PaymentClientId)` together — never `TenantId` alone (INV-PAY-005/INV-PAY-007).

### Conditions attached to this sign-off

- `GetStoredPaymentMethodsByClientQuery`'s DTO must carry no `ProviderToken` field — enforced by a unit test, not by convention alone.
- Revoke is idempotent and must never be a hard delete — the audit trail is preserved (mirrors `DisconnectExternalProvider`'s documented idempotency rule).
- GDPR delete/export workflows must cover stored payment methods.
- A tenant-isolation test for `StoredPaymentMethod` is a merge blocker for #2296.

### Sign-off

**Status: SIGNED** — the security/compliance owner has reviewed the hard rules, evidence, residual risks, and conditions above and accepts the "no new PCI scope" conclusion as a compliance sign-off, not merely an architectural reading. #2296 persistence is unblocked (subject to the conditions attached above still holding at merge time).

- Signed off by: Danylo Mykhalchenko
- Date: 2026-07-10
- Notes: None beyond the conditions already listed above.

