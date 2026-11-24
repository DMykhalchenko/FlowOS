# Conversations, the Write Contract, Live Signals and ActionItem — Design Note for Chain A

Trace ID: TRC-CONVERSATIONS-LIVE-SIGNALS-001
Issue: #7829 (chain A, step A0) · Parent epic: #7633
Chain A steps this unblocks: A1 #7448 · A2 #7449 · A3 #7452 (+ #7453) · A4 #7349 · A5 #7454 → #7455 · A6 #7459 · A7 #7329
Status: **accepted with amendments** by the owner on 2026-10-16 — the answers are `docs/ui/redesign/decisions-D24-inbox-conversations.md` section 5b (ids `D24-A0-1…5`, `D24-Q7/Q8/Q12/Q13/Q15`) and are folded in below; two of them replace what this note first proposed (section 3.2). A second set of owner answers (to QA's five questions, 2026-10-16: `D24-A0-6/7/8`, a revised `D24-Q7`, `D24-Q8` and `D24-A0-4`) is folded in too. What is still open is in section 9. Reviewed by QA and by Tesseract/Zenbook before any code of A1–A7 (owner, 2026-10-16).

## Purpose

Chain A adds one new module (`Conversations`), the contracts in `BuildingBlocks`, one aggregate in
`Notifications` and one Web singleton. Each step is its own issue, and each issue says what it builds; none says
how the four fit together. This note does that once — boundaries, types, invariants, events, the order of the
steps — so that the first line of code in A1 does not decide something A3 must live with.

It does **not** restate what the owner has already decided. Those decisions are cited by id; the sources are the
accepted ADRs and the D22 / D24 decision documents (table below). Where two of them disagree, or a decision
leaves a hole, that is section 9 — a question with a recommendation, not a quiet choice.

Every statement about the code was measured on `origin/main` on 2026-10-16; the commands are in the notes at
the end of each section.

## 1. What is already decided (cited, not repeated)

| Decision | Source |
|---|---|
| `Conversations` is a new module, named so because `Messenger` is the Meta integration | ADR-0025 item 1, DEC-262, D22-Q1 |
| A conversation is owned by its participants — an aggregate with **no scope marker** and a `Person \| Space` discriminator, like `SlotOwner` | ADR-0025 item 2, D24-OWN |
| The right to write is a **contract**, not an event; `Conversations` does not consume `TeacherEdgeEstablished` / `RelationshipChannelRevoked`. ADR-0025 item 3 says *one* contract; **D24-A0-1 makes it two** (platform, tenant) and `Conversations` chooses — the ADR still reads «one», see Q16 | ADR-0025 item 3, D24-K1, D24-K2, **D24-A0-1**, #7448 |
| On behalf of a space only the owner and the administrators write; the author is always stored and shown | ADR-0025 item 4, D24-I4, DEC-257 |
| A person with no account has no conversation | ADR-0025 item 5, D24-K3 |
| Live signals are data-free, in-process broker + PostgreSQL LISTEN/NOTIFY backplane; no UI hub; lost signals are not replayed; the backplane does not make several replicas possible | ADR-0026, D22-L1…L6, D24-K4 |
| Initial signal kinds: `ActionItemChanged`, `InboxChanged`, `SlotChanged`, `ConversationMessage` | D22-Q3 |
| `ActionItem` is the source of everything that needs a decision; `NotificationRequest` informs | D22-R1, #7349 |
| Measure the drain delay of `OutboxDrainWorker` before promising «live» | D24-K8, ADR-0026 consequences |
| The basis follows the kinds of the two parties and the bases never compete; both sides may write while a basis exists, otherwise `conversations.no_basis`; a teacher who is also a host has two threads with one student | D24-A0-2, D24-Q12, D24-Q13 |
| Erasure removes only the erased person's part of a thread, which becomes read-only; messages up to 2000 characters after trim; two DECs (`Conversation`+`Message` without a marker; `ActionItem` as `INullableTenantOwned` with `NULLS NOT DISTINCT`) | D24-Q7, D24-Q8, D24-Q15 |
| Event recipients are added as **new fields only**, by the module that owns the event; «live» is about five seconds and A3 measures p50/p95 (above 2 s: wake the drain from `NOTIFY` on outbox insert, as its own task, not a shorter interval) | D24-A0-4, D24-A0-5 |

## 2. How the four parts fit

```mermaid
flowchart LR
    subgraph Modules["Domain modules (reference BuildingBlocks only)"]
        BK[Booking]:::m
        AT[Attendance]:::m
        PY[Payments]:::m
        CV[Conversations]:::new
        RL[Relationships]:::m
        CR[CRM]:::m
        NT[Notifications<br/>ActionItem]:::new
    end
    OB[(outbox, ADR-0015<br/>drain every 5 s)]
    subgraph Web["Web — the composition root"]
        H1[outbox handlers<br/>event → ActionItem]
        H2[outbox handler<br/>event → signal]
        LS[ILiveSignals broker]:::new
        UI[components: re-read on signal]
    end
    BK & AT & PY & CV -->|domain events| OB
    OB --> H1 --> NT
    OB --> H2 --> LS
    NT -->|ActionItem events| OB
    LS -->|"{kind, refId}"| UI
    UI -->|ordinary query, every access check| NT & CV
    CV -.->|"IPlatformWriteBasis (BuildingBlocks)"| RL
    CV -.->|"ITenantWriteBasis (BuildingBlocks)"| CR
    classDef new fill:#fff,stroke:#2f6f3a,stroke-width:2px
    classDef m fill:#fff,stroke:#888
```

The only synchronous cross-module calls in chain A are the dotted ones: `Conversations` asks `Relationships` or
CRM — through a contract in `BuildingBlocks` each, and **it** chooses which by the kinds of the two parties
(D24-A0-1, D24-A0-2) — whether a message may be sent, **before** it is stored. Everything else is an event handled
in `Web`, because `Web` is the only project that references every module.

### Edge table, checked against the derived graph

`.tmp/flowos/diagrams/module-dependency-graph.mmd` (regenerated 2026-10-16): every domain module has exactly one
outgoing edge, to `BuildingBlocks`; `Web` references every module. So:

| From | To | Through | New edge? |
|---|---|---|---|
| Conversations | BuildingBlocks | `IPlatformWriteBasis`, `ITenantWriteBasis`, the people-of-a-space contract (Q21), privacy contracts | yes, the module's only edge |
| Relationships | BuildingBlocks | implements `IPlatformWriteBasis` | no |
| CRM | BuildingBlocks | implements `ITenantWriteBasis` | no |
| Notifications | — | `ActionItem` addresses a person with Notifications' own `RecipientRef`; it needs nothing new from the kernel | no |
| Web | Conversations | handlers, queries, components | yes |
| any module | `ILiveSignals` | **none** — it is a contract in `BuildingBlocks` and an implementation in `Web`; no module publishes a signal | no |

`TeacherEdgeDeliveryReadGuardTests` stays untouched: nothing outside `Relationships` references the edge events,
and `Conversations` never will (ADR-0025 item 3). INV-REL-007 already names `Conversations` as a sanctioned
reader of `IsChannelOpen`, and the reader is `Relationships`' own implementation of `IPlatformWriteBasis`.

## 3. Contracts in `BuildingBlocks`

The **split** of the write basis into two contracts is the owner's decision (D24-A0-1); the names and exact shapes below are A1's to settle in review. They follow the style of the existing contracts in
`BuildingBlocks.Application` (`IProEntitlementQuery`, `ICrmLinkedClientIdsResolver`, `IPersonalDataSubjectResolver`):
a direct query, never an event — a message is not stored on an asynchronous reaction.

### 3.1 `ConversationParty` — it lives in the module, not in the kernel

`Person(PlatformActorId) | Space(TenantId)` is a `readonly record struct`, the same shape as `SlotOwner`
(Scheduling), `SubscriptionSubject` (Platform) and `ConnectionOwner` (Payments). *The first version of this note
put it in the kernel, because the contract «has to name it». That was wrong, and A1 showed why: the two write-basis
contracts take plain ids (`PlatformActorId`, `TenantId`), so nothing in `BuildingBlocks` has to name a conversation
party.* It was built where it belongs — in `Conversations.Domain.ValueObjects` (A2, #7837). The contracts are in
`BuildingBlocks.Application/Platform`, next to `ICrmLinkedClientIdsResolver`.

### 3.2 The write basis — two contracts, chosen by `Conversations`

*This section replaces the first version of the note, which proposed one `ICanWriteTo` implemented in
`Relationships` that would call CRM. The owner decided otherwise (D24-A0-1) and the reason is visible in the code:
`Relationships` references `BuildingBlocks` only, and «is this person a client of that studio» is CRM's knowledge.*

```csharp
// BuildingBlocks.Application — implemented by Relationships (reads TeacherStudentEdge.IsChannelOpen)
public interface IPlatformWriteBasis
{
    // Symmetric: the order of the two actors carries no meaning — either side may write (D24-Q12).
    Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken ct);   // Open | Revoked | None
}

// BuildingBlocks.Application/Platform — implemented by CRM
public interface ITenantWriteBasis
{
    // Is this person a CRM client of this studio, with an account (DEC-153)?
    Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken ct);
}
```

`ICrmLinkedClientIdsResolver` is **not** extended (D24-A0-1): it maps an actor to the client ids of *all* tenants,
returns no tenant, and its empty answer means «Unknown», not «no» — the wrong shape for a yes/no per studio.

**`Conversations` decides which basis applies** — in its Application layer, as a small policy that returns the
`WriteDecision` the aggregate takes as an argument (4.2):

| Pair of parties | Basis | Asked of |
|---|---|---|
| `Person`–`Person` | platform only | `IPlatformWriteBasis` — allowed when `ChannelState.Open` |
| `Space`–`Person` | tenant only | `ITenantWriteBasis` — allowed when the person is a linked client |
| `Space`–`Space` | none | refused |

The bases never compete (D24-A0-2). Both contracts shipped in A1 (#7835) in exactly the shape above, each on an existing query. A teacher who is also a studio's host has **two** threads with one student —
a personal one and a studio one — and neither can be rescued by the other basis (D24-Q13).

**Both sides may write while a basis exists** (D24-Q12): a student answers and also starts a conversation, with no
consent and no «first reply» step. The policy is therefore asked on **every** send, whichever side sends. When the
basis is gone — a revoked channel (terminal, INV-REL-007) or a client no longer linked — the thread stays readable
and a new message is refused with **`conversations.no_basis`**. Nothing is cached on the conversation.

A CRM client with **no account** is never a `Person` party, so it cannot form a pair at all; the bulk «Написати
записаним» orchestration skips and counts such clients before any send (D24-K3).

A1 is therefore **two contracts and two implementations** (Relationships, CRM). The owner allows the CRM half to be
a separate PR in the same task if it does not fit one. CRM already exposes a cross-tenant read by linked actor
(`GetByLinkedActorAcrossTenantsAsync`, #2659); the tenant-scoped read `ITenantWriteBasis` needs is **not checked
here** — A1 finds out whether an existing query serves or a new one is needed.

«Is this author an owner or administrator of that space» (DEC-257) is a different question — see Q1.

### 3.3 `ILiveSignals`

```csharp
public enum LiveSignalKind { ActionItemChanged, InboxChanged, SlotChanged, ConversationMessage }
public readonly record struct LiveSignal(LiveSignalKind Kind, Guid RefId);          // no data, by ADR-0026
public enum LiveSignalScopeKind { Actor, Tenant }
public readonly record struct LiveSignalScope(LiveSignalScopeKind Kind, Guid Id);   // Actor(PlatformActorId) | Tenant(TenantId)

public interface ILiveSignals
{
    ValueTask PublishAsync(LiveSignalScope scope, LiveSignal signal, CancellationToken ct);
    IDisposable Subscribe(LiveSignalScope scope, Func<LiveSignal, Task> onSignal);
}
```

The kind is not persisted, so the enum may grow freely; on the `NOTIFY` wire it travels as its name. A signal
carries a kind and a reference and **nothing a person could be identified by**: the component re-reads through the
ordinary query, where rights and privacy are checked in one place (ADR-0026 item 2).

## 4. The `Conversations` module

References `BuildingBlocks` only. New `DbContext` and migration; the outbox interceptor is registered
open-generic, so the module's events are delivered without further wiring (`AGENTS.md` → Architecture Rules).

### 4.1 Aggregates

- **`Conversation`** — aggregate root, **no scope marker**. Two distinct `ConversationParty` values, stored in a
  canonical order so that «A with B» and «B with A» are one pair; **one conversation per unordered pair** (Q3).
  Holds the read mark of each party. Because the pair is unique and `Message` is a separate root, **two first
sends at once (or a double press) race on get-or-create**: a unique index on the canonical pair, a retry in the send
handler when the insert loses, and `ConversationStarted` raised only by the insert that won.
- **`Message`** — **its own aggregate root**, not a child collection of `Conversation`: a thread grows without
  bound and is read a page at a time, and loading it through the root would make every `MarkRead` pay for it.
  It carries `ConversationId`, the **author** (`PlatformActorId`, always stored, always shown — D24-I4), the
  party it was written on behalf of, the body and the send time. It is immutable in v1 (Q8).
- **Read state** — per party, a «read up to» mark on the `Conversation`; unread is computed, not stored. For a
  `Space` party the mark is shared by the owner and the administrators (Q2).

### 4.2 Invariants and typed errors

Error keys carry the owner's prefix **`conversations.`** (D24-A0-7; the uk and en sentences are the table in D24 5b, and go into the resx with A2's code; the repository uses both singular and
plural prefixes — `payment.` 103 uses, `schedule.` 78, `booking.` 65, `relationships.` 57 — so neither breaks a
convention). Two kinds of check, kept apart because the domain cannot call an async contract (`AGENTS.md`:
«Application orchestrates; domain decides»):

**Enforced by the aggregates** (synchronous, on values the handler passes in):

| Invariant | Error key |
|---|---|
| Exactly two distinct parties, never `Space`–`Space` | `conversations.invalid_parties` |
| A message is not empty, and is at most **2000 characters after trim**, a character being a Unicode **text element** (`StringInfo.LengthInTextElements`: 👍 and a family emoji count as 1); a second limit of **8000 UTF-16 units**, with the same key, stops composite sequences from inflating the text. The column is `text` with no length — the domain checks (D24-Q8). Tests: 2000 × 👍 passes, 2001 does not | `conversations.message_empty`, `conversations.message_too_long` |
| The writer is one of the two parties (for a space: the party it writes on behalf of) | `conversations.not_a_participant` |
| The send was **allowed** — `Conversation.Send` takes the already-computed `WriteDecision` and refuses a `Refused` one with `conversations.no_basis`. This stops a refusal from being stored; it does **not** stop a caller that passes `Allowed` without ever asking — the type system cannot. That half is held by a **test**: the send handler is the only caller of `Conversation.Send`, and a handler test with fakes of the two contracts proves they are consulted and that `Refused` stops the send | `conversations.no_basis` |
| A thread with an erased participant is read-only (D24-Q7): a send into it is refused with **`conversations.participant_deleted`**, **checked before `no_basis`** | `conversations.participant_deleted` |

**Enforced by the send handler, before the aggregate is called** (they need I/O):

| Check | Through | Error key |
|---|---|---|
| The pair may exchange messages | the policy of 3.2 → `IPlatformWriteBasis` / `ITenantWriteBasis` | `conversations.no_basis` |
| The author is the owner or an administrator of the space they write for (DEC-257) | `ISpaceAuthority` (Q1) | `conversations.author_not_authorised_for_space` |

Domain refusals are `InvalidOperationException` with these dot-namespaced keys. Every key needs a localized
sentence in both resx files, or it becomes the next #7759.

### 4.3 Events

| Event | Raised when | Carries |
|---|---|---|
| `ConversationStarted` | first message of a pair | ids, the two parties |
| `MessageSent` | a message is stored | `ConversationId`, `MessageId`, author, recipient party — **never the body** |
| `ConversationRead` | a party advances its read mark | ids, party |

`MessageSent` names a person, so it implements `ICarriesPersonalData` (`BuildingBlocks.Domain.Privacy`), like
`WaitlistPromoted` does.

**Consumers of `MessageSent` (outbox, #9400):** the live signal (`ConversationMessageOnMessageSentHandler`, data-free) and the web push
(`ConversationMessagePushHandler`, owner ruling 2026-11-03, D22-M1). The push goes to the person written to, or — for a message to a space —
to each of the space's owner and administrators (DEC-257), never to the author, and only to a person with a push device. Template key
`conversations.message_received` (Operational/Normal, so a person may mute it for themselves), channel `WebPush` only — no e-mail, a message is
not a mandatory letter. **It shows who writes and what (D52-X30, owner 2026-11-24, #11384):** the title is the sender — «Марія · Простір Дихання» when a space writes — and the line is the start of the text, one line, at most 120 characters, read from the conversation's read model (`IMessagePushContent`) because the event never has the text (ADR-0026 item 2 is about the live signals, not the push); the two lines ride on the notification row as `PushTitle` and `PushBody` and are dropped with the captured address once delivery is over, so a copy of what a person wrote does not outlive the push or the author's erasure. When the text cannot be read the push goes by its template. The row is not for the bell: the bell's list and badge do not read the templates of messages (`NotificationTaxonomy.MessageTemplateKeys`); the entrance of messages is the envelope with the unread counter and «Повідомлення». No «hide the text» switch yet (owner). The tag is the conversation (a newer push replaces the older) while the notification's
correlation key is the message. The team chat is not this event: it pushes only on an @-mention.

**Mentions in the team chat (#9400, DEC-397 item 6, owner 2026-11-03).** A `TeamMessage` stores `MentionedActorIds` (`uuid[]`, never null; the empty array is «nobody») — the ids the author chose from
the chat's members, **never parsed out of the text**. `TeamConversation.Post` makes them canonical (each once, never the author, at most `TeamMessage.MaxMentions` = 20, else
`conversations.team_too_many_mentions`); `PostTeamMessageHandler` keeps only people who are members NOW (a student, a stranger or a teacher who left is dropped, not an error, so the message still
goes). The id rides on `TeamMessagePosted.Mentions` (null on an event stored before the field, which is nobody). **Consumers of `TeamMessagePosted`:** the live signal
(`TeamMessagePostedSignalHandler`, data-free) and the push (`TeamMentionPushHandler`): a `WebPush` row, template `conversations.team_mention`, to each MENTIONED person who is still a member and has
a device — never the author, the sender and the start of the text as the push shows them (D52-X30, as above), tag = the chat, correlation = the message, no e-mail. The rest of the team hears nothing. Erasure: `ClearMentionsOfAsync` clears the mentions the
person made (their messages are redacted) and removes their id from what others wrote of them. The participant's own setting of the team chat is the next layer.

### 4.4 Privacy and tenancy

- A message body is personal data of both participants. The module takes part in the privacy framework that
  already exists (`ICarriesPersonalData` and `IErasesPersonalData` in `BuildingBlocks.Domain.Privacy`,
  `IPersonalDataSubjectResolver` in `BuildingBlocks.Application.Privacy`).
- **Erasure (D24-Q7, answered):** erasing one participant (D38-D1) erases **only that participant's part** — the
  texts of their messages become «Повідомлення видалено», their name «Видалений обліковий запис»; the counterpart's
  messages stay with the counterpart; the thread becomes read-only and a send is refused with
  `conversations.participant_deleted`; for a studio thread the rule is the same. A
  person's own messages are part of «Забрати копію даних».
- **Tenant rule** (ADR-0025 consequences): a space reads **by participant** — `Space(tenantId)` — never by a global
  query; INV-PRIV-003 is a read-contract test (the «Кому · N людей» list returns no names to anyone but the owner
  and administrators).
- **`Message` is a second marker-less aggregate root** and takes its scope from its own `Conversation` (D24-Q15).
  `AGENTS.md`: «a new marker-less aggregate needs a DEC entry naming it and a row here in the same change»;
  DEC-262 names `Conversation` only. The owner's answer is **two DECs**, numbered after DEC-359 (359 is the highest
  today): (1) `Conversation` and `Message` without a tenancy marker, the participant a discriminator
  (person \| space, like `SlotOwner`), plus the register row — **A2 starts with it**; (2) `ActionItem` as
  `INullableTenantOwned` with a `NULLS NOT DISTINCT` key — **A4 starts with it** (5.3).
- The register row for `Conversations…Conversation` already exists in `AGENTS.md` («not built yet», ratified by
  DEC-262 / ADR-0025). A2 changes the words «not built yet» and nothing else there;
  `PlatformScopeRatificationGuardTests` is satisfied by the DEC that is already written.

## 5. `ActionItem` (Notifications)

The aggregate is specified in #7349 (type, recipient, subject reference, deadline, `VisibleFrom`, open / done /
expired; unique per tenant + recipient + type + subject; a closed item never reopens). This section covers what
the issue leaves to the implementer.

### 5.1 Who creates and closes it

`Notifications` cannot reference `Booking`, `Attendance` or `Payments`, so the handlers live in `Web`
(`IOutboxEventHandler`, which is **not** generic; its idempotency is part of the contract — delivery is
at-least-once). The events that exist today (checked in `*/Domain/Events`):

| Item | Created by | Recipient | Closed by |
|---|---|---|---|
| mark attendance | `ActOccurrenceOpened` — carries `ExpectedEndAt`, so `VisibleFrom = ExpectedEndAt` with no call to Scheduling | the class's leader — **not on the event today**; D24-A0-4 has Attendance add it as a new field; until then the handler reads it from Scheduling (`Web` may) | `OccurrenceSealed` / `OccurrenceAbandoned` (they carry the occurrence), and — for a mark made early — **`ParticipantMarkedPresent` for a student** (it already carries the `OccurrenceId`, the role and the subject). `AttendanceMarked.OccurrenceId` (D24-A0-4, #7849) is set only on the marks an occurrence republishes **at seal**, when the item is closed by `OccurrenceSealed` anyway; a per-booking mark has none (Q11) |
| refund owed | `PaymentRefundOwed` — carries `TenantId`, `PaymentId`, `OrderId`, `Reason`; D24-A0-4 has Payments add **`PayerActorId`** (and keep `TenantId`) | the space's owner and administrators — the subscriber **in Notifications** resolves them through a `BuildingBlocks` contract that Platform implements (D24-A0-6, Q9, Q21); the **payer** gets no `ActionItem` but an entry in «Події» («повернення очікується») | `PaymentRefunded` |
| take the seat | `WaitlistPromoted` — carries `ClientId` and `PromotionExpiresAtUtc` (the deadline) | `RecipientRef.ForClient(ClientId)` — the event knows the CRM client, not the person | `WaitlistPromotionExpired`; or `BookingConfirmed`, matched on the **client and `SlotId`** — it carries no waitlist `EntryId`, its tenant is `TenantIdOrNull` (reading `.TenantId` throws `booking.tenant_id_not_applicable_for_platform_subject` for a platform subject) and its client is `ClientIdOrNull` |
| payment awaiting | **no event exists** | — | — |

**New fields on an event record must be optional, with a default** (D24-A0-4: «only new fields, nothing changed or removed»): events are stored as JSON in the outbox, and a row written before the change has no such field — `BookingConfirmed(…, bool IsDiscountedTrial = false)` is the precedent. A required field would fail to deserialise a message that is still waiting for its handler. Each is a small PR in the module that owns the event.

**Who resolves recipients (D24-A0-6):** Notifications, not `Web` — `ActionItem` lives there. The event type itself is Payments' and Notifications may not reference it, so the reading of this decision that fits the boundaries is: a thin `Web` handler translates the event into a Notifications **command** carrying the tenant and the payer, and the command's handler in Notifications asks the contract for the people of that space. (An interpretation — the owner's text does not say how the event reaches Notifications.)

The handlers in this table are **A4's** (#7349's second criterion), not A6's; A6 only needs them to exist. The last row is why **A7 (#7329) cannot start before chain C's #7323** (the due date of an unpaid booking as an
event): there is nothing to hang the item on.

### 5.2 Reading

`GetOpenActions` takes **recipient refs**, plural, and is not scoped by the reader's tenant claim — the
personal-inbox rule of #2673, which is already how `NotificationRequest` (an `ITenantOwned` entity) is read:
`GetNotificationsByRecipientQuery` takes refs and **no `TenantId`**. `ActionItem` follows that precedent; it is not
a new reading of the tenancy invariant. D24-Q15 (2) records the type choice as a DEC. **One gap that precedent does not close:** an item addressed to a space's administrator is read by that person's
refs, so an administrator **removed** from the space would keep seeing the tenant-level items already created for
them (Q9 covers only one added later). Platform raises no role-removal event today, so closing on an event is not
available without a new one (Q14). `TenantScopeGuard` applies on the other path — a host acting through a
tenant context — and there is no EF global query filter in `Notifications` (no `HasQueryFilter` in the module or
in `BuildingBlocks`) that the personal read would have to bypass. The reader's refs are the actor ref plus one client ref per CRM client linked to the
actor, across tenants — which is exactly what `ICrmLinkedClientIdsResolver` returns. That is why a person with a
studio-less account and a client of two studios sees one list.

### 5.3 The tenancy problem (decided: D24-Q15 (2))

#7349 says `ITenantOwned`. Today every `ActOccurrenceOpened` carries a non-null `TenantId`, so the first three
rows work. But chain C's #7393 introduces an occurrence **for a class with no studio** (`hostSubject`), and a
solo teacher's «mark attendance» item then has no tenant to belong to. The kernel already has the answer for
«a studio only sometimes»: `INullableTenantOwned` (DEC-109, `ScheduleSlot`). The owner decided it (D24-Q15 (2)): `INullableTenantOwned`, because a person with no studio has no tenant. `INullableTenantOwned` has four implementers today (`ScheduleSlot`, `Booking`, `Enrollment`,
`LearningPath`), so the type is established practice.

**One consequence must be designed in, not found later:** the uniqueness key «tenant + recipient + type +
subject» now has a NULL tenant for a studio-less item, and a PostgreSQL unique index treats NULLs as distinct —
at-least-once redelivery would insert a second item. The index must be `NULLS NOT DISTINCT` (PostgreSQL 15+; the
repository pins `postgres:16-alpine`) or the key must coalesce the tenant. The pinned `Npgsql.EntityFrameworkCore.PostgreSQL`
10.0.2 exposes it — `IndexBuilder.AreNullsDistinct(false)` is in the package's own documentation — but nothing in `src/`
uses it yet, so A4 is the first user and its migration needs a test that a second item with a NULL tenant is refused — the owner asks for the same as an integration test: a redelivered event produces **one** row (D24-Q15 (2)). The recipient is part of the key, so
Q9's «one item per administrator, all closed by one event» works.

### 5.4 The expiry worker

Closing by deadline needs a periodic worker. A new worker must be covered by
`WorkerHeartbeatCoverageGuardTests`; the LISTEN loop of section 6 is another one.

## 6. Live signals

### 6.1 Latency — measured from the code, not yet from the system

`OutboxDrainWorker.DrainInterval` is **5 seconds** (`BuildingBlocks.Infrastructure/Outbox`). A signal produced by
an outbox handler therefore reaches a component up to five seconds after the commit, plus the handler time.
That is the honest meaning of «live» today: **within about five seconds, not instant**. D24-K8 asks for the
measured number before the word is promised; A3 measures the end-to-end delay on a running host and puts it in
its PR. The owner's rule (D24-A0-5): the interface does not promise «instantly»; A3 measures **p50 and p95**; if p95 is
above **2 s**, the drain is woken from `NOTIFY` on insert into the outbox — **not** by shortening the interval — as a
separate task after the measurement (Q4, answered).

**Measured (A3, PR #7836, `LiveSignalLatencyTests`: the real host, the real `OutboxDrainWorker`, a row written into the outbox, the time to the signal at random phases of the cycle; 30 samples, one idle host):** p50 **3.11 s**, p95 **4.91 s**, max 4.92 s, min 0.03 s. **p95 is above 2 s, so the owner's rule applies** — D24-A0-9 asks for the drain to be woken from `NOTIFY` on insert, with `DrainInterval` as the safety net, done when p95 is at or below 2 s on the same measurement; filed as #7839.

### 6.2 Who may subscribe

The broker is a singleton and accepts any scope. A component must therefore **never pass an id it was given**:
subscription goes through a per-circuit facade in `Web` — **scoped**, not a singleton — that supplies the signed-in
actor's own `ActorId` and, for a host or administrator, the tenants they hold — nothing else. A signal arrives on
the broker's thread, so a component must hop onto its circuit with `InvokeAsync` before `StateHasChanged`, and the
facade unsubscribes on dispose (a leaked subscription holds a dead circuit alive). Without this, the data-free design still leaks
*that something happened to someone else*.

### 6.2a Which scope each signal goes to

A3's tests need this table; it follows D22-L2 («by `ActorId`, and by `TenantId` for host screens»):

| Kind | Published to | Resolved from |
|---|---|---|
| `ActionItemChanged` | `Actor` of the recipient | the item's `RecipientRef`; a **client** ref is resolved to an account with `IPersonalDataSubjectResolver` `(tenant, clientId)` → actor — no account, no live signal (the row appears on reload); a **space** ref goes to the `Tenant` scope of that studio (#8467) |
| `InboxChanged` | `Actor` of every recipient of the new event | same |
| `ConversationMessage` | `Actor` of the recipient when it is a `Person`; `Tenant` of the space when it is a `Space` (every administrator's screen) — **and the sender's side**: the author's `Actor` (their other tab or device) and, for a message written for a space, that space's `Tenant` (the other administrators see who wrote it arrive). The signal carries the **conversation id**, nothing else (#7459) | the message's recipient party, `OnBehalfOf` and `Author` |
| `SlotChanged` | `Tenant` of the slot (host screens) and `Actor` of each person holding a booking or an offered seat | the event's `TenantId` and the booking subjects |

### 6.3 The backplane

With one `web` container (ADR-0008) the broker is in memory behind the interface. The LISTEN/NOTIFY
implementation needs a **dedicated, long-lived connection outside the pool**, must resubscribe after a
reconnect, and loses signals while it is down — which ADR-0026 item 6 accepts (a component re-reads
everything after a reconnect). A signal is `{kind, refId, scope}`, a few hundred bytes, far below the NOTIFY
payload limit. Tests run on the in-memory implementation; one integration test proves the NOTIFY relay.

## 7. Checklist for A1–A7

| Step | The architecture tests and registers it touches |
|---|---|
| A1 `IPlatformWriteBasis`, `ITenantWriteBasis` — **first commit: the ADR-0025 item 3 amendment** «2026-10-16: one contract became two — platform basis (Relationships), tenant basis (CRM), D24-A0-1» (D24-A0-8) | `TeacherEdgeDeliveryReadGuardTests` **unchanged and green**; a test per basis (open / revoked / none; linked / not linked); the CRM half may be a second PR in the task (D24 5b) |
| A2 Conversations | **DEC (1) first** (D24-Q15); the four keys with their uk and en sentences into the resx in the same PR, `participant_deleted` checked before `no_basis`; a synchronous aggregate test, no mocks, for each of D24-Q7 (erasure replaces the texts and name, the thread is read-only), Q8 (2000 after trim, empty), Q12 (both sides write, `conversations.no_basis` when the basis is gone) and Q13 (a teacher who is also a host gets two threads with one student, and neither can be rescued by the other basis); new csproj trio references `BuildingBlocks` only (module-boundary tests); **the unique pair index and the lost-race retry**, with a test of two concurrent first sends that ends in one conversation and one `ConversationStarted`; **a register row and a DEC for `Message`** (4.4); `docs/domain/aggregates.md`; regenerate its class diagram (`flowos diagram generate Conversations`); add the `DbContext` to the migration smoke test and pin its history schema; tenant isolation by participant |
| A3 `ILiveSignals` | broker tests: subscribe, dispose, reconnect re-read; heartbeat for the LISTEN loop; the measured drain delay in the PR |
| A4 `ActionItem` | **the `PaymentRefundOwed` subscriber resolves recipients through the people-of-a-space contract (D24-A0-6) — if it does not exist in `BuildingBlocks` yet, this PR adds it, the implementation in Platform (Q21)**; **DEC (2) first**, then `INullableTenantOwned` and the `NULLS NOT DISTINCT` key with the redelivery-gives-one-row integration test (D24-Q15), `TenantOwnershipCoverageTests`; heartbeat for the expiry worker; idempotent redelivery; one integration test per event pair |
| A5 WebPush | the new `WebPush` channel behind the existing dispatcher (D22-R1/R4: one item, one notification per device); a `PushSubscription` per device, deleted on 404/410; no module reference added |
| A6 «Вхідні» | `WebClientScopeIsolationGuardTests`: Web clients of `Conversations` resolve per operation from `IServiceScopeFactory` (ADR-0014) — not a constructor-injected `DbContext` |
| Event fields (D24-A0-4) | one small PR per owning module: `ActOccurrenceOpened` + leader, `AttendanceMarked` + `OccurrenceId` (Attendance), `PaymentRefundOwed` + `PayerActorId` and `TenantId` (Payments); each field optional with a default; A4's handlers need them |
| A7 «Нагадати» | **blocked** until A4 **and** chain C's #7323 (no «payment awaiting» event exists, 5.1); then one more handler in the A4 table, nothing new in the kernel |

## 8. Order inside the chain

`A0 → A1, A3, A4` can run in parallel (three different projects). `A1` is now two contracts and touches CRM
(3.2), and may be two PRs. `A2` needs both contracts and, for the author check, the people-of-a-space contract of A4 (Q21). `A4`'s handlers need the event-field PRs (7); `A6` needs A2, A3 and A4; `A7` needs A4 and #7323. The only shared file between A1 and A3 is the `BuildingBlocks` project
itself; neither touches a hot file. `A5` (push) waits for A3 and does not depend on `Conversations`.

## 9. Open questions

Each has a recommendation. **Answered by the owner (D24 5b, two rounds):** Q4, Q5, Q7, Q8, Q9 (recipients), Q12, Q13, Q15, Q16, Q17, Q18, Q19. **Settled as a consequence of an answer (D24-A0-4), not asked:** Q11. **Answered by the owner in the second round (D24 5c, 2026-10-16):** Q1, Q2, Q3, Q9 (the tail: an administrator added later), Q10, Q14, Q20 (`D24-A0-3` never existed — the number was skipped), Q21 (the contract is A4's; #7435 stays P2) and the blank-looking letters of Q8. **Settled as a stale line:** Q6. **Open:** none from this section.

| # | Question | Recommendation |
|---|---|---|
| Q1 | Who checks «this author is an owner or administrator of that space» (DEC-257)? The write-basis contracts cannot — `Relationships` holds no roles and CRM answers only «is a client». | **Answered — D24-Q1, D24-Q21 (5c):** one contract, `ISpaceAuthority` (A2), extended by A4 with a second method — the list of a space's people; no second interface. (Before: `ISpaceAuthority.IsOwnerOrAdminAsync(actor, tenant)` in `BuildingBlocks.Application`, implemented in Platform, called as the **first** check in the send handler, like `IProEntitlementQuery`. **Reuse the contract D24-A0-6 asks for** — the people of a space — as one contract with both methods (is-a-person-of / list-people) instead of two. Depends on Q21.) |
| Q2 | Read state of a space conversation: per administrator or per space? | **Answered — D24-Q2 (5c):** read state of a studio thread is kept per space. (Before: Per space. One conversation, one unread dot; per-administrator marks can be added later without a model change.) |
| Q3 | One conversation per unordered pair, or per pair and context (class, role)? | **Answered — D24-Q3 (5c):** one thread per unordered pair of participants; a person or a space is a participant, so D24-Q13 is two different pairs. (Before: Per pair. D24-I2 shows context as a label on the row, and D24-C1 puts the class as a card inside the thread.) |
| Q4 | Wake the outbox drain on commit through NOTIFY? | **Answered — D24-A0-5:** measure p50/p95 first (A3); if p95 is above 2 s, wake the drain from `NOTIFY` on outbox insert (not a shorter interval), as a separate task. |
| Q5 | `ActionItem` for a person with no studio: `ITenantOwned` or `INullableTenantOwned`? | **Answered — D24-Q15 (2):** `INullableTenantOwned` with a `NULLS NOT DISTINCT` key; A4 starts with the DEC and the redelivery test. |
| Q6 | **A stale line, not an open decision.** D22-Q1 still reads «платформенный, `IPlatformOwned`, участники — `PlatformActorId`»; D24-OWN and ADR-0025 (same day) say no marker, `Person \| Space`. The decision record already settles it: DEC-262 item 9 is titled «D22-Q1 + D24-OWN» and states the no-marker shape. | **Answered — 5c (D22-Q1 line corrected):** the D22-Q1 row now reads «без маркера тенантности (DEC-262, ADR-0025)». (Before: Nothing to decide; an implementer reading only the D22 document would build `IPlatformOwned` and fail `PlatformScopeRatificationGuardTests`' register. Mark the D22-Q1 row as superseded by D24-OWN — a one-line edit in the owner's document, so the owner's call; not made here.) |
| Q7 | What does erasure of one participant do to a thread the counterpart still reads? | **Answered — D24-Q7 (revised):** only that participant's part is erased (texts → «Повідомлення видалено», name → «Видалений обліковий запис»), the counterpart keeps their messages, the thread is read-only and a send fails with `conversations.participant_deleted`, checked before `no_basis`; same for a studio thread; own messages are in the data export. |
| Q8 | Message length limit; edit and delete? | **Answered — D24-Q8 (revised):** up to 2000 characters after trim, a character being a Unicode text element, plus a second limit of 8000 UTF-16 units with the same key; column `text`, the domain checks; counter by D45, counting the same way. Edit and delete are not mentioned, so **none in v1** stands. A text of letters that only look empty (Braille blank, Hangul filler) passes as non-empty — accepted (D24-Q8a, 5c). |
| Q9 | Recipients of an item raised by a tenant-level event? | **Answered — D24-A0-6:** the owner and administrators get the `ActionItem`; Notifications resolves them through a `BuildingBlocks` contract Platform implements; the payer gets an entry in «Події» instead. **D24-Q9a (5c):** a studio item is addressed to the space (`TenantId`), and who sees it is decided on read through the Q21 contract — so an administrator added later **does** see the open items already created, and a removed one stops seeing them; the decision on an item (the «done» mark) is stored with its author; personal items are addressed to the `ActorId`. |
| Q10 | Does a new message create an `ActionItem`? | **Answered — D24-Q10 (5c):** a new message creates no `ActionItem`; it informs (`NotificationRequest` and the `ConversationMessage` signal). (Before: No. D22-R1: `ActionItem` is for what needs a *decision*; a message informs, so it is a `NotificationRequest` plus the `ConversationMessage` signal. «Needs a reply» can be added later as its own item type.) |
| Q11 | When does the «mark attendance» item close? | **A consequence of D24-A0-4, not an answer to this question; corrected in review of #7849 (Zenbook).** Close on the **first `ParticipantMarkedPresent` for a student of the occurrence** — that is the event a mark made early from the slot sheet raises, and it carries the `OccurrenceId` already — and always on `OccurrenceSealed` / `OccurrenceAbandoned`. The first version of this answer named `AttendanceMarked`; that event gets its `OccurrenceId` only at seal (when `OccurrenceSealed` closes the item anyway) and a per-booking mark has none, so it could not close an item early. |
| Q12 | Does the student's **reply** need the teacher's channel to be open? | **Answered — D24-Q12:** both sides may write, and start a conversation, while a basis exists; no consent and no «first reply»; when the basis is gone the thread is read-only and a send fails with `conversations.no_basis`. |
| Q13 | A teacher who is also a studio's host has two conversations with the same student. Intended? | **Answered — D24-Q13:** yes — a personal thread («особисто») and a studio thread («· Простір Дихання»); the studio one is seen by the owner and administrators (D24-I4), the personal one by the two people only; never merged or linked. «Написати записаним» from a studio class sheet writes to the studio thread, from a class with no studio to the personal one. |
| Q14 | An administrator removed from a space keeps seeing the tenant-level `ActionItem`s created for them. | **Answered — D24-Q14 (5c):** rights on studio items are checked on read, once per tenant per request, through the Q21 contract; the badge count of «Вхідні» and «Потребує дії» comes from the same filtered query as the list. (Before: Re-check authority **on read** for tenant-level item types (`ISpaceAuthority`, once per tenant per request) — the single source of truth, no new event. Closing on a role-removal event would be cheaper per read but Platform raises none today.) |
| Q15 | `Message` as a separate root needs a register row and a DEC. | **Answered — D24-Q15:** two DECs after DEC-359 — (1) `Conversation` + `Message`, no marker, `Message` takes its scope from its `Conversation`, plus the register row (A2); (2) `ActionItem`'s tenancy and key (A4). |
| Q16 | **ADR-0025 item 3 says one contract**; D24-A0-1 makes it two. | **Answered — D24-A0-8:** an amendment line in ADR-0025 item 3, in A1's first commit. |
| Q17 | The unit of «2000 characters after trim». | **Answered — D24-Q8 (revised):** Unicode text elements, with an 8000-UTF-16-unit second limit. |
| Q18 | The error key for a send into an erased thread. | **Answered — D24-Q7 (revised):** `conversations.participant_deleted`, checked before `no_basis`. |
| Q19 | Whom `PaymentRefundOwed` names under D24-A0-4. | **Answered — D24-A0-4 / A0-6:** the payer, as `PayerActorId`, plus `TenantId`; the recipients of the item are the space's people, resolved in Notifications. |
| Q20 | **`D24-A0-3` is missing** from D24 5b: the ids run A0-1, A0-2, Q13, Q12, Q7, Q8, Q15, A0-4, A0-5. | **Answered — D24-A0-3 (5c):** the number never existed; it was skipped in the numbering of 5b; no answer was lost, and numbers are not renumbered. (Before: Restore the answer if one was dropped, or note that the number was skipped. (Tesseract)) |
| Q21 | **The people of a space do not exist in the code yet.** D24-A0-6 and DEC-257 need «owner and administrators»; today a studio has **one role** (`FlowOSRoles.Host`) and no second person, no screen, no invitation — the mechanic is **#7435** (P2, «Доступи», D23-K2) and is in neither the chain-A table nor any step's «waits for». No BuildingBlocks contract for it exists (checked). | **Answered — D24-Q21 (5c):** A4 (#7349) adds the contract to BuildingBlocks (is-a-person-of, list of people); Platform implements it over today's Host accounts of the tenant; #7435 stays P2 and only changes that implementation. (Before: A2 (the author check for a studio thread) and A4 (the refund item) can start on the **owners that exist today — the tenant's Host accounts — behind the contract**, and widen when #7435 lands, with no change to their code; but the contract and its Platform implementation have to be written by one of them. Say which step does, and whether #7435's priority should rise. Owner's call.) |

**Answered by the owner on 2026-10-17 (D24 5d, DEC-362), not numbered Q above because they came from the screens of A6:** the relation caption has no gender («займається у вас» / «займається з вами», never «Користувач»); the default tab is always «Повідомлення»; a class does not disappear from a thread when one side erased their account (the card is the class's data, not the person's).

**Answered by the owner on 2026-10-17, evening (team chat §5; recorded here because an answer left only in chat does not count):** (1) **user templates (#7450, DEC-363):** at most **50 templates per author**, a title of at most **60 characters**, a body by the message limit (**2000**, D24-Q8) — accepted as the DEC wrote them; **templates are part of «Забрати копію даних»** (the person's own; a space's templates are the space's) — to be built, not yet done; (2) the copy «учень/учениця, Користувач» is **closed by D24 A-1** (2026-10-17: no gender, «Користувач» is not used) — where a Note still carries the old caption it is replaced with a reference to that decision; (3) the lesson of #7911 (merged on an old head, its fixes closed by #7914): before merging, the reviewer compares the PR's head commit with the one they approved.

**Answered by the owner on 2026-10-17, 20:10 (team chat, replies to the summary):** (1) **a new conversation from a client card (#7450 slice 3):** route `/me/notifications/c/new?with={personId}&as={spaceId}`; `as` is a hint only — the server checks the right to write for the space through `ISpaceAuthority` (D24-Q21) and the basis (D24-A0-1); «Написати» only for a client with an account; if the pair already has a thread the key opens it (D24-Q3); (2) **«займається з вами» needs no read model:** the relation caption comes from the basis of the conversation that already exists (D24-Q13) — a personal thread «особисто», a studio one «· {Простір}» — and A-1 stands (no gender, no «Користувач»); (3) **the class card in a thread** carries the set of a feed row: title · day and time · hall and space (online — «онлайн») · a state when not ordinary (cancelled, moved, paused); a tap opens the class sheet; **no price**; the feed row component is reused if it fits, otherwise a small shared one.

## 10. Not decided here

The class room (D22-M4, needs its own privacy decision); WebPush and the service worker (A5); the screens of
«Вхідні» (A6 and the D24 canon); bulk «Написати записаним» (D24-C4) — an orchestration over `SendMessage` per
recipient that skips and counts clients without an account (D24-K3); `E2` of D44.

## Measurements (2026-10-16, `origin/main`)

- `OutboxDrainWorker.DrainInterval = TimeSpan.FromSeconds(5)` — `src/BuildingBlocks/FlowOS.BuildingBlocks.Infrastructure/Outbox/OutboxDrainWorker.cs`.
- Module graph: `flowos diagram generate --all`, `.tmp/flowos/diagrams/module-dependency-graph.mmd` — domain modules → `BuildingBlocks` only; `Web` → all.
- Events and their fields: `ActOccurrenceOpened(…, ExpectedEndAt, …)`, `PaymentRefundOwed(TenantId, PaymentId, OrderId, Reason, OccurredAt)`, `WaitlistPromoted(…, ClientId, …, PromotionExpiresAtUtc)`; resolution events `AttendanceMarked`, `OccurrenceSealed`, `OccurrenceAbandoned`, `PaymentRefunded`, `BookingConfirmed`, `WaitlistPromotionExpired` all exist as records under `src/Modules/*/Domain/Events`. No event for «payment awaiting».
- `ICrmLinkedClientIdsResolver.ResolveAsync(PlatformActorId)` returns every CRM client id across tenants for an actor.
- Cross-module contract precedents in `BuildingBlocks.Application`: `Entitlements/IProEntitlementQuery`, `Platform/ICrmLinkedClientIdsResolver`, `Privacy/IPersonalDataSubjectResolver`; privacy contracts: `ICarriesPersonalData`, `IErasesPersonalData` in `BuildingBlocks.Domain.Privacy`; `IPersonalDataSubjectResolver` in `BuildingBlocks.Application.Privacy` (it maps `(tenant, clientId)` → account — the opposite direction from the one the tenant basis needs).
- `INullableTenantOwned` exists in `BuildingBlocks.Domain/Tenancy` and has four implementers: `ScheduleSlot`, `Booking`, `Enrollment`, `LearningPath`.
- `ICrmLinkedClientIdsResolver` has one consumer outside CRM: `AttendanceRecordEmptinessProbe`.
- `BookingConfirmed(TenantId? TenantIdOrNull, BookingId, BookingSubject Subject, SlotId, …)`; `AttendanceMarked(TenantId, AttendanceId, BookingId, ClientId, …, Status)` — no `OccurrenceId`.
- No `HasQueryFilter` / `IgnoreQueryFilters` in `src/Modules/Notifications` or `src/BuildingBlocks`; `NotificationRequest : ITenantOwned` is read by recipient refs with no tenant (`GetNotificationsByRecipientQuery`, #2673).
- D24 5b (PR #7831) compared word by word with the owner's text in the team chat (2026-10-16): every word of the section is in the original; the original's extra words are its preamble and its closing working rules.
- Error-key prefixes in use (`"<prefix>.…"` literals under `src/Modules/*/*Domain*` and `src/BuildingBlocks`): `payment` 103, `schedule` 78, `booking` 65, `relationships` 57, `crm` 35, `membership` 30, `shop` 20, `notification` 15, `scheduling` 12, `attendance` 9.
- The highest DEC is DEC-359 (`docs/domain/decision-log.md`); `D38-D1` exists in `decisions-D38-legal-data-feedback.md`.
- DEC-262 item 9 (`docs/domain/decision-log.md`) is headed «D22-Q1 + D24-OWN» and states the no-marker, `Person(PlatformActorId) | Space(TenantId)` shape.
