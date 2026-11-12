# ADR-0025: Conversations Is a New Module; a Conversation Is Owned by Its Participants, Not by a Tenant

Trace ID: TRC-ADR-0025
Status: Accepted (owner, 2026-10-13)
Related: DEC-262 (the decision record), `docs/ui/redesign/decisions-D22-live-and-push.md` (D22-M, Q1, Q5),
`docs/ui/redesign/decisions-D24-inbox-conversations.md`, INV-REL-007, INV-PRIV-003, DEC-153, DEC-032,
DEC-011 (only its InstructorAssignment part is DEC-031's), DEC-115, `TeacherEdgeDeliveryReadGuardTests`, `PlatformScopeRatificationGuardTests`, #1967, #7349

## Context

FlowOS has no conversation. «Написати» is `tel:` / `mailto:` because the platform has no sender (#1967);
the host's manual send is a template chosen from `NotificationTemplates` and pushed down one channel
(`SendNotificationSheet`). D22/D24 replace that with a message inside the service.

Three facts decide where it lives:

- **The name `Messenger` is taken** by the Meta integration (`MessengerIdentityBinding`,
  `MessengerPageConnection`, the 24-hour window). It is not a chat.
- **`Notifications` is tenant-owned.** A conversation between a student and a teacher who has no studio
  has no tenant, and a conversation of a space with a student has a tenant and a person.
- **The right to write is not a conversation's own business.** It is the channel right of
  `TeacherStudentEdge` (`IsChannelOpen`, INV-REL-007) or a tenant's CRM client (DEC-153).
  `TeacherEdgeDeliveryReadGuardTests` forbids any code outside `Relationships` from referencing
  `TeacherEdgeEstablished` / `RelationshipChannelRevoked` until a sanctioned consumer is named.

## Decision

1. **A new module `Conversations`** (Domain / Application / Infrastructure), not an extension of
   `Notifications` and not under the name `Messenger`.
2. **Ownership.** `Conversation` is an aggregate root **with no scope marker** and a value-object
   discriminator of the participant (`Person(PlatformActorId) | Space(TenantId)`), the same shape as
   `SlotOwner` and `SubscriptionSubject`. It is neither `IPlatformOwned` nor `ITenantOwned`, because one
   conversation can have a person on one side and a space on the other. It is recorded in the register
   of marker-less aggregate roots in `AGENTS.md` in the same change, as
   `PlatformScopeRatificationGuardTests` requires.
3. **The right to write is a contract, not an event.** A contract «can A write to B» is declared in
   `BuildingBlocks` and implemented in `Relationships`; it returns the basis — platform
   (`TeacherStudentEdge.IsChannelOpen`) or tenant (a CRM client, DEC-153) — or a refusal. `Conversations`
   **does not consume** `TeacherEdgeEstablished` or `RelationshipChannelRevoked`, so the guard is not
   edited; INV-REL-007 names `Conversations` as a sanctioned reader of `IsChannelOpen`.
   **Amendment, 2026-10-16 (D24-A0-1, D24-A0-8):** the one contract became **two** — a platform basis
   (`IPlatformWriteBasis`, implemented in `Relationships` from `TeacherStudentEdge.IsChannelOpen`) and a tenant
   basis (`ITenantWriteBasis`, implemented in `CRM`: the person is a linked CRM client of that studio). Both are
   declared in `BuildingBlocks`; `Conversations` calls them and chooses the basis by the kinds of the two parties
   (a person with a person → platform; a space with a person → tenant; D24-A0-2). `Relationships` references
   `BuildingBlocks` only and «is this person a client of that studio» is CRM's knowledge, which is why it is not
   one contract implemented in `Relationships`. Nothing else in this item changes: `Conversations` still does not
   consume the edge events, and the guard is still not edited.
4. **On behalf of a space** only the owner and the administrators of the space write (DEC-257); the
   author of a message is always stored and always shown.
5. **A person without an account has no conversation** (a CRM client with no `LinkedActorId`, an
   instructor). There is no fallback channel for a message.
6. **Templates become drafts.** System templates stay the source of the text; a user template is a new
   entity (substitutions); the manual send of a template through a channel is removed (D22-Q5).

## Consequences

- A new module means a new `DbContext`, a migration, an entry in the module dependency graph (it
  references `BuildingBlocks` only) and architecture tests (tenant isolation by participant).
- A cross-module read of a conversation by a tenant is by participant (`Space(tenantId)`), never by a
  global query.
- INV-PRIV-003 is a read-contract test: a list «Кому · N людей» returns no names to anyone but the
  owner and the administrators of the space.
- The room of a class (D22-M4) is **not** decided here; it needs its own decision on privacy.

**Amended by DEC-402 (#10244, Meta v2 L3):** a third side kind, `MetaContact` — a sender who wrote to a space's own Facebook Page or Instagram and is not a FlowOS person — talks only with that space; linking through the m.me code moves the conversation to the person. See `docs/domain/decision-log.md` → DEC-402.
