# Messenger (Facebook/Instagram) Identity Binding

Trace IDs: TRC-NOTIFICATIONS-001, TRC-INT-001
Related: #3680 (parent), #3708 (superseded design), #3709, #3710, #3854 (this correction)

## Status today (post-#3858, #4902)

**Shipped.** #3708's OAuth-login flow (`/connect/messenger/{surface}/start` → Meta consent → `GET /me`)
stored the returned Graph API user id as the binding's `PageScopedUserId` and activated it immediately.
#3854 confirmed against Meta's own Messenger Platform documentation that this id is **never** a valid
Send API page-scoped id (PSID) — the OAuth flow could not have worked, and was removed (see
`MessengerIdentityBinding.cs`, `IMetaOAuthClient.cs` for the retained comments explaining why). #3858
then built the corrected design below in full: `MessengerLinkCode`, the `Pending` binding status, and
`MessengerWebhookProcessor`/`BindMessengerIdentityHandler` as the real inbound-webhook caller, wired into
Settings via `MessengerConnectClient`.

`CreateActiveMessengerIdentityBindingHandler` — the pre-#3858 "create/reconnect an Active binding given a
real page-scoped id" operation this doc used to say was still correct, just uncalled — was **deleted**
in #4902: `BindMessengerIdentityHandler` (below) already does that job as part of resolving a Pending
binding, so the older handler had no gap left to fill, not merely no caller yet.

## The confirmed Meta constraint

Verified live against Meta's Messenger Platform "Account Linking and PSID Acquisition" docs during
#3854:

- A PSID (Facebook Messenger) or IGSID (Instagram) is the *only* identifier the Send API accepts.
- It is minted **only once the person has an inbound conversation open** with the studio's Page / IG
  professional account — there is no way to acquire one from a person who has never messaged the
  account.
- Meta's own "Log In with Messenger" account-linking flow "can only be started via Log In buttons" sent
  **inside** an active Messenger conversation — never from a persistent menu, a URL button, or an
  already-opened webview/settings page.

Also verified live (Meta's "m.me Links" and "ig.me Links" docs): both surfaces support a **deep link with
a `ref` parameter** —
- Facebook: `https://m.me/<page-id-or-username>?ref=<code>`. The `ref` is delivered via the
  `messaging_postbacks` webhook event (new conversation, "Get Started" pressed) or `messaging_referrals`
  (existing conversation) — always alongside the sender's real PSID.
- Instagram: `https://ig.me/<username>?ref=<code>`, delivered via the inbound message's `referral` object
  (`source: "SHORTLINKS"`, `type: "OPEN_THREAD"`) alongside the sender's real IGSID.

This is the direct analog of Telegram's `t.me/<bot>?start=<code>` deep link + `/start <payload>` webhook
handling — both platforms support organic-inbound-first correlation via a one-time code, they just deliver
it through a `ref` field instead of a command payload.

## Corrected design (shipped in #3858)

Mirror `TelegramIdentityBinding` / `TelegramLinkCode` exactly:

- `MessengerBindingStatus` gains `Pending = 3` (appended, ordinal-persisted — never renumber `Active`/
  `Revoked`).
- `MessengerIdentityBinding.ActorId` becomes nullable (`PlatformActorId?`) — a Pending binding may exist
  before FlowOS knows which person it is (organic inbound with no correlating code).
- New factory `CreatePending(tenantId, pageId, surface, pageScopedUserId, displayName, localeCode)` —
  raised on first inbound contact from an unrecognized PSID/IGSID (new event
  `MessengerIdentityBindingCreated`, mirroring `TelegramIdentityBindingCreated`).
- New transition `Activate(actorId)` — Pending → Active once a link code correlates the PSID/IGSID to a
  FlowOS person.
- `Reconnect`'s allow-list gains `Pending` alongside `Revoked` (a returning-but-not-yet-linked contact can
  reconnect too).
- New aggregate `MessengerLinkCode` (mirrors `TelegramLinkCode`): `Id`, `TenantId`, `ActorId`, `Surface`,
  `Code`, `IssuedAtUtc`, `ExpiresAtUtc`, `ConsumedAtUtc?`. `IsRedeemable(now)`, `Consume(now) →
  ActorId`. Minted when a person clicks "Підключити" in Settings; the actor is already known (they're
  signed in) — only their platform identity on Messenger/Instagram is not yet known.
- Settings UI: mint a `MessengerLinkCode`, return the `m.me`/`ig.me` deep link carrying its code —
  replacing #3708's OAuth-start route.
- New inbound webhook endpoint (does not exist for Messenger today, unlike Telegram's bot webhook):
  verify the request (HMAC-SHA256 per DEC-065, same discipline as `meta-social-blueprint.md`'s Pattern
  A/B), resolve `TenantId` from the Page/IG account id, look up or `CreatePending` the binding by PSID/
  IGSID, consume the `ref` code if present, `Activate`/`Reconnect`.

### Open questions for the owner (carried from #3854, not yet answered)

1. Which mechanism to build first/only — Messenger's `m.me?ref=` (verified) is materially simpler than
   the "Log In with Messenger" button-in-conversation flow #3854's original research named; both solve
   the same constraint, but only the deep-link route has been live-doc-verified end to end.
2. ~~Ship Instagram alongside Messenger, or defer~~ — **resolved in #3858's follow-up**:
   `MessengerPageConnection` gained a `Username` field (captured at connect time), so `ig.me/m/<username>
   ?ref=<code>` mints alongside Facebook's `m.me/<page-id>?ref=<code>`. A connection whose `Username` is
   still null (predates the field) falls through to "unavailable" for that surface rather than minting a
   link `ig.me` cannot resolve.
3. Whether `MessengerPageConnection` (#3709) needs the `messaging_referrals`/inbox webhook subscription
   added to the shared Meta App's configuration, and whether that is covered by the existing App Review
   scope grant (DEC-064) or needs additional review.
4. This entire channel remains gated on Meta App Review, which was not granted as of 2026-08-10 (#3680's
   own checkpoint date) — the corrected design does not change that external dependency.

## Person-level binding on the platform Page (#7121) — ratified, DEC-167

Owner ruling (#7117, restated in #7121): a Messenger binding belongs to the **person**, for everyone who has a
messenger, with no studio in the flow. Everything above this section is the *studio-Page* binding and stays
as shipped; this section adds the platform-scoped one beside it.

### Why it needs a platform Page

A PSID/IGSID is page-scoped: it is valid only for sends from the **same** Page/IG account that received the
person's first message. A binding with no studio can therefore only be minted against a **FlowOS-operated
platform Page and Instagram professional account** — never a studio's. Studio-originated notifications then
leave through that platform account, exactly as they leave through the platform bot for Telegram
(`telegram-identity-binding.md`, DEC-101/ADR-0005). The sending identity is FlowOS's, not the studio's.

State on 2026-10-07 (measured in Meta Business Suite): the Facebook Page "Flowos" exists and an Instagram
profile is attached to it. Not yet done: a Messenger/Instagram-messaging use case on the Meta app
(`flowos.in.ua` has Facebook Login only), webhook subscription of the Page, the messaging permissions, and
App Review. Until App Review passes, the flow works only for app roles in development mode.

### Model — one new aggregate, the Page is configuration, no re-keying

| Type | Scope marker | Purpose |
|---|---|---|
| `PlatformMessengerBinding` | `IPlatformOwned` (`PlatformActorId`, no `TenantId`) | One person on one surface. Holds the single-use link code **and** the binding in one aggregate, like `PlatformTelegramBinding`: the actor is known when the code is minted, so a separate code aggregate adds nothing. |
| platform Page / IG account | none — **configuration + a secret** (`PlatformMessengerOptions`) | The platform Page id, the IG account id and username, and the page access token. Its health would be read by a health check, as `PlatformTelegramBotOptions` / `PlatformTelegramWebhookHealthCheck` do for the Telegram bot — **that check is not built yet** (see *Send path*). |

**The Page is configuration, not an aggregate (owner ruling 2026-10-07).** A credential-holding
`IPlatformGlobal` aggregate has no precedent — every existing one is a non-secret (`LegalDocument`,
`PhoneVerificationCode`, `ConversionLead`, …) — and the platform Telegram bot is already configuration. The
aggregate's advantages (operator rotation without a redeploy, reusing the #5024 health lifecycle, a database
one-row-per-surface constraint) were weighed and not taken: the token is rotated the way the other platform
secrets are, and "one Page per surface" is what a single options object already means. Consequences:

- **No token encryption service is involved.** The tenant-keyed `ICredentialEncryptionService` (purpose
  `FlowOS.Messenger.Credentials.{tenantId}`) is not used for the platform token, so no sentinel `TenantId` and
  no new purpose is needed; the secret reaches the process through the same configuration/sops path as the
  Telegram bot's.
- **No platform-global aggregate, no `IPlatformGlobal` exception, no Page events.** Page health is meant to be a
  health-check result, not a state transition with an event; the check itself is still to be built.

`MessengerIdentityBinding`, `MessengerLinkCode`, `MessengerPageConnection` and their migrations are **not
touched**. Widening the tenant binding would put a null in the `TenantId` its uniqueness and every query
depend on — the reason DEC-101 gave for Telegram. Existing studio bindings stay valid.

`PlatformMessengerBinding` fields: `ActorId`, `Surface`, `Code` (single use, short lived, width constant
enforced in the domain — #5411), `PageId`, `PageScopedUserId?`, `DisplayName?`, `LocaleCode?`,
`LastMessageAtUtc?`, `FailureCode?`, `CreatedAtUtc`, `ExpiresAtUtc`, `ActivatedAtUtc?`, `RevokedAtUtc?`,
`RevocationReason?`.

**Status is persisted as a string** (owner, 2026-10-07): `Pending`, `Active`, `Revoked`, `Failed`. A string
carries no ordinal-renumbering hazard. **Do not read the new `Pending` as the old one**: the studio binding's
`Pending = 3` means *a PSID is known, the person is not*; this one means *the person is known, the PSID is
not*. Separate type, separate enum, separate name.

### Invariants

- At most one `Active` binding per `(ActorId, Surface)`; a new activation revokes the older one. Facebook and
  Instagram are independent bindings.
- A `PageScopedUserId` is unique per `(PageId, Surface)` among active bindings — one person cannot take
  another's PSID. A partial unique index backs both rules.
- `Activate` needs `Pending` and an unexpired code; `Revoke` is idempotent; an expired or revoked binding is
  replaced by a **new** code, never reused.
- **A revoked person who messages the Page again is not silently re-activated** — only a fresh code does it.
  A `Failed` binding is different: an inbound message from its PSID **recovers** it to `Active` (the person
  unblocked the Page; the failure was never their choice).
- A code is honoured only on the Page it was minted against (`messenger.platform_binding.page_mismatch`) — a
  PSID is valid nowhere else.
- **Superseding is two saves, not one.** The partial unique indexes are checked per statement and EF does not
  order the UPDATEs of one `SaveChanges`, so a caller revokes the old `Active` row and saves **first**, then
  activates the new one.
- Notifications are delivered only to an `Active` binding, and only when the platform Page is configured for
  that surface.

Typed errors: `messenger.platform_binding.{already_active,revoked,code_expired,code_invalid,code_too_long}`,
`messenger.platform_page.not_configured`.

Events (`sealed record`s): `PlatformMessengerBindingIssued` / `Activated` / `Revoked` / `Failed`, each
carrying the `PlatformActorId`. The outbox stamps every event of an aggregate that is neither `ITenantOwned`
nor `INullableTenantOwned` with a null tenant (`DomainEventOutboxInterceptor.cs`, the
`TenantId? tenant = entry.Entity switch` block, `_ => null`).

### Entry point, studios, surfaces

- **Entry point:** the Facebook and Instagram actions in the «Сповіщення» row menu, beside Telegram. «Підключити»
  mints a code for that surface and opens `m.me/<platform-page>?ref=<code>` or `ig.me/m/<username>?ref=<code>`.
  A code is minted on the explicit action only — never on a read, because every mint revokes the previous one.
- **Several studios:** the question disappears. One binding serves every studio the person belongs to; the
  notification's tenant decides content, not routing, and the recipient-is-a-client-of-that-tenant check stays
  at recipient resolution.
- **Facebook / Instagram:** two rows keyed `(ActorId, Surface)`, each with its own code, status and badge.

### Badges (projection, not a stored field)

| Badge | Domain state |
|---|---|
| не підключено | no row for `(ActorId, Surface)`, or only an expired `Pending` |
| очікуємо повідомлення | `Pending`, not expired |
| підключено | `Active` |
| відкликано | `Revoked` |
| помилка | `Failed`. The owner asked for «помилка» to cover an unhealthy platform Page as well, but there is **no Page health signal yet**, so today it is `Failed` only; a surface that is not configured is hidden, not an error |

`Failed` is set only by a **terminal** send failure on that PSID (recipient blocked, PSID invalid). A
retryable one (`meta_429`, `meta_503`) never sets it.

### Webhook processor

`entry.Id` is resolved in two steps: first against the configured platform Page / IG account ids (no tenant), then the
existing `FindByPageIdAcrossTenantsAsync` studio path, unchanged. On the platform path: read `ref`, find the
`Pending` binding by code, `Activate` with the PSID; a message with no code from an unknown PSID creates
nothing (no tenant, no person); a message from a known PSID updates `LastMessageAtUtc`. HMAC verification
(DEC-065) is unchanged.

### Delivery

`NotificationRecipientReach` gains an actor-keyed lookup (no tenant filter) for active platform bindings, and
`MessengerNotificationDispatchWorker` sends with the **platform** Page token. Where a person has both, the
platform binding wins; the studio-Page flow is hidden from settings but not deleted (owner: ок). The 24 h
window and tag logic stay per binding via `LastMessageAtUtc`. Concretely, these ports change or appear:

- `IMessengerSender.SendAsync` takes a `TenantId` and `MetaGraphMessengerSender` loads that tenant's page
  token — a **platform send path** is needed (an overload or a second port) that reads the page token from
  `PlatformMessengerOptions`.
- Health: `MarkMessengerPageDegraded/HealthyCommand` (#5024) are keyed `(TenantId, PageId, Surface)` and drive a
  tenant aggregate, so they are **not** reused. The platform path has no state to mark; a terminal send failure marks the *binding* `Failed`, and a failure
  that is the Page's is logged (a platform Messenger health check is not built yet).
- `NotificationRecipientReach.ActiveMessengerBindingsAsync` is tenant-keyed; an **actor-keyed, tenant-free**
  lookup is new. `HostChannelReachability` calls the same functions and changes in the same PR.
- The worker's order is: active platform binding first; if the person has none, fall through to the studio
  binding exactly as today. The `PageNotConnected` / `RecipientHasNoAddress` branches are re-examined for the
  new path. `ProcessOneAsync` is unit-tested, so its signature change carries a test cost.
- State transitions (`Activate`, `Revoke`, `MarkFailed`) stay inside the aggregates; the static reach code only
  chooses a recipient.

### Application layer (shipped, #7121)

`PlatformMessengerOptions` (section `Messenger:Platform`: `FacebookPageId`, `InstagramAccountId`,
`InstagramUsername`, `PageAccessToken`) — a surface is configured only when **every** part it needs is present.
`IssuePlatformMessengerBindingHandler` (explicit «Підключити»: revokes that surface's older pending code, mints a
new one, returns the deep link; an already active binding is left alone until a message actually supersedes it),
`RevokePlatformMessengerBindingHandler`, `GetPlatformMessengerStateHandler` (the badge projection, with
precedence Active > Failed > awaiting message > revoked > not connected, plus an `Available` flag for an
unconfigured surface) and `PlatformMessengerInboundHandler`, which `MessengerWebhookProcessor` calls **first**,
for an entry whose account id is the configured platform one. A code whose PSID is already active for a
**different** person is rejected, never stolen.

### Send path (shipped, #7121)

`IPlatformMessengerSender` is a port of its own — no `TenantId` — so a platform send can never be mistaken for a
studio one. `MetaGraphPlatformMessengerSender` reads the token from `PlatformMessengerOptions` (nothing is
decrypted) and shares the Graph request/response shaping with the studio sender through `MetaSendApi`. It
refuses, without calling Meta, when the surface is not configured **or** the binding's `PageId` is not the
configured account: a PSID is valid on one Page only, so an operator who changed the account leaves older
bindings undeliverable rather than misrouted.

`MessengerNotificationDispatchWorker` asks for the person's platform bindings **first**
(`NotificationRecipientReach.DeliverablePlatformMessengerBindingsAsync`, keyed on the person alone, most
recently heard from first) and falls through to the studio path only when there is none; `HostChannelReachability`
asks the same function, so the request side and the dispatch side agree on who is reachable.

**A failed platform send does not cost the notification.** Whatever the reason — a dead PSID, an expired platform
token, an outage — the worker still tries the studio Page in the **same attempt** when the person has a
deliverable one there; only when the studio path has nothing to offer does the platform failure become the
notification's own (so «недоступно» is never reported for a person the platform Page could in fact reach).

A new failure reason, `RecipientUnreachable` (Meta error 551, or 100 with subcode 2018001 — **not yet verified on
a live Page**, same caveat as the existing code-10 mapping), is a fact about the recipient: the worker marks the
**binding** `Failed` and the notification `messenger.recipient_unreachable`, and never degrades anything. Because
551 ("this person isn't available right now") may in practice be transient, a `Failed` binding is recoverable by
the person's next inbound message, and shows as «помилка» in settings; if the live check shows 551 is mostly
transient, narrow the mapping rather than the recovery. A rate limit or an outage is not unreachable and leaves
the binding active. There is no platform Page "connection" to mark Degraded or Healthy — its health is meant to be a health
check's, not a state transition. **That check is not built yet**, so a failure that is the Page's (an expired token,
a rate limit) is **logged** per attempt by the worker, and that line is the only trace until one exists. The worker
tries every platform binding the person has, most recently heard from first, before it falls through to the studio
Page.

### Web layer

An actor-only client (working name `IPlatformMessengerConnectClient`: `GetAsync(actorId)`,
`ConnectAsync(actorId, surface)`, `DisconnectAsync(actorId, surface)`) resolving each operation from a fresh
`IServiceScopeFactory` scope (ADR-0014) — compliant from day one, so it needs **no** allowlist entry. It
replaces the first-connected-surface-wins loop of `MessengerConnectClient` for the person-level path, and it
deliberately corrects that client's behaviour of minting a fresh code on every `GetAsync` view. The studio
`IMessengerConnectClient` and its handlers stay registered but unreferenced from settings; check
`OrphanedHandlerGuardTests` when the UI stops calling them.

### Build-time consequences

- `PlatformMessengerBinding` has a `PlatformActorId`, so `EmptinessProbeRegistryCoverageTests` requires it in
  `Covered` or `Excluded`, and `PlatformScopeInvariantTests` picks it up — both expected.
- Domain error keys are string literals in the aggregate, like every other Messenger domain type (the domain layer cannot reference `DomainErrorCodes`); the `DomainErrorCodes.Messenger` constants are for application-layer failures only.
- The partial unique indexes filter on the string status `'Active'`.

### Meta policy — what is and is not established

- Established: an `m.me?ref=` / `ig.me?ref=` flow satisfies "the person opened the conversation"; promotional
  content is allowed only inside the 24 h window; out-of-window sends need an approved tag or a one-time
  notification the person explicitly requested; the One-Time Notification API is not available on Instagram.
- **Not established** (checked 2026-10-07, Meta's policy overview does not address it): whether *transactional
  notifications about a third-party studio's bookings*, sent from FlowOS's own Page, fit an approved tag. Treat
  this as an App Review risk and settle it with the review submission, not by assumption.
- Revocation is FlowOS-side only; Meta offers no call to unsubscribe a PSID.

### Open

1. Which message tag, if any, covers out-of-window booking notifications from the platform Page (App Review).
2. Whether an unrecognised, code-less inbound message gets an auto-reply pointing to Settings.
3. UI work waits for #7117 (it reworks the same FB/IG row into one channel row with an action menu and brand
   icons); the badge/menu spec change belongs in `docs/ui/components/NotificationsSettingsBody/spec.md` after it
   merges.

## `MessengerPageConnection` health — Degraded/Healthy (#5024)

Out of scope for the binding design above, but the closest existing home for it: `MessengerPageConnection`
(the Page-level connection, not the per-person binding this file is about) carries its own
`Connected`/`Degraded`/`Disconnected` status. Until #5024, nothing ever drove a transition into or out of
`Degraded` — the two handlers existed, DI-registered, uncalled — even though the Settings UI
(`MessengerSettingsBody.razor`) already read and displayed `DegradeReason` if it were ever set.

`MetaGraphMessengerSender` now classifies a failed Send API call by HTTP status: `401`/`429`/`503` become
`meta_401`/`meta_429`/`meta_503`, anything else `meta_error` (a JSON error envelope, e.g. Meta's own error
code 10 for "outside window", is still checked first and mapped to its own `MessengerSendFailureReason`
where one applies — the status-based classification only fires for the generic `ProviderError` bucket).
`MessengerNotificationDispatchWorker.ProcessOneAsync` then drives the connection's lifecycle around every
send: a `ProviderError` calls `MarkMessengerPageDegradedHandler` with that code as `DegradeReason`; a send
that gets through calls `MarkMessengerPageHealthyHandler` unconditionally. The other three failure reasons
(`PageNotConnected`, `TemplateNotApproved`, `OutsideWindow`) are precondition failures already caught
before or during the send, not evidence the Page's own token/session misbehaved, so they leave the
connection's health untouched.

Because a `Degraded` connection is still attempted (deliberately — see the worker's own comment), there is
no separate manual "retry" action the way `PractitionerCalendarPullSyncJob`/`TenantIntegration` needs one:
the next successful send against it is the recovery. This mirrors that precedent's shape (classify the
call's outcome, call `Mark*` inline in the caller) but not its Syncing tri-state, which
`MessengerPageConnection` has no equivalent of.

## References

- `docs/architecture/domain/integrations/meta-social-blueprint.md` — a **different** Meta integration
  (Pattern A lead-ads, Pattern B Instagram content posting). Confirmed to contain no Messenger
  identity-binding content; do not conflate the two.
- `docs/architecture/telegram-identity-binding.md` — the pattern this design mirrors.
- `docs/architecture/meta-integration-blueprint.md` — capability scope, consent, audit model this
  specializes.
- `.tmp/flowos/diagrams/modules/Messenger.mmd` — regenerate (`flowos diagram generate Messenger`) once
  the corrected design lands; the current diagram predates it.
