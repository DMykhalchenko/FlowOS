# Security

Trace ID: TRC-SEC-ARCH-001

## Authentication Model

- ASP.NET Core Identity + OpenIddict
- Local credentials + social providers

## Authorization Model

Two orthogonal dimensions — see `authorization-model.md` (TRC-AUTHZ-001) for the full model:

Platform authorization roles (infra rights, no trust):
- PlatformOwner
- PlatformAdmin
- BillingAdmin
- SupportAdmin

Facet identity (trust-bearing, self-activated, not an authorization grant — a person may
hold several at once):
- Student
- Teacher (`Practitioner`)
- Host

There are no tenant-scoped authorization roles. The legacy "Studio roles" (StudioOwner,
StudioAdmin, Instructor, Receptionist, Client) are dissolved.

## Tenant Isolation

- `TenantId` required for tenant-owned data
- tenant-scoped reads/writes by default
- explicit elevation path for cross-tenant operations

## Webhook and Payment Security

- Verify signatures before state changes
- Idempotent webhook handling
- Reconciliation for uncertain states

## Secret Management

- no secrets in source code
- environment/secret store managed configuration
- key rotation policy

## Audit Requirements

- append-only audit trails
- actor, action, tenant, before/after, correlation id
- controlled access by role and scope

## Rate Limiting and Cloudflare

- protect auth, booking, payment, webhook routes
- WAF + bot protection + TLS strict mode

### No zone feature may inject inline script (DEC-076, #3626)

Our CSP carries `script-src 'self'` with **no `'unsafe-inline'` and no nonce**, and every FlowOS script
is an external file under `/js/`. So any Cloudflare zone feature that works by injecting an inline
`<script>` into the served page is **blocked by the browser** — it does not degrade, it does not run,
and it leaves a CSP violation on every page for every visitor.

That combination is worse than not having the feature, in two ways that are easy to miss:

- **The control is believed to be on and is not.** JS Detections was enabled and had never executed.
- **It disarms a verification signal.** A "zero CSP violations" assertion — the shape the `/verify`
  skill's worked example relies on so a stray client call fails loudly instead of quietly succeeding —
  reads 1 on every Cloudflare-fronted page regardless of what is under test. Whoever writes such a
  check next either hand-filters `/cdn-cgi/` or, more likely, accepts 1 as the baseline and stops
  counting.

**JS Detections is therefore off** (DEC-076). Before enabling any other zone feature, ask whether it
injects inline script; if it does, it needs a CSP decision *first*, not afterwards.

Verifying that the edge is clean has one trap worth stating, because it was hit while investigating
#3626: **a scripted fetch from the VPS gets a 403 challenge page, not our page.** Grepping that body
finds `challenge-platform` and concludes the injection is live, when what was actually measured is
Cloudflare's own interstitial. Always carry a positive control — `blazor.web.js` must appear in the
same fetch — and treat its absence as "this response is not our page", not as evidence about the app.

**That 403 is a property of the VPS, not of the method.** From a dev host the same fetch returns 200
and the control passes, so the edge *is* verifiable — the first version of this note generalised one
host's result into a limitation and very nearly left the fix with no acceptance criterion at all:

```bash
B=$(curl -s -m 20 -A "Mozilla/5.0 (X11; Linux x86_64) Chrome/151.0.0.0" https://staging.mykhalchenko.org/)
printf "%s" "$B" | grep -c blazor.web.js      # must stay 1 — the control
printf "%s" "$B" | grep -c challenge-platform # 1 = JS Detections is injected; 0 = clean
```

Both numbers are the reading. `0` on the second line with `0` on the first is a request that never
reached the app, and passes for the wrong reason.

## Attack Surfaces

- auth endpoints
- webhooks
- admin operations
- integration credentials

## Trust Boundaries

- public edge (Cloudflare)
- application boundary
- data boundary (PostgreSQL)
- external integration boundary

## Security-Sensitive Operations

- role changes
- payment/refund transitions
- integration configuration changes
- tenant suspension/activation
