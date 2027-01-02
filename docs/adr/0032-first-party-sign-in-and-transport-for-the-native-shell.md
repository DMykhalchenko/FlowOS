# ADR-0032: First-Party Sign-In and Transport for the Native Shell — a Public Client with Authorization Code + PKCE, Opaque Rotating Tokens Held by a Device Session Owned by the Person, Revoked by the Security Stamp That Already Ends a Web Session

Trace ID: TRC-ADR-0032
Status: Accepted — the four open questions were answered on 2026-12-22, when the owner told the pair in chat to take them to discussion and implement the recommendations as written (see *Answered*). It fixes a token protocol that cannot be changed once an app is in a store, and it lifts ADR-0028's "no public clients in v1" for FlowOS's own shell only
Related: [`docs/planning/milestone-net11-blazor-hybrid.md`](../planning/milestone-net11-blazor-hybrid.md) §6 row 3.1 (#11866, epic #11824) and decision В3, [ADR-0028](0028-public-api-and-install-consent-protocol.md), [ADR-0033](0033-ui-host-boundary-razor-class-library-and-web-contracts.md), [ADR-0014](0014-web-client-scope-isolation-for-circuit-scoped-dbcontext.md), DEC-141 §6 (the security stamp ends sessions), DEC-011 (a person has no tenant)

## Context

The shell (a MAUI Blazor Hybrid app, epic 3) does not run on the server, so it has no cookie and no `HttpContext`. Its data comes from HTTP implementations of the `I*Client` interfaces in `FlowOS.Web.Contracts` (ADR-0033), which call an API of FlowOS's own. That API needs a way to know who is calling. The facts that bound the choice, read from the repository on 2026-12-22:

- **ADR-0028 has the machinery but excludes this caller.** Its tokens are opaque and hashed, access 1 hour, refresh 30 days rotating, family revoked on reuse, authorization code single use for 60 seconds, PKCE S256 only. It says *"No public (browser/native) clients in v1"*, and its `ApiToken` is `ITenantOwned` and bound to an `AppRegistration` and an installation (`TenantId`, `AppId`, `InstallationId`). A person using the shell is none of those: a person has no tenant (DEC-011), and FlowOS's own shell is not an installed third-party app.
- **The web already has one mechanism that ends a session, and it is the security stamp.** `FlowOSUser.EndAllSessions()` rotates it, as do the operator lock, the withdrawal of a review account and the release of an account; the code says *"the stamp is what every cookie and every circuit is validated against, so changing it is the whole mechanism"*. The host sets the validation interval of the cookie to zero (`HostWebExtensions`), so a rotation takes effect on the next request.
- **The client interfaces take the actor as an argument** (`PlatformActorId` in `IStudentBookingClient`, `IEventDetailClient`, `IVenuelessBookingClient`). On the server the argument is filled from the signed-in user. Over HTTP the same argument would be filled by the caller, which is the shape of an authorization hole if the server believes it.
- **Microsoft's guidance for Blazor Hybrid** (the plan row cites "Blazor Hybrid authentication and authorization"): sign in natively through the system browser (`WebAuthenticator`), not inside the `BlazorWebView` and not with a JavaScript OAuth library; tokens are not given to JavaScript, the .NET code makes the HTTP calls; Blazor learns only the user, through its own `AuthenticationStateProvider`.
- **Sign-in has several doors** (phone code, passkeys, Telegram). They are pages on the web host and stay as they are; the shell does not re-implement them.

## Decision

1. **The shell is a public client of FlowOS's own authorization server, registered by FlowOS, not by a developer.** One `client_id` per platform build (`flowos-shell-android`, `flowos-shell-ios`), no `client_secret` (a secret in an installed app is not a secret). The flow is authorization code + PKCE with S256 only; `plain` and the implicit flow are not offered. This lifts ADR-0028's exclusion of public clients for these registered first-party clients and for nothing else: a third-party app remains a confidential client with consent.
2. **Sign-in happens in the system browser.** The shell opens `/connect/authorize` through `WebAuthenticator`; the person meets the same sign-in pages as on the web (phone, passkeys, Telegram); the host redirects to the registered `redirect_uri` with a code. There is no consent screen, because the client is FlowOS's own (ADR-0028's consent exists to install a third-party app). `redirect_uri` is registered per client and matched exactly; an https app link (Android App Links, iOS universal link) is preferred over a custom URL scheme, which any app can claim, and PKCE is the defence if the scheme is used. A `state` value is required and checked. After a sign-out in the app the next request carries `prompt=login` (#14112): the host ends the browser's own session and shows the sign-in page, so the person who signed out is not signed in again without being asked.
3. **Tokens are the ADR-0028 kind: opaque, hashed at rest, shown once.** Prefixes `fos_ft_` (access) and `fos_fr_` (refresh) tell a first-party token from a developer's. Access token 1 hour; refresh token 30 days, rotating; presenting a refresh token that was already rotated revokes the whole family and writes an audit event. The code is single use and lives 60 seconds. Every request resolves the hash against the row, so revocation is synchronous, the cost ADR-0028 already accepted.
4. **A device session owns the tokens, and a person owns the device session.** A new aggregate `DeviceSession` is `IPlatformOwned` (it carries a `PlatformActorId` and never a `TenantId`); the token rows of one family reference it. It records: a device id the shell generates once and keeps in secure storage, a name the person can read ("iPhone of Olena"), the platform, when it was granted and last used, and the **security stamp of the account at grant time**. Not an `ApiToken`: that aggregate is tenant-owned, installation-bound, and reusing it would force a tenant onto a person.
5. **Revocation is the security stamp, not a second event.** On every refresh, and on every request, the server compares the stamp stored on the device session with the user's current one; a difference revokes the session and answers `401`. So a password change, "sign out everywhere", an operator lock and the release of an account end the shell exactly as they end the web, with nothing to wire per case. (`UserManager`'s own password operations rotate the stamp as framework behaviour; the tests of row 3.2 must prove it for the change and the reset, not assume it.) An explicit sign-out in the shell revokes its own session by RFC 7009 (`/connect/revoke`) and deletes the local tokens. The person sees their devices under "My devices" and can end any one.
6. **Storage on the device.** The refresh token lives only in the platform's secure storage (`SecureStorage`: Keychain on iOS, Keystore-backed on Android); the access token lives in memory only. Neither is written to `Preferences`, a file, a log or the `BlazorWebView`'s storage. A person who signs out, or whose session is revoked, leaves nothing behind that works.
7. **Tokens never reach JavaScript.** The HTTP calls are made by .NET code (the handler of row 3.3 adds the header). If a call from JavaScript cannot be avoided, the request is intercepted and the real token is added after the destination is checked; the default is no such call.
8. **The actor comes from the token, never from the argument.** The first-party API takes the person from the validated token and ignores, or rejects with `403`, an actor id in the request that differs. A route that names a tenant is authorized against what the person may do in it, exactly as the web does; a tenant the person has no part in is not readable (`ITenantOwned` stays a hard invariant). Row 3.2 carries an authorization test per endpoint.
9. **Limits.** A token bucket per person (not per tenant, not per app) on the existing `RateLimiter`, default 120 requests a minute with burst 30, configuration-driven; a per-IP limit on the token and revoke endpoints and on requests with an unrecognised token, as in ADR-0028. The in-process limiter is correct only while there is one `web` replica, the same caveat as ADR-0028.
10. **The surface of the first slice follows the scenario "signed in → sees the schedule → books → cancels" and no more.** Resource by resource (the client interface that implements each is named so row 3.2 can check it):
    - `POST /connect/token` (code and refresh grants), `POST /connect/revoke`, `GET /connect/authorize` (the page);
    - `GET /api/me` and `GET /api/me/devices`, `DELETE /api/me/devices/{id}`;
    - `PUT` and `DELETE /api/me/push-token`: the push token of the caller's own device session (net11 3.7), never a session id from the request;
    - schedule read: the events of a space or practitioner in a window (the read behind `IBookingWidgetClient.GetAsync` and the event page, `IEventDetailClient`);
    - book and cancel as the signed-in person (`IEventDetailClient`: register, `CancelAsync`; `IVenuelessBookingClient.BookAsync`);
    - my bookings, upcoming and history (`IStudentBookingClient`).
    Payments, memberships, messaging and everything on the teacher and studio side are outside the first slice and get their own endpoints when their layer is built.

## Considered Options

- **A WebView sign-in inside `BlazorWebView`.** Rejected: contradicts the Hybrid guidance, puts the credential page inside the app's own surface, and passkeys need the system browser anyway.
- **Reuse `ApiToken` with a fake tenant and app.** Rejected: it would make every first-party token an "installation" and put a tenant on a person, against DEC-011.
- **JWT access tokens.** Rejected for ADR-0028's reason: synchronous revocation needs the lookup anyway.
- **A cookie in the WebView against the web host (a thin web view).** Rejected as a different product (plan decision В1): the PWA in a wrapper.
- **Sender-constrained tokens (DPoP, RFC 9449) bound to a key in the device keystore.** Not chosen for v1: it needs per-platform key generation and attestation that the shell does not have yet, and the device session already limits a stolen refresh token to one revocable family. Recorded as the first revisit item.
- **Revocation by events for each case (password change, lock, deletion).** Rejected: the stamp already is the mechanism for the web, and a second one that must be kept equal to it will drift.

## Consequences

- One new aggregate (`DeviceSession`, `IPlatformOwned`, guard `PlatformScopeInvariantTests`), one token table and an authorization server surface; the Opaque token and PKCE code of ADR-0028 is reused, not rewritten.
- The shell and the web end together on every case the stamp already covers, and the owner of a stolen phone can end its session from the web.
- The refresh token in secure storage is the asset a thief wants; the 30-day life, the rotation with family revocation and the per-device list are the answer, not the elimination.
- Deep links need a file on `flowos.in.ua` for each platform (`assetlinks.json`, `apple-app-site-association`); that is a hosting change, not a code one.
- Row 3.2 must be able to say, for each endpoint, which `I*Client` method it serves and which test proves another person's data is not readable.
- Push on the device (row 3.7): the shell registers its FCM string at `PUT /api/me/push-token` after sign-in and at launch, replaces it when the system rotates it, and removes it before sign-out; the server removes it with the session in any case. The Firebase client configuration of the owner's project (`google-services.json`) is not in git: a build machine places it at `src/App/FlowOS.App/google-services.json` from the secret store, and a build without it runs with push off. Asking the person for the notification permission, and whether they are reached at all, is the consent rule of the product, not of the registration.

## Security-review note

- *Authorization code:* single use, 60 seconds, bound to `(client_id, redirect_uri, code_challenge)`; S256 only; exact `redirect_uri`; `state` checked by the shell.
- *Token handling:* hashed at rest; shown once; never logged (the request logger redacts `Authorization` and the token endpoint's form fields); constant-time comparison; refresh reuse revokes the family.
- *Actor spoofing:* decision 8; an endpoint that trusts a body or route actor id is a finding.
- *Residual risk:* malware with the device's user rights can use a refresh token held in secure storage until the session is revoked; the per-device list and the stamp bound the damage and do not remove it.

## Rollback / Revisit Criteria

Revisit if a measured abuse of a stolen refresh token shows (then DPoP), if the store review requires a different sign-in surface, if a second `web` replica is introduced (the rate-limit counter must move to a shared store), or if the shell needs a scope narrower than "the person" (then a scope set like ADR-0028's, not a new token type).

## Answered (2026-12-22)

The owner's instruction in chat was to put the four questions to discussion with the partner and implement the recommendations. Taken as written:

1. **`redirect_uri`:** an https app link only (`assetlinks.json` and `apple-app-site-association` on the web host); no custom URL scheme in the first build.
2. **Session cap:** none. The security stamp and the device list already end a session.
3. **Biometric or device-PIN gate** before the refresh token is read: off in v1, switchable later without a protocol change.
4. **Lifetimes:** access 1 hour, refresh 30 days rotating, 120 requests a minute per person with burst 30 — the ADR-0028 values, to be measured, not promised.
