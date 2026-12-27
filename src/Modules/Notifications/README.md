# Notifications Module

Delivery of what the product says to a person, and the list of what needs their action. Bounded context: it reaches other modules only through domain events and its own contracts.

- **`NotificationRequest`** — one intent to tell a recipient something on a channel (in-app, email, Telegram, push). `Requested → Sent | Failed | Undeliverable`; `Undeliverable` is terminal. `INullableTenantOwned`: a class with no studio is addressed to an `actor:` (DEC-366). The delivery gate reads the recipient's preference, the studio's default and the platform floor; Transactional types are always on.
- **`ActionItem`** — an open action for a recipient («Потребує дії»), `INullableTenantOwned` (DEC-361).
- **Preferences** — `NotificationPreference`, `TenantNotificationDefaults` (tenant-owned); `PlatformNotificationPreference`, `PlatformQuietHours`, `PlatformDigestPreference`, `PlatformCountdownPreference`, `PushSubscription` (person-owned, `IPlatformOwned`).
- Delivery is at-least-once: a duplicate email is accepted, a lost alert is not (`docs/architecture/domain-event-outbox.md`).

The rules enforced are `INV-NTF-001 … INV-NTF-011` in `docs/domain/invariants.md`; the events, commands and queries are in `docs/domain/events.md` and `docs/domain/commands-and-queries.md`. Tests: `tests/Unit/FlowOS.Tests.Unit.Notifications.*`, `tests/Integration/FlowOS.Tests.Integration.Notifications.Domain`.
