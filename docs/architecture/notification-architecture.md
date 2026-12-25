# Notification Architecture

Trace ID: TRC-NOTIFICATION-ARCH-001

## Core Concepts

- Notification: business-triggered delivery intent.
- Message: channel-specific rendered payload.
- Template: reusable content pattern with placeholders.
- Channel: delivery medium.
- Recipient: target identity/contact endpoint.
- DeliveryAttempt: single send attempt with outcome.
- Campaign: grouped multi-message communication flow.
- ActionItem: a notification with an open action for its recipient — type, recipient, a reference to the subject, deadline, status `open / done / expired`, `INullableTenantOwned` — the tenant is empty for a person with no studio (DEC-203, D14-H7 as amended by DEC-361). It is the source of «Потребує дії»; the inbox shows a closed one as an informational row.

## Channels

Current:
- Telegram — `TelegramNotificationDispatchWorker` polls `Requested`/retry-eligible rows and sends via the Telegram Bot API; resolves `actor:<guid>` (a person — the only form staff can be addressed by) or `client:<guid>` (resolved through to the person behind it, #2671) to the same underlying binding.
  When the studio has no binding for the person, or the row has no studio, the worker sends through the person's own binding to the **platform** bot, the Telegram they signed in with (#12203, D52-X63g), with the same templates. The request side (`HostChannelReachability`) asks the same question through `NotificationRecipientReach.DeliverablePlatformTelegramChatAsync`, so neither can request a Telegram the other would not deliver to. A platform bot with no token reaches nobody.
- Email — `EmailNotificationDispatchWorker` polls and sends via SMTP (`SmtpEmailSender`); needs no app and no connecting step, so it is the only channel that works before a person has linked anything.
- Messenger — `MessengerNotificationDispatchWorker` delivers via the Meta Graph API to a person's bound Facebook/Instagram identity (`MessengerIdentityBinding`), through the studio's connected page (`MessengerPageConnection`); constrained by Meta's 24h messaging window (requires an approved message tag outside it) and by Meta App Review approval of the page for messaging — see [Messenger — the channel with a delivery window](#messenger--the-channel-with-a-delivery-window-3710) below. Distinct integration pattern from the Lead Ads / Instagram-posting patterns in `meta-social-blueprint.md` — same provider, unrelated data flow and OAuth scopes.
- InApp — no dispatch worker; requests are read directly off `NotificationRequest` by `PersonalNotificationsClient` for the Notifications Center, with no external transport or send step.

Future:
- SMS/Viber
- Push

### Messenger — the channel with a delivery window (#3710)

Unlike Telegram and Email, Messenger delivery is not available on demand: Meta permits a Page to
message a person freely only for **24 hours after that person's last message to it**. Outside that
window a send is allowed only when it declares a **Message Tag** — a fixed Meta-defined enum
(`MessengerMessageTags`) for qualifying, non-promotional updates.

Consequences that shape the rest of this document for this channel:

- Delivery can fail for reasons a retry cannot fix, so `MessengerNotificationDispatchWorker` records
  `messenger.page_not_connected`, `messenger.outside_messaging_window` and
  `messenger.template_not_approved` instead of a single generic code — each names a different remedy.
  They are **not** marked non-retryable, because that flag would not be honoured: `GetDueForDeliveryAsync`
  re-polls on `Status == Failed && RetryCount < maxRetryCount` and never reads `WillRetry`, so a row
  claiming "no further attempt" would be retried anyway and the notification centre (#3672) would be
  showing the person something false. Genuinely terminal failures need a change in this module.
- The **tag**, not the clock, is what the dispatcher can pre-check. `MetaGraphMessengerSender` posts
  `messaging_type: MESSAGE_TAG` on every send, so a tag Meta does not recognise fails inside the window
  as surely as outside it, and a recognised one crosses the window — which makes a local
  `LastMessageAtUtc` comparison unable to change any outcome. `messenger.outside_messaging_window` is
  therefore reported only where it is actually observed: Meta's own error 10.
- The Page gate is the **binding's own Page**, not any Page on that surface. A studio that reconnects on
  a new Page leaves bindings naming the old one, and a tenant-wide lookup would pair the old Page's URL
  with the new Page's token.
- A tenant with no connected Page fails only its own Messenger requests; the same notification's
  Email/Telegram/InApp siblings are dispatched by other workers from other batches.

#### The template catalogue (#3864)

Messenger copy is FlowOS's own — Meta hosts no message text — so it lives in the platform-level
`Messenger:Templates` configuration section, one catalogue for every tenant (DEC-064: one shared Meta
App). Each entry carries the copy per locale and the Meta **Message Tag** that entry qualifies for:

```jsonc
"Messenger": {
  "Templates": {
    "booking.confirmed": {
      "MessageTag": "CONFIRMED_EVENT_UPDATE",
      "Text": { "en": "Your booking is confirmed!", "uk": "…", "uk-UA": "…" }
    }
  }
}
```

Resolution mirrors the Telegram resolver: exact locale → language → `en`. Because `en` is the last step
of that chain, a template without it resolves to nothing for any locale it does not name explicitly.

**A key is matched verbatim, and that is where this goes wrong.** The registry looks up the
`TemplateKey` the notification carries, with no normalisation — so the catalogue must use the spelling
the *handler* requests, not the tidy one a reader would write. Today that means `booking.confirmed`,
`booking.host_notified` and `telegram.waitlist.promoted`, the last keeping a `telegram.` prefix that
looks like a mistake and is not (`NotificationTaxonomy` registers it under that name, and renaming it is
delivery-affecting). The same mismatch in the opposite direction once left a booking confirmation
undelivered on every tenant — see `TelegramMessageTemplateResolver`'s own note.
`MessengerTemplateCatalogueGuardTests` pins both the required keys and that prefix.

The tag matters as much as the copy: it is what carries a message past Meta's 24h standard-messaging
window, and Meta penalises a Page for off-purpose tags. All three launch templates are updates about a
specific class the person signed up for, so all three are `CONFIRMED_EVENT_UPDATE` (owner ruling,
2026-08-11). `HUMAN_AGENT` is reserved for a human replying and must not be used for automated sends.

Both a bad tag and missing `en` copy are deployment mistakes rather than runtime ones, so they are
validated **on startup** (`MessengerTemplateOptionsValidator` + `ValidateOnStart`) instead of surfacing
one undelivered notification at a time. An empty catalogue stays valid — most environments do not use
the channel, and failing their startup over it would be the validator causing the outage it prevents.

Note that a configured catalogue does **not** by itself send anything: the channel is switched on
per-handler, by adding `NotificationChannel.Messenger` to that handler's `Channels` array — this was
deliberately withheld while Meta App Review was outstanding for the messaging permission. Approval landed
2026-08-11, and `BookingHostNotifiedNotificationHandler` (#3680) is the first requester wired to it.

## Architecture Rules

- Trigger notifications from domain/integration events.
- Keep template rendering separate from business decisions.
- Localization at notification composition layer.
- Deduplicate by business event + recipient + channel + template key; an ActionItem is unique per tenant + recipient + type + subject reference.
- An ActionItem is created by the handler of a domain event and closed by a resolution event or its deadline; it stores a pointer to the subject, never the subject's state. Modules reach it only through events and BuildingBlocks contracts.
- Track attempts and outcomes for retries and audit.

## Reliability

- Retry policy with bounded backoff.
- Idempotent send orchestration.
- Failure escalation path for persistent delivery failures.

## Preferences and Tenant Settings

- Respect recipient channel preferences.
- Respect tenant-level channel availability.
- Respect quiet-hours policy: the recipient's own window, else the sending tenant's default, else the
  platform floor (`PlatformQuietHoursDefault`, 22:00-07:00 UTC — DEC-005) when neither is configured.
- **What the window holds, and what passes through it (DEC-267, #7457).** Only `Critical` bypasses the window; the
  category plays no part, so a `Transactional`/`Normal` receipt (e.g. `booking.confirmed`) is held like any other
  Normal type — pinned by `QuietHoursPassThroughTests`. A person may let kinds **through** their own window
  (`PlatformQuietHours.PassThrough`, flags, default none): `ClassStart`, `ClassChange` (replacement, cancellation,
  move, changed terms), `DeadlineReply` (an invitation, hall offer or request awaiting an answer) and `Message`.
  The key→kind table is `QuietHoursPassThroughMap`; a key in no kind is always held. It changes only the moment of
  delivery — never the category, the opt-out right or `Mandatory`. The enum is persisted by number: append-only.
  Not built here: reminding a deadline that falls inside the window before it starts (needs a deadline producer),
  and the settings screen (#7460).

## Example Triggers

- class reminder
- booking confirmation
- payment success
- membership expiration
- reward granted

## D42 delta (DEC-336…DEC-339, owner 2026-10-13, #7610)

- **Matrix.** «Вхідні» and «Потребує дії» always; push for what does not wait (one `Push` channel with a `tag`, depends on D22); Telegram / Messenger as a mirror; e-mail only the mandatory by default — the 136 `Email.*` keys are classified mandatory / not and the optional ones are off by default and switchable in «Сповіщення»; SMS only a code and the link of a paid guest booking.
- **Letter shell** (`EmailLetterComposer`): a table of details, one button, the footer with the reason and the requisites from `PricingCatalogueOptions.Merchant`; the sender name «{Простір} через FlowOS» at `no-reply@flowos.ua`; «Це не я» in the new-sign-in letter after DEC-295.
- **Telegram.** Up to two inline buttons; a destructive action is confirmed as a second step in the bot with a check that the `telegram_id` is bound to the account of the booking; new callbacks «Взяти місце» and «Маршрут».
- **Text.** One reminder of non-payment (`payment.client_checkout_abandoned`; the `_final` key is removed); uk and en for every key; the language is the person's.

### The message catalogue — one source (#7621, DEC-336 items 1–2)

A letter is **one row in three places that must agree, and a test keeps them agreeing** (`MessageCatalogueTests`, `NotificationPreferenceMandatoryTests`):

| Part | Where | Held by |
|---|---|---|
| key + whether it is **mandatory** (`Transactional`) or not (`Operational`) | `NotificationTaxonomy` (Notifications.Domain) — the only place a key is classified | every `Email.<key>.Subject` letter is registered, or the build fails |
| text, **uk and en** | `Email.<key>.Subject` / `.Body` (and `.Body.Templated`) in `SharedResource.resx` / `.uk.resx` | the two files carry the same `Email.*` keys, none empty |
| the letter's mood (how it looks) | `EmailLetterMoodMap` | every registered key with a letter has a mood |

**E-mail is off by default for every non-mandatory key** (#7622, DEC-336): `NotificationClassification.IsOffByDefaultOn(Email)` is true for any opt-out-able category, so the delivery gate (`RequestNotificationCommand`) refuses an Email request with no explicit choice — *before* the studio default, which cannot switch on a letter the person never asked for — and `NotificationsSettingsBody` shows that toggle off. An explicit stored choice of either value is kept, and so is a `Daily` digest cadence (an explicit choice about e-mail). Other channels keep their own default. The exceptions, on without being switched on (`NotificationTaxonomy.IsEmailOnByDefault`): the «Шукаю» match letters (D52-X63r) and the reply-deadline reminder (`notifications.reply_deadline_reminder`, #13505 — no settings row, so it cannot be switched off yet).

A key that is not registered falls to the `Operational` default, which a person may switch off — so an unregistered billing or privacy letter would be a mute switch on something mandatory. Hence the join above. A **mandatory key has no switch**: `SetNotificationPreference` refuses to disable it on any channel (tested for every mandatory key, not a sample), the delivery path ignores a stored preference for it, and the settings page renders no menu for a `Transactional` row.

**Classified mandatory by DEC-336:** the data letters (`privacy.*`) and the Pro subscription's notices to its owner (`platform.subscription.*`, all ten — #4631 had four of them `Operational` and six unclassified; the owner's ruling supersedes it). **Not decided here:** the channels column of the catalogue (a key's channels live in its handler today) and e-mail off-by-default for the optional keys (their own task).
