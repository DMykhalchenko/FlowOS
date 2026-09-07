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
