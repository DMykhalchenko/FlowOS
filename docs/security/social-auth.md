# Social Authentication Baseline

Trace ID: TRC-SEC-SOCIAL-AUTH-001


## Purpose

Define secure registration and authentication with external social providers.

## Supported Flows

- local account registration/login
- social registration/login (external identity provider)
- linking social identity to existing local account

## Candidate Providers

- Google
- Facebook
- Apple
- Telegram (as optional channel-specific auth)

## Account Linking Rules

- never auto-link by unverified email
- require explicit confirmation for linking when account already exists
- keep one internal user identity with multiple external login bindings
- store provider user id as immutable external key

## Tenant and Role Safety

- external login must resolve to tenant-aware account context
- role assignment is controlled by internal authorization rules, not by provider claims
- platform roles and studio roles remain separated

## Security Rules

- use OAuth2/OIDC flows through ASP.NET Core Identity + OpenIddict integration points
- validate issuer, audience, signature, and token lifetime
- protect against replay and CSRF for auth callbacks
- never store provider access tokens in plaintext

## GDPR Requirements

- process personal data lawfully, transparently, and for explicit purposes only
- collect only minimum required profile data from social providers
- provide consent tracking where required by law
- support data subject rights workflows (access, rectification, erasure, export)
- define retention limits and deletion/anonymization policy for auth-related personal data

## Provider-Specific Rules

### Google

- Use OAuth 2.0 Authorization Code flow with PKCE for web clients.
- Request minimum scopes: `openid email profile`. Never request write scopes unless a specific feature requires them — document the justification per scope.
- Validate `hd` (hosted domain) claim if restricting to Google Workspace tenants.
- Store refresh tokens encrypted; rotate on every use if Google issues a new one.
- Handle `invalid_grant` (expired/revoked refresh token) gracefully: mark integration as degraded, prompt tenant admin to reconnect.
- Never expose the Google access token to the browser or client application.

### Meta (Facebook)

- Use OAuth 2.0 with `signed_request` validation for any Facebook Login flow.
- Validate the `appsecret_proof` parameter on server-side API calls.
- Store long-lived user access tokens encrypted; never client-side.
- Exchange short-lived tokens for long-lived tokens immediately after auth callback.
- Handle token revocation via Meta's data deletion callback — implement the callback endpoint and honour deletion requests within the legally required window.

  **Where a callback actually goes (#3855 → #3860).** The endpoint records a `PrivacyRequest` and hands
  back a confirmation code plus the anonymous `/data-deletion?code=…` status page — the caller may hold
  no FlowOS credential at all, having only ever signed in through Facebook. Honouring it is then a
  **human** step: the request appears in the `/platform/privacy-requests` operator queue, and an operator
  moves it to `Completed`/`Rejected`, which is what the status page then reports. There is no automated
  erasure — see [`../architecture/data-retention.md`](../architecture/data-retention.md) → *How a subject
  request is actually fulfilled today* for the mechanism and for the open erase-vs-anonymise ruling that
  blocks automating it. Until #3860 the request was recorded and nothing ever read it, so "honour within
  the window" had no mechanism behind it at all.
- Do not request permissions beyond what the current feature uses. Excess permissions increase audit and GDPR surface.

### Account-Linking Confirmation Flow

When a social login is attempted and an existing local account shares the same verified email:

1. Do **not** auto-link. Present an explicit confirmation screen.
2. Require the user to authenticate with their local credentials (or an already-linked provider) before linking.
3. Record the linking action in the audit log: actor, provider, timestamp, IP.
4. Allow the user to unlink any provider from their profile as long as one active login method remains.

### Token Hygiene

- All provider tokens (access, refresh, id) are stored encrypted using a tenant-scoped encryption key.
- Tokens are never logged, never included in error responses, and never serialised into event payloads.
- Token fields in audit records are replaced with `[REDACTED]`.
- On provider disconnection, tokens are immediately revoked with the provider API before being deleted locally.

## Fallback and Recovery

- keep local credential recovery path even for social-login users
- allow user to detach provider only when at least one safe login method remains
