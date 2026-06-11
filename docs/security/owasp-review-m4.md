# OWASP Top 10 Review — M4 SaaS Hardening

Trace ID: TRC-SEC-OWASP-001


**Date:** 2026-06-03  
**Scope:** FlowOS.Web API surface as of M4 branch

## A01 — Broken Access Control
**Status: Addressed**  
All endpoints use `RequireAuthorization()`. Tenant isolation enforced in every query/command handler via `TenantId` from claims. Admin endpoints restricted to `StudioOwner`/`StudioAdmin` roles.  
**Remaining:** Role-based access should be audited per endpoint as new modules are added.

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
