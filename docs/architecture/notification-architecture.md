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
