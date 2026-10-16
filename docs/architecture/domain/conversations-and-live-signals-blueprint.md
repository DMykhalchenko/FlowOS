# Conversations, the Write Contract, Live Signals and ActionItem — Design Note for Chain A

Trace ID: TRC-CONVERSATIONS-LIVE-SIGNALS-001
Issue: #7829 (chain A, step A0) · Parent epic: #7633
Chain A steps this unblocks: A1 #7448 · A2 #7449 · A3 #7452 (+ #7453) · A4 #7349 · A5 #7454 → #7455 · A6 #7459 · A7 #7329
Status: **proposal for review** — no code of A1–A7 starts until a second agent has read this note (owner, 2026-10-16).

## Purpose

Chain A adds one new module (`Conversations`), three contracts in `BuildingBlocks`, one aggregate in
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
| The right to write is a **contract** «can A write to B» that returns a basis (platform or tenant) or a refusal; `Conversations` does not consume `TeacherEdgeEstablished` / `RelationshipChannelRevoked` | ADR-0025 item 3, D24-K1, D24-K2, #7448 |
| On behalf of a space only the owner and the administrators write; the author is always stored and shown | ADR-0025 item 4, D24-I4, DEC-257 |
| A person with no account has no conversation | ADR-0025 item 5, D24-K3 |
| Live signals are data-free, in-process broker + PostgreSQL LISTEN/NOTIFY backplane; no UI hub; lost signals are not replayed; the backplane does not make several replicas possible | ADR-0026, D22-L1…L6, D24-K4 |
| Initial signal kinds: `ActionItemChanged`, `InboxChanged`, `SlotChanged`, `ConversationMessage` | D22-Q3 |
| `ActionItem` is the source of everything that needs a decision; `NotificationRequest` informs | D22-R1, #7349 |
| Measure the drain delay of `OutboxDrainWorker` before promising «live» | D24-K8, ADR-0026 consequences |

## 2. How the four parts fit

```mermaid
flowchart LR
    subgraph Modules["Domain modules (reference BuildingBlocks only)"]
        BK[Booking]:::m
        AT[Attendance]:::m
        PY[Payments]:::m
        CV[Conversations]:::new
        RL[Relationships]:::m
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
    CV -.->|"ICanWriteTo (BuildingBlocks)"| RL
    classDef new fill:#fff,stroke:#2f6f3a,stroke-width:2px
    classDef m fill:#fff,stroke:#888
```

The only synchronous cross-module call in chain A is the dotted one: `Conversations` asks `Relationships`
through a contract in `BuildingBlocks` whether a message may be sent, **before** it is stored. Everything else
is an event handled in `Web`, because `Web` is the only project that references every module.

### Edge table, checked against the derived graph

`.tmp/flowos/diagrams/module-dependency-graph.mmd` (regenerated 2026-10-16): every domain module has exactly one
outgoing edge, to `BuildingBlocks`; `Web` references every module. So:

| From | To | Through | New edge? |
|---|---|---|---|
| Conversations | BuildingBlocks | `ICanWriteTo`, `ConversationParty`, privacy contracts | yes, the module's only edge |
| Relationships | BuildingBlocks | implements `ICanWriteTo`; reads the tenant basis through `IClientAccountLookup` (3.2) | no |
| CRM | BuildingBlocks | implements `IClientAccountLookup` | no |
| Notifications | — | `ActionItem` addresses a person with Notifications' own `RecipientRef`; it needs nothing new from the kernel | no |
| Web | Conversations | handlers, queries, components | yes |
| any module | `ILiveSignals` | **none** — it is a contract in `BuildingBlocks` and an implementation in `Web`; no module publishes a signal | no |

`TeacherEdgeDeliveryReadGuardTests` stays untouched: nothing outside `Relationships` references the edge events,
and `Conversations` never will (ADR-0025 item 3). INV-REL-007 already names `Conversations` as a sanctioned
reader of `IsChannelOpen`, and the reader is `Relationships`' own implementation of the contract.

## 3. Contracts in `BuildingBlocks`

Shapes below are **proposals** for the review, in the style of the existing contracts in
`BuildingBlocks.Application` (`IProEntitlementQuery`, `ICrmLinkedClientIdsResolver`, `IPersonalDataSubjectResolver`):
a direct query, never an event — a message is not stored on an asynchronous reaction.

### 3.1 `ConversationParty` — the discriminator lives in the kernel

`Person(PlatformActorId) | Space(TenantId)` is a `readonly record struct`, the same shape as `SlotOwner`
(Scheduling), `SubscriptionSubject` (Platform) and `ConnectionOwner` (Payments). It is a conversation-specific
value object and it goes in the kernel (`BuildingBlocks.Domain`) only because it must: the contract below has to
name it, and `Conversations` may reference nothing but `BuildingBlocks`. The contracts themselves go in
`BuildingBlocks.Application`, next to `IProEntitlementQuery`. A1 introduces all of it; A2 uses it.

### 3.2 `ICanWriteTo` — and the contract it needs from CRM

```csharp
public interface ICanWriteTo
{
    Task<WriteDecision> DecideAsync(ConversationParty a, ConversationParty b, CancellationToken ct);
}

// Allowed(Platform) | Allowed(Tenant, TenantId) | Refused(WriteRefusal)
public enum WriteRefusal { NoRelationship, ChannelRevoked, RecipientHasNoAccount, PairNotPermitted }

// BuildingBlocks.Application/Platform, beside ICrmLinkedClientIdsResolver; implemented by CRM
public interface IClientAccountLookup
{
    // The CRM client of this STUDIO that is linked to this ACCOUNT, if any.
    Task<Guid?> FindLinkedClientAsync(TenantId tenant, PlatformActorId actor, CancellationToken ct);
}
```

**The decision is about the pair, in either direction.** A student replying to a teacher is `(Person, Person)`, a
student writing to a studio is `(Person, Space)`; both are the same relationship that allowed the first message,
so the contract answers «may these two exchange messages» and is called for every send, whichever side sends.
The two arguments are ordered only so that a refusal can say which side has no right. (Whether the student's
reply needs the channel to be open is the same rule as the teacher's message — Q11.)

**The basis is a function of the pair's kinds, so the two bases never compete:** `Person`–`Person` → platform
basis only; `Space`–`Person` → tenant basis only; `Space`–`Space` → refused. A teacher who is also a studio's
host therefore has **two** conversations with the same student — one as themself (needs the edge), one for the
space (needs the client link) — and a revoked platform channel cannot be "rescued" by the tenant link, nor the
other way round (Q13).

- **Platform basis** — a teacher ↔ a student with `TeacherStudentEdge.IsChannelOpen`. A revoked channel is
  `ChannelRevoked`, **terminal** (INV-REL-007), checked on every send and never cached on the conversation.
- **Tenant basis** — a space ↔ a person who is a linked client of that space (DEC-153, D24-K3). No linked
  client is `RecipientHasNoAccount` from the studio's side: there is nobody to write to.
- **`PairNotPermitted`** — student ↔ student, an instructor, space ↔ space (D24-I3 lists only
  space-or-teacher ↔ student).

**`Relationships` cannot answer the tenant basis alone.** It references `BuildingBlocks` only, and «is this
person a client of that tenant» is CRM's knowledge. The existing `ICrmLinkedClientIdsResolver` is the wrong
shape: it maps an actor to the client ids of *all* tenants and returns no tenant (and the only consumer today is
`AttendanceRecordEmptinessProbe`; its empty answer means «Unknown», not «no»). CRM does expose the tenant-scoped
read (`GetByLinkedActorAcrossTenantsAsync`, #2659, used by notification settings), but not as a kernel contract.
So A1 adds **two** contracts, not one: `ICanWriteTo` (implemented in `Relationships`) and `IClientAccountLookup`
(implemented in CRM, called by the `Relationships` implementation). Name and shape are the review's to change; the
need is not.

This contract answers **the relationship**. «Is this author an owner or administrator of that space» (DEC-257)
is a different question — see Q1.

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

Two kinds, kept apart because the domain cannot call an async contract (`AGENTS.md`: «Application orchestrates;
domain decides»):

**Enforced by the aggregates** (synchronous, on values the handler passes in):

| Invariant | Error key |
|---|---|
| Exactly two distinct parties, never `Space`–`Space` | `conversation.invalid_parties` |
| A message has text and is not longer than the limit | `conversation.message_empty`, `conversation.message_too_long` |
| The writer is one of the two parties (for a space: the party it writes on behalf of) | `conversation.not_a_participant` |
| The send was **allowed** — `Conversation.Send` takes the already-computed `WriteDecision` as an argument and refuses a `Refused` one. This stops a refusal from being stored; it does **not** stop a caller that passes `Allowed` without ever asking — the type system cannot, and a hand-built `Allowed` would need a constructor `Relationships` could not reach. That half is held by a **test**: the send handler is the only caller of `Conversation.Send`, and a handler test with a fake `ICanWriteTo` proves it is consulted and that `Refused` stops the send | `conversation.write_not_permitted`, `conversation.recipient_has_no_account` |

**Enforced by the send handler, before the aggregate is called** (they need I/O):

| Check | Through | Error key |
|---|---|---|
| The pair may exchange messages | `ICanWriteTo.DecideAsync` | `conversation.write_not_permitted` / `conversation.recipient_has_no_account` |
| The author is the owner or an administrator of the space they write for (DEC-257) | `ISpaceAuthority` (Q1) | `conversation.author_not_authorised_for_space` |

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

### 4.4 Privacy and tenancy

- A message body is personal data of both participants. The module takes part in the privacy framework that
  already exists (`ICarriesPersonalData` and `IErasesPersonalData` in `BuildingBlocks.Domain.Privacy`,
  `IPersonalDataSubjectResolver` in `BuildingBlocks.Application.Privacy`). What erasure
  does to a thread the counterpart still sees is Q7.
- **Tenant rule** (ADR-0025 consequences): a space reads **by participant** — `Space(tenantId)` — never by a global
  query; INV-PRIV-003 is a read-contract test (the «Кому · N людей» list returns no names to anyone but the owner
  and administrators).
- **`Message` is a second marker-less aggregate root**, so it needs its own row in the register and its own DEC —
  `AGENTS.md`: «a new marker-less aggregate needs a DEC entry naming it and a row here in the same change»;
  DEC-262 names `Conversation` only, and `PlatformScopeRatificationGuardTests` fails the build for a root with
  neither. A2 therefore ships a **proposed** DEC for the owner to ratify and the row (Q15). The alternative —
  `Message` as a child entity of `Conversation` read through a paged repository query — avoids both and costs the
  clean aggregate boundary; not recommended, but it is the owner's modelling call.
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
| mark attendance | `ActOccurrenceOpened` — carries `ExpectedEndAt`, so `VisibleFrom = ExpectedEndAt` with no call to Scheduling | the class's leader — **not on the event**; the handler reads it from Scheduling (`Web` may) | `OccurrenceSealed` / `OccurrenceAbandoned` (they carry the occurrence); `AttendanceMarked` is **per client and booking, with no `OccurrenceId`** — see Q11 |
| refund owed | `PaymentRefundOwed` — carries `TenantId`, `PaymentId`, `OrderId`, `Reason` | the space's owner and administrators — **not on the event** (Q9) | `PaymentRefunded` |
| take the seat | `WaitlistPromoted` — carries `ClientId` and `PromotionExpiresAtUtc` (the deadline) | `RecipientRef.ForClient(ClientId)` — the event knows the CRM client, not the person | `WaitlistPromotionExpired`; or `BookingConfirmed`, matched on the **client and `SlotId`** — it carries no waitlist `EntryId`, its tenant is `TenantIdOrNull` (reading `.TenantId` throws `booking.tenant_id_not_applicable_for_platform_subject` for a platform subject) and its client is `ClientIdOrNull` |
| payment awaiting | **no event exists** | — | — |

The handlers in this table are **A4's** (#7349's second criterion), not A6's; A6 only needs them to exist. The last row is why **A7 (#7329) cannot start before chain C's #7323** (the due date of an unpaid booking as an
event): there is nothing to hang the item on.

### 5.2 Reading

`GetOpenActions` takes **recipient refs**, plural, and is not scoped by the reader's tenant claim — the
personal-inbox rule of #2673, which is already how `NotificationRequest` (an `ITenantOwned` entity) is read:
`GetNotificationsByRecipientQuery` takes refs and **no `TenantId`**. `ActionItem` follows that precedent; it is not
a new reading of the tenancy invariant. **One gap that precedent does not close:** an item addressed to a space's administrator is read by that person's
refs, so an administrator **removed** from the space would keep seeing the tenant-level items already created for
them (Q9 covers only one added later). Platform raises no role-removal event today, so closing on an event is not
available without a new one (Q14). `TenantScopeGuard` applies on the other path — a host acting through a
tenant context — and there is no EF global query filter in `Notifications` (no `HasQueryFilter` in the module or
in `BuildingBlocks`) that the personal read would have to bypass. The reader's refs are the actor ref plus one client ref per CRM client linked to the
actor, across tenants — which is exactly what `ICrmLinkedClientIdsResolver` returns. That is why a person with a
studio-less account and a client of two studios sees one list.

### 5.3 The tenancy problem (Q5)

#7349 says `ITenantOwned`. Today every `ActOccurrenceOpened` carries a non-null `TenantId`, so the first three
rows work. But chain C's #7393 introduces an occurrence **for a class with no studio** (`hostSubject`), and a
solo teacher's «mark attendance» item then has no tenant to belong to. The kernel already has the answer for
«a studio only sometimes»: `INullableTenantOwned` (DEC-109, `ScheduleSlot`). Decide before A4, not when #7393
lands. `INullableTenantOwned` has four implementers today (`ScheduleSlot`, `Booking`, `Enrollment`,
`LearningPath`), so the type is established practice.

**One consequence must be designed in, not found later:** the uniqueness key «tenant + recipient + type +
subject» now has a NULL tenant for a studio-less item, and a PostgreSQL unique index treats NULLs as distinct —
at-least-once redelivery would insert a second item. The index must be `NULLS NOT DISTINCT` (PostgreSQL 15+; the
repository pins `postgres:16-alpine`) or the key must coalesce the tenant. The pinned `Npgsql.EntityFrameworkCore.PostgreSQL`
10.0.2 exposes it — `IndexBuilder.AreNullsDistinct(false)` is in the package's own documentation — but nothing in `src/`
uses it yet, so A4 is the first user and its migration needs a test that a second item with a NULL tenant is refused. The recipient is part of the key, so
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
its PR. Whether to shorten it — for instance by waking the drain from the same `NOTIFY` channel on commit — is
Q4, and is decided **after** that number exists.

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
| `ActionItemChanged` | `Actor` of the recipient | the item's `RecipientRef`; a **client** ref is resolved to an account with `IPersonalDataSubjectResolver` `(tenant, clientId)` → actor — no account, no live signal (the row appears on reload) |
| `InboxChanged` | `Actor` of every recipient of the new event | same |
| `ConversationMessage` | `Actor` of the recipient when it is a `Person`; `Tenant` of the space when it is a `Space` (every administrator's screen) | the message's recipient party |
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
| A1 `ICanWriteTo`, `ConversationParty` | `TeacherEdgeDeliveryReadGuardTests` **unchanged and green**; a test per basis and per refusal |
| A2 Conversations | new csproj trio references `BuildingBlocks` only (module-boundary tests); **the unique pair index and the lost-race retry**, with a test of two concurrent first sends that ends in one conversation and one `ConversationStarted`; **a register row and a DEC for `Message`** (4.4); `docs/domain/aggregates.md`; regenerate its class diagram (`flowos diagram generate Conversations`); add the `DbContext` to the migration smoke test and pin its history schema; tenant isolation by participant |
| A3 `ILiveSignals` | broker tests: subscribe, dispose, reconnect re-read; heartbeat for the LISTEN loop; the measured drain delay in the PR |
| A4 `ActionItem` | `ITenantOwned` or `INullableTenantOwned` per Q5, `TenantOwnershipCoverageTests`; heartbeat for the expiry worker; idempotent redelivery; one integration test per event pair |
| A5 WebPush | the new `WebPush` channel behind the existing dispatcher (D22-R1/R4: one item, one notification per device); a `PushSubscription` per device, deleted on 404/410; no module reference added |
| A6 «Вхідні» | `WebClientScopeIsolationGuardTests`: Web clients of `Conversations` resolve per operation from `IServiceScopeFactory` (ADR-0014) — not a constructor-injected `DbContext` |
| A7 «Нагадати» | **blocked** until chain C's #7323 (no «payment awaiting» event exists, 5.1); then one more handler in the A4 table, nothing new in the kernel |

## 8. Order inside the chain

`A0 → A1, A3, A4` can run in parallel (three different projects). `A1` is now two contracts and touches CRM
(3.2). `A2` needs A1's `ConversationParty` and both contracts. `A6` needs A2, A3 and A4. The only shared file between A1 and A3 is the `BuildingBlocks` project
itself; neither touches a hot file. `A5` (push) waits for A3 and does not depend on `Conversations`.

## 9. Open questions

Each has a recommendation; none is a decision. Q7, Q8, Q12, Q13 and Q15 need the owner; the rest a reviewer can settle.

| # | Question | Recommendation |
|---|---|---|
| Q1 | Who checks «this author is an owner or administrator of that space» (DEC-257)? `ICanWriteTo` cannot — `Relationships` holds no roles. | A further contract in `BuildingBlocks.Application`, `ISpaceAuthority.IsOwnerOrAdminAsync(actor, tenant)`, implemented in Platform and called as the **first** check in the send handler, the way `IProEntitlementQuery` is. It answers «is this person an administrator», which is all `Conversations` needs; the `Web` handlers of 5.1 that need the **list** of a space's administrators read it from Platform directly, because `Web` references every module. |
| Q2 | Read state of a space conversation: per administrator or per space? | Per space. One conversation, one unread dot; per-administrator marks can be added later without a model change. |
| Q3 | One conversation per unordered pair, or per pair and context (class, role)? | Per pair. D24-I2 shows context as a label on the row, and D24-C1 puts the class as a card inside the thread. |
| Q4 | Wake the outbox drain on commit through NOTIFY? | Do not decide now; A3 measures first (D24-K8). |
| Q5 | `ActionItem` for a person with no studio: `ITenantOwned` (#7349 as written) or `INullableTenantOwned`? | `INullableTenantOwned` (DEC-109 precedent). Reads are by recipient refs anyway, so the tenant is storage scope, not an access rule. |
| Q6 | **A stale line, not an open decision.** D22-Q1 still reads «платформенный, `IPlatformOwned`, участники — `PlatformActorId`»; D24-OWN and ADR-0025 (same day) say no marker, `Person \| Space`. The decision record already settles it: DEC-262 item 9 is titled «D22-Q1 + D24-OWN» and states the no-marker shape. | Nothing to decide; an implementer reading only the D22 document would build `IPlatformOwned` and fail `PlatformScopeRatificationGuardTests`' register. Mark the D22-Q1 row as superseded by D24-OWN — a one-line edit in the owner's document, so the owner's call; not made here. |
| Q7 | What does erasure of one participant do to a thread the counterpart still reads? | Anonymise the author reference and keep the text for the counterpart; needs the owner (and legal) before A2's erasure code. |
| Q8 | Message length limit; edit and delete? | A limit from configuration (value from the owner); **no edit, no delete** in v1 — an immutable log is the smaller privacy surface. |
| Q9 | Recipients of an item raised by a tenant-level event (`PaymentRefundOwed` names no person)? | One item per recipient, resolved at creation (the space's owner and administrators), all closed by the one resolution event. An administrator added later does not get it. |
| Q10 | Does a new message create an `ActionItem`? | No. D22-R1: `ActionItem` is for what needs a *decision*; a message informs, so it is a `NotificationRequest` plus the `ConversationMessage` signal. «Needs a reply» can be added later as its own item type. |
| Q11 | When does the «mark attendance» item close? `AttendanceMarked` is per client and booking and has no `OccurrenceId`; #7349 says marking early from the slot sheet closes it before it appears. | Close on `OccurrenceSealed` / `OccurrenceAbandoned` (they carry the occurrence) always; and on the **first** `AttendanceMarked` for the class, found through the booking's slot, to honour «marking early closes it». The handler needs that lookup; say so in A4's test plan. |
| Q12 | Does the student's **reply** need the teacher's channel to be open? | Yes — the channel is the right to exchange messages (INV-REL-007), not the right of the teacher to speak first; a revoked channel closes the thread for both. The contract is therefore symmetric (3.2). Needs the owner's word, because it decides whether a student can answer a teacher who has since revoked. |
| Q13 | A teacher who is also a studio's host has two conversations with the same student (Person–Person and Space–Person), each with its own basis. Is that the intended model? | Yes — the basis follows the pair's kinds and never competes (3.2); it keeps «who is speaking» (me, or the studio) visible to the student, which D24-I4 asks for. Needs the owner to confirm, because a student then sees two threads from one human. |
| Q14 | An administrator removed from a space keeps seeing the tenant-level `ActionItem`s created for them. | Re-check authority **on read** for tenant-level item types (`ISpaceAuthority`, once per tenant per request) — the single source of truth, no new event. Closing on a role-removal event would be cheaper per read but Platform raises none today. |
| Q15 | `Message` as a separate root needs a register row and a DEC. | A2 ships the row and a **proposed** DEC; the owner ratifies (it cannot merge without the DEC, by `PlatformScopeRatificationGuardTests`). |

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
- DEC-262 item 9 (`docs/domain/decision-log.md`) is headed «D22-Q1 + D24-OWN» and states the no-marker, `Person(PlatformActorId) | Space(TenantId)` shape.
