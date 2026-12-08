# OWASP Top 10 Review — M4 SaaS Hardening

Trace ID: TRC-SEC-OWASP-001


**Date:** 2026-06-03  
**Scope:** FlowOS.Web API surface as of M4 branch

## A01 — Broken Access Control
**Status: Audited per endpoint and per handler (2026-11-09, #9891, pentest A) — two gaps closed, four open.**
The June claim — «all endpoints use `RequireAuthorization()`», admin endpoints restricted to `StudioOwner`/`StudioAdmin` — was neither complete nor precise: the roles the code knows are `Host` and `Teacher`, the studio-staff gate is the `StudioStaff` policy (role `Host`), and two REST groups carried a bare `RequireAuthorization()` that admits any principal with a `tenant_id` claim. This section replaces it with what was measured.

**How the tenant reaches a handler.** Every tenant read or write in the Web endpoints takes the tenant from the principal's `tenant_id` claim (`TenantIntegrationAdminEndpoints.TryGetTenantId`), never from the request; route and body ids (client, slot, membership) are then looked up *inside* that tenant. A handler cannot check a tenant it is not told, so the code guard asks whether a request carries its scope at all.

**Guard in code (layer 1).** `HandlerScopeGuardTests` finds every command/query handler by reflection (715) and requires that the request carries a `TenantId`, a `PlatformActorId` or a member named for a person/owner/recipient/subject, or that the handler is scope-free by nature (operator, account merge, scheduled job, provider callback, public read). The 103 that carry nothing are named in `HandlerScopeAllowlist.txt` with a reason key — platform-scope 51, person-addressed 29, **id-addressed 18**, public-read 4, inbound-webhook 1 — and the list may only shrink.

**Closed.**
- `/clients` and `/payments` had a bare `RequireAuthorization()`: any tenant-bound principal, whatever its role, could list and write clients and list payments or create checkouts. Now `StudioStaff` (layer 2). Same class as `/memberships` (#8678). No production path is known to hand a non-Host that claim, so this is hardening, not a known exploit; which roles are issued a `tenant_id` claim was not traced.
- Cross-tenant refusal is now asserted over HTTP for memberships (list and suspend), clients (read, search, update, inactivate) and schedule (list behind the output cache, delete), each with its positive control in the same run (layers 3–4).

**Open — found, not fixed here.**
1. **Caller-supplied tenant in the Web clients.** `BookingAdminClient.CreateBookingAsync` and `CrmAdminClient.SearchClientsAsync` take a tenant from the caller and check no caller; the only gate is a hidden control (#9904, reported 2026-11-09 from staging).
2. **`POST /memberships` does not check that `clientId` belongs to the tenant** — a Host can attach a membership to another studio's client id. An integrity weakness, not a data read (`GET /memberships` filters by tenant and client).
3. **Closed (#12391):** `POST /payments/checkout` and `POST /payments/mono/checkout` were removed; nothing in the product called them.
4. **The 18 `id-addressed` handlers** take an id whose tenant is read from the loaded aggregate, not from the request: `GetConductedClassCountsQuery`, `GetOccurrenceSlotsQuery`, `GetPendingReflectionsForSubjectQuery`, `CancelBookingsForCancelledSlot`, `CancelOwnVenuelessBooking`, `CloseWaitlistForCancelledSlot`, `ExchangeBookingReturnKey`, `GetBookingsForSlotsQuery`, `GetWaitlistForSlotsQuery`, `IssueBookingReturnKey`, `MarkBookingOnlineJoined`, `GetEnrollmentsForSubjectsQuery`, `GetNewSpaceRentableHallQuota`, `CountActorFollowers`, `PreviewTeacherStudentInvitation`, `ScrubLapsedTeacherStudentInvitations`, `ConfirmScheduleImport`, `UpdateScheduleSlotSeries`. Each is to be read for who may call it; the allowlist shrinks as they are.

**By design, recorded.** `POST /payments/callback` takes `tenantId` from the query and is protected by the provider signature checked in the handler; `POST /payments/mono-terminal/callback/{tenantId}/{paymentId}` carries no signature and confirms only through the bank's own status read (INV-PAY-023). Conversations have no HTTP surface: the reader is a `PlatformActorId` and a named space is verified with `ISpaceAuthority` on every call (`ConversationsClientTests`).

**Payments.** What `GET /payments` lists and a payment lookup finds is covered at repository level on Postgres by `PaymentTenantIsolationTests` (`GetByTenantAsync`, `CountByTenantAsync`, `FindAsync` from another tenant; layer 6/6). The HTTP route itself as another tenant's Host is not exercised: the tenant comes from the claim in the same way as in the routes that are.
**Remaining:** the open items above; role-based access is re-audited per endpoint as modules are added — the guard now fails the build for a handler that gains no scope.

## A02 — Cryptographic Failures
**Status: Addressed (M4)**  
JWT signing key validated with `SymmetricSecurityKey` and HMAC. `ClockSkew` capped at 30 s. `RequireExpirationTime = true`. Signing key must be injected via environment variable — never committed to source.  
**Remaining:** Rotate signing key on production deploy. Consider RS256 for multi-service deployments.

## A03 — Injection
**Status: Low Risk**  
Domain inputs are strongly typed (value objects). EF Core uses parameterised queries exclusively. No raw SQL in any repository.

## A04 — Insecure Design
**Status: Addressed**  
Domain invariants enforced in aggregate roots. Application layer cannot bypass domain logic. Tenant isolation is a hard invariant (`ITenantOwned`).

## A05 — Security Misconfiguration
**Status: Addressed (M4)**  
Security headers middleware adds `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Content-Security-Policy`, `X-Permitted-Cross-Domain-Policies`.  
CORS restricted to `Security:AllowedOrigins` config — no wildcard in production.  
`AllowedHosts` should be set per environment.

## A06 — Vulnerable and Outdated Components
**Status: Addressed**  
All packages are .NET 10 / latest stable as of M4. Dependabot or manual audit recommended on release cadence.

## A07 — Identification and Authentication Failures
**Status: Addressed (M4)**  
JWT validation parameters are explicit: issuer, audience, lifetime, clock skew, signing key. `RequireExpirationTime = true`.  
**Remaining:** Refresh token rotation not yet implemented — add in a subsequent task if short-lived access tokens are adopted.

## A08 — Software and Data Integrity Failures
**Status: Low Risk**  
No deserialization of untrusted data. No dynamic code loading. NuGet package signatures enforced via NuGet.Config.

## A09 — Security Logging and Monitoring Failures
**Status: Addressed (M4)**  
Serilog structured logging with `TenantId` and `CorrelationId` on every request. OpenTelemetry traces available.  
**Remaining:** Alert rules on 429 / 401 / 403 spikes should be configured in the observability stack.

## A10 — Server-Side Request Forgery
**Status: Low Risk**  
No outbound HTTP calls triggered by user-controlled input. LiqPay webhook validates HMAC signature before processing.

## Summary

| Finding | Severity | Status |
|---------|----------|--------|
| JWT clock skew was unbounded | Medium | Fixed — capped at 30 s |
| No security headers | Medium | Fixed — SecurityHeadersMiddleware |
| CORS wildcard | Medium | Fixed — AllowedOrigins config |
| Rate limiting absent | Medium | Fixed — FixedWindowRateLimiter |
| Refresh token rotation absent | Low | Deferred — document in future task |
