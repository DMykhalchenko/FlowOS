# Notifications (`/admin/notifications`) — page spec

Board: `canvas/NotifSettings.html`, `canvas/MsgCatalog.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D22 + D24 (DEC-262, owner 2026-10-13):** the manual send of a template through a channel (`SendNotificationSheet`) is replaced by a message in a conversation; «Шаблони» are drafts of the text.

| field | value |
|---|---|
| **Route** | `/admin/notifications` — **a redirect, not a screen** |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Notifications/NotificationsPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=notifications`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) — **Host only**, as the screen was |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Повідомлення» (renamed from «Сповіщення» #6266) · page-canon §6 |
| **Status** | **retired as a screen (#2514, epic #2473)** — the fifth surface folded after the `/admin/*` exception was abolished. |

## What this route is

**Nothing renders here.** `/admin/notifications` redirects to the **«Повідомлення» cell** (renamed from «Сповіщення» #6266) of the Стрічка ring — **Host facet only**, as this page was. The fold must not quietly widen who can see, or send, a studio's client notifications.

## The read that never had a bound

This is the fold that **bounds a query that had no bound at all.** `GetPendingAsync` takes **no page arguments** — every pending notification the tenant has ever accumulated, in one query, into one grid. Every other list in the `/admin/*` inventory was at least offset-paged; this one was not paged in any sense. That is right for the **background delivery sweep** (which wants everything outstanding) and wrong for a **screen**.

The cell reads a **90-day window** instead (`GetTenantNotificationsInWindowQuery`), and the sweep keeps its own unbounded read.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list **pending** requests | the **drum**, on the «зараз» axis, with **every status**: **requested above** (what the studio still owes its client), **sent and failed below** as history. Failed is not the same as sent, and the row says which. Status is what *places* the row — so the source must not filter by it. |
| show a raw recipient ref | **a name.** The grid printed `client:8f3a…`; the cell resolves it through the CRM by-ids read (#2506). *A row that says `client:8f3a…` names nobody.* An unresolvable ref (a deleted client, or a non-client `actor:` ref, #2325) keeps its raw ref rather than going blank — better a technical string than a lie about who was contacted. |
| show a raw template key + enum status | **localized labels.** The template's own `AdminResource` label key — the one the send form already used — is reused rather than a parallel key set invented. |
| the **send form** (inline on the page) | **Removed (#7450 slice 3, D24-C3):** a message is written from the client's card, in a conversation (`/me/notifications/c/new`); the cell keeps no send trigger. |
| **retry** a failed request | — see *Dropped*, below. |

## Dropped, on purpose and on the record

- **Per-row retry.** The retired grid rendered a status column with a retry affordance in its template. The cell's rows are **read-only**: a requested notification is delivered by the **background sweep**, not by the operator, and a *failed* one needs a considered answer (does retry mean re-request? re-queue? does it respect `retry_count`?) that belongs to the Notifications domain, not to a fold PR. Recorded here rather than quietly lost — what a fold costs is exactly the thing that gets forgotten.

## Discrepancies / backlog

- The **Email channel has no dispatcher** (#1967), so an Email request rests `Requested` forever and sits above «зараз» indefinitely. That is honest — it *is* undelivered — but once #1967 ships, its rows will settle like Telegram's.
- Anything else about the notifications surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
