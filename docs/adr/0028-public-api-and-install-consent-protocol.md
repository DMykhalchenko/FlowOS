# ADR-0028: Public API and Install/Consent Protocol — Opaque Hashed Tokens, Authorization Code + PKCE, Derived Per-Pair Webhook Secrets, Per-(Tenant,App) Rate Limits

Trace ID: TRC-DEVPLAT-BLUEPRINT-001
Status: Accepted (ratified by the owner 2026-12-14, with the defaults below; built in #12887)
Related: ADR-0021 (Model A), DEC-114, DEC-094 rule 6,
`docs/architecture/domain/developer-platform-blueprint.md` §1.3 / §3 / §4 / §6,
`docs/architecture/authorization-model.md` (AppScopeSet), #6635, #5032

## Context

ADR-0021 puts the trust boundary at the network edge: *a scoped, revocable API token in, a signed webhook out.*
The blueprint fixes the domain model (`AppRegistration`, `TenantAppInstallation`, `WebhookDelivery`) and defers the
concrete protocol (§6): token format and lifetime, the consent flow, the app credential, how revocation reaches a
token, the key behind the per-(tenant,app) webhook secret, and the rate-limit mechanism. None of it may be
decided inside an implementing slice, because each choice is hard to change once a third party has built on it.

Facts about the host that bound the choice: one `web` container with no load balancer (`AGENTS.md` → Production);
the ASP.NET `RateLimiter` already partitions by tenant in `SecurityExtensions`; secrets come from the host `.env`
(sops), never from the repo.

## Decision

1. **Tokens are opaque, not JWT.** 256 bits from a CSPRNG, base64url, with a type prefix (`fos_at_…`, `fos_rt_…`).
   Only the SHA-256 hash is stored; the plaintext is shown once, on issue. Every API request resolves the hash
   against the token row **and** the installation's status, so a revoked installation fails on the very next
   request. A self-contained JWT would need a denylist or a short expiry to approximate that; the blueprint
   requires revocation to be synchronous (§1.3), so a database lookup per request is the chosen cost.
2. **Lifetimes.** Access token 1 hour. Refresh token 30 days, rotating: each refresh issues a new pair and
   retires the old one. Presenting an already-rotated refresh token revokes the whole token family and raises
   an audit event (theft signal). Authorization code: single use, 60 seconds.
3. **Flow: authorization code + PKCE, S256 only.** A studio administrator is sent to a FlowOS consent page for
   one app version; the consent is the install and records a scope subset strictly inside the version's declared
   `AppScopeSet`. `redirect_uri` is registered on the `AppRegistration`, `https` only, matched exactly, and bound
   to the code. `plain` PKCE and the implicit flow are not offered. The code binds `(tenant, app, version,
   scopes, code_challenge, redirect_uri)`.
4. **App credential: confidential clients only.** An app is a server outside FlowOS (Model A), so it holds a
   `client_id` and a `client_secret` (256 bits, stored as SHA-256). Up to two secrets are active at once so a
   developer can rotate without downtime. No `client_credentials` grant: every call is made on behalf of one
   installation, so no token exists without a tenant and an `AppScopeSet`. No public (browser/native) clients in v1.
5. **Revocation is one transaction.** Uninstall and the suspension cascade set the installation to its
   terminal state, delete its access/refresh tokens and authorization codes, and write `TenantAppUninstalled`
   to the outbox in the same commit (§1.3). No token cache sits in front of the lookup in v1.
6. **Webhook signing secret is derived, not stored.** `secret = HKDF-SHA256(masterKey[kid], salt =
   "flowos-webhook-v1", info = tenantId ‖ appId ‖ generation)`. `generation` is an integer on the
   `TenantAppInstallation`, so one pair can be rotated (bump `generation`) without touching the master key. The
   master key is a 256-bit value in the host secrets, addressed by `kid`; it never appears in the database, a log
   or a response. A request is signed `HMAC-SHA256(secret, timestamp ‖ "." ‖ body)`; headers carry `kid`,
   `generation`, the timestamp and the signature; receivers should reject a timestamp more than 5 minutes old.
7. **Key rotation.** A new `kid` signs new deliveries; for a 7-day overlap the old derivation is also
   accepted for the app's *verification* by sending both signatures (`v1=…,v1=…`). Compromise of one pair's secret
   is answered by bumping that pair's `generation`, not by rotating the master key.
8. **Rate limiting: a token bucket per `(tenant, app)` pair**, on the existing ASP.NET `RateLimiter`, partitioned
   by the pair taken from the validated token. Default **300 requests/minute sustained, burst 60**, configuration-driven
   (`DeveloperPlatform:RateLimit`), answering `429` with `Retry-After`. A separate per-IP limit applies to the
   token endpoint and to requests with an unrecognised token (60/minute), so guessing is throttled before it
   reaches the database. The in-process limiter is correct only while there is one `web` replica; the
   SignalR-backplane work that lifts that constraint must also move this counter to a shared store.
9. **No payment scope exists in the taxonomy** (DEC-094 rule 6), so no token can carry one; the scope check runs
   on every request against the installation's consented subset, not the version's declared set.

## Considered Options

- **JWT access tokens.** Rejected: cannot be revoked synchronously without a denylist, which reintroduces the lookup.
- **Per-app webhook secret.** Rejected by the blueprint: one leak would expose every studio.
- **A stored random secret per pair.** Rejected: derivation needs no table of secrets to protect, back up or leak.
- **Client-credentials grant for apps.** Rejected: it would create tokens with no tenant.
- **Rate limit per app globally.** Rejected by the blueprint: one studio's traffic would spend another's allowance.

## Consequences

- Each API request costs a read of the token row and its installation; indexed by hash, this is one lookup.
- The master key is the one secret whose loss voids every webhook signature; it needs a runbook entry and a
  restore test before the first third-party install.
- Thresholds are defaults to be measured, not promises; the first real app should drive revision.

## Security-review note

- *Secret derivation:* HKDF with a distinct `info` per pair means a leaked pair secret does not reveal the
  master key or any other pair; the `generation` counter is public and must not be treated as secret.
- *Token handling:* hashed at rest; shown once; never logged (the request logger must redact `Authorization` and
  the token endpoint's form fields); constant-time comparison for hashes and signatures; refresh reuse revokes the family.
- *Consent:* exact `redirect_uri`, PKCE S256, single-use 60-second code, a `state` value tied to the studio session.
- *Residual risk:* an app that leaks its `client_secret` can mint tokens for installations that already consented;
  mitigated by two-secret rotation and by revocation, not eliminated.

## Rollback / Revisit Criteria

Revisit if per-request token lookup becomes a measured bottleneck (then a short signed-token cache with an
explicit staleness bound), if a second `web` replica is introduced (rate-limit store), or if public clients are required.

## Answered at ratification (2026-12-14)

1. Lifetimes of 1 hour and 30 days and the default of 300 requests a minute are accepted as the starting point.
2. The 7-day verification overlap on master-key rotation stands.
3. Consent is given only for a `Published` version, which is what `TenantAppInstallation.Install` already requires; a private app is published by its developer and installed by a studio they manage.
