# Privacy request queue (`/platform/privacy-requests`) — page spec

> **D34 (DEC-303, owner 2026-10-13):** a request is steps with a term of 30 days; the deletion opens after all the steps and anonymises the history.

| field | value |
|---|---|
| **Route** | `/platform/privacy-requests` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Privacy/PrivacyRequestsPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — a work queue, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformPrivacy.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../legal/spec.md`](../legal/spec.md)) |
| **Status** | spec-done |

## Purpose

The operator's end of a GDPR request. A person asks FlowOS to export or delete their data — from the
Приватність settings tab, or through the Meta data-deletion callback (#3855) — and until #3860 the
request was written to a table that **no surface read**: `PrivacyRequestStatus` had one value, nothing
transitioned it, and neither event had a subscriber. The product collected a legal obligation and then
lost it.

This page is the smaller half of the fix, and deliberately so. It does **not** erase anything. Whether a
person's history in Booking, Attendance, CRM, Payments and the trust ledger is *erased* or *anonymised*
is an unresolved owner ruling — a sealed attendance record and a trust signal are other people's history
too — and a screen that quietly deleted across five modules would pre-empt that ruling irreversibly. So
the mechanism here is honest about what it is: **a human does the work, and the product records that
they did, who they were, and when.** See [`../../../../architecture/data-retention.md`](../../../../architecture/data-retention.md).

## Why this is not a feed cell

page-canon §6 folds every management **list** into a feed cell by archetype, not audience. This is the
case §6 reserves for stating a reason instead, and it is the *same* reason as its sibling
[`/platform/legal`](../legal/spec.md):

- **There is no shell to put the cell in.** A feed cell is a role-scoped cell in the Стрічка ring, and
  the ring is built from **facets**. `PlatformAdmin` is deliberately not a facet — it is authorization,
  not a hat, and `FlowOSUser` refuses to *wear* it (#2583, DEC-075). A platform administrator signed in
  as a Host would see other studios' people in the **Host's** ring, which is both the DEC-075 confusion
  and a disclosure: these requesters are not that studio's clients.

The second bullet of the legal spec — *"it is a ledger, not a stream"* — deliberately does **not** apply
here, and the difference drives the layout below. This surface *is* a stream with a next move: every
pending row is work someone owes, against a clock. It is a queue, not an archive.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat
divided rows · **Form** (§4a) for the resolve action. No **Plate**, no card-fills, no filter pills, no
Inspector, no table.

- **Header** — «Запити на приватність» + a muted count line: pending first, because that number *is* the
  state of the obligation («2 відкриті · 5 закритих за 30 днів»).
- **Two sections** — «Відкриті» then «Закриті», each a group heading over its rows. Closed rows are
  present but visually quiet; they answer "did I already do this one?" and nothing else.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.
- **Status pill** — `dot + text`, the **dot carries the colour, the text is always `--sumi-2`**
  (the AA rule established at [`../legal/spec.md`](../legal/spec.md): tinted status text measured
  1.55:1 there, and *"never colour alone"* is not satisfied by text nobody can read).
  «Відкрито» (`--sumi-3` dot) · «Виконано» (`--take` dot) · «Відхилено» (`--sumi-4` dot).
- **Age line** — «12 днів» on a pending row. See *The clock* below.

### Row anatomy

```
Відкриті
[ Видалення акаунта · Відкрито ·  12 днів      olena@example.com   Опрацювати ]
[ Експорт даних     · Відкрито ·  3 дні        (акаунт видалено)   Опрацювати ]

Закриті
[ Видалення акаунта · Виконано ·  закрито 8 серпня · Danylo                   ]
                     «стерто з CRM та Booking, відвідування знеособлені»
```

- **The subject's email is load-bearing, not decoration** — it is the only thing on the row that says
  *whose* data to act on. A row for an actor with no surviving account reads «акаунт видалено» rather
  than falling back to a raw GUID: page-canon forbids exposing a technical id, and the id would not help
  anyway. The row is still shown — an account already gone from under an open request is precisely the
  one an operator must not lose track of.
- **The resolution note is shown on a closed row**, wrapped under it. It is what makes the record an
  audit trail rather than a checkbox, and hiding it behind a click would make the trail unread.

## The clock

A pending row shows its **age in days**, and passes a threshold at **30 days** — GDPR Art. 12(3)'s
"without undue delay and in any event within one month". Past it, the row's age takes the overdue
treatment (a `--rose` dot + the word «прострочено» — never colour alone) and the header count says so.
`--rose` is this palette's negative ink (`.flow-inline-message-error`); there is no `--danger` token.

This is the one number on the page that changes what the operator does next, which is why it is on the
row and not in a detail view. It is derived from `RequestedAtUtc` at render — deliberately **not**
stored: a deadline recomputed from the request date cannot drift out of sync with it, and the policy
(one month) may be amended without a migration.

## The resolve action

The row's «Опрацювати» opens an inline **form** (component-canon §4a) under that row — not a dialog, and
not a separate route. The operator is comparing this request against work they just did in a database
client; taking the list away from them to confirm one row is the wrong trade.

- **Two keys, and they are not equals.** «Виконано» is the primary; «Відхилено» is secondary and sits
  apart, because refusing a person's GDPR request is the consequential one.
- **A rejection requires a reason; a completion does not.** The field is one line, required only for
  the refusal path, and the domain enforces it (`privacy.rejection_reason_required`) rather than the
  form alone. The asymmetry is deliberate and is stated in the aggregate: a refusal the person cannot be
  told the grounds for is indistinguishable from silently dropping the request — the exact failure this
  slice exists to end. A completion needs no words because the effect speaks — except for a
  **`DataExport`** row, where the effect is a file, and the domain will not take the operator's word for
  it: completing one shows a required "where was it delivered" link field the domain enforces
  (`privacy.export_artifact_required`, #4533). An `AccountDeletion` completion carries no such field —
  "the data is gone" is the artefact there, and nothing else to point at.
- **Terminal is terminal.** A resolved row offers no action at all; the aggregate refuses a second
  resolution (`privacy.request_already_resolved`), so offering one would be an action that always fails
  — the #2520 defect (a row offered «Скасувати» against an aggregate that refused it).
- **A warning, not a refusal, when the account is already gone (#3921).** Completing an **Account
  deletion** row whose subject account no longer exists — the same signal the row already renders as
  «акаунт видалено» — shows an inline warning in the form: *«Цей акаунт уже видалено — підтвердження
  зараз не дійде до людини»*. This is the delete-then-resolve order the data-retention ruling names as
  still open: `PrivacyRequestCompleted`'s address capture runs when the event is *handled*, strictly
  after the operator resolves, so an account already gone by then leaves the confirmation with nowhere
  to go. The domain accepts the completion regardless — refusing it would leave the request
  **permanently unresolvable**, which is worse than an email that cannot be sent — so the warning
  changes only what the operator sees before they choose «Виконано», not what `Complete()` accepts. See
  [`../../../../architecture/data-retention.md`](../../../../architecture/data-retention.md) → the
  #3921 ruling.

## Export packages (#5986)

Since #4619 a `DataExport` request is answered by a machine, and this queue is only its fallback — but
the queue showed nothing of the machine's work. An operator looking at an open export row could not tell
*building* from *failed* from *built and never sent*, which are three different next moves. A third
section below the two request groups answers that, and only that: **state and metadata, never content.**

- **Where** — a section «Пакети експорту» under «Закриті», same page, same flat divided rows. Not a new
  route: the operator arrives here *from* a request, and a package is that request's machine half.
- **Two groups, because they are two questions.** «Потребують уваги» — a package a human still owes
  something for: **Failed**, or **Built with no delivery verdict for longer than
  `DataExportDeliveryStallTimeout`** (24 h, read from the constant the stall sweep already uses, so this
  page and the sweep cannot disagree about "stalled"), **and whose request is still open**. «Інші» —
  everything else: building, built and within the timeout, delivered in the last 30 days, and a failed
  package whose request an operator has already closed by hand (the failure is history, not work).
  Attention first; within a group, newest request first.
- **Status pill** — dot + text, text always `--sumi-2` (the AA rule above): «Збирається» (`--sumi-3`
  dot) · «Очікує доставки» (`--sumi-3`) · «Завис» (`--rose`) · «Збій» (`--rose`) · «Доставлено»
  (`--take`). «Завис» is the *unswept* case — a Built package past the timeout the sweep has not yet
  failed; once swept it reads «Збій» with the stall reason. Never colour alone: the word is always there.
- **Row facts, in words** — the subject (email, else «акаунт видалено», never a GUID); when it was
  requested; when it was built / delivered; the **failure reason in words** (a key the page has no phrase
  for shows as the raw key, never blank); and, once a link exists, «використань 1 з 5» — a **count**, so
  the operator can tell "delivered and downloaded" from "delivered, never opened".
- **What is never shown** — the delivery token, the delivery link, the artefact key, or anything from
  inside the archive. The link's *state* (uses spent, budget) is metadata; the link itself is a
  credential to a full personal dossier (see the discrepancy on the artefact link above, which is
  deliberately not a working link for the same reason). Section counts from `manifest.json` would mean
  reading the archive, which is a separate, audited read and **out of scope here**.
- **No action.** Executing an account deletion stays in #4538. Re-running a failed assembly is not
  offered: the operator's recovery for a failed package is the manual flow in the request row above,
  which is unchanged.
- **Not audited.** The read spans no tenant (a package is platform-owned, DEC-011 (only its InstructorAssignment part is DEC-031's)) and exposes only the
  subject email the request rows already show, so it takes no `OperatorAuditTrail` entry — the same
  standing as the queue itself. It runs only behind the in-page `PlatformAdmin` gate; a Host reaching the
  route sees the denied state and the client is never called.
- **A failed package read is its own error**, scoped to the section: «Не вдалося отримати пакети
  експорту». The request rows above stay usable, and the section never renders as «пакетів немає» — that
  is a claim, and a failed read makes no claim (*unknown is not empty*).
- **Empty** — «Пакетів експорту немає»: the good state, no call to action. When the queue itself is
  empty **and** there are no packages the whole section is omitted, so the page's own good state stays quiet.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — no requests at all. This is the *good* state and must not read as a failure or an
  error: «Немає запитів на приватність», no call to action, because there is nothing to do and inventing
  a button here would manufacture work.
- **permission-denied** — a signed-in Host reaching the route. Says the platform, not the studio, owns
  these requests; links back to `/me/feed`.

  **This is why the policy is not a route attribute** — the reasoning is `/platform/legal`'s, verbatim
  and for the same router: a failing `[Authorize(Policy = …)]` falls through `Routes.razor` →
  `NotAuthorized` → `RedirectToSignIn` to `/error/403`, so the page never renders and this state is
  unreachable. The page carries `[Authorize]` and evaluates the policy in `OnInitializedAsync` through
  `IPlatformAdminGate` → `IClientPermissionCheck` — the **same** `IAuthorizationService` that backs
  every route attribute (#2723), gating every data call and not merely the render.

## Behaviour

- **Data** — `GetPrivacyRequestQueueQuery`. One page, no pagination: pending is unbounded in principle
  but rare in fact, and the closed tail is windowed to 30 days and capped, because a queue that grows
  forever stops being a queue.
- **Responsive** — one column at every width; the email drops to its own line under 640px rather than
  truncating, since it is the row's identifying field. Actions are ≥44px hit areas.
- **After resolving**, the list reloads and the row moves from «Відкриті» to «Закриті» in place. No
  toast: the row moving *is* the feedback, and it is where the operator is already looking.

## What the person sees

The terminal state must reach the two surfaces that already report status, or this page silently changes
a fact the requester is never told:

- **`PrivacySettingsBody`** — the Приватність tab showed only an open request and fell back to "you may
  request" once resolved, so a completed deletion looked identical to never having asked. It now names
  the outcome and its date.
- **`/data-deletion?code=…`** — the anonymous status page (#3855) said only «зафіксовано». It now reports
  the terminal state too. It still names **nobody**: the caller holds only a confirmation code, so the
  operator's name and the resolution note stay out of that response (the account-existence-oracle rule
  in [`../../data-deletion/spec.md`](../../data-deletion/spec.md) is unchanged).

## Who is told, and when (#3883)

Nobody has to *look* at this page for a request to be seen, and nobody has to remember to be the human
who gets in touch. Both directions travel by outbox consumer, and they are not symmetric:

- **On arrival** — `DataExportRequested` / `AccountDeletionRequested` notify **the platform
  administrators**, by email and in-app. The roster is **role membership**
  (`IPlatformAdminResolver` over the two roles the `PlatformAdmin` policy accepts), never the
  `Platform:Admins` configuration key: that key is the seeder's input and the seeder grants only, so it
  records who was once granted the role rather than who holds it now. Whoever can open this page is
  exactly who is told about it.
- **On resolution** — `PrivacyRequestCompleted` / `PrivacyRequestRejected` notify **the subject**,
  addressed as an actor (a privacy request spans studios, so a tenant-scoped client ref would reach the
  wrong scope or nobody). One notification type per (obligation, outcome), because an export and a
  deletion are different news.
- **The resolution note still reaches nobody but the operator.** The subject-facing handler's payload
  does not declare `Reason` at all, so the field cannot be put into a message by a later edit. A refusal
  says a refusal happened and that a person will explain — the grounds reach the requester as prose
  written for them, which is what the note is not.
- All six types are classified **Transactional** in `NotificationTaxonomy`, i.e. not opt-outable. The
  arrival alert is the mechanism enforcing a one-month legal deadline; an obligation the law places on
  the platform must not be silenceable by whoever happens to hold the role.
- Both notifications are keyed on the **privacy request id**, so an at-least-once redelivery collides
  with the row the first attempt wrote. That is absolute **in-app**, where the uniqueness guard ignores
  status; on **email** it covers a row still awaiting send, so a redelivery landing after the mail went
  out can send a second copy. The alternative — a permanent block — would mean a person whose first
  email failed could never be told at all, so the duplicate is the deliberate side of the trade.

**The three holes #3883 named are closed (#3915).** What closed each, and what is left:

- **A completed deletion now survives the account being deleted after it — but not before it.** The
  address is read when the resolution event is *handled* rather than when the email is sent, so
  **resolve-then-delete** is safe: the address is captured while the account is certainly there, and the
  old window (the width of an email-worker tick) is gone. **Delete-then-resolve is not fixed** — the
  handler runs after the operator resolved, so the account is already gone and the lookup finds nothing.
  **The ordering rule therefore still stands: resolve the request, then delete the account.** Closing the
  other order means storing the subject's address on the request from the moment it is made, which is a
  larger retention footprint and an open ruling — the reasoning both ways is in
  [`../../../../architecture/data-retention.md`](../../../../architecture/data-retention.md).
  The copy that does exist is deliberately narrow: only a completed **deletion** (a completed export
  deleted nothing; a rejection deleted nothing), only the email leg, and the row drops it as soon as
  delivery ends. The in-app copy survives and can never be read, because nobody can sign in to a deleted
  account — email is the channel that carries this message.
- **Delete-then-resolve is not closed either, but it is no longer silent (#3921).** The owner ruling was
  not to capture the address at request time — that trades a whole-life retention footprint for a window
  that already has a cheap answer at the surface where it happens. Instead, the resolve form warns the
  operator, before they click «Виконано», that an `AccountDeletion` row whose account is already gone
  cannot reach its subject — see *The resolve action* above and the #3921 ruling in
  [`../../../../architecture/data-retention.md`](../../../../architecture/data-retention.md).
- **A request alerted into an empty room is alerted again.** A six-hourly sweep selects requests still
  «Відкрито» that nobody has been told about in the last week and alerts whoever holds the role *now*.
  The request records when administrators were **actually told** — never that an attempt was made — so an
  alert that reached nobody leaves the request findable by the next sweep, and granting somebody the role
  tomorrow surfaces it. Two distinct notification types (`privacy.*_pending_reminder`), because «a request
  arrived» is the wrong sentence about a request that has been waiting forty days.
- **Requests created before the consumers shipped are covered by the same sweep**, with no backfill: a
  request nobody was ever told about carries no alert stamp, which is exactly what an untouched old row
  already has. Nothing needs checking by hand after deploy.
- **The reminder does not page anyone daily**, and two separate guards say so. The *cadence* guard is the
  stamp: a request alerted inside the week is not selected at all, so the gap between reminders is a week
  and not a tick. The *idempotency* guard is the correlation key, which carries the reminder's window
  number — a redelivery inside one window collides on the notification module's unique index, while the
  next window gets a key of its own. A single reused key would be refused as a duplicate forever on the
  in-app channel, whose guard ignores status by design, and every reminder after the first would silently
  vanish.
- **At 21 days the sweep escalates instead of reminding** (#4621), once per request. The overdue mark on
  this page appears at 30 days — the day the promise is already broken — so it records a miss rather than
  preventing one; the escalation is the signal that arrives while there is still a week to act. It is a
  distinct pair of notification types (`privacy.*_overdue_escalation`), routed through the same
  platform-admin fan-out as every other platform alert rather than being visible only on this queue, and
  it is guarded by an escalation stamp on the request, so it cannot repeat. The 21 and the 30 are one
  source (`PrivacyResponseDeadlines`), so this page's threshold and the escalation cannot drift apart.
- **It never stops reminding** while a request stays open. The thing being counted down to is a legal
  deadline, and a reminder that gave up before the obligation did would fall silent exactly when it
  matters most.

## «Нагадати простору» (#13553)

Boards `PlatformPrivacy`, `PlatformPrivacyReminded`, `PlatformPrivacyReminderLetter`. The key stands on an open deletion from «Знайдено» until the spaces step is complete, and takes the reason like every step (DEC-306).

- It sends a letter and a notification to the owners and administrators of every space of the account. The person is not written to.
- Once a day, by the Kyiv calendar: after a press the key is held, with «Нагадали сьогодні · знову можна завтра». The spaces step shows when the reminder went.
- A space confirms nothing; «N з M» stays the operator's.
- After a reminder the person cannot withdraw the request (DEC-326: the spaces have been told).

## Discrepancies / backlog

- **No erasure, by design** (**#3878**). The erase-vs-anonymise ruling per module is the blocking
  prerequisite; this surface is what closes the legal exposure in the meantime.
- **The export is automated now (#4619), and this queue is its FALLBACK rather than its path.** A
  `DataExport` request assembles a dossier, stores it, and sends the person a link on its own; the
  request then closes with `ResolvedBy = system:data-export` and `/privacy/export/{packageId}` as its
  artefact reference. **Two consequences for this surface, both visible in the list.** A row can go
  from «Відкрито» to «Виконано» with nobody having clicked anything, so an operator opening the queue
  may find work already done — the resolver name is what says by whom. And the artefact link shown on
  such a row **is not a working link**: it carries no token, deliberately, because this queue is read
  by operators and a tokenised one would be a key to that person's complete dossier for every one of
  them. Following it answers 404, which is the correct behaviour for both readers.
- **When the automated path fails, the row simply stays open** — that is the whole design: the package
  aggregate cannot reach `PrivacyRequest`, so a failed assembly or an undeliverable notification
  leaves the request exactly where it was, in this queue, and the manual flow below is unchanged.
- **The manual flow, still the one an operator uses for a fallback (#4533).** `Complete()` on a
  `DataExport` row refuses without an artefact reference (`privacy.export_artifact_required`), so the
  resolve form asks the operator **where the export was delivered** — a link, shown only on a
  `DataExport` row and required only to complete it, not to reject. The closed row then shows that
  link the same way it shows the resolution note. This closes the shape that would have failed before:
  `Complete()` callable with nothing produced. See the public-copy fix on `Home.razor`/`PricingPage.razor`
  for the other half of #4533.
