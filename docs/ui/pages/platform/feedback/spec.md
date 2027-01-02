# Feedback queue — page spec

> **«Звернення» (D52-X41, DEC-425, #11550):** `/platform/feedback` is now the operator's queue of support conversations of people and spaces — page `Platform/Feedback/SupportInboxPage.razor`, boards `PlatformInbox`, `PlatformInboxPerson`, `PlatformInboxPersonTask`. This spec below describes the **earlier queue**, which stays at **`/platform/feedback/legacy`** (page `FeedbackQueuePage.razor`) while an old feedback with its own reply channel (Telegram, e-mail, none) is open; a feedback from the signed-in form (channel `Conversation`) is a thread of the new queue and is not here. The new page is described next; the legacy queue is removed in its own PR when none is open.

## «Звернення» (`/platform/feedback`)

- **The queue.** One row per support thread: who (a space by its name, a person by first name and the initial of the surname, never a contact), «людина · простір», the age of the last message, the state, and the last line («Ви: …» when the operator wrote it). Chips «Нові N · Чекають відповіді N · Люди · Простори · Закриті»; a second press of the chip that is on returns to the open queue. A search field narrows the loaded rows by name and text. The state is read off the thread — `нове` (the operator has not written), `чекає відповіді` (the counterpart wrote last), `відповіли` (the operator wrote last) — and only `закрито` is stored. The last, quiet row «Відгуки до 26.11 · N відкритих ›» leads to the legacy queue while N > 0.
- **The thread** (right at 1440 px, in place of the list on a phone): the facts «Від кого», «Розмова» (a space's thread says who sees it), the messages oldest first (the operator's as «Name · Підтримка FlowOS»), the reply field, the required «Причина» and the keys «Відповісти · Завести задачу · Закрити». The operator opens the conversation and nothing else — no bookings, no payments.
- **A complaint (#14135, DEC-460; board `PlatformInboxReport`).** A person reports a message, or the other side of a conversation, from the chat; it is written into their support thread. While it is the last word of the thread the row reads «людина · скарга на повідомлення», «Скарга: «…»» and the card's eyebrow is red: «Скарга · нове · 5 хв тому». The card adds the fact «Скарга» (the reason, whom it is about by the full name, the kind of the conversation) and the ONE message complained about, with «з розмови відкрито лише це повідомлення». Its conversation is never opened, and an erased message reads «Повідомлення видалено.».
- **Every act carries a reason** (at least ten characters, DEC-425 item 4) that goes to the Audit and never to the counterpart; the keys are inactive without it, and the entry is written before the act (ADR-0022). «Закрити» sets the thread's closed time; the counterpart's next message opens it again. «Завести задачу» keeps the number of the FlowOS issue on the thread (a feedback's linked issue, #6969, the same mechanism) and shows «Задача · FlowOS#N ›» in place of the key.
- **States.** loading · empty (the good state: «Немає звернень») · ready · error · permission-denied (the in-page `PlatformAdmin` gate, as the legacy queue).
- **Not here (a later part of the layer):** «Передати простору» and the rows «Відгук» of a thread that began as a feedback — they need the form's report linked to its thread.

---

# The earlier feedback queue (`/platform/feedback/legacy`)

> **D37 (DEC-322, owner 2026-10-13):** a type, the screen, TraceId; a reply by the message's channel; a hand-over to a space only by the person's tick.

| field | value |
|---|---|
| **Route** | `/platform/feedback` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Feedback/FeedbackQueuePage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states*. DEC-138 grades this (read: Support, change status: Operator); the graded roles are not in code yet (#5977), so this page enforces `PlatformAdmin` until they are |
| **Archetype** | Tenant-Desktop — a work queue, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformFeedback.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../conversion-leads/spec.md`](../conversion-leads/spec.md)) |
| **Status** | spec-done |

## Purpose

A `FeedbackSubmission` is a public, unauthenticated message left through the `/feedback` form (#4153) — a
bug report, a suggestion, a reaction. Until #5981 it was captured, announced to the admins once, and then
lost: no queue, no state, no way to say «we looked at this». A message nobody replied to was
indistinguishable from one nobody read.

This page is the other half — a place an operator takes a message into work and closes it, so the list
says which messages still need someone.

**Statuses are `New → In progress → Resolved`** (owner ruling on #5966, 2026-09-21). The original wording of
the issue said «answered / dismissed»; that was superseded, and a message that needs no reply is simply
resolved. There is no reopen: a resolved message that turns out to matter is a new message.

**No re-alert sweep**, same ruling as the conversion-lead queue: a message has no legal deadline, and
pushing an unread one onto the privacy queue's cadence would invent urgency the product has no evidence
for.

## Why this is not a feed cell

Same reasoning as its sibling [`/platform/conversion-leads`](../conversion-leads/spec.md): `PlatformAdmin`
is authorization, not a facet, so there is no shell in the Стрічка ring to put this cell in (DEC-075).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat divided
rows · plain action keys per row. No **Form** (the one free-text control is the issue-link line-field below — a flat §4a line-field, not a form), no **Plate**, no card-fills, no
filter pills, no Inspector, no table.

- **Header** — «Відгуки» + a muted count line: «N відкритих» (New + In progress).
- **One section.** Resolved messages drop off this screen, as they do on the lead queue. Showing resolved
  history is a separate decision (the lead queue's own follow-up is #5982) and is not made here.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.
- **Age line** — «3 дні» since submission. No overdue treatment.

### Row anatomy

```
[ Оксана · oksana@example.com                         3 дні    Нове        Взяти в роботу  Вирішено ]
[ «Кнопка запису не працює на iPhone, після тапу нічого не відбувається…»  Показати повністю        ]
[ Анонімно                                            9 днів   В роботі    Вирішено                 ]
```

- **Sender line** — name and email when given, «Анонімно» when neither is. Both are optional on the form,
  so an absent one is omitted, never shown as an empty field. The email is load-bearing (it is who to write
  back to), never truncated, wraps under 640px.
- **Message** — the reason the row exists, so it is the row's body, not a tooltip. A long message is shown
  **cut** — its first four lines, at most 240 characters, ending «…» — with a «Показати повністю» key
  (≥44px hit area) that restores the whole text in place («Згорнути» cuts it again). The cut is made on the
  text by the page, **not by a CSS line clamp**: Blazor Server cannot measure rendered lines, so a
  clamp-based key would be offered for a message that still fits and would toggle nothing (found on the
  first live run at 1440px). The key therefore exists exactly when the text differs; a short message shows no
  key. Line breaks in the message are kept.
- **Status** — a text label (`Нове` / `В роботі`) beside the age, never colour alone. `New` carries the
  stronger weight, `In progress` the muted one.
- **Issue link** (#6969, `process/project-management/feedback-triage.md`) — under the message, one line.
  Unlinked: a plain key «Прив'язати задачу» (≥44px). Linked: «Задача #123», a text link to that issue in the
  FlowOS repo, plus a «Змінити» key. The key swaps the line for **one flat line-field** (numeric, `inputmode`
  numeric, 16px so iOS does not zoom) with «Зберегти» / «Скасувати» beside it, in the row — no dialog, no
  dock (this page has none). Only the number is entered: the repo is always the product repo. Empty save
  clears the link. Offered on `New` and `In progress` rows only; a resolved message has left the queue.
- **Actions act immediately, no confirmation and no note field**, same reasoning as the lead queue — there
  is nothing to type and nothing owed to the sender:
  - `New` → «Взяти в роботу» (primary) and «Вирішено» (secondary — a message that needs no work can be closed
    straight away).
  - `In progress` → «Вирішено» (primary).

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — nothing open. The *good* state: «Немає відкритих відгуків», no call to action.
- **permission-denied** — a signed-in Host reaching the route. Same reasoning and back-link as
  `/platform/conversion-leads`: the platform, not the studio, owns these messages (a submission names no
  tenant — `FeedbackSubmission` is deliberately actor-less and tenant-less).

  `[Authorize]` + an in-page `IPlatformAdminGate` check in `OnInitializedAsync`, not a route-level policy —
  a failing `[Authorize(Policy = …)]` would fall through to `/error/403` before this state could render.

## Behaviour

- **Data** — `GetOpenFeedbackSubmissionsQuery`, oldest first. One page, bounded at 200 — the form is public
  but low-volume, the same bound as the lead queue.
- **The card and the chips (#7586 layer 5, board PlatformFeedback).** Over the list: chips «Усі · Нові N · У роботі N · Помилки · Скарги · Ідеї» (the second is the in-work and planned messages together). A row names what it is and where («Помилка · Оплата заняття») before its age and state. The card's eyebrow reads «Помилка · № 17 · 6 дн. · Нове», its title is the message as a quote (the whole text sits under it when it is longer than the quote), and its rows are «Від кого», «Екран» with the short build, «TraceId» and «Передати простору» (allowed by the tick, or handed over); then «Відповідь» — a field that answers through the channel the sender chose, absent when they asked for none — and the keys «Відповісти», «Передати простору» (only with the tick, only once), «Взяти в роботу», «Вирішено», «Прив'язати задачу». The old rows from before the type existed show none of the new rows. The table layout of the board (columns що·де / від кого / текст / стан) and the platform tree's counts are the frame's, not this page's.
- **Commands** — `LinkFeedbackSubmissionIssueCommand` (set or clear the linked issue number; audited as
  `platform.feedback.link_issue`, no `ResolvedBy`), `StartFeedbackSubmissionCommand` (`New → In progress`) and
  `ReplyToFeedbackSubmissionCommand` (#7586 layer 3: answers the sender through the channel they chose — their e-mail, or the platform Telegram bot when they are bound; refused when they asked for no reply, audited as `platform.feedback.reply` without the text, the time kept as `RepliedAtUtc`) and
  `HandOverFeedbackSubmissionCommand` (#7586 layer 4: passes the message on to the space it is about — only when the sender ticked it on a form opened from that space, once, audited as `platform.feedback.hand_over` against the space; the space's hosts get the text, the number, the screen and the `TraceId` in-app and by e-mail, never the sender's name or address, and a space with no host account refuses it) and
  `ResolveFeedbackSubmissionCommand` (`New | In progress | Planned → Resolved`). Only `Resolve` records the acting
  operator and the time (`ResolvedBy` — a `PlatformActorId?`, #6022 — / `ResolvedAtUtc`, required); `Start`
  records the status alone — see *Discrepancies / backlog → Who took it*. A transition from a state that does not allow it fails with a typed domain error
  (`feedback.invalid_transition`); a second operator acting on a row the first already changed sees that
  message, not a silent overwrite.
- **Responsive** — one column at every width; actions drop below the message under 640px. Actions are ≥44px
  hit areas.
- **After acting**, `Start` re-renders the row in place with its new label and actions; `Resolve` removes the
  row. No toast: the change *is* the feedback, and it is where the operator is already looking.

## Home page

`/platform` gains one row under «Черги»: **«Відгуки» → `/platform/feedback`**, count = open messages
(New + In progress), never «needs attention» (no deadline). The row is added here, in the PR that builds
the queue, exactly as [`../home/spec.md`](../home/spec.md) requires — an absent queue is absent, not zero.
The page renders the shared `PlatformBackLink` in its header (also defined in the home spec).

## Discrepancies / backlog

- **Graded roles** — until `PlatformOperator`/`SupportAdmin` are wired (#5977), reading and changing status
  are both `PlatformAdmin`. The DEC-138 split is a follow-up, not a gap here.
- ~~**Operator audit trail** — writing each change to the operator audit log waits on #5971~~ — **#5971
  shipped, and #6022 wires it here**: `Start`/`Resolve` each write an `OperatorAuditTrail.StageChange`
  call (`platform.feedback.start`/`.resolve`, its own audit subject kind) in the same unit of work as the
  status change. `ResolvedBy`/`ResolvedAtUtc` still live on the aggregate too — the audit trail is the
  durable log, the aggregate fields are what this page reads to render the row.
- **Who took it** — «В роботі» records the status, not which operator took it. If two operators need to see
  who holds a message, that is a new field and a new decision.
- **Resolved history** — not shown; see *Component inventory*.
