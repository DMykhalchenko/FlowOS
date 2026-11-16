# Stuck outbox events (`/platform/outbox`) — page spec

> **D34 (DEC-305, owner 2026-10-13):** stuck domain events are one source of the delivery board; the payload is never shown.

| field | value |
|---|---|
| **Route** | `/platform/outbox` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Outbox/StuckOutboxPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page graded check (DEC-138) — **list read at `PlatformSupport`** (`SupportAdmin`/`PlatformOperator`/`PlatformAdmin`/`PlatformOwner`), same level `/platform/metrics` and `/platform/notifications` use; **requeue at `PlatformAdmin`** (`PlatformAdmin`/`PlatformOwner` only), enforced at the client the same way `/platform/metrics`' payment-funnel section is — a Support/Operator caller never receives a requeue affordance, not merely a UI that hides it. Not a route attribute — see *Required states*. |
| **Archetype** | Tenant-Desktop — flat divided rows grouped by event type, no ring, no facet. See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformDelivery.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../notifications/spec.md`](../notifications/spec.md) — same archetype and unknown-not-zero mechanism, plus the graded read/act split `/platform/metrics` established) |
| **Status** | shipped (#5987's second slice) |

## Purpose

`OutboxDrainer` skips a message after `MaxAttempts` (5) and nothing surfaces it today: a domain event is
silently never handled. #6006 (shipped) raised a `LogCritical` and a `flowos.outbox.poisoned` counter the
moment a message crosses that ceiling — the Loki/Grafana-visible half. This page is the **product-visible**
half feature #5969 also names: an operator lists every currently-stuck message, without database access,
and — Admin only — requeues one.

## Requeue is not a retry button

An ordinary at-least-once retry and an operator-initiated requeue are different operations with different
risk, and the census behind this distinction is recorded in full in
`docs/architecture/domain-event-outbox.md` → *Requeue safety — idempotency census (#6019)*:

- `OutboxMessage.MarkRequeued()` (already shipped, ahead of this page, in #6053) resets `Attempts`/
  `HandledAtUtc` and sets `WasRequeued = true` — a flag an ordinary retry never sets — because a requeue
  deliberately replays a message whose subscribers may already have reached a **terminal** state (`Sent`,
  not merely `Requested`), which an ordinary at-least-once retry's race window does not risk.
- The two safety gaps that made blanket requeue unsafe (#6053: the shared `NotificationRequest`
  pending-only dedup guard; #6054: the five Telegram `StudioAnnouncementHandlerBase` handlers with no
  dedup key at all) have **both shipped** ahead of this page, per the same census. Every registered
  handler is requeue-idempotent as of this spec's writing — re-verify against the census's own "not
  independently verified" footnote before relying on this for a NEW handler type.
- **The operator still sees the subscriber list before acting** (owner ruling, #5987 comment,
  2026-09-21) — the census closing the *known* gap is not a reason to hide what a requeue is about to
  re-invoke; it is why doing so is now honest rather than a false sense of safety.

## Component inventory

Canon vocabulary (`../../component-canon.md`), reusing `/platform/notifications`' vocabulary directly —
same section/row/unknown/retry shapes, `.ox-*` in place of `.nf-*`:

- **Freshness line** (`.ox-fresh`) — «станом на зараз» (no fixed window; this is a live queue, not a
  30-day rollup — same reasoning `/platform/audit` gives for why a queue has no window).
- **Event-type sub-heading** (`.ox-sub-group`) — messages grouped by `EventType`, most-attempts-first
  within a group.
- **Stuck-message row** (`.ox-row`) — one message: subject id (best-effort, see *What is rendered*),
  attempts (`N / MaxAttempts`), age (relative, from `OccurredAtUtc`), last error truncated to one line.
  Tapping a row opens the **subscriber sheet** (bottom sheet on a phone) — the handler types that would
  re-run, per *Requeue is not a retry button* — with the **Requeue** action inside it, never on the row
  itself, so requeue is always a deliberate second step. Support/Operator sees the same sheet with no
  Requeue action (read-only, DEC-138).
- **Requeue confirmation** — the subscriber sheet's own action, not a separate dialog: naming the message
  again, the subscriber list again, a **mandatory reason** («Причина» — «Піде в Аудит», DEC-306 / D34-F4,
  board `PlatformDelivery`) and a single «Поставити в чергу повторно» control that stays inactive until the
  reason is typed. It was «no reason field» until DEC-306 made a reason mandatory for every changing
  action of the operator; the handler refuses a blank one (`platform.outbox.reason_required`) as well.
- **Count tile** feeding `/platform/home`'s work-queue list (page-canon's *Platform home* bullet) — the
  same `Unknown is not zero` mechanism every home-page tile already uses.
- **Empty line** (`.ox-empty`) — «Немає застряглих подій» — the page's good state, no icon.

## Required states

`loading` · `ready` (`known` / `unknown`, same section-level mechanism as `/platform/notifications`) ·
`permission-denied` · `requeued` (transient confirmation on the row just acted on) — page-canon §8.

- **permission-denied** — a caller below `PlatformSupport`. Same shape as every sibling `/platform/*`
  page: an in-page message, never `/error/403`, evaluated before the first data call.
- **loading** — a skeleton per group, same shape as `/platform/notifications`'s `.sk`.
- **unknown** — «Невідомо», a Retry button that reloads the whole list (there is one section here, unlike
  `/platform/notifications`'s two independent ones).
- **empty** — the good state: nothing past `MaxAttempts` right now.
- **requeued** — the acted-on row's sheet closes and the row itself is removed from the list (a requeued
  message is no longer stuck — its `Attempts` is back to 0), replaced by a one-line toast naming the
  event type, not a full reload.

## What is rendered — and what is not

- **Rendered:** `EventType`, `Attempts`/`MaxAttempts`, `LastError` (already a message, never a stack
  trace — `OutboxDrainer.MarkFailed` stores only `Exception.Message`), age (`OccurredAtUtc` relative to
  now), and a best-effort **subject id** — a single GUID-shaped value read out of the stored JSON
  `Payload`, when one can be identified, shown as a plain id with no label claiming which aggregate it
  names (an operator matching it against a support ticket already knows what it is; this page does not
  guess the property's business meaning). **Not every message yields one** — a payload with no
  GUID-shaped top-level property renders no subject id, not a wrong one. This is deliberately generic:
  requiring `Payload` to carry a maintained per-event-type mapping would make this page's own DoD another
  thing a new event type must remember to update, defeating the reason the outbox writes one raw log
  in the first place (ADR-0015).
- **Not rendered, ever:** the raw `Payload` JSON, or any field from it that is not the subject id above —
  no name, no email, no phone, no free-text field of any kind. A message whose event type is known to
  carry personal data (`ICarriesPersonalData`) is exactly as restricted as one that doesn't; the
  restriction is structural (only a GUID-shaped value can surface at all — see *Behaviour*), not a
  per-type allowlist that a new personal-data field could silently bypass.
- **Not audited, the list read:** same reasoning `/platform/notifications`' failures section states in
  full — a queue list of counts and ids carries no personal data (ADR-0022 §2). **The requeue action IS
  audited** — one entry per requeue, `platform.outbox.requeue`, subject kind `OutboxMessage`, no
  `SubjectStudioId` (a message may be platform-scoped).

## Behaviour

- **Data** — `IPlatformOutboxAdminClient` (`src/Web/FlowOS.Web/Platform/`), each operation its own fresh
  `IServiceScopeFactory` child scope (ADR-0014): `ListStuckOutboxMessagesQuery` (messages with
  `Attempts >= OutboxDrainer.MaxAttempts` and `HandledAtUtc == null`) and `RequeueOutboxMessageCommand`
  (Admin only, loads the message, calls `MarkRequeued()`, stages one `OperatorAuditTrail` entry, commits
  both in the SAME `SaveChangesAsync` — the same atomicity `AccountControlHandler`'s five controls
  already use, not a best-effort pair of separate saves).
- **Subject-id extraction** is a pure, generic JSON scan (`OutboxPayloadIdentity`, BuildingBlocks —
  co-located with `OutboxMessage` because it reads the same `Payload` shape the drain does): the first
  top-level property, other than `TenantId`, whose JSON value is either a Guid-parseable string or a
  single-property object shaped `{"Value": "<guid>"}` (the default serialization of a `readonly record
  struct Id(Guid Value)` value object, which is how most aggregate ids in this codebase are typed).
  Never inspects a nested object beyond that one level, never treats a non-Guid string as a candidate —
  the GUID-shape requirement is what keeps this safe against a future event whose first property happens
  to be a name or a phone number, not a per-type allowlist someone has to remember to update.
- **Responsive** — one column at every width, same rule `/platform/notifications` states: designed at
  390px first, the row is the hit area, no hover-only affordance.

## What is NOT here

- No payload viewer, no raw JSON, ever — see *What is rendered*.
- No bulk requeue — one message at a time, Admin-confirmed, per the owner's ruling on #5987.
- No delivery-failure or SMS view — that is `/platform/notifications` (#5988), a sibling page under the
  same feature (#5969).
- No worker heartbeat or integration-failure view — that is `/platform/integrations` (#5989), also a
  sibling, also out of scope here.
- No edit of `MaxAttempts` or of the drain's own schedule — those are configuration, not this page.

## Discrepancies / backlog

- The subject-id heuristic (*Behaviour*) is best-effort by design; a message type whose identifying id is
  not its own top-level property (nested more than one level, or not GUID-shaped) renders no subject id.
  Not a bug to fix here — see the reasoning in *What is rendered*.
- `OperatorAuditTrail`'s own write path on a requeue-triggered replay is the one case ADR-0022's own
  census (`docs/architecture/domain-event-outbox.md`) flags as not independently verified — low risk
  (append-only audit log, not a customer-facing send), carried here rather than duplicated.
