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

## Channels

Current:
- Telegram
- Email
- Messenger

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

## Architecture Rules

- Trigger notifications from domain/integration events.
- Keep template rendering separate from business decisions.
- Localization at notification composition layer.
- Deduplicate by business event + recipient + channel + template key.
- Track attempts and outcomes for retries and audit.

## Reliability

- Retry policy with bounded backoff.
- Idempotent send orchestration.
- Failure escalation path for persistent delivery failures.

## Preferences and Tenant Settings

- Respect recipient channel preferences.
- Respect tenant-level channel availability.
- Respect quiet-hours policy where configured.

## Example Triggers

- class reminder
- booking confirmation
- payment success
- membership expiration
- reward granted
