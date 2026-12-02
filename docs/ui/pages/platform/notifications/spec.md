# Notifications & SMS (`/platform/notifications`) — page spec

> **D34 (DEC-305, owner 2026-10-13):** the channels of the week and «Не доставлено · 24 год» by recipient, without the message text.

| field | value |
|---|---|
| **Route** | `/platform/notifications` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Notifications/NotificationsOperabilityPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page graded check — reading is **`PlatformSupport`** (`SupportAdmin`/`PlatformOperator`/`PlatformAdmin`/`PlatformOwner`, DEC-138); «Повторити зараз» and «Відкинути» are **Admin** and above, checked again in `PlatformNotificationDeliveryClient` before any handler is resolved. Below Admin the card shows the facts with no reason row and no keys. Not a route attribute — see *Required states*. |
| **Archetype** | Operator console (boards `Platform*`): the channel cards, a table, and the card of the chosen row (`PlatformSplit` / `PlatformCard`). **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformDelivery.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../metrics/spec.md`](../metrics/spec.md) — same archetype and unknown-not-zero mechanism) |
| **Status** | implemented (#7559) |

## Purpose

DEC-305 (D34-D1, D34-D2) and DEC-306, owner 2026-10-13; built in #7559. The operator sees how each channel did this week and what failed in the last day, by recipient, without the text of any message. They can put a failed delivery back for one more attempt, or set it aside. Either action needs a reason, and the reason goes to the audit.

## Sections, each fed by its own read

Each read fetches and fails on its own, so one outage never blanks the others. The stuck domain events stay on `/platform/outbox`, fed by their own source (K6); the two routes share the board.

1. **The channel cards of the week** (D34-D1), in the board's order:
   - **SMS** — the sign-in codes issued in the last seven days (`PhoneVerificationCode`), with the price estimate «≈ N ₴» (`IPlatformWeekClient.GetSmsAsync`, `ISmsPriceSource`). There is no delivered share: TurboSMS's delivery report is not read, so issued is not sent (see *Discrepancies*).
   - **Telegram, Push, E-mail** — the notifications requested in the window (`GetChannelWeekForOperatorQuery`): the count, the share delivered (sent ÷ sent + failed with no attempt coming; none when nothing ended — unknown is not zero), and the most frequent failure code among those, in words.
2. **«Не доставлено · 24 год»** (D34-D2) — `ListUndeliveredNotificationsForOperatorQuery`: deliveries currently `Failed` in the last day that no operator discarded and that were not erased, newest first, at most 200, from every space and from none (DEC-366). The columns:
   - **Коли** — the Kyiv time of the failure.
   - **Канал** — the channel.
   - **Що · кому** — the type (`INotificationLabelResolver`) and the recipient masked (`RecipientMask`: «••• 90 11», or «o•••@domain»).
   - **Причина** — the failure code in words (`DomainErrorLocalizer`; an unknown code reads «інша помилка»).
   - **Далі** — «спроба N · ще спробуємо», or «не повторюємо».
3. **The card of the chosen row**:
   - **Кому** — the mask, and «учень простору «X»» for a space's student.
   - **Канал**.
   - **Спроби** — the count and what next.
   - **Помилка** — in words, with the provider's code under it.
   - **Якщо не вийде** — «лишиться в «Актуальне»»: the in-app record is not touched.
   - **Причина** — a mandatory reason, then the note, then «Повторити зараз» and «Відкинути». Both keys are inactive without a reason.

## The actions

- **«Повторити зараз»** puts the delivery back to `Requested` for one more attempt now. The dispatcher resolves the address again, since a corrected number or a re-linked bot is the usual reason to ask. A web push whose lines were already dropped cannot be retried (`notification.retry_content_gone`). A retry beside a newer pending request for the same key is refused (`notification.duplicate_request`).
- **«Відкинути»** stamps `DiscardedAtUtc`, and the row leaves the list. The row stays `Failed`, so every other reader, the recipient's own delivery line included, still reads it as a failure.
- **Only a delivery the dispatcher has given up on** (`WillRetry` false) can be acted on. A row still being retried shows its card with the reason field and keys inactive and the line «Ми ще повторюємо…» (`notification.retry_pending`). The dispatcher may load such a row in the same instant, and the row has no concurrency token.
- Each action raises an event with the operator and the reason. `NotificationRetriedByOperatorAuditHandler` / `NotificationDiscardedByOperatorAuditHandler` write the audit entry from the outbox (`platform.notifications.retry` / `.discard`, subject `NotificationRequest`). After the action the card closes, the confirmation stands above the list, and the list is read again.
- **No read-audit entry**: the page shows each recipient masked, and ADR-0022 §2 does not audit a queue list of masked rows. The opaque `actor:` / `client:` reference never leaves the server-side client.

## Required states

`loading` · `ready` (each section independently known / unknown) · `empty` · `permission-denied` — page-canon §8.

- **permission-denied** — a caller below `PlatformSupport` gets an in-page message, never `/error/403`, evaluated before the first read.
- **loading** — a skeleton per card and per table row, at their final size.
- **unknown** — a card reads «Невідомо», which reads again on a press; the table shows «Невідомо» with «Повторити». Never a fabricated zero.
- **empty** — «За останні 24 години все дійшло.»

## Responsive

- From 1024 px the table and the card stand side by side (`PlatformSplit`). Below it the table is the screen, and a picked row's card takes its place with «До списку» above it.
- On a phone the table keeps Коли, Що · кому and Далі.
- The cards are two per row below 1024 px and four from it.

## What is NOT here

- No message body, no template parameters, no unmasked address.
- No «наступна о 14:52» and no attempt ceiling («з 5»): the next attempt time is not stored, and the ceiling lives in each dispatch worker. The board's «спроба 3 з 5» reads «спроба 3 · ще спробуємо».
- No «замінено e-mail»: there is no fallback from one channel to another to report.
- The stuck domain events and their requeue are `/platform/outbox`.

## Discrepancies / backlog

- **SMS delivered share** — the board draws «98,9 % доставлено» on the SMS card. It cannot be measured without TurboSMS's delivery report, and «issued» over-counts billed traffic by the sends the provider rejected. The card shows the count and the price estimate only.
