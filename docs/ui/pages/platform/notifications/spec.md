# Notifications & SMS (`/platform/notifications`) — page spec

> **D34 (DEC-305, owner 2026-10-13):** the channels of the week and «Не доставлено · 24 год» by recipient, without the message text.

| field | value |
|---|---|
| **Route** | `/platform/notifications` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Notifications/NotificationsOperabilityPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page graded check — **`AuthorizationPolicies.PlatformSupport`** (`SupportAdmin`/`PlatformOperator`/`PlatformAdmin`/`PlatformOwner`, DEC-138), the same level `/platform/metrics` uses (#5990). Read-only: neither section mutates anything, so there is no Admin-only sub-section here the way the payment funnel is. Not a route attribute — see *Required states*. |
| **Archetype** | Tenant-Desktop — a dashboard of aggregate counts, flat divided rows grouped by section (and, within the failures section, by studio). **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformDelivery.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../metrics/spec.md`](../metrics/spec.md) — same archetype and unknown-not-zero mechanism) |
| **Status** | spec-done |

## Purpose

Two operator-visibility gaps feature #5969 names: a studio's notification failures are visible only to
that studio's own Host at `/admin/notifications` (retired as a screen, folded into the feed — see that
page's own spec), so an operator has no cross-tenant view of what is failing; and OTP/SMS issuance
(`PhoneVerificationCode`) has no visibility anywhere. This page is the first cross-tenant reader of either.

## Two independent sections

Same discipline as `/platform/metrics`: each section is its own client call, fetched and failing
independently, so one section's outage never blanks the other (spec → *Required states*).

1. **Delivery failures** — every `NotificationRequest` currently `Status == Failed` (a row that later
   succeeds moves to `Sent` and drops out — `NotificationRequest.MarkSent` clears `FailureCode`, so this
   never double-counts a retried-then-delivered request), within the last 30 days, grouped by **studio,
   channel and failure code**, each row a count and the most recent occurrence. No recipient, no template,
   no message body anywhere on this page — every row is a count, never a subject (ADR-0022 §2: "not
   audited: queue lists that carry no personal data" — this section writes no operator-audit entry for
   the same reason `/platform/metrics`'s counts don't).
   **A recipient with no address on the channel is not a delivery failure (#6412)** — a phone-only client
   has nothing wrong for the platform team to fix, only a channel that was never applicable to them.
   `NotificationRequest.MarkUndeliverable` records that as its own `Status == Undeliverable`, distinct
   from `Failed`, so `PlatformAdminNotificationRepository.ListFailureGroupsAsync`'s `Status == Failed`
   predicate excludes it without any change to this page — the count here now means what the section
   title says, rather than including every phone-only booking alongside genuine transport errors.
2. **SMS** — how many `PhoneVerificationCode` rows were issued in the same 30-day window, across every
   purpose (sign-in/registration, forgot-password, account-key change) and every phone. **Not tenant data**
   (`PhoneVerificationCode` is `IPlatformGlobal` — the subject is a phone, not a studio), so this is not a
   cross-tenant read in the ADR-0022 sense, unlike section 1.

The 30-day window is fixed — no date picker, same reasoning `/platform/metrics` states in full: a window
that can move invites "why did this number change" without an obvious cause.

## Discrepancy — SMS spend is not tracked, and this page does not invent it

The task this page implements (#5988) asks for "SMS count **and spend** per period". Spend cannot be
shown: no code anywhere records a per-message cost. `TurboSmsSender.SendAsync` reads TurboSMS's success
response and discards it; `TurboSmsOptions` carries no unit price; no config key across any stand's
`appsettings*.json` names an SMS rate or currency-per-message. This is a genuine product gap — the same
standing `/platform/metrics`' own spec gives the missing `TenantCreated` event — and it is **recorded**,
not silently worked around: the SMS section shows the issued **count**, states plainly that spend is not
tracked, and points at the provider's own billing as the only place that number currently exists. Adding a
configured per-SMS price (or reading TurboSMS's balance/usage API) is its own, considered task if the
product wants the number here specifically.

A second, narrower gap in the same section: **issued ≠ sent**. `SendPhoneVerificationCodeHandler.IssueAsync`
persists the row before `SendIssuedAsync` calls the provider, so a row exists even when the send throws
`auth.phone_otp_send_failed` immediately after. The count is stated as "codes issued", not "SMS sent", for
this reason — it is an upper bound on billed traffic, not the traffic itself.

## Component inventory

Canon vocabulary (`../../component-canon.md`): **Header** · flat divided rows grouped by section heading
(and, in the failures section, by a studio sub-heading). No Plate, no card-fills, no filter pills, no
table, no Inspector — every row here is a count, nothing is tapped into.

- **Section heading** (`.nf-group`) — same weight as `/platform/metrics`'s `.mt-group`.
- **Studio sub-heading** (`.nf-sub-group`) — the resolved studio name, or, when the name
  lookup failed, «Назва недоступна · 3f2a…» — a localized label (en/uk, `PlatformOperability.StudioNameUnavailable`) plus the first four hex characters of the tenant id, which the operator triages by (owner ruling 2026-11-18, #10735; decoration, never a dependency — same discipline
  `OperatorAuditAdminClient.TryResolveStudiosAsync` already uses: a failed lookup degrades to the id
  rather than failing a page whose evidence is already in hand). Studios are ordered by name, then by
  failure count within a studio (highest first).
- **Count row** — channel + failure code on one line, the failure code in `--sumi-3` beneath the channel
  name (`<small>`), the count in `--num`. No status colour — every row here is a neutral fact, matching
  `/platform/metrics`'s own rule that a fact row is not a status pill.
- **Freshness line** — under each section heading, `--sumi-3`, the window («за 30 днів»).
- **Empty line** (`.nf-empty`) — the failures section's own good state: «Немає помилок доставки за останні
  30 днів», no icon, no call to action.
- **Spend note** (`.nf-note`) — italic, `--sumi-3`, under the SMS count, stating the *Discrepancy* above in
  the operator's own words.

## Required states

`loading` · `ready` (each section independently `known` / `unknown`) · `permission-denied` — page-canon §8.

- **permission-denied** — a caller below `PlatformSupport`. Same shape as every sibling `/platform/*` page:
  an in-page message, never `/error/403`, evaluated before the first data call — see
  `../privacy-requests/spec.md` → *Required states* for why.
- **loading** — a skeleton per section, same shape as `/platform/metrics`'s `.sk`.
- **unknown** (per section) — «Невідомо», a Retry button that reloads only that section, no fabricated
  zero.
- **empty** — the failures section only (SMS always renders a count, even `0`, since a zero SMS count in a
  30-day window is a real, knowable fact — unlike a studio count that has never been computed).

## Behaviour

- **Data** — two independent reads, composed by `IPlatformNotificationsAdminClient`
  (`NotificationsOperabilityAdminClient`, `src/Web/FlowOS.Web/Platform/`): `ListFailedNotificationsForOperatorQuery`
  (Notifications module, `Application/PlatformAdmin/`) and `GetSmsSpendForOperatorQuery` (Platform module,
  same folder). Each resolves its handler from its own fresh `IServiceScopeFactory` child scope (ADR-0014).
  Studio names are resolved afterward, as decoration, via `ITenantRepository` — a third, best-effort call
  that never fails the section it decorates.
- **Responsive** — one column at every width, same rule `/platform/metrics` states: designed at 390px
  first, the row is the hit area, no hover-only affordance. From tablet width the content column stays
  ≤ 720px rather than stretching.

## What is NOT here

- No per-row action: nothing is retried, resolved, or dismissed from this page. A considered retry
  affordance for a stuck notification is `/admin/notifications`'s own retired-screen spec's *Dropped*
  section — a Notifications-domain decision, not a fold of this dashboard.
- No SMS spend figure (*Discrepancy*, above).
- No recipient, template, or message body — this is a count surface, not a delivery log.
- No worker heartbeat or integration-failure data — that is `/platform/integrations` (#5989), a sibling
  page under the same feature (#5969), not a section folded in here.
- No stuck-outbox view or requeue — that is `/platform/outbox` (#5987), also a sibling, also out of scope
  here; #5987's own comments record why requeue additionally needs #6019 before it can ship.

## Discrepancies / backlog

- SMS spend (above) — needs a configured per-SMS price or a TurboSMS usage-API read, either its own task.
- "Issued" over-counts billed SMS traffic by however many sends the provider itself rejected (above) — an
  exact billed count would need TurboSMS's own delivery-report webhook, which does not exist in this
  codebase today.
- Reached from `/platform`'s «Розділи» list («Сповіщення та SMS», #6930); until then it had no inbound link and
  this spec did not say so.
