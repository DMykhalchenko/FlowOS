# Invariants

Trace ID: TRC-DOMAIN-INVARIANTS-001


## Purpose

Define business invariants that must always hold across FlowOS domain behavior.

This is a source of truth for:
- domain rules
- command validation expectations
- automated test design

## Severity Levels

- `Critical`: violation can cause financial/security/tenant-boundary damage.
- `High`: violation causes major business inconsistency.
- `Medium`: violation degrades business quality or UX.

## Invariant Format

- ID
- Context
- Aggregate
- Rule
- Severity
- Error Code (when violated)

---

## Platform / Tenancy

### INV-TEN-001
- Context: Platform / Tenancy
- Aggregate: Tenant
- Rule: Tenant identity must be globally unique within platform constraints.
- Severity: Critical
- Error Code: `tenant.already_exists`

### INV-TEN-002
- Context: Platform / Tenancy
- Aggregate: Tenant
- Rule: Suspended tenant cannot execute tenant-owned transactional flows.
- Severity: Critical
- Error Code: `tenant.suspended`

### INV-TEN-003
- Context: Platform / Tenancy
- Aggregate: Tenant
- Rule: Tenant activation requires minimum required settings configured.
- Severity: High
- Error Code: `tenant.settings_incomplete`

### INV-TEN-004
- Context: Platform / Tenancy
- Aggregate: Tenant
- Rule: A tenant's geographic coordinates are stored as a whole pair or not at all — never one half, and never a value outside latitude ±90 / longitude ±180. Coordinates are captured from a Places Autocomplete selection, never typed by the owner.
- Severity: Medium
- Error Code: `geo.incomplete_pair`, `geo.latitude_out_of_range`, `geo.longitude_out_of_range`
- Enforced by: the shared `GeoCoordinates` value object (`BuildingBlocks.Domain.Geo`), not by `Tenant` (#3532). The keys are `geo.*` rather than `tenant.*` because the same object now guards Practitioner's host-facet location too — the rule is not the tenant's. A value that reaches an aggregate cannot violate it, so no writer can forget to check: `GeoCoordinates.CreateOptional` is the only way to turn two loose halves into a pair.

### INV-TEN-005
- Context: Platform / Tenancy
- Aggregate: Tenant
- Rule: Stored coordinates require a street address to accompany them. This one stays on `Tenant` — it is a rule about the rest of the aggregate, which the value object cannot see. The reverse does not hold — an address without coordinates is the normal state for a tenant whose address was typed as free text or predates #3519.
- Severity: Medium
- Error Code: `tenant.coordinates_require_address`

### INV-PRIV-001
- Context: Platform / Privacy
- Aggregate: PrivacyRequest
- Rule: At most one `Requested`-status `PrivacyRequest` may exist per `(ActorId, RequestType)` pair at a time. Enforced by the application handler checking the repository before creating a new request, plus a DB-level partial unique index (`(actor_id, request_type) WHERE status = 'Requested'`) as the hard backstop.
- Severity: Medium
- Error Code: `privacy.request_already_pending`

### INV-PRIV-002
- Context: Platform / Privacy
- Aggregate: PrivacyRequest
- Rule: `Complete()` on a `DataExport`-type request must carry a non-blank `ArtifactReference` — where the export was actually delivered — or it is refused. An `AccountDeletion` completion carries no such requirement; "the data is gone" is that request type's artefact. #4533: closes the shape where a `DataExport` request could be marked done with nothing produced.
- Severity: High
- Error Code: `privacy.export_artifact_required`

### INV-PRIV-003
- Context: Platform / Privacy
- Aggregate: — (a rule of every read surface; Relationships, Attendance, Booking)
- Rule: A student sees only **their own** data. No surface shows a student another student's name, avatar, attendance, favourites («В обране») or session requests. A number without names may be shown **only** where a decision allows it, and then from a threshold of 3 (demand for a host or a teacher, DEC-243). A host or the teacher of a class sees their roster by their own role (DEC-153 for contacts).
  **«Написати записаним» (D24-C4/K7, #7451) names its recipients to no one but the owner and administrators of the space and the leader of that class (DEC-416):** the list «Кому · N» and the send are one Web composition (`ISendToBookedClient`) that answers `NotFound` — the same answer as for a class that is not the space's — to anyone else, so there is no other path the names are on. Each person with an account receives the message in their OWN conversation with the space and sees nothing of who else did; a client without an account is only counted.
  **A class a message is about (D24-C1, #7874) follows two rules, both in Web, because Conversations stores the reference and never resolves it.** (1) *The card is authorised per READER, never per sender:* it shows only what that reader may already see of the class — open and public, or they are booked in it, or it belongs to the space they act for (or is their own as a practitioner); a draft, a class by invitation to somebody else, a class the reader has no right to and an unknown id are all the same unavailable-class label, so the card is no way to find out which of those it was. «Public» is `BookingOpen && !ByInvitation` — the filter of the public calendar and the student feed — and does **not** apply the tenant's launch gate; the class reached the reader through someone who is staff or booked, so it is a person sharing their own class, not a probe. A **cancelled** class is told to staff and to everyone who ever held a booking in it (any status — cancelling a class cancels its bookings), and to nobody else. (2) *A class is attached only by somebody with a right to it:* staff of the class's space acting for it, or someone booked in it; refused with `conversations.context_not_permitted` whether or not the class exists, and nothing is stored.
- Severity: High (privacy)
- Error Code: `conversations.context_not_permitted` (the sender's refusal); the card's unavailable label is a state, not an error
- Notes: **The threshold is one constant, `AggregateDisclosure.MinimumGroupSize` (BuildingBlocks.Domain/Privacy; DEC-270 D25-K5, #7464):** every aggregate of demand filters by it in SQL (`HAVING count >= MinimumGroupSize`), with a test at 2 (absent) and 3 (present); a confidential discipline (D49-D12) is excluded from discipline demand whatever the count; the demand of a space is `GetSpaceDemandQuery` (Relationships), read by the owner and administrators through `ISpaceAuthority`. DEC-243 (D19-F6, 2026-10-13). Until now the rule lived in the spec of `EventDetail` («Who sees what», #6709) and in the code of `PastClassClient.CanSeeNames` (#6364); there is no structural guard yet. «Знайомі ходять сюди» with avatars is withdrawn.
- Message context (#7865, D24-C1; carried by #7874): a message may reference a class, chosen by the SENDER and stored unresolved. Two rules keep that reference from becoming a way to read a class the reader may not see: **(1)** the card resolver (Web) authorises per **reader**, never per sender — it shows only what that reader may already see of the class, and a class they may not see (another studio's, a draft, an invitation-only one) renders as the same «unavailable» label as a class that does not exist; **(2)** the send path checks the sender's right to the referenced class (staff of its space, or booked in it) before calling `SendMessage` — Conversations stays ignorant of classes. Neither is built yet; no screen may draw a card from a context until #7874 is done.

### INV-SIGN-001
- Context: Platform / Subscriptions
- Aggregate: DocumentSigningRequest
- Rule: A subscription's paperwork state is never claimed as signed without a verifiable qualified signature. `RecordSignatureVerified` is reachable ONLY through `SubmitSignedArtifactHandler` calling `ISignatureVerificationService` first — no other code path may call it — and the resulting `SignatureProof` must carry the verifying certificate's subject and the stored artefact's reference, so the signature can be produced to either party later. `RecordSignatureVerified` further refuses if the submitted proof's `Provider` does not match the `Provider` the signer committed to in `BeginSigningSession`, closing a swap between the two in-scope instruments (DiiaSignature, FileKey) mid-flow.
- Severity: Critical
- Error Code: `platform.signing.invalid_transition`, `platform.signing.proof_provider_mismatch`

---

## Identity & Access

### INV-AUTH-001
- Context: Identity & Access
- Aggregate: UserAccount
- Rule: Role assignments must respect platform-role vs tenant-role separation.
- Severity: Critical
- Error Code: `auth.role_scope_invalid`

### INV-AUTH-002
- Context: Identity & Access
- Aggregate: ExternalLoginBinding
- Rule: External identity cannot be auto-linked by unverified email.
- Severity: High
- Error Code: `auth.external_link_unverified`

---

## CRM

### INV-CRM-001
> **Status: planned — not implemented.** CRM has no `Lead` aggregate, command or event in `src/Modules/CRM` (audit AUD-CRM-007, `docs/audit/crm-audit.md`). Described here as design intent only.

- Context: CRM
- Aggregate: Lead
- Rule: Lead conversion can occur once per lead lifecycle.
- Severity: High
- Error Code: `crm.lead_already_converted`

### INV-CRM-002
- Context: CRM
- Aggregate: Client
- Rule: Within one tenant a client's canonical (lower-case) email is unique, and one platform actor links to at most one client. Enforced today by the database only: `uq_clients_tenant_email` on `(tenant_id, email)` and the partial `uq_clients_tenant_linked_actor` on `(tenant_id, linked_actor_id)`. A duplicate email is refused with `crm.client_duplicate` (HTTP 409, field `email`): `ClientRepository.SaveChangesAsync` translates a Postgres `23505` on `uq_clients_tenant_email` and nothing else — a violation of `uq_clients_tenant_linked_actor` stays a raw `DbUpdateException` until it has a key of its own (#8597). Erasure also collides with the email key (tracked in #8595).
- Severity: High
- Error Code: `crm.client_duplicate`

### INV-CRM-003
- Context: CRM
- Aggregate: Client
- Rule: A client must carry a name; email and phone are both optional contact on `Create()` — a host may register a named, fully contact-less person (DEC-137, #6123). `UpdateProfile`/`CreateLinked` enforce the stricter email-or-phone-at-least-one rule instead (DEC-133): those paths edit or link a person already presumed reachable, so they must not leave them unreachable. A non-blank email or phone must still parse regardless of path. **Declared exception:** `CreateAnonymousVisitor` (DEC-057, #6365) carries no real name at all — `FirstName` holds an optional, non-identifying roster tag (defaulting to "Гість") and `LastName` is always blank — because the visitor gave literally no personal data, unlike `Create()`'s contact-less-but-still-named record above. It exists solely to mint a `ClientId` for DEC-057's tenant-local surrogate `TrustSubjectRef`.
- Severity: Medium
- Error Code: `crm.client_name_required`, `crm.client_email_invalid`, `crm.client_phone_invalid`, `crm.client_email_required` (UpdateProfile/CreateLinked only)

### INV-CRM-004
- Context: CRM
- Aggregate: Client
- Rule: A blocked client cannot gain a NEW link to a platform actor (`Link` with no `LinkedActorId` yet), however the link is reached — accepting an invitation, binding a pre-existing record at booking time, or any other caller. A re-link to the SAME actor stays allowed, so the phone backfill on an existing link keeps working. A block does not revoke an invitation already issued (no revoke-on-block); the invitation simply cannot be used while the client is blocked, and works again after `Unblock`. Decided by the owner (#8596, DEC-032).
- Severity: Medium
- Error Code: `crm.client_blocked`

### INV-CRM-005
- Context: CRM
- Aggregate: Client
- Rule: A client is created with the person's GDPR consent.
- Severity: High
- Error Code: `crm.gdpr_consent_required`

### INV-CRM-006
- Context: CRM
- Aggregate: Client
- Rule: An erased client is frozen: its profile, note and link cannot change. `Erase` anonymises the personal data in place and is idempotent.
- Severity: High
- Error Code: `crm.client_erased`

### INV-CRM-007
- Context: CRM
- Aggregate: Client
- Rule: A blocked client cannot be inactivated or reactivated; it leaves the blocked state only through `Unblock`.
- Severity: Medium
- Error Code: `crm.client_blocked`

### INV-CRM-008
- Context: CRM
- Aggregate: Client
- Rule: A client links to one platform actor, by that actor's own action (DEC-032, anti-capture). An already linked client cannot be linked to a different actor; a merge does not re-point a client onto an actor that already holds a client in the same tenant — that tenant is skipped and reported.
- Severity: High
- Error Code: `crm.client_already_linked_to_different_actor`, `crm.client_link_conflict_on_merge`

### INV-CRM-009
- Context: CRM
- Aggregate: ClientInvitation
- Rule: An invitation is accepted at most once and only before it expires; accepting again as the same actor is idempotent. A client can be invited as a student only when it is not erased, not blocked and not already linked (`Client.EnsureCanBeInvitedAsStudent`, used by the invite handler; #8596). Accepting is additionally governed by INV-CRM-004.
- Severity: Medium
- Error Code: `crm.invitation_not_found`, `crm.invitation_already_accepted`, `crm.invitation_expired`, `crm.client_already_linked`, `crm.client_not_found`

### INV-CRM-010
- Context: CRM
- Aggregate: Client (enforced by `CreateClientHandler`: an aggregate cannot see its siblings)
- Rule: The host cannot create a second client with a phone that already belongs to a client of the same tenant (matched through every stored form of the number, `PhoneMatchForms`; an erased client's phone is free). A missing phone stays legal (INV-CRM-003). A person met at a door that holds proof of the phone is resolved, not created (`ResolveOrCreateUnlinkedClientHandler`, exactly one confirmed match resolves, several create one for the host to merge). A phone match never links or merges with a linked client. DEC-277 item 5, D27-S5. Not yet backed by a unique index: it waits for the census of duplicates already stored (#7486).
- Severity: Medium
- Error Code: `crm.client_phone_duplicate`


---

## Relationships

### INV-REL-002
- Context: Relationships
- Aggregate: StudentProfile / Edge (Relationships module, `IPlatformOwned`)
- Rule: For a no-studio event (no tenant), the only authoritative record of participation is the
  practitioner's platform-scoped portable ClientBase — a participant must never be written to any
  tenant-scoped `CRM.Client`. Enforced structurally: `AddEventParticipantToClientBaseCommand`
  depends only on Relationships-module aggregates (`IPlatformOwned`, no `TenantId`) and cannot
  reach `CRM.Client` by construction.
- Severity: Critical
- Error Code: `relationships.no_studio_participant_written_to_tenant_crm`
- Notes: Named in code comments, DEC-032/DEC-107/DEC-119 and
  `AddEventParticipantToClientBaseHandlerTests`, but had no entry here until DEC-119 (2026-09-05) —
  documented now to close that drift, not because the rule changed. `INV-REL-001` is not currently
  used anywhere in this codebase.

### INV-REL-003
- Context: Relationships
- Aggregate: TeacherClientAct, TeacherClientProfile (platform-owned by the teacher)
- Rule: **Isolation by construction.** The query that resolves a teacher's relationships joins only on `TeacherId`; no code path accepts a bare `TenantId`. A teacher's list and a space's list are never one query (DEC-276, D27-G1).
- Severity: High (privacy)
- Error Code: n/a (a query-shape rule)
- Notes: DEC-097. Existed only in code comments until D27 (DEC-278).

### INV-REL-004
- Context: Relationships
- Aggregate: TeacherClientAct, TeacherClientProfile
- Rule: **No PII on the chain row.** A `TeacherClientAct` row carries two opaque ids, an opaque occurrence ref and a timestamp. A display name lives on `StudentProfile`; the one-time first-name snapshot of a studio's client lives on `TeacherClientProfile.DisplayLabel` and is **cleared on `ClientDataErased`** (`ScrubOnClientDataErased`) by `TeacherClientProfileErasureHandler` (Web composition root, #7481), which finds every teacher's profile through the `LinkedActorId` the event carries; an event written before that field existed, or a client with no linked actor, scrubs nothing.
- Severity: High (privacy)
- Error Code: n/a
- Notes: DEC-097; the consumer of `ClientDataErased` that calls the scrub is missing — DEC-278 (D27-T4), a P2 defect.

### INV-REL-005
- Context: Relationships
- Aggregate: TeacherClientAct
- Rule: **Survives the end of a tenant relationship.** A `TeacherClientAct` row carries no reference to `StudioCollaboration` (nor a tenant), so ending a collaboration or any tenant-side change cannot reach it.
- Severity: Medium
- Error Code: n/a
- Notes: DEC-097. The studio tag of D27-T3 is read at display by `OccurrenceRef`, so this rule is unchanged.

### INV-REL-006
- Context: Relationships
- Aggregate: TeacherClientAct
- Rule: **No student ↔ student rows.** A row's two sides come one from `{Host, Teacher}` and one from `{Student}` of the same sealed occurrence; enforced by the composing handler.
- Severity: High (privacy)
- Error Code: n/a
- Notes: DEC-097, mirrors DEC-042 / EDGE-001.

### INV-REL-007
- Context: Relationships
- Aggregate: TeacherStudentEdge (Relationships module, `IPlatformOwned`)
- Rule: Channel-right state must be persisted on the aggregate (`IsChannelOpen`) and checked before any
  cross-module delivery read of a `TeacherStudentEdge` — a consumer that reacts to
  `TeacherEdgeEstablished`/`RelationshipChannelRevoked` to decide whether to deliver something must read
  this field as a hard precondition; `false` is terminal, never a downgrade. Enforced structurally today
  by `TeacherEdgeDeliveryReadGuardTests` (`tests/Architecture/`), which refuses any code outside the
  `Relationships` module that references either event type at all, until a sanctioned consumer honoring
  this invariant is named in that guard's own allowlist. `Conversations` (DEC-262, ADR-0025) is a sanctioned **reader** of `IsChannelOpen` through a contract declared in `BuildingBlocks` and implemented in `Relationships`; it does not reference either event type, so the guard is not edited.
- Severity: Critical
- Error Code: n/a (a structural/architectural guard, not a domain-thrown error — see `TeacherStudentEdge
  .RevokeChannel()`'s idempotent state transition for the aggregate-level behaviour this invariant
  protects)
- Notes: DEC-123 point 3/point 6, DEC-124 (2026-09-07) — `IsChannelOpen` shipped by #5329;
  `RelationshipChannelRevoked` still has zero consumers anywhere in `src/`, so this invariant is
  currently enforced by absence (the guard) rather than by a real consumer honoring it. DEC-124 records
  the minimal contract the eventual consumer must honor.
  DEC-283 (#7500): the contact a teacher may read is gated on `IsChannelOpen` FIRST, then on the student's
  global disclosure, then on the per-edge override (`PhoneDisclosureOverride` / `EmailDisclosureOverride`,
  null = inherit); an override can narrow what is shown but never widen past the global value
  (`TeacherStudentEdge.CanSeeContact`, `GetStudentContactForTeacherHandler`). The override cannot be set on a
  closed channel (`relationships.channel_closed`).

### INV-REL-008
- Context: Relationships
- Aggregate: SessionInterestRequest (Relationships module, `IPlatformOwned`)
- Rule: At most one Open request per (student, practitioner, requested window); a duplicate is rejected.
- Severity: Medium
- Error Code: `relationships.duplicate_interest_request`
- Notes: **Application-enforced** (#6232), backed by a database index — a single aggregate instance cannot
  see its siblings, so this cannot live in `SessionInterestRequest` itself. `RequestSessionInterestHandler`
  checks first. The partial unique index `ux_session_interest_requests_open_window`
  (`WHERE status = 'Open'`) refuses the loser of a race, and the repository translates that index's
  violation into the same code. Because the index is partial, a resolved request does not block the same
  window again. A «Шукаю» request (`SeekSessionHandler`, #12147 layer 2b) has no window and is not deduplicated by
  it: by D52-X63e (2) a request with the same student, addressee (or none, «Усім викладачам»), discipline, format and
  place, whose days AND parts of the day overlap (a time counts as the part it falls in), is not refused but MERGED into
  the open one — days joined, another 30 days (`SessionInterestRequest.Duplicates` / `MergeDuplicate`). A request already
  past its expiry is neither merged into nor counted. TRC-INTEREST-001.

### INV-REL-009
- Context: Relationships
- Aggregate: SessionInterestRequest (Relationships module, `IPlatformOwned`)
- Rule: The requested window must be strictly in the future at creation (a window equal to "now" is
  already past). Enforced in `SessionInterestRequest.Request(...)` against the clock it is handed.
- Severity: Medium
- Error Code: `relationships.window_already_past`
- Notes: Related in-aggregate refusals on the same type: `relationships.self_request_forbidden` (a student
  cannot request themselves — same shape as `relationships.self_edge_forbidden`),
  `relationships.interest_request_not_open` (Acknowledge/Decline/Withdraw/Expire are legal only from Open),
  `relationships.interest_request_not_yet_expirable` (Expire before the stored `ExpiresAtUtc`: 30 days after the
  request was sent, moved by «Подовжити» — D52-X63a; until 04.12 it was the window's start),
  `relationships.interest_request_not_renewable` (`Renew` is legal only from Open — an expired request is sent again,
  not revived; #12147 layer 2a),
  `relationships.seek_when_required` / `relationships.seek_when_ambiguous` («Коли» names at least one day, and either
  parts of the day or one time, never both or neither — D52-X63a), `relationships.seek_city_unknown` («Де» has a city
  slug when it is given; whether the city and district exist in `cities.json` is checked by the command that accepts a
  place) and `relationships.seek_district_not_in_city` (a blank district; the command also refuses a district the city
  does not have), `relationships.interest_request_not_addressed` (Acknowledge, Decline and LinkSession need an
  addressee: a request to «Усім викладачам» is answered by nobody and shown only as a group of 3, D52-X63e (1); #12147
  layer 2b; `Renew` also refuses a request already past its `ExpiresAtUtc` that the sweep has not closed). Parts of the day are read from a class's start time in the space's local time: ранок before 12:00, день from
  12:00, вечір from 17:00, a boundary belonging to the later part (`PartOfDayBands`, owner 04.12) — one rule for requests,
  «Попит» and matching, not the hall's «Вечір з» (D52-X42),
  `relationships.interest_note_too_long` (the trimmed note exceeds `MaxNoteLength` = 500, #6232: it is free text
  sent to another person and copied into the outbox payload, so it is bounded).
  TRC-INTEREST-001.
  A request that names a space and no teacher is declined by that space's owner or administrator (`DeclineBySpace`, D52-X63z, #12806) — the one answer a space has.

### INV-REL-010
- Context: Relationships
- Aggregate: SessionInterestRequest (Relationships module, `IPlatformOwned`)
- Rule: Spam cap — at most **3** concurrent Open requests from one student to one practitioner
  (`RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner`, #6232). A resolved request frees its place.
- Severity: Medium
- Error Code: `relationships.too_many_open_requests`
- Notes: **Application-enforced** (#6232) — it counts sibling requests, which a single aggregate instance
  cannot do. It is a count, not an index, so two concurrent requests can both pass it and leave the student one
  over the cap. That is accepted for a spam guard: the dedup index still refuses a second request for the same
  window. A second cap holds for «Шукаю» (D52-X63e (2), #12147 layer 2b): at most **5** live requests per student,
  addressed or not (`SessionInterestRequest.MaxLivePerStudent`); the sixth is refused with
  `relationships.seek_request_limit`, a duplicate is merged instead and adds none. Same accepted race. Until the sheet moves
  to `SeekSessionHandler` (layer 4) only that command applies it. TRC-INTEREST-001.

### INV-REL-014
- Context: Relationships
- Aggregate: SessionInterestRequest (Relationships module, `IPlatformOwned`)
- Rule: #6794 — a session is linked to a request only while the request is Acknowledged, only once, and
  only as a non-empty id. The link is a bare `Guid` (like `StudioHintId`): Relationships holds no reference
  to Scheduling, and the aggregate stays `IPlatformOwned`. Acknowledging itself creates nothing.
- Severity: Medium
- Error Code: `relationships.interest_request_not_acknowledged`, `relationships.interest_request_already_linked`,
  `relationships.linked_session_required`
- Notes: Enforced by the aggregate. A race between two links is refused by the row's `xmin` concurrency token.
  TRC-INDIVIDUAL-001, TRC-INTEREST-001.


### INV-REL-015
- Context: Relationships
- Aggregate: ContactRequest (Relationships module, `IPlatformOwned`, DEC-422, #11042)
- Rule: The same asker (a space or a teacher, as a pair of kind and id) may not ask the same person again until 30 days after the answer time of the latest declined request; one open request at most per asker and person. The waiting time counts over the asker, not over whoever pressed the button, so a second administrator of one space cannot step round it.
- Severity: Medium
- Error Code: `relationships.contact_ask_cooldown`
- Notes: An ask nobody answers expires after 30 days (D52-X7a) and starts NO waiting time: only a decline does. **Application-enforced**, like INV-REL-008 — a rule over several instances cannot live in one. The pure rule is `ContactRequest.EnsureMayAsk(lastDeclinedAtUtc, now)` (30 days from `WaitAfterDecline`, allowed at exactly 30 days, clock passed in); `SendContactRequestHandler` reads the latest declined row of the pair (`IContactRequestRepository.GetLastDeclinedAtAsync`) and calls it, and the partial unique index `ux_contact_requests_open_pair` (`WHERE status = 'Open'`, keyed on asker kind, asker id and person) holds the one-open-request rule race-proof — the repository translates its refusal, matched by name, into `relationships.contact_ask_already_open`, and an `xmin` conflict between two answers into `relationships.contact_ask_not_open`. In-aggregate refusals on the same type: `relationships.contact_ask_self_forbidden`, `relationships.contact_ask_reason_too_long` (the trimmed reason exceeds `MaxReasonLength` = 500 — free text sent to a third party and copied into the outbox payload), `relationships.contact_ask_not_open` (an answer is legal only from Open), `relationships.contact_ask_channel_required` («Відкрити» with no channel is «Не зараз»), `relationships.contact_asker_invalid` (an empty asker id).

### INV-REL-011
- Context: Relationships
- Aggregate: CollaborationRecommendation (Relationships module, `IPlatformOwned`)
- Rule: A recommendation requires that the recommender follows BOTH the studio and the practitioner
  (`FollowEdge`), that the practitioner has not blocked them (`FollowBlock`), and that the pair has no live
  `StudioCollaboration` (Active/Paused; a pending Invited is not disclosed — see Notes). At most one Open **or Dismissed** recommendation exists per
  (recommender, direction, studio, practitioner): a Dismissed row is the permanent per-recommender block, so it
  is the same row as the dedup. Expired and Superseded rows free the pair again.
- Severity: Medium
- Error Code: `relationships.recommendation_unavailable` (no follow of either side, a block, or no such target —
  one code for all three), `relationships.already_collaborating`, `relationships.duplicate_recommendation`
- Notes: **Application-enforced** (`RecommendCollaborationHandler`, #6775) — it reads sibling rows, follow edges
  and, through `IStudioCollaborationProbe`, another module. A blocked retry after a Dismiss answers with the
  duplicate code so the dismissal is not disclosed. The block is per recommender AND per direction (owner,
  2026-10-01): a dismissal comes from the recipient, and the two directions have different recipients, so a
  practitioner dismissing «studio → practitioner» says nothing about whether the studio wants «practitioner →
  studio». Someone else may still recommend the same pair. A pending `Invited` collaboration answers with the
  same `relationships.recommendation_unavailable` as no relationship, because an unaccepted invitation is not
  public; only an established (Active/Paused) one answers `relationships.already_collaborating`. The partial unique index `ux_collaboration_recommendations_open_or_dismissed` backs this (#6776): one Open-or-Dismissed row per recommender, direction, studio and practitioner. In-aggregate refusals on
  the same type: `relationships.self_recommendation_forbidden`, `relationships.recommendation_note_too_long`
  (`MaxNoteLength` = 500), `relationships.recommendation_not_open` (Dismiss/Expire/Supersede are legal only from
  Open), `relationships.recommendation_not_yet_expirable` (Expire before `OpenLifetime` = 7 days has run).
  TRC-COLLAB-RECOMMEND-001.

### INV-REL-012
- Context: Relationships
- Aggregate: CollaborationRecommendation (Relationships module, `IPlatformOwned`)
- Rule: Spam cap — at most **3** concurrent Open recommendations from one recommender, in one direction, to one
  recipient (the practitioner for `StudioToPractitioner`, the studio for `PractitionerToStudio`)
  (`RecommendCollaborationHandler.MaxOpenRecommendationsPerRecipient`, #6775). A resolved recommendation frees
  its place.
- Severity: Medium
- Error Code: `relationships.too_many_open_recommendations`
- Notes: **Application-enforced** — a count over sibling rows, like INV-REL-010, with the same accepted race.
  TRC-COLLAB-RECOMMEND-001.

### INV-REL-013
- Context: Relationships
- Aggregate: CollaborationRecommendation (Relationships module, `IPlatformOwned`)
- Rule: A recommendation is a signal and nothing else. It never creates, activates or alters a
  `StudioCollaboration`, and it is never a trust signal: it emits no `TrustSignalIssued`, and no consumer may
  read it as endorsement or reputation (Poruka and the trust ledger are stakes a studio makes, DEC-020).
  Relationships references no Practitioner project; the only cross-module reads are the BuildingBlocks probes
  `IStudioCollaborationProbe` and `IStudioHostProbe`, neither of which can write.
- Severity: High
- Error Code: N/A (a structural invariant)
- Notes: A recommendation closes as `Superseded` when the pair becomes a live collaboration by any route (#6776
  consumes `CollaborationInvited` and `CollaborationActivated`). Only the recipient may dismiss — the practitioner, or any host of the studio, the
  dismissal applying to the studio as a whole; a missing id and "not addressed to you" answer with one code,
  `relationships.recommendation_not_found`. TRC-COLLAB-RECOMMEND-001.

---

## Scheduling

### INV-SCH-001
- Context: Scheduling
- Aggregate: Schedule
- Rule: Schedule slot time windows must be valid and non-corrupt.
- Severity: High
- Error Code: `schedule.slot_invalid_time_range`

### INV-SCH-002
- Context: Scheduling
- Aggregate: Schedule
- Rule: Cancelled class/slot cannot be opened for booking.
- Severity: High
- Error Code: `schedule.class_cancelled`

### INV-SCH-003
- Context: Scheduling
- Aggregate: PractitionerAvailability
- Rule: A practitioner's Unavailable ranges must be individually valid (Start < End) and pairwise
  non-overlapping, enforced per PractitionerId across every studio the practitioner works with — not
  per tenant. PractitionerAvailability is IPlatformOwned, not ITenantOwned (#4479).
- Severity: High
- Error Code: `scheduling.availability_range_overlap`, `scheduling.availability_invalid_range`,
  `scheduling.availability_invalid_window`, `scheduling.availability_range_outside_window`

### INV-SCH-004
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: A practitioner cannot be assigned to (self-claimed or admin-substituted onto) a session whose
  time range overlaps one of their own Unavailable ranges (INV-SCH-003). Enforced at
  `ScheduleSlot.ClaimByPractitioner` and `ScheduleSlot.AssignInstructor` call sites
  (`ClaimSlotHandler`, `UpdateScheduleSlotHandler`) via `PractitionerAvailabilityGuard`; not enforced at
  initial slot creation (#4480 scope — see the guard's own remarks). Hard block, no override path. A
  `StudioInstructor` with no `LinkedActorId` (unregistered roster entry) has no Unavailable calendar and
  is unaffected.
- Severity: High
- Error Code: `schedule.practitioner_calendar_unavailable`

### INV-SCH-HALL-001
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: `Capacity ≤ Hall.Capacity`, conditional on `HallId.HasValue` (DEC-109/#4952) — a venue-less slot
  has no hall to bound capacity by, so the check no-ops rather than refusing. Previously implicit (a code
  comment on `ScheduleSlot.cs`, never a documented invariant); formalized here in the same change that
  made `HallId` optional.
- Severity: Medium
- Error Code: `schedule.slot_capacity_exceeds_hall`

### INV-SCH-005
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: DEC-109/#4952 — `HallId.HasValue` implies `TenantId.HasValue` (a hall is always a tenant's own
  row; naming one without the tenant that owns it is meaningless). Implication, not equivalence: a
  tenant with no hall is legal (a studio's own off-site event). A venue-less slot (`TenantId` null) must
  be owned by `SlotOwner.Practitioner` — a `Studio`-kind owner is meaningless with no tenant to name.
  DEC-109 addendum/#6480 — the same rule applies per-occurrence to `CreateSlotSeriesCommand`'s batch
  producer: every `ScheduleSlot` it mints for a venue-less series obeys this invariant identically, since
  each is created through the same `ScheduleSlot.Create` door the single-slot path uses.
- Severity: High
- Error Code: `schedule.hall_requires_tenant`, `schedule.venueless_slot_requires_practitioner_owner`,
  `schedule.slot_owner_required`

### INV-SCH-006
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6765 — a slot of type `Individual` has `Capacity` exactly 1. Enforced on `Create`, on
  `UpdateDetails` (a second seat cannot be added) and on `SetEventType` (a group class cannot be retyped
  into an individual one while it has more than one seat). An individual slot is never part of a series:
  the existing `Series`/`RecurrenceGroupId` agreement already refuses it (`schedule.event_type_series_locked`).
- Severity: Medium
- Error Code: `schedule.individual_capacity_must_be_one`

### INV-SCH-007
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6765 — `ByInvitation` may be set only on an `Individual` slot, and only at creation; a
  by-invitation slot cannot be retyped away from `Individual`. A by-invitation slot is returned by no
  public reader — discovery (`GetPublicOpenSlots`), the studio's bookable list (`GetAvailableSlots`), the
  public class calendar and booking calendar, the followed-teacher feed (`GetStudentFeed`), the public
  iCal feed, the public studio directory's "has open classes" check — and is not announced to the
  studio's Telegram groups. The readers are application-enforced: the aggregate holds the flag, each
  public reader filters on it — including the public booking page's slot lookup (`/s/{slug}/book/{slotId}`,
  #6767), which answers it with the same "nothing to book" result as any other unbookable slot. The owner's and
  the instructor's own views still return it.
- Severity: High (privacy — that two named people meet is not public)
- Error Code: `schedule.by_invitation_requires_individual`

### INV-SCH-008
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6978 / DEC-163, restated for Hybrid by #7308 / DEC-196 — an `Online` **or `Hybrid`** slot has a `MeetingLink`; an `InPerson` slot has none. The database check `ck_schedule_slots_online_link` is `(format IN ('Online','Hybrid')) = (meeting_link IS NOT NULL)`.
- Severity: High
- Error Code: `schedule.online_link_required`, `schedule.meeting_link_requires_online`
- Notes: #7308 — a draft may be born without its link; it cannot be opened without one, for Online and Hybrid alike.

### INV-SCH-009
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6978 (applies unchanged to a Hybrid class's link, #7308) — a `MeetingLink` is an https URL on a public DNS host: no credentials, no non-default port, no IP literal in any encoding, no single-label host, no `localhost`/`*.local`/`*.internal`/`*.lan`/`*.intranet`/`*.home.arpa`, at most 2048 characters. FlowOS never fetches the link.
- Severity: High (security — a stored internal address must never be reachable through a server-side fetch)
- Error Code: `schedule.meeting_link_invalid`, `schedule.meeting_link_too_long`

### INV-SCH-010
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6978, restated by #7308 / DEC-196 — an `Online` slot has no `HallId`, no typed address and no GPS point; the link is the venue. A **`Hybrid` slot is the opposite on this point**: it keeps its place, and must have one — a hall, a typed address or a GPS point — because the class is held somewhere as well as online (capacity counts the hall's seats; the online part is not limited). `TenantId` may stay set (DEC-109). `UpdateDetails` refuses a hall on an online class (the edit path is not a back door).
- Severity: Medium
- Error Code: `schedule.online_class_has_no_venue` (Online with a place), `schedule.hybrid_class_requires_place` (Hybrid with none — at create, and when a hybrid draft is opened)
- Notes: #7308 — the Pro gate and the weekly online quota apply to Hybrid as to Online (it contains online; D17-Q1). Hall and instructor availability apply to Hybrid as to InPerson. `MoveOnline` (DEC-236) may turn a Hybrid class Online when its hall rental is cancelled: the narrow exception of INV-SCH-011 extends to it. Format stays fixed at creation otherwise.

### INV-SCH-013
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7904 / DEC-362 B-5 — a class a practitioner holds in a studio's hall is the PRACTITIONER's: `Owner` is the person and `TenantId` is the venue (the studio). `PlaceInLeasedHall` gives a venue-less practitioner draft that venue without touching the owner; it is allowed only on an unopened in-person practitioner-owned draft with no place yet, and the Application layer is what proves the lease. The same drafts, and only they, may PLAN a hall instead (`PlanLeasedHall`, #11695): the choice is remembered, the draft gets no venue, and `OpenSlotForBooking` places it after proving the lease again.
- Severity: High (ownership)
- Error Code: `schedule.draft_owner_not_practitioner`, `schedule.draft_already_placed`, `schedule.no_lease_for_hall`

### INV-SCH-011
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6978 — `Format` is fixed at creation; a host cancels and recreates. Changing it on a class that may already have bookings changes what clients signed up for.
- Severity: Medium
- Error Code: `schedule.format_locked`
- Notes: DEC-236 (D18-C2, 2026-10-12) — one **narrow exception**: `MoveOnline(link)` changes `InPerson → Online`, only as part of cancelling a hall rental, only before the start and on a slot that is not cancelled; it clears the hall, address and coordinates (INV-SCH-010) and applies the link rules of INV-SCH-012. `EnsureFormatUnchanged` and the edit form are unchanged. Implemented by #7384: `ScheduleSlot.MoveOnline` and `MoveSlotOnline` (owner-only; the owner's weekly online quota is checked first; a repeat with the same link is a no-op, any other online class is `schedule.class_already_online`).

### INV-SCH-012
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #6978 — the link is repairable until the class ENDS (unlike the time, which freezes at the start, #3067), and never on a cancelled class. A participant sees it only from 30 minutes before the start until 2 hours after the end; the host reads it with no window. The link is in no event, shared DTO, public feed or log line.
- Severity: High (privacy)
- Error Code: `schedule.slot_already_ended`, `schedule.class_cancelled`

### INV-SCH-014 — a draft may be incomplete; opening booking is where it is completed
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7306 / DEC-204 item 7 — `ScheduleSlot.CreateDraft(tenant?, title, owner?)` mints a `Draft` slot with only an owner and a title; the time range, capacity, discipline, price, hall and instructor are optional on it (`TimeRange` and `Capacity` are NULL until given). What a draft already enforces: the title (`schedule.slot_title_required`, `…_too_long`), the ownership rules of Create (`schedule.slot_owner_required`, `schedule.venueless_slot_requires_practitioner_owner`, `schedule.slot_owner_tenant_mismatch`), `schedule.hall_requires_tenant`, and each optional field that IS given by the rule Create applies to it. `OpenBooking` (the Draft → BookingOpen transition) enforces every invariant Create enforces, with the SAME keys: a valid time range (`schedule.slot_invalid_time_range`), a start not in the past for a slot born as a draft (`schedule.slot_start_in_past`), a positive capacity within the hall's (`schedule.capacity_invalid`, `schedule.slot_capacity_exceeds_hall`), a discipline (`schedule.discipline_required`), a non-negative price, and one seat for an Individual. A draft with a missing field cannot be opened; it stays a draft. An online draft is born online (the format is fixed at creation, INV-SCH-011) without a hall and may lack its link until it is opened (`schedule.online_link_required`). The checks that live in `CreateScheduleSlotHandler` rather than in the aggregate run in `OpenSlotForBookingHandler` for a draft (#7860), in the order and with the keys of the create path: the Pro gate on an online class, asked of the owning studio and failing closed when no entitlement query is wired (`platform.pro_required`); the discipline taxonomy (`schedule.discipline_unknown`); then the hall / instructor overlap against other non-cancelled classes with the draft itself excluded (`schedule.hall_unavailable`, `schedule.instructor_unavailable`; an online draft with no instructor has nothing to compare). Not yet run for a draft: the resolution of a practitioner's class inside a studio's hall under a host lease (the draft's owner stays the studio unless a venue-less practitioner draft names one).
- Events: a draft raises nothing. `ScheduleCreated` (and `SlotInstructorAssigned`) is raised ONCE, at `OpenBooking`, with the real start/end/capacity (`CreationPending` marks a slot that has not announced itself yet); a draft cancelled before it was opened raises no `ClassCancelled`. A slot created through `Create` announces itself at once, as before.
- Severity: High
- Error Code: as above; `schedule.slot_not_a_draft` (`UpdateDraftDetails` on a slot that is open), `schedule.slot_has_no_time` (a reader of classes met a timeless draft — `ScheduledRange`)
- Notes: readers of classes (feeds, calendars, availability, the public listings) read the range through `ScheduledRange`; every list is cut by a time window, which a timeless draft is in none of. A reader that can be handed a draft by id (event detail, class availability, slots-by-ids, the edit read, the claim) answers "not found" / "not open" for a draft without a time.

### INV-SCH-016 — a class is paused by hand, with the time it goes on
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7309 / DEC-182 item 3, DEC-192 F2 — `Pause(resumeAt, now)` is allowed only on a `BookingOpen` class that has not ended, with `resumeAt` in the future; it sets `Status = Paused` (= 3, appended: the status is persisted by ordinal) and `ResumeAtUtc`. `Resume(now)` is allowed only on a `Paused` class and clears the time. No reason is asked or stored. A paused class is not bookable (`IsBookableAt` is `BookingOpen`-only) and `Cancel` still works on it (`ClassCancelled.WasBookingOpen` is true, the time is cleared).
- Events: `ClassPaused(resumeAt)`, `ClassResumed`; the passing of the resume time raises nothing.
- Severity: Medium
- Error Code: `schedule.slot_not_open_for_pause`, `schedule.slot_already_paused`, `schedule.slot_already_ended`, `schedule.resume_time_in_past`, `schedule.slot_not_paused`
- Notes: availability checks exclude only `Cancelled`, so a paused class still holds its hall and instructor.

### INV-ATT-005 — the occurrence of a class moved after an alarm is closed as Moved, and the new time opens a new one
- Context: Attendance
- Aggregate: ActOccurrence
- Rule: #7347 / DEC-385 item 7 — `MarkMoved(now)` closes an occurrence that is still being run (`Open` or `Closing`) with the outcome `Moved` (= 4, appended after `Abandoned = 3`: the status is persisted by ordinal) and drops its alarm hold. A sealed act is settled and refuses (`act.occurrence_already_sealed`); an abandoned or already moved one is left alone. Nothing is resolved, proved, credited or debited, and the marks of the old time count for nothing; a moved act refuses roster edits (`act.occurrence_moved`). The class's NEW time opens a new occurrence: the unique key over (tenant, slot) is filtered to `status <> 4`, and `FindBySlotAsync` / `FindStatusesBySlotIdsAsync` ignore a Moved row. The move is driven by Scheduling's `ClassMovedPending` through an outbox handler in the composition root; the command is quiet when the class has no occurrence, and quiet for one opened AFTER the move (a redelivery must not close the new time's occurrence).
- Events: `OccurrenceMoved` (no presence proof, republishes nothing).
- Severity: Medium
- Error Code: `act.occurrence_moved`
- Notes: layer 5/7 of #7347.

### INV-ATT-004 — a class held by an alarm is not abandoned, and the held time is not the host's closing time
- Context: Attendance
- Aggregate: ActOccurrence
- Rule: #7347 / DEC-229 item 6 — `HoldForAlarm(since)` is allowed on an `Open` or `Closing` occurrence and records `AlarmHeldSinceUtc`; a second hold is a no-op, and so is a hold that is not newer than the latest release seen (`AlarmLastReleasedAtUtc`: outbox delivery is at-least-once and an «ended» can be handled before its «entered», and a hold that stuck would exclude the occurrence from the timeout for good). `ReleaseFromAlarm(ended)` records `AlarmLastReleasedAtUtc`, adds to `AlarmHeldTotal` only the part of the hold that lies AFTER `ExpectedEndAt` (the host's closing window opens when the class ends, so an alarm inside the class took none of it) and clears the hold; a release with nothing held adds no time, so a redelivery counts it once. The timeout sweep (`FindOpenPastGraceAsync`, shared by `OccurrenceTimeoutService` and the unclosed-class reminder sweeper) never returns a held occurrence and measures the grace from `ExpectedEndAt + AlarmHeldTotal` (owner 2026-10-28: the alarm does not eat the closing time). A sealed or abandoned occurrence is never held.
- Events: none raised by Attendance; it reacts to Scheduling's `ClassAlarmEntered` / `ClassAlarmEnded` through two outbox handlers in the composition root.
- Severity: Medium
- Error Code: none (both commands are quiet when the class has no occurrence yet: an alarm can begin before it opens)
- Notes: an occurrence that OPENS while its class is already in an alarm is held from the alarm's start: `OpenActOccurrenceCommand` / `OpenOccurrenceOnScheduleCommand` carry `AlarmSinceUtc` (the slot's `AlarmSinceUtc`, passed by the composition root). Layer 3/3 of #7347.

### INV-ATT-003 — an occurrence remembers the practices of the class's parts as they stood when it opened
- Context: Attendance
- Aggregate: ActOccurrence
- Rule: #7345 / DEC-384 item 1 — `ActOccurrence.PracticedDisciplines` is the distinct practices (trimmed, case-insensitive) of the class's parts, part 0's first, fixed at `Open()` / `OpenOnSchedule()` like `Discipline` and `Conductor`: a later edit of the slot does not change what the occurrence credits. The first practice is `Discipline` (a list that opens with another is refused, `act.practiced_disciplines_disagree`). A class of one practice stores the EMPTY list, so an ordinary class is byte-identical to before; `CreditedDisciplines` reads the empty list as just `Discipline`, and as nothing when the slot named no practice.
- Events: none new (`OccurrenceSealed` is re-read by its consumers).
- Severity: Medium
- Error Code: `act.practiced_disciplines_disagree`
- Notes: persisted as one jsonb list (`act_occurrences.practiced_disciplines`, default `[]`). Crediting mastery from it is #7345 layer 3b; layer 3a only remembers.

### INV-SCH-018 — an alarm holds a class; it is a state, not a pause
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7347 / DEC-229 item 5 — `EnterAlarm(now)` is allowed only on a `BookingOpen` or `Paused` class that has not ended (an alarm overrides a pause, owner 2026-10-28: the pause's `ResumeAtUtc` is kept through the alarm); it sets `Status = Alarm` (= 4, appended after `Paused = 3`: the status is persisted by ordinal) and `AlarmSinceUtc`. A class already in `Alarm` is left as it is and raises nothing (an alarm source may repeat itself, an outbox may redeliver). `EndAlarm(now)` is allowed only on a class in `Alarm`, clears `AlarmSinceUtc` and returns it to `Paused` when a `ResumeAtUtc` was kept, otherwise to `BookingOpen`. An alarm changes neither the bookings, the payment nor the hall; the class stays listed and is not bookable. `Pause` / `Resume` refuse a class in `Alarm`. `Cancel` works on it (`ClassCancelled.WasBookingOpen` is true, the alarm is cleared and `ClassAlarmEnded` is raised so a consumer that began holding the class on `ClassAlarmEntered` is told it stopped).
- Events: `ClassAlarmEntered`, `ClassAlarmEnded` (carries when the alarm began). FlowOS announces nothing of its own (DEC-266).
- Severity: Medium
- Error Code: `schedule.slot_not_open_for_alarm`, `schedule.slot_already_ended`, `schedule.slot_not_in_alarm`, `schedule.slot_not_found` (a lookup that is not the tenant's, or a null tenant on a studio's class)
- Notes: built in layers 1/3, 2/3 and 3/3 (part) of #7347 (the occurrence side is INV-ATT-004). The space's rule is read through `IShelterRuleQuery` (BuildingBlocks; DEC-359 keeps the rule in the place's shelter amenity, no second store) when an alarm begins (DEC-385): «Пауза й укриття» enters Alarm, «Продовжуємо на місці» leaves the class as it is, «Скасовуємо» enters Alarm and cancels through `CancelFromAlarm` (a started class may be cancelled ONLY as the way out of an alarm; a manual `Cancel` of a started class still refuses with `schedule.slot_already_started`), and the refund follows `ClassCancelled`. A space that set no rule of its own (a studio that declared no shelter, a class with no studio) runs by the default rule (pause, 45 minutes), and `EnterSlotAlarmCommand` / `EndSlotAlarmCommand` take a null tenant that reaches ONLY a class with no studio. An online class has no alarm. Not built yet: the move past the threshold («перенесено, час уточнюється», «Потребує дії · оберіть новий час») and the three-hour «відбій не надійшов» item — both behind a board, the second behind the signal of #7348.

### INV-SCH-019 — a class moved after an alarm keeps its bookings and payment, and waits for the host to choose a time
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7347 / DEC-385 item 6 — `MoveFromAlarm(now)` is allowed only on a class in `Alarm`: it sets `Status = MovedPending` (= 5, appended after `Alarm = 4`: the status is persisted by ordinal), clears `AlarmSinceUtc` and `ResumeAtUtc`, remembers the time it had as `OriginalStart` (D13-R5), and keeps its bookings, payment and hall (nothing is cancelled, refunded or released). `ChooseNewTime(range, now)` is allowed only on a `MovedPending` class: the new time must be valid, ahead of now, and of the same length (a change of length breaks the sum of the parts); the class is `BookingOpen` again and `ScheduleUpdated` tells the calendar. A moved class is not bookable, may still be cancelled by the host (it has no time to have started), and cannot be paused, alarmed or edited by time any other way. The host's choice of the new time is held to the same hall and instructor check as any edit of a class's time (`SlotAvailabilityGuard`: `schedule.hall_unavailable` / `schedule.instructor_unavailable`), and `SuggestNewTimeQuery` offers a week on at the same time and says whether it is free.
- Events: `ClassAlarmEnded` (the alarm ends because the class is moved, so Attendance releases its hold), `ClassMovedPending` (carries the time it was moved from), then `ScheduleUpdated` on the new time.
- Severity: Medium
- Error Code: `schedule.slot_not_in_alarm`, `schedule.slot_not_moved_pending`, `schedule.slot_invalid_time_range`, `schedule.new_time_in_past`, `schedule.moved_class_length_changed`
- Notes: the threshold is the space's (`IShelterRuleQuery`: only «Пауза й укриття» has one; a space that set no rule of its own — a studio that declared no shelter, and a class with no studio — runs by the default, 45 minutes). `AlarmTransferSweeper` (Web) moves classes past it, behind `AlarmTransfer:Enabled` (default off: nothing raises an alarm until #7348). Layer 4 of 7 of #7347; the occurrence side is INV-ATT-005 (5/7), the host's surfaces (the «Потребує дії» item, the detail, choosing the time) are 6/7, and telling the booked on `ClassMovedPending` / the new time is 7/7.

### INV-SCH-020 — an in-person class with no studio names its place
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #8950 / DEC-385 item 8 — creating an in-person class (`ClassFormat.InPerson`) with no `TenantId` is refused unless it carries a non-blank address (`Location`) or a point on the map (`GeoLocation`). A draft is born without a place and `OpenBooking` refuses it the same way: only a draft is checked there (`CreationPending`), since a class created whole passed the check when it was made. Not covered: an online class (INV-SCH-010 — the link is the venue), a hybrid class (its own rule, INV-SCH-008), a class that has a studio (the studio is the venue), a draft taken into a studio's hall (`PlaceInLeasedHall` sets the tenant), and `CreateHistoricalFixture` (seed data that predates the rule).
- Events: none when the class is refused; `ClassPlaceSet` when the place of an open class is set later (layer 2/3).
- Severity: Medium
- Error Code: `schedule.place_required`, `schedule.slot_has_a_venue` (layer 2: setting the place of a class that has a studio), `schedule.alarm_requires_place` (layer 3: an alarm for a class with no studio and no place)
- Notes: layers 1 and 2 of 4 of #8950. The paths that create a class are listed in `ScheduleSlotCreationSitesGuardTests` (Architecture): a new call of a `ScheduleSlot` factory fails it until the list says how the new path meets this rule. The place of a class that already exists is set by `ScheduleSlot.SetPlace` through `SetSlotPlaceCommand` (layer 2/4): only the practitioner who owns it, only a class with no studio (a studio's class, a draft taken into a leased hall and a request to a foreign studio refuse with `schedule.slot_has_a_venue`; an online class with `schedule.online_class_has_no_venue`), and it cannot clear a place (`schedule.place_required`). The edit paths (`UpdateDetails`) never wrote the place, so they cannot clear it. A draft saved with no place can be opened once it has one. Layer 3/4: `SetPlace` on an open class also raises `ClassPlaceSet`; an alarm is a fact about a place, so `EnterAlarm` refuses a class with no studio and no place (`schedule.alarm_requires_place`); and `ClassPlaceItemSweeper` (Web, behind `Release.Scheduling.ClassPlaceItem`, dark in production) opens the item «Додайте адресу заняття» (`ActionItemType.ClassPlace`) for the practitioner who owns each such class that predates the rule, closed by `ClassPlaceSet` or `ClassCancelled`, lapsing at the end of the class; existing classes and the migrations are not changed. The «Де» step keeps the address of a «особисто» draft at «Інше місце» (layer 4/4, the page gives it to the draft through `SetSlotPlace` right after the draft exists; no pixel changes, the boards `EventWherePersonal` stand). The row of the item in «Потребує дії» still has no board.

### INV-SCH-017 — a class is an ordered list of parts that add up to its time
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7345 / DEC-229 item 3 — `ScheduleSlot.Parts` is an ordered list of `SlotPart(Order, Discipline, LeaderId?, Minutes)`. A list given at creation has between one and six parts (`MaxParts`), the places `0..N-1` in order, a practice and at least five minutes (`MinPartMinutes`) on every part, and minutes that add up to the class's `TimeRange` exactly; part 0 names the same discipline and leader as the slot's own `Discipline` / `InstructorId` (the legacy fields are that part, not a second fact). A class created with no parts has an empty list and reads as the one part those fields describe. While a list is stored, part 0 IS the slot's `Discipline` and `InstructorId`, and the edit paths write both together: changing the discipline changes part 0's; `AssignInstructor` / `ClaimByPractitioner` name the person as leader of EVERY part that has none and leave a part already led alone (owner 2026-10-28; `AssignInstructor` on a fully-led class is refused, `schedule.parts_all_led`, and a claim on one is `schedule.slot_already_claimed`); a new length is taken by a single part and refused for several (`schedule.parts_edit_unsupported` — how to divide a new length among parts is not decided). A class given no parts reads, through `EffectiveParts`, as the one part its fields describe.
- Events: `ScheduleCreated` and `ScheduleUpdated` carry `Parts` (the effective list), additively — rows written before the field read as null.
- Severity: Medium
- Error Code: `schedule.parts_required`, `schedule.part_order_invalid`, `schedule.part_discipline_required`, `schedule.part_duration_invalid`, `schedule.part_too_short`, `schedule.parts_too_many`, `schedule.parts_duration_mismatch`, `schedule.parts_disagree_with_slot`, `schedule.parts_edit_unsupported`, `schedule.parts_all_led`; at the boundary (`CreateScheduleSlotHandler`) `schedule.discipline_unknown`, `schedule.part_leader_not_on_roster`, `schedule.part_leader_requires_studio`, `schedule.instructor_unavailable`
- Notes: that a part's practice is in the taxonomy and that its leader is on THIS studio's roster are facts the aggregate cannot see, so the handler checks them (a leader is checked for double-booking over THEIR part's window, not the whole class — owner 2026-10-28; the floor is `scheduling.slot_leader_windows` with `ex_slot_leader_windows_no_overlap`, one row per led part, rewritten with the slot in one transaction). A studio-less class (DEC-109) has no roster, so a part's leader there is null («leads the slot's owner»); any other person is refused until shared leading exists (DEC-276 G1). Stored as one jsonb list (`schedule_slots.parts`, default `[]`).

### INV-SCH-015 — the first time people were told is kept
- Context: Scheduling
- Aggregate: ScheduleSlot
- Rule: #7307 / DEC-201 (D13-R5) — when the time of a `BookingOpen` slot first changes, `ScheduleSlot.OriginalStart` takes the start it had before the change, and keeps it through every later move (the row strikes through the time the attendees were first told, not the previous hop). A `Draft` never sets it, because editing a draft tells nobody anything, and a cancelled slot cannot be moved at all (`schedule.class_cancelled`). An unchanged resubmission is not a move.
- Events: `ScheduleUpdated` carries `OriginalStart` (null until the first move); outbox JSON written before the field existed still deserialises.
- Severity: Medium
- Error Code: none new
- Notes: the choice left open by the issue (first move vs last move) is first move, because the row needs the first time attendees were told. Existing moved slots have no value, so their rows show no «Перенесено» until moved again.

---

## Booking

### INV-BKG-001
- Context: Booking
- Aggregate: Booking
- Rule: Confirmed bookings cannot exceed slot capacity.
- Severity: Critical
- Error Code: `booking.class_is_full`

### INV-BKG-002
- Context: Booking
- Aggregate: Booking
- Rule: Booking cannot be created for suspended tenant.
- Severity: Critical
- Error Code: `tenant.suspended`

### INV-BKG-003
- Context: Booking
- Aggregate: Booking
- Rule: One active booking per client-slot according to policy.
- Severity: High
- Error Code: `booking.duplicate_active_booking`

### INV-BKG-004
- Context: Booking
- Aggregate: Booking
- Rule: Cancellation must respect cancellation window policy. DEC-274 item 2 (#7474): that refusal now binds the system and host callers only. The participant's own cancellation (`allowAfterWindowWithoutRefund`) is accepted after the window while the class has not begun — the payment is kept (`BookingCancelled.WithoutRefund`), the seat goes to the queue, nothing is refunded; once the class has begun it is refused with `booking.class_already_started`. D52-X70 (#12332): a booking the participant moved themselves after the free-cancellation deadline (`Booking.MovedAfterCancellationDeadline`) opens no new deadline — their own cancellation of it keeps the payment (`WithoutRefund`) however early it is. A move made by the space or the teacher does not set the mark. A membership visit is not touched either way: it is consumed at the seal of the occurrence (`SealedVisitConsumptionAdapter`), never at booking or cancellation, so a cancellation has nothing to return.
- Severity: High
- Error Code: `booking.cancellation_window_expired`, `booking.class_already_started`

### INV-BKG-005
- Context: Booking
- Aggregate: Waitlist
- Rule: Waitlist promotion is first-in-first-out by `Position` (DEC-002): the repository reads the queue `OrderBy(Position)` and the oldest queued entry is offered a freed seat. There is no configurable priority or order rule. A lapsed offer returns its person to the queue at their old position; a declined one leaves it (`Removed`). AUD-BOOK-008: the key `booking.waitlist_promotion_invalid` that this entry used to name is thrown nowhere in the code and is unused; an out-of-order promotion step is `booking.invalid_waitlist_transition` (INV-BKG-010).
- Severity: Medium
- Error Code: none (`booking.waitlist_promotion_invalid` is unused)

### INV-BKG-006
- Context: Booking
- Aggregate: WaitlistEntry
- Rule: #6767 — nobody joins the waitlist of an `Individual` session: it has one seat and the practitioner
  chooses who takes it, so a queue has no meaning. `WaitlistEntry.Join` refuses it before the capacity check
  (a taken individual slot is always "at capacity" and would otherwise be the one place a queue was accepted).
  Booking cannot reference Scheduling, so the fact (`slotIsIndividual`) is resolved by the host from the slot's
  own `EventType` — `SlotStartLookup` for the staff and API doors, the loaded `EventDetailDto` for the student
  door — and never taken from a request body.
- Severity: Medium
- Error Code: `booking.waitlist_not_offered_for_individual`

### INV-BKG-007
- Context: Booking
- Aggregate: WaitlistEntry
- Rule: AUD-BOOK-002 / #8667 — a client who holds an active booking (any status but `Cancelled`) for the slot
  does not join that slot's waitlist: the client already has a seat, and a queue place could only end in
  `booking.duplicate_active_booking` on the accept path after another client was passed over.
  `WaitlistEntry.Join` refuses it (`bookerHasActiveBooking`); `JoinWaitlistHandler` resolves the fact with
  `IBookingRepository.HasActiveBookingForSlotAsync`, so the student, staff and API doors all get it. Ruled
  2026-10-26 (STOP 1). The queue also reconciles with the client's own booking (owner ruling 2026-10-27):
  `PromoteFromWaitlistHandler` skips a queued client who holds an active booking for the slot and offers the seat to
  the next, and `CloseWaitlistEntryOnBookingConfirmedHandler` (a `BookingConfirmed` outbox consumer) removes that
  client's `Queued` entry with reason `booked_directly`.
- Severity: High
- Error Code: `booking.duplicate_active_booking`

### INV-BKG-008
- Context: Booking
- Aggregate: Booking
- Rule: #8669 (AUD-BOOK-004) — a cancellation needs a reason, and a reason a person typed never enters the outbox.
  `Booking.Cancel` refuses a blank reason (the API answers 400). Only a system code (`BookingCancellationReasons`:
  `client_request`, `reschedule`, `host_transfer`, `host_added_in_error`, `payment_*`, `class_cancelled`, …) is
  written to `BookingCancelled.ReasonCode`; any other text is kept on the booking (`CancellationReasonCode`), is
  `[JsonIgnore]` on the event (`ReasonText`, so the outbox log never holds it) and is described into the
  personal-data export; the payload says `other`. `EraseStudentNotesHandler` clears a typed reason with the note;
  a system code stays. Same design as the student note (#7675, `BookingStudentNoteSet`).
- Severity: High
- Error Code: `booking.cancellation_reason_required`

### INV-BKG-009
- Context: Booking
- Aggregate: WaitlistEntry
- Rule: AUD-BOOK-001 / #8654 — one `Queued` entry per `(tenant, slot, client)` and one `Position` per entry of a
  slot, whatever the interleaving of concurrent joins. `JoinWaitlistHandler` runs its duplicate check, position
  read and insert under the slot capacity lock `CreateBookingHandler` takes (#6178), and the database is the
  second half: partial unique index `ux_waitlist_entries_queued_client_slot` on `(tenant_id, slot_id, client_id)
  WHERE status = 0` (`WaitlistStatus.Queued`) and unique index `ux_waitlist_entries_slot_position` on
  `(tenant_id, slot_id, position)` (positions count removed and promoted entries too, so one is never reused in a
  slot). `WaitlistRepository.SaveChangesAsync` answers a violation of either with
  `booking.duplicate_waitlist_entry`, matched on the index name, as the sequential path already does.
- Severity: High
- Error Code: `booking.duplicate_waitlist_entry`

### INV-BKG-010
- Context: Booking
- Aggregate: WaitlistEntry
- Rule: #8668 (AUD-BOOK-003) — a cancelled class closes its queue. On `ClassCancelled`, `CloseWaitlistForCancelledSlotHandler`
  moves every `Queued` and `Promoted` entry of the slot to `Removed` (reason `class_cancelled`) and releases a live
  offer's `PromotedForBookingId`. An `Accepted` entry stays: the person holds a booking, which the booking half cancels.
  The expiry sweep (`WaitlistPromotionExpiryWorker`) additionally offers a seat only while the slot is `BookingOpen`,
  so a lapsed offer on a class that is cancelled, paused or still a draft is not re-offered to the next person.
- Severity: Medium
- Error Code: `booking.invalid_waitlist_transition`

### INV-BKG-011
- Context: Booking
- Aggregate: Booking
- Rule: AUD-BOOK-008 — who may book, and when, beyond capacity and tenant state. A self-service booking needs only a signed-in person (D52-X51, #10525: the confirmed-email gate of #4787 and its phone escape of #5317 are lifted, since a Telegram sign-in has neither channel); the verified-phone gate of #4788 is deleted (DEC-432, ruling E, #12166), so no confirmation of the account is asked; the conductor's walk-in (`Booking.CreateForWalkIn`, #7328) skips the trial claim. A class accepts bookings only while it is open for booking (`booking.slot_not_open_for_booking`; the same refusal guards a waitlist join) and while it has not begun (`booking.class_already_started`). The host of a class does not book it (`booking.instructor_cannot_book_own_class`, `SlotParticipationGuard`). A studio that has closed public intake refuses with `tenant.booking_not_open`. Confirming a `Cancelled` booking is `booking.invalid_transition` (as is leaving a moved-online class from a booking that is not `Confirmed`, INV-BKG-014).
- Severity: High
- Error Code: `booking.slot_not_open_for_booking`, `booking.instructor_cannot_book_own_class`, `tenant.booking_not_open`, `booking.invalid_transition`

### INV-BKG-012
- Context: Booking
- Aggregate: Booking
- Rule: AUD-BOOK-008 — a trial claim (`trialRequested`) is refused when the client already has a confirmed booking in the discipline (`trial.not_eligible_for_discipline`), and a booking cannot be marked a discounted trial without being a trial (`trial.discounted_flag_without_trial`). A claim that passes raises `TrialClassClaimed`.
- Severity: Medium
- Error Code: `trial.not_eligible_for_discipline`, `trial.discounted_flag_without_trial`

### INV-BKG-013
- Context: Booking
- Aggregate: Booking
- Rule: AUD-BOOK-008 — the subject and the tenant of a booking are two axes (DEC-119 as refined by DEC-276, #7480), and the aggregate holds the half it can see. A `Client` subject always has a tenant (`booking.client_subject_requires_tenant`); a booking made for an actor on a studio's hall needs the slot to be a practitioner's (`booking.actor_subject_requires_practitioner_slot`) — a studio's own class mints a `Client`. A reader asks for the half that exists: `TenantId` of a tenant-less booking (`booking.tenant_id_not_applicable_for_platform_subject`), the client id of a `PlatformActor` subject (`booking.client_id_not_applicable_for_platform_subject`) and the actor id of a `Client` subject (`booking.platform_actor_id_not_applicable_for_client_subject`) each throw rather than return a made-up value. The account-merge step moves only a `PlatformActor` subject (`Booking.MoveSubjectToActor` -> `BookingSubjectReassignedOnMerge`; a `Client` subject: `booking.subject_not_platform_actor`).
- Severity: High
- Error Code: `booking.client_subject_requires_tenant`, `booking.actor_subject_requires_practitioner_slot`, `booking.tenant_id_not_applicable_for_platform_subject`, `booking.client_id_not_applicable_for_platform_subject`, `booking.platform_actor_id_not_applicable_for_client_subject`, `booking.subject_not_platform_actor`

### INV-BKG-014
- Context: Booking
- Aggregate: Booking
- Rule: AUD-BOOK-008 — the cancellation paths that are not the participant's own. Walk-in compensation (`CancelBecauseWalkInAdmissionFailed`, #7328) answers only for a booking made as a walk-in, still `Confirmed`, within `WalkInRollbackWindow` (5 minutes) of its confirmation, else `booking.walk_in_rollback_not_allowed`. Leaving a class moved online (`CancelBecauseClassMovedOnline`, DEC-236 item 5, #7385) needs the slot to have been moved online (`booking.class_not_moved_online`), the booking to have been made before the move (`booking.booked_after_class_moved_online`), to be `Confirmed` (`booking.invalid_transition`) and the class not to have started (`booking.class_already_started`). A venue-less booking is cancelled by the slot's owner (`CancelAsSlotOwner`, #6311), which refuses a booking that is not venue-less (`booking.not_venueless`) and a caller that is not the owner (`booking.cancel_not_slot_owner`); the window is Cancel's, unchanged.
- Severity: High
- Error Code: `booking.walk_in_rollback_not_allowed`, `booking.class_not_moved_online`, `booking.booked_after_class_moved_online`, `booking.not_venueless`, `booking.cancel_not_slot_owner`

### INV-BKG-015
- Context: Booking
- Aggregate: Booking
- Rule: AUD-BOOK-008 — online join and the student's note. A join is marked only on a `Confirmed` booking (`booking.online_join_requires_confirmed`) and only the first one raises `OnlineJoined`. A note is refused on a `Cancelled` booking (`booking.student_note_not_allowed`) and above `Booking.MaxStudentNoteLength` (500) characters after trimming (`booking.student_note_too_long`); an empty note clears it. The text never enters the outbox (INV-BKG-008).
- Severity: Medium
- Error Code: `booking.online_join_requires_confirmed`, `booking.student_note_not_allowed`, `booking.student_note_too_long`

### INV-BKG-016
- Context: Booking
- Aggregate: WaitlistEntry
- Rule: AUD-BOOK-008 — the waitlist offer's own lifecycle. Joining needs the slot to be at capacity (`booking.slot_not_at_capacity`; a seat that is free is booked, not queued). Expiry of an offer is allowed only once its window has run out (`booking.promotion_not_yet_expired`), and accepting is refused after it, even if the expiry job has not caught up (`booking.promotion_expired`). The email and phone gates of INV-BKG-011 apply to joining too. Every command that loads an entry or a booking by id answers `booking.waitlist_entry_not_found` / `booking.not_found` when it is absent.
- Severity: Medium
- Error Code: `booking.slot_not_at_capacity`, `booking.promotion_not_yet_expired`, `booking.promotion_expired`, `booking.waitlist_entry_not_found`, `booking.not_found`


### INV-BKG-017
- Context: Booking
- Aggregate: Booking
- Rule: #7370 / DEC-233 items 4–5 — a booking carries how the person attends, `AttendanceMode` (`InPerson = 0`, `Online = 1`, append-only, stored and serialised by ordinal). An in-person-only class fixes `InPerson` and an online-only class fixes `Online` (asking for the other is refused, not ignored); a hybrid class asks the person at booking. The hall's seats of a hybrid class are counted over confirmed `InPerson` bookings only (and held invitations): the online part has no seat limit, so an `Online` booking is never refused for seats, while an online-only class keeps its capacity. The mode can change until the class starts (`Booking.ChangeAttendanceMode`, under the slot capacity lock) — a seat of the hall is checked when moving to `InPerson` — and from the start on it is read-only. Rows that predate the column read `InPerson`.
- Severity: High
- Error Code: `booking.attendance_mode_required`, `booking.attendance_mode_not_offered`, `booking.attendance_mode_fixed`, `booking.attendance_mode_change_after_start`, `booking.class_is_full`
- Related: DEC-233, DEC-196, #7308, #7377

---

## Attendance

### INV-ATT-001
- Context: Attendance
- Aggregate: AttendanceRecord
- Rule: Marking attendance is idempotent for the same booking: marking a `Present` record `Present`, or a `NoShow` record `NoShow`, is a no-op (`MarkPresent` / `MarkNoShow` return `false` and raise no event). It is not an error. The opposite outcome is the conflict of INV-ATT-002. `AttendanceRecord` is a frozen read-only legacy archive (DEC-145); the live participation model is `ActOccurrence` (INV-ACT-*).
- Severity: High
- Error Code: n/a — idempotent no-op. The key this entry used to name, `attendance.already_marked`, is not thrown by any code.

### INV-ATT-002
- Context: Attendance
- Aggregate: AttendanceRecord
- Rule: `Present` and `NoShow` cannot be simultaneously final outcomes.
- Severity: High
- Error Code: `attendance.invalid_state_transition`

### INV-ACT-001
- Context: Attendance — Act & Proof-of-Participation (DEC-057)
- Aggregate: ActOccurrence
- Rule: Sealing (`Seal()`) never rejects an occurrence over a participant's platform-registration status. A tenant-local surrogate subject (`TrustSubjectRef.From(TenantId, ClientId)`, minted when a CRM `Client.LinkedActorId` is null) counts toward presence-key assembly exactly like a platform-rooted one; only a still-`Pending` part blocks sealing.
- Severity: High
- Error Code: n/a (a structural guarantee — the counterexample would be `Seal()` throwing on a surrogate part, which it does not)

### INV-ACT-002
- Context: Attendance — Act & Proof-of-Participation (DEC-057/DEC-058)
- Aggregate: ActOccurrence
- Rule: `TrustEdgeEligibilityRaised` is never emitted for a part whose subject is not platform-rooted (`IsPlatformRooted = false`) — a tenant-local surrogate raises and receives no trust-edge eligibility, at seal or on any later reconciliation (`ComputeEligibleEdges` is the one computation `EmitEdgeEligibilities`, `PendingLedgerEdges`, and `ReconcileLedgerEligibilities` all share, so the three cannot drift into disagreeing about it).
- Severity: Critical
- Error Code: n/a (silent suppression, not a thrown rejection — the invariant is what must NOT be emitted)

### INV-ACT-003
- Context: Attendance — Act & Proof-of-Participation (DEC-057)
- Aggregate: ActOccurrence
- Rule: `IssueTrustSignal` refuses a subject that is not platform-rooted — there is no platform account to move trust toward.
- Severity: High
- Error Code: `act.subject_not_platform_registered`

### INV-ACT-004
- Context: Attendance — conduct (DEC-147, proposed)
- Aggregate: ActOccurrence
- Rule: When a conductor is named (`Conductor` — the class's teacher at the start, with a platform account), every conduct write — the nine that call `EnsureConductor`: `RecordTeacherPresent`, `RecordStudentPresent`, `RecordAllStudentsPresent`, `AttachConfirmedWalkIn`, `RemoveWalkInPart`, `RecordOwnPaymentRequested`, `RecordPartNotFulfilled`, `HostResolvePresence` and `Seal(sealedBy, …)` — refuses any other actor, the host included. The corrections of a sealed roster are the same rule with the studio owner added (INV-ACT-015). With none named the aggregate refuses nobody and the Web client restricts conduct to a Host of the studio. The participant's own acts and the clock's `SealOnTimeout` are not conduct.
- Amendment (DEC-458): a Host of the studio passes the same check beside the named conductor. Who is a Host is Identity's fact, so the caller states it (`actingAsHost`); the aggregate ignores it for a class with no studio. The caller does not claim it for a class a practitioner holds in the studio's hall under a named teacher (D50-E6).
- Severity: Critical
- Error Code: `act.not_conductor`

### INV-ACT-005
- Context: Attendance — conduct (DEC-147, proposed)
- Aggregate: ActOccurrence
- Rule: A teacher who conducts never rules on the host's part, either way; a host part still `Pending` when the teacher seals, or when a Host seals a class somebody else leads (DEC-458), is closed as `NotFulfilled` with `Timeout` provenance, so the host may still self-attest after the seal.
- Severity: High
- Error Code: `act.host_part_not_rulable_by_teacher`

### INV-ACT-006
- Context: Attendance — walk-ins (DEC-148 rule 1, ratified 2026-09-27)
- Aggregate: ActOccurrence
- Rule: A walk-in attached by `AttachConfirmedWalkIn` — the person confirmed a code sent to their own phone — is Present and self-attested at the moment of confirmation, so its trust edges are never dormant; the subject must be platform-rooted, and re-attaching the same person creates no second part.
- Severity: High
- Error Code: `act.walk_in_requires_platform_subject`

### INV-ACT-007
- Context: Attendance — walk-ins (DEC-148 rule 2, ratified 2026-09-27)
- Aggregate: ActOccurrence
- Rule: A walk-in added without a code (host-marked) stays dormant until it corroborates itself, **or** until both (a) an order minted for exactly that walk-in part (`WalkInPaymentOrderId`, keyed by the part id) is settled by a provider — LiqPay, monobank or a POS terminal, never the desk/cash `PaymentAccepted`, which is the conductor's word — and (b) the part is `Present` when the occurrence is `Sealed`. Neither half alone wakes it. The settlement is a nullable `OwnPaymentSettledAt` stamp on the part, never a `PresenceEvidence` value; the wake is one-way (a refund does not re-sleep it); what it releases to the ledgers is INV-ACT-008. Once the conductor has asked a walk-in to pay (`OwnPaymentRequestedAt`, laid before any checkout exists), or its own payment settled, the part cannot be hard-removed: money may land on its order at any later moment, so a mistake is retracted as an absence.
- Severity: High
- Error Code: `act.walk_in_with_own_payment_not_removable`, `act.own_payment_only_for_walk_in`

### INV-ACT-008
- Context: Attendance — walk-in ledger credit (DEC-149)
- Aggregate: ActOccurrence
- Rule: A dormant walk-in (INV-ACT-007) raises no `TrustEdgeEligibilityRaised` at the seal or on a post-seal presence change, so neither the host's nor the teacher's ledger is credited for it. When it wakes, its edges become eligible again: at the seal if it woke before, via `CorroborateWalkInAfterSeal` if the walk-in confirms after, and through deferred settlement (`PendingLedgerEdges` / `ReconcileLedgerEligibilities`) if its own payment settles after the seal. Each edge is composed at most once, and an edge stays pending until the ledger has taken it (#8662): the seal and the self-attest handlers do not record it as composed; the composing layer does (`MarkLedgerEdgesComposed`), edge by edge, after `TrustLedger.AppendActEntry` appended it or the weight rule withheld it. An append that failed — an exception, a domain refusal — leaves the edge pending for the host's next sealed-roster reopen (`ReconcileLedgerEligibilities`). Not covered: a mark that fails after its append landed re-offers that edge, and the ledger has no idempotency key (occurrence + edge) to absorb it — a Practitioner decision.
- Severity: High
- Error Code: —

### INV-ACT-009
- Context: Attendance — host as arbiter (#3088, owner ruling 2026-07-21 and 2026-10-26, #8660)
- Aggregate: ActOccurrence
- Rule: A non-fulfilment the HOST recorded (`NonFulfilmentSource.Host` — a roster no-show or a `HostResolvePresence(…, NotFulfilled, …)` ruling) is the host's word, and no self-attestation of the participant overturns it, before the seal or after: `ConfirmOwnPresence` and `SelfAttestAfterSeal` refuse it, and `TrySelfAttestFromOnlineJoin` writes nothing (it answers `false`, being a consumer's entry point). The host may change their own ruling with `HostResolvePresence`. The asymmetry is deliberate: the host overriding a participant's own word is allowed and raises `PresenceDisputed`, while the participant overriding the host's ruling of absence is not, and raises no dispute — there is no participant→host dispute state. A non-fulfilment of any other provenance (`Timeout`, `SelfDeclared`) is not the host's word: the participant may still correct a `Timeout` one after the seal (`SelfAttestAfterSeal`), and confirm a `SelfDeclared` one before it. `DeclineOwnPresence` after a host ruling of presence is not covered by this rule.
- Severity: High
- Error Code: `act.non_fulfilment_not_self_correctable`

### INV-ACT-010
- Context: Attendance — concurrent writers (#8652, AUD-ATT-002)
- Aggregate: ActOccurrence
- Rule: Two writers that both change the occurrence row cannot both commit (a writer that only inserts child rows — a part, a signal — leaves the row, and so its version, untouched and is not covered): the row carries a Postgres `xmin` row version, so the second `SaveChanges` is refused instead of overwriting the first, and the events it staged (`OccurrenceSealed`, `AttendanceMarked`, `TrustEdgeEligibilityRaised`) never reach the outbox. `IActOccurrenceRepository.SaveChangesAsync` names the refusal `act.occurrence_conflict`; the two seal handlers (`SealActOccurrenceHandler`, `TimeoutSealActOccurrenceHandler`) run once more from a fresh load, where the aggregate's own guard answers against the winner's state (`act.occurrence_already_sealed`). So a double «Завершити» in two tabs, or the host against `OccurrenceTimeoutService`, seals once and the host-side ledger append runs once. Not covered: an idempotency key on `TrustLedger.AppendActEntry` (occurrence + edge) — a Practitioner decision, separate from this rule.
- Severity: High
- Error Code: `act.occurrence_conflict`

### INV-ACT-011
- Context: Attendance — one occurrence per slot (#8658, AUD-ATT-003; DEC-364)
- Aggregate: ActOccurrence
- Rule: There is at most one occurrence per (tenant, slot). The database holds the rule: `uq_act_occurrences_tenant_slot` is unique over (tenant, slot) and is `NULLS NOT DISTINCT`, so a studio-less class (a null tenant, DEC-364) is unique per slot too. The handlers' existence check is a read and does not serialise two openers, so the loser of a concurrent open reaches the index; `IActOccurrenceRepository.TryAddAsync` answers `false` for exactly that index (no other unique violation) and drops the loser's pending changes with the tracker. The clock-driven open (`OpenOccurrenceOnScheduleHandler`) is idempotent, so it returns `AlreadyOpen` with the winner's id; the host's open (`OpenActOccurrenceHandler`) throws `act.occurrence_already_open`, the same key a sequential second open gets and the one `AttendanceAdminClient` maps. No `DbUpdateException` reaches the caller.
- Severity: High
- Error Code: `act.occurrence_already_open`

### INV-ACT-012
- Context: Attendance — one part per subject (#8659, AUD-ATT-005, AUD-ATT-007)
- Aggregate: ActOccurrence
- Rule: A subject holds **one** part in an occurrence, in one role. `OwnPartOf` and `HostResolvePresence` read the first part of a subject, so a second part would be invisible to every later ruling and would leave the person both present and absent. Every path that adds a part for a named subject goes through one private `LayPart`, which refuses a part in a different role (`act.subject_already_holds_role`, the rule `RecordStudentPresent` already kept) and any second part for the subject (`act.part_already_exists`). The callers decide first whether a repeat is idempotent: `ExpectPart` for a subject who already holds that role's part lays nothing; `RecordPartNotFulfilled` converts a Pending part in place, does nothing on one already `NotFulfilled` (the same fact, no second `PartNotFulfilled`), and refuses one already `Present` (`act.part_already_present`) — a presence is overturned by `HostResolvePresence`, which raises `PresenceDisputed`, not by laying an absence beside it. `RecordTeacherPresent` for a teacher already ruled absent is refused by `LayPart` rather than laid a second time. A part with no subject (an unnamed role slot) is outside this rule.
- Severity: High
- Error Code: `act.subject_already_holds_role`, `act.part_already_exists`, `act.part_already_present`

### INV-ACT-013
- Context: Attendance — the no-show window (#8664, AUD-ATT-011, DEC-027)
- Aggregate: none — an **Application** rule, deliberately outside `ActOccurrence`
- Rule: A roster no-show may be recorded only once `AttendanceWindowPolicy.Default.NoShowWindowDuration` (15 minutes) has passed since the class's scheduled start. `RecordPartNotFulfilledHandler` checks it before it loads the occurrence and refuses with `attendance.window_not_expired`. The rule is not in the aggregate because the aggregate does not hold what it needs: an occurrence knows when the class is expected to END (`ExpectedEndAt`), not when it was scheduled to start (`OpenedAt` is when the roster was opened, which is not the slot's start), and `RecordPartNotFulfilled` takes no clock. The caller supplies `ScheduledStartAt` from the slot. Consequence, stated so it is not rediscovered as a gap: only this entry point is windowed. `HostResolvePresence(…, NotFulfilled, …)` — the conductor's ruling on a part of an open occurrence — and the timeout path (`ResolvePendingPartsAsNotFulfilled`) carry no window; both are the conductor's or the clock's word on an open act, not a first-minutes no-show. Moving the window into the aggregate needs a scheduled-start on the occurrence and a clock on the method, which is a change to the model and not part of #8664.
- Severity: Medium
- Error Code: `attendance.window_not_expired`

### INV-ACT-014
- Context: Attendance — the reflection window, held once (#8664, AUD-ATT-010, #3089)
- Aggregate: ActOccurrence
- Rule: The reflection window is **48 hours from `ExpectedEndAt`** (`ActOccurrence.ReflectionWindow`), closed for an `Abandoned` occurrence, and anchored on the end of the class — never on `SealedAt`. The aggregate holds it once: `IsReflectionWindowOpen(now)` is what its own guards ask (`SelfAttestAfterSeal`, `JoinBySelfAttest`, `CorroborateWalkInAfterSeal`, `IssueTrustSignal`, `PendingReflectionEdgesFor`, `IsSelfAttestableBy`, `IsWalkInCorroborableBy`), and `ActOccurrence.ReflectionWindowOpenAt(now)` is the same rule as a predicate a store translates to SQL, so the repository's inbox pre-filters (`FindSealedWithinReflectionWindowAsync`, `…ForSubjectAsync`) use it instead of a second spelling of the window. The two forms are pinned to each other at the window's edges by `ReflectionWindowRuleTests` and, against Postgres, by `ActOccurrenceReflectionWindowQueryTests`. Separately from the window, **issuing** a signal (`IssueTrustSignal`) and listing an act in the inbox still require a `Sealed` occurrence (`act.occurrence_not_sealed`, formerly named `act.presence_key_not_assembled` although no presence key is evaluated there): the ledger's edge eligibility is still raised at the seal and `HostResolvePresence` can still rewrite presence under an open act. `PendingReflectionEdgesFor` offers edges before the seal (#3089) but no surface can act on them until eligibility moves to the moment the second endpoint is Present — #3089's second definition-of-done line, not yet built.
- Severity: High
- Error Code: `act.reflection_window_closed`, `act.occurrence_not_sealed`

### INV-ACT-015
- Context: Attendance — correcting the roster of a sealed class (#9161, DEC-390)
- Aggregate: ActOccurrence
- Rule: A sealed roster is correctable only through `RemoveWalkInPartAfterSeal`, `AddWalkInAfterSeal` and `HostResolvePresenceAfterSeal`; the pre-seal methods keep refusing a sealed record (`act.occurrence_already_sealed`). A correction needs a `Sealed` occurrence (`act.occurrence_not_sealed`; `Abandoned` and `Moved` keep their own refusals), the window of INV-ACT-014 (`act.correction_window_closed`) and the conductor or the studio owner (`act.not_conductor`; the owner is the composing layer's answer, `actingAsStudioOwner`). Only a student part is corrected (`act.correction_only_for_students`), and only a walk-in is removed (`act.only_walk_in_removable`). A part whose trust has moved is refused (`act.correction_trust_moved`): its own attestation, a signal issued by or about it, a composed ledger edge, or a Present part that is not the dormant host-marked walk-in the seal withheld edges from. A Present part with a membership is refused (`act.correction_visit_drawn`), and one whose own payment was asked or settled keeps `act.walk_in_with_own_payment_not_removable` (DEC-148 rule 2). Nothing is compensated or deleted in the ledger (DEC-017). Events: `ParticipantRemovedAfterSeal`, `OccurrencePresenceCorrected`, and `ParticipantMarkedPresent` for an added or flipped-to-present person; both new events carry the tenant, null for a class with no studio.
- Amendment (DEC-459): «trust has moved» is now the person's own answer only — their attestation (`SelfAttestedAt`) or a signal they issued. Signals about them, composed ledger edges and the edges the close raised stay as history and lock nothing; a drawn membership visit locks nothing either: taking the mark off returns it, once, through the outbox (`VisitReturned` / `TeacherMembershipVisitReturned`). `act.correction_visit_drawn` is no longer raised; `act.correction_trust_moved` keeps its name and now means the person has answered. A part with an own payment stays locked.
- Severity: High
- Error Code: `act.correction_window_closed`, `act.correction_trust_moved`, `act.correction_only_for_students`, `act.only_walk_in_removable`, `act.not_conductor`

### INV-ACT-016
- Context: Attendance — the life of an occurrence (#8665, AUD-ATT-013)
- Aggregate: ActOccurrence
- Rule: An occurrence moves Open → Closing → Sealed, or is Abandoned, and each step refuses what does not belong to it. An `Abandoned` occurrence accepts no write that goes through `EnsureNotAbandoned` (`act.occurrence_abandoned`). `AdvanceToClosing` is refused before the class is expected to end (`act.occurrence_not_yet_closing`; `IsClosing(now)` is `Open` and `now ≥ ExpectedEndAt`) and is a no-op on a `Closing` one. `Seal` is refused while any part is still `Pending` (`act.cannot_seal_with_pending_parts`, DEC-059); the clock's timeout seal first closes the pending parts as `NotFulfilled` so that it can seal. A host's ruling is `Present` or `NotFulfilled`, never `Pending` (`act.cannot_resolve_to_pending`, on `HostResolvePresence` and `HostResolvePresenceAfterSeal`). A command that is given an occurrence id that names no occurrence says `act.occurrence_not_found` (thrown by the Application handlers, not by the aggregate).
- Severity: High
- Error Code: `act.occurrence_abandoned`, `act.occurrence_not_yet_closing`, `act.cannot_seal_with_pending_parts`, `act.cannot_resolve_to_pending`, `act.occurrence_not_found`
- Notes: written from the code of #8665, where the audit (AUD-ATT-013) found these five thrown and in no invariant. `act.occurrence_already_sealed` is named by INV-ACT-015 and `act.reflection_window_closed` by INV-ACT-014.

### INV-ACT-017
- Context: Attendance — who may speak about a part (#8665, AUD-ATT-013)
- Aggregate: ActOccurrence
- Rule: A person is heard about a part only if the occurrence expects them. A subject with no part in the occurrence has nothing to speak about: `OwnPartOf` refuses it (`act.no_expected_part_for_subject`), and so do the writes that look a student part up by subject (`RemoveWalkInPart`) or by part id (`WalkInPart`, which answers with its own key, `act.part_not_found`, so that a lookup by id is never told «no part for this subject»). Someone who is already `Present` cannot self-attest again after the seal (`act.already_present`). The teacher's role has one occupant: `RecordTeacherPresent` refuses a second, different subject when another already holds the role `Present` (`act.role_already_taken`; recording the same teacher again is not refused).
- Severity: High
- Error Code: `act.no_expected_part_for_subject`, `act.part_not_found`, `act.already_present`, `act.role_already_taken`
- Notes: `ConfirmOwnPresence`, `DeclineOwnPresence`, `SelfAttestAfterSeal`, `CorroborateWalkInAfterSeal` and `HostResolvePresence` read the part through `OwnPartOf`, so a stranger is refused before any evidence is looked at; the comment on `SelfAttestAfterSeal` names `JoinBySelfAttest` as what the caller does with that refusal. The comment above `EnsureSingleOccupantRoleNotTaken` says «Host and Teacher», but its only call site is the teacher's — the host's role is not guarded by it.

### INV-ACT-018
- Context: Attendance — the reflection signal (#8665, AUD-ATT-013; DEC-042)
- Aggregate: ActOccurrence
- Rule: `IssueTrustSignal` is a reflection between two people who were both there. The signaller and the subject must each hold a `Present` part (`act.signaller_not_participant`, `act.subject_not_participant`); the subject must be platform-rooted (INV-ACT-003); two students never signal one another (`act.student_student_edge_forbidden`, the hard anti-gaming rule of DEC-042); the edge must match the subject's role — a Teacher is signalled as knowledge, a Host as space (`act.edge_nature_mismatch`); one (signaller, subject, edge) is signalled once (`act.trust_signal_already_issued`), because reflection is a single judgement and not a tally; nobody signals themselves (`act.trust_signal_to_self`); and a dormant edge takes no signal until one end is corroborated (`act.trust_edge_dormant`, the same predicate that keeps it off the form). The occurrence must be `Sealed` (`act.occurrence_not_sealed`) and the window of INV-ACT-014 open before any of this is asked.
- Severity: High
- Error Code: `act.signaller_not_participant`, `act.subject_not_participant`, `act.student_student_edge_forbidden`, `act.edge_nature_mismatch`, `act.trust_signal_already_issued`, `act.trust_signal_to_self`, `act.trust_edge_dormant`
- Notes: the guards run in this order in the aggregate: sealed, window, signaller, self, subject, platform-rooted, student–student, nature, repeat, dormant.

### INV-ACT-019
- Context: Attendance — the dormant walk-in (#8665, AUD-ATT-013; DEC-148)
- Aggregate: ActOccurrence
- Rule: Two refusals keep INV-ACT-007 honest. A walk-in that has already corroborated itself (`SelfAttestedAt` is set) cannot be removed by the host — corroboration is exactly what woke its trust edge, and removing it would destroy the person's own word about a class they attended (`act.corroborated_walk_in_not_removable`). And `CorroborateWalkInAfterSeal` wakes only the dormant case — a `Present` part that `IsUncorroboratedHostMarkedWalkIn` (a walk-in whose evidence is still `HostMarked` and that its own settled payment has not already woken); a booked part, a part whose evidence is no longer the host's mark, one the host ruled absent, or one its own payment woke has nothing to wake there (`act.not_uncorroborated_host_marked_walkin`).
- Severity: High
- Error Code: `act.corroborated_walk_in_not_removable`, `act.not_uncorroborated_host_marked_walkin`
- Notes: a walk-in with its own payment has its own refusal, `act.walk_in_with_own_payment_not_removable` (INV-ACT-007).

### INV-ACT-020
- Context: Attendance — merging two identities (#8665, AUD-ATT-013)
- Aggregate: ActOccurrence
- Rule: When two accounts are merged, `ReassignParticipantSubject` moves the retired subject's parts to the survivor on an occurrence that is neither sealed nor abandoned (`EnsureOpen`) — unless the survivor already holds a part there, in which case it refuses (`act.participant_conflict_on_merge`) rather than leave one person with two parts, which INV-ACT-012 forbids. `RecordedBy` and the `Conductor` follow the survivor too, so that nobody is left unable to conduct a class.
- Severity: High
- Error Code: `act.participant_conflict_on_merge`
- Notes: the caller is `ReassignAttendanceParticipantSubjectsOnMergeCommand`.

### INV-ACT-021
- Context: Attendance — a class with no studio (#8665, AUD-ATT-013; DEC-364)
- Aggregate: ActOccurrence
- Rule: An occurrence of a studio-less class has no tenant (`TenantIdOrNull` is null). The backward-compatible `TenantId` view does not return a default for it: it throws, so that a consumer that has not been made null-aware fails visibly instead of writing under the wrong tenant. The uniqueness of such an occurrence per slot is INV-ACT-011.
- Severity: High
- Error Code: `attendance.tenant_id_not_applicable_for_studioless_occurrence`
- Notes: a studio-less occurrence is opened only behind the default-off release flag `Release.Attendance.StudioLessOccurrence`; every reader of `TenantId` is a place to check when that flag is lit.

---

## Memberships

### INV-MEM-001
- Context: Memberships
- Aggregate: Membership
- Rule: Expired membership cannot be used for booking/visit consumption.
- Severity: Critical
- Error Code: `membership.expired`
- Notes: #8656 (AUD-MEMB-005) — «expired» is judged against the studio day the CLASS was held, never the day the draw runs. The seal draws each visit (`SealedVisitConsumptionAdapter` → `MembershipConsumeAdapter`) and the timeout seal runs 25 hours after the class ends, so `IMembershipConsumePort` carries the occurrence's `ExpectedEndAt` and the adapter turns it into `ConsumeVisitCommand.StudioToday`. A class held on the last valid day is charged; one held the day after is still refused. A draw the unique index refuses as a duplicate (AUD-MEMB-008) means the visit was already taken and is logged as such, not as a failed draw. A draw that DID fail is handed back by `ISealedVisitConsumptionPort` and recorded by both seal handlers on the sealed occurrence as `VisitDrawFailed`, which the studio's host is told of by email (`attendance.host_visit_not_drawn`) — no longer one log line.

### INV-MEM-002
- Context: Memberships
- Aggregate: Membership
- Rule: Frozen membership cannot consume visits until unfrozen.
- Severity: High
- Error Code: `membership.frozen`

### INV-MEM-016
- Context: Memberships
- Aggregate: Membership
- Rule: A membership issued from a plan with a pause allowance (`PauseDaysAllowed`, DEC-418) may be paused only while some of the allowance is left (`membership.pause_not_allowed`), and resuming it moves its last valid day later by the calendar days actually paused, capped at the allowance that was left; the days given are never more than the allowance, summed over every pause. A membership with no rule (allowance `null`) is unchanged: its pause has no limit and does not move the term. #10847.
- Severity: High
- Error Code: membership.pause_not_allowed, membership.plan_pause_invalid


### INV-MEM-017
- Context: Memberships
- Aggregate: Membership
- Rule: A membership sold on a first-visit plan (`FirstVisitStartWithinDays` = N, DEC-419) carries the widest window it could end with and the latest day its term may start (`TermStartLatestOn` = purchase day + N). Its first consumed visit on a day not after that latest day starts the term that day and pulls the end in by the unused grace days, keeping any pause or extension already added; a first visit later than the latest day, or no visit at all, leaves the stored window as it is. The term is fixed at most once. A membership with no such rule is unchanged: its term starts on the purchase day. #10848.
- Severity: High
- Error Code: membership.plan_first_visit_start_invalid

### INV-MEM-018
- Context: Memberships (enforced by a Web outbox handler across Booking and Memberships)
- Aggregate: Membership
- Rule: A cancellation by the participant after the studio's cancellation window (`BookingCancelled` with `WithoutRefund`, DEC-274) of a booking paid from a membership takes exactly one visit from that membership, once per booking (the booking id is the visit's key) — never inside the window, never from an unlimited membership, and never as a failure when the membership is spent, past its term, paused or not yet started (then it takes nothing). DEC-420, #10849.
- Severity: High
- Error Code: none (the handler takes a visit or nothing; it never refuses the event)
### INV-MEM-003
- Context: Memberships
- Aggregate: Membership
- Rule: Consumed visits cannot exceed allowed entitlement.
- Severity: Critical
- Error Code: `membership.visits_exhausted`

### INV-MEM-004
- Context: Memberships
- Aggregate: MembershipPlan
- Rule: A count-based plan must grant from one to 100 visits (`MembershipPlan.VisitCountMax`, D21-M2 / DEC-252); an unlimited plan ignores the count and holds it at 0. The bound is judged on creation and when the visit count is edited, never on read: a plan stored with more stays readable and sellable until its own field is edited (D21-K5).
- Severity: High
- Error Code: `membership.plan_visits_invalid`

### INV-MEM-005
- Context: Memberships
- Aggregate: MembershipPlan
- Rule: Validity is at least one day and at most 365 days (`MembershipPlan.ValidityDaysMax`, D21-M2 / DEC-252; it was 3650), counted inclusively from the first day — a 1-day plan is valid for that day only. Zero is not "no expiry"; it is a window `Membership.Create` refuses. The cap is the plan's own and, like the visit bound, is judged on creation and on edit of the field, never on read (D21-K5): a stored plan of 400 days stays sellable until its days are edited. Without it, an absurd value is stored at authoring time and fails as `ArgumentOutOfRangeException` on every later purchase from that plan, far from the form that caused it.
- Severity: High
- Error Code: `membership.plan_duration_invalid`

### INV-MEM-006
- Context: Memberships
- Aggregate: MembershipPlan
- Rule: A sellable plan has a positive price. The price lives on the plan (a catalog price tag), never on the issued `Membership` — see `docs/patterns/payment-patterns.md` §Entitlement Mapping (RES-S4-3): a membership holds a right to future service, not a money balance.
- Severity: High
- Error Code: `membership.plan_price_invalid`

### INV-MEM-007
- Context: Memberships
- Aggregate: MembershipPlan, Membership
- Rule: A plan name is not blank and fits its column (128 chars, measured after trimming). This is the free-typed authoring surface, so without the invariant an over-long name passes every domain check and fails as Npgsql `22001` at save, and a blank one as an `ArgumentException` — errors the admin form cannot attribute to a field. `Membership.Create` and `Membership.UpdateDetails` enforce it (AUD-MEMB-004, #8677) and store the trimmed name; `Membership.PlanNameMaxLength` is the one constant the guard and the `plan_name` column mapping share.
- Severity: Medium
- Error Code: `membership.plan_name_invalid`

### INV-MEM-008
- Context: Memberships
- Aggregate: Membership
- Rule: A visit cannot be drawn on a studio day before the membership's `ValidFrom` day, the same window `IsValidOn` reports; the aggregate refuses it itself, so a caller that skips the booking-path check (`ConsumeVisitHandler`, the walk-in draw) cannot spend a membership that has not started.
- Severity: High
- Error Code: `membership.not_yet_valid`

### INV-MEM-009
- Context: Memberships
- Aggregate: Membership
- Rule: A count-based membership is issued, or edited, with at least one visit; an unlimited membership ignores the count and holds it at 0. This is the issued entitlement's own guard (`Membership.Create`, `Membership.UpdateDetails`); the plan-authoring twin is INV-MEM-004.
- Severity: High
- Error Code: `membership.visits_invalid`

### INV-MEM-010
- Context: Memberships
- Aggregate: Membership
- Rule: A validity window is a range of days and is invalid only when it ends on an earlier day than it starts; a one-day window (same start and end day) is valid. Both ends are normalised to a day boundary before the check, so the guard and the stored value agree on which days they are. `Membership.Create` and `Membership.UpdateDetails` enforce it.
- Severity: High
- Error Code: `membership.invalid_validity_period`

### INV-MEM-011
- Context: Memberships
- Aggregate: MembershipPurchase
- Rule: A purchase can only be requested against a plan that is on sale (`MembershipPlan.IsActive`). `MembershipPurchase.Request` is the only door into a purchase and checks it itself, because a plan can be withdrawn between the storefront rendering and the click.
- Severity: High
- Error Code: `membership.plan_not_available`

### INV-MEM-012
- Context: Memberships
- Aggregate: MembershipPurchase
- Rule: A completed purchase is bound to exactly one membership. `Complete` with the same membership id is a silent no-op (a redelivery); with a different id it is refused, because it means two memberships were created for one payment. `Cancel` on a completed purchase is refused too — undoing a completed purchase is a refund, in Payments.
- Severity: Critical
- Error Code: `membership.purchase_already_completed`

### INV-MEM-013
- Context: Memberships
- Aggregate: MembershipPurchase
- Rule: A cancelled purchase is terminal and cannot be completed. Callers that race a cancellation against a payment landing treat the refusal as a no-op rather than a failure.
- Severity: High
- Error Code: `membership.purchase_cancelled`

### INV-MEM-014
- Context: Memberships (enforced by a Web outbox handler across Memberships and Payments)
- Aggregate: MembershipPurchase
- Rule: Money that settles against a purchase that is already `Cancelled` buys nothing, so it is owed back: the payment is marked `RefundOwed` (reason `payment.settled_after_purchase_cancelled`, dated by the settlement's own instant) and the host is alerted. This covers a purchase cancelled while its order still stands for it; an order that is voided is the same obligation written by the voided-order handler (#3821) under its own reason, and exactly one of the two writes a given settlement. An order repointed at another subject is left alone: money on it pays what it covers now. Only a row that moved money (`Charge`, `Cash`) is owed back, never a `Comp` or `WriteOff`. Nothing refunds at the provider: the record is the obligation, as for every `RefundOwed`. Owner ruling 2026-10-27, #8657 (AUD-MEMB-006).
- Severity: High
- Error Code: none (the handler records an obligation and never refuses the event)

### INV-MEM-015
- Context: Memberships
- Aggregate: TeacherMembership
- Rule: A package a teacher sold is redeemed only on a class that same teacher owns, and a package never crosses the owner boundary: a teacher's package is not readable by a studio and a studio's is not readable by a teacher (DEC-276 G1, DEC-417). The aggregate refuses another owner's class itself (`TryRedeemVisit` takes the class owner); the redemption is idempotent per attendance. Owner decision 2026-11-01, #9266.
- Severity: High
- Error Code: membership.teacher_package_other_owner

---

## Payments

### INV-PAY-001
- Context: Payments
- Aggregate: Payment
- Rule: Payment state transitions must follow the state machine of `PaymentStatus` (`Pending`, `Completed`, `Failed`, `Refunded`, `Accepted`, `RefundOwed`, `Expired`, `RefundFailed`). From `Pending`: `MarkCompleted` / `MarkCompletedByMonobank` / `MarkPosChargeCompleted` → `Completed`; `MarkFailed` / `MarkFailedByMonobank` / `MarkPosChargeFailed` → `Failed`; `Accept()` (the host recorded an offline receipt) → `Accepted`, and only from `Pending`; `Expire()` (no callback arrived and the in-flight window ran out) → `Expired`. A provider settlement that arrives for a row that is already `Failed` (`MarkCompletedByMonobankAfterFailure`, `MarkCompletedByLiqPayAfterFailure`) → `RefundOwed`, not `Completed`: money moved on a row that was reported failed. An `Expired` row is a presumption about an abandoned checkout, not a statement that no money moved, so a late callback still settles it (`Payment.IsSettleable`). `Completed | Accepted` → `RefundOwed` (`MarkRefundOwed`, with a reason from a closed set, INV-PAY-038). `Completed | Accepted | RefundOwed` → `Refunded` (`MarkRefunded(reason, now)`, `MarkRefundedManually`, `MarkReversedByProvider`); `MarkRefunded` takes a mandatory non-empty reason. A `Refund`-kind attempt row has its own lifecycle (INV-PAY-028): `Pending → Completed` (`MarkRefundConfirmed`) or `→ RefundFailed` (`MarkRefundRejected`, an explicit provider rejection only; an ambiguous outcome stays `Pending`). The states `Succeeded` and `Canceled` do not exist.
- Severity: Critical
- Error Code: `payment.invalid_transition` (a transition from a state that does not allow it) / `payment.refund_requires_completed` (a refund from a state other than `Completed`, `Accepted` or `RefundOwed`) / `payment.refund_owed_requires_completed` (`RefundOwed` from anything but `Completed` or `Accepted`)

### INV-PAY-002
- Context: Payments
- Aggregate: Payment
- Rule: Callback/webhook must pass signature validation before state mutation. LiqPay: `ProcessLiqPayCallbackHandler` verifies the signature before it touches the payment; Monobank: `ProcessMonobankCallbackHandler` does the same, and a callback whose payee's credential cannot be resolved is held (INV-PAY-021) and verified at replay, never applied on trust.
- Severity: Critical
- Error Code: `payment.invalid_signature` (LiqPay) / `payment.monobank_invalid_signature` (Monobank). The key this entry used to name, `integration.liqpay.signature_invalid`, is not thrown by any code.

### INV-PAY-003
- Context: Payments
- Aggregate: Payment
- Rule: Duplicate webhook processing must be idempotent: a callback for a row that is no longer settleable (`Payment.IsSettleable`) returns early without mutating it, and the `xmin`-backed optimistic concurrency of `Payment` (INV-PAY-037) decides two concurrent deliveries.
- Severity: Critical
- Error Code: n/a — a silent no-op, not an error. The key this entry used to name, `payment.already_processed`, is not thrown by any code.

### INV-PAY-004
- Context: Payments
- Aggregate: Payment
- Rule: Client->Studio payments must remain separated from Studio->Platform billing.
- Severity: Critical
- Error Code: n/a — structural. The separation is the project graph: no Payments project (`Domain`, `Application`, `Infrastructure`) references a Platform project, and platform billing (`Subscriptions`) lives in the Platform module. The key this entry used to name, `payment.domain_separation_violation`, is not thrown by any code.
- Note: no architecture test names Payments for this rule today: `ProjectDependencyRulesTests.M1Module_DoesNotReferenceSiblingModules` runs over Attendance, Booking, CRM, Notifications, Scheduling and Telegram only, so a new Payments → Platform reference would not fail a test.

### INV-PAY-005
- Context: Payments
- Aggregate: StoredPaymentMethod (DEC-067, #2296; display shape enforced by `StoredPaymentMethod.Save`, #8694, INV-PAY-027)
- Rule: Raw PAN, CVV, and full card expiry must never be accepted as domain input or persisted — only a provider-opaque token and a masked display (brand/last4/expiry) may be stored.
- Severity: Critical
- Error Code: `payment_method.raw_card_data_forbidden`

### INV-PAY-006
- Context: Payments
- Aggregate: StoredPaymentMethod (enforced — DEC-067, #2296; `ProviderToken.ToString()` is redacted and the `StoredPaymentMethod*` events carry no token)
- Rule: ProviderToken must never be exposed through queries, DTOs, audit logs, exception messages, or domain events (mirrors INV-INT-003).
- Severity: Critical
- Error Code: n/a — structural (a redacted `ToString()` and events that carry no token; nothing is thrown). The key this entry used to name, `payment_method.token_exposure_forbidden`, is not thrown by any code. Covered by `ProviderTokenExposureTests`.

### INV-PAY-007
- Context: Payments
- Aggregate: StoredPaymentMethod (enforced — DEC-067, #2296; `StoredPaymentMethodRepository` scopes every read by tenant and client)
- Rule: A stored method belongs to exactly one (TenantId, PaymentClientId) pair; cross-tenant or cross-client read/mutate is forbidden.
- Severity: Critical
- Error Code: n/a — structural (predicate scoping in the repository; `tenant.isolation_violation` is not thrown here). Covered by `StoredPaymentMethodTenantIsolationTests`.

### INV-PAY-008
- Context: Payments
- Aggregate: StoredPaymentMethod (enforced — DEC-067, #2296; `StoredPaymentMethod.Revoke`)
- Rule: Revoking an already-Revoked stored method is a safe idempotent no-op, not an error (mirrors DisconnectExternalProvider). Covered by `StoredPaymentMethodTests`.
- Severity: Medium
- Error Code: n/a (no-op, not an error)

### INV-PAY-009
- Context: Payments
- Aggregate: PaymentProviderConnection (persisted — unique index on (TenantId, Provider) — #2345)
- Rule: At most one `Connected` `PaymentProviderConnection` may exist per `(TenantId, Provider)` pair.
- Severity: Critical
- Error Code: `payment.provider_already_connected`
- Note (#8696): the unique index `uq_payment_provider_connections_owner_provider` is the authoritative guard, because `ConnectPaymentProviderHandler` reads then inserts and nothing serialises two first connects. The loser's 23505 is translated to `payment.provider_already_connected` by `PaymentProviderConnectionRepository.SaveChangesAsync`, not left to escape as a `DbUpdateException`. The same applies to the pending-refund slot: a lost race on `uq_payments_pending_refund` (`SettleRefund`, `StartMonobankTerminalRefund`) answers `payment.refund_already_pending` from `PaymentRepository.SaveChangesAsync`. Only the named constraint is translated; any other unique violation stays an error.

### INV-PAY-010
- Context: Payments
- Aggregate: PaymentProviderConnection (domain implemented — #2344; re-affirmed at the credential-resolution call-site boundary — `IPaymentProviderCredentialResolver`, #2346)
- Rule: The raw provider credential (monobank X-Token / LiqPay private key) must never be persisted, logged, or exposed via query, DTO, or domain event in plaintext — only an opaque, encrypted `ProviderCredential.CipherText` reference may be stored, and its `ToString()` is redacted (mirrors INV-PAY-006 / INV-INT-003).
- Severity: Critical
- Error Code: n/a — structural (`ProviderCredential.ToString()` is redacted and the value is stored only as ciphertext through `ICredentialEncryptionService`; nothing is thrown). The key this entry used to name, `payment.credential_exposure_forbidden`, is not thrown by any code. Covered by `PaymentProviderConnectionTests` and `CredentialPurposeCompatibilityTests`.

### INV-PAY-011
- Context: Payments
- Aggregate: PaymentProviderConnection (domain implemented — #2344)
- Rule: Connecting, rotating, or disconnecting a provider connection must never retroactively mutate or reprocess a `Payment` created before the connection existed — the two aggregates are structurally independent (no reference in either direction).
- Severity: High
- Error Code: n/a (structural — enforced by absence of a reference, not a runtime check)

### INV-PAY-012
- Context: Payments
- Aggregate: PaymentProviderConnection (enforced — `DisconnectPaymentProviderHandler` / `RotatePaymentProviderCredentialHandler`, #2346)
- Rule: Disconnecting or rotating a provider's credential must be blocked while any `Pending` `Payment` exists for that tenant — clearing/replacing the credential mid-flight risks stranding an in-flight checkout unresolvable (most acute for LiqPay, whose callback signature depends on the same private key used at checkout time). Scoped conservatively to *any* Pending payment for the tenant rather than strictly per-provider, since `Payment` carries no explicit `Provider` field (only an optional `MonobankInvoiceId`) — the wider block only ever over-blocks, never under-blocks.
- Severity: Critical
- Error Code: `payment.provider_disconnect_blocked_pending_payments`
- Note (ADR-0017, #3442): since `Payment` became one **settlement row** against an `Order`, "any `Pending` `Payment` for the tenant" reads as "any pending settlement row". The rule is unchanged and deliberately so — an in-flight attempt is exactly what must not lose its credential, and an order is never itself `Pending` (it has no status at all; its state is the balance of its rows).
- Note (DEC-094, #4544): the count is now taken **by the order's `Payee`**, not by tenant. A `Payment` is tenant-owned, so the tenant-scoped count could only ever protect a *studio's* rail; a practitioner-owned connection skipped the guard entirely, which #4545 pinned as a known hole — correct only while nothing routed money to a practitioner. #4544 routes money to one. Counting by payee is also strictly more precise for a studio: a charge in flight for a practitioner-owned class held in that studio depends on the *practitioner's* credential, so blocking the venue's rotation on it would refuse a rotation that is perfectly safe.
- Note (#4601): and it counts only the rows that could actually be **carrying money on this credential**. A `Payment` row is written when the checkout form is generated — *before* the provider has seen anything — so a credential the provider rejects at the door (LiqPay `public_key_not_found`) strands `Pending` rows that never carried a hryvnia, and, counted as in-flight, they held the credential lock for the full INV-PAY-016 expiry TTL: the studio was refused the rotation precisely because its key was broken. So while `PaymentProviderConnection.LastVerifiedAt` is null — the provider has never demonstrably accepted this credential — the guard blocks only on rows the provider itself acknowledged: a Monobank invoice it minted, a POS operation token it issued, **plus every `SettlementKind.Refund` row**, which carries neither marker and is nonetheless a provider call already made (DEC-069-A). A proven credential blocks on any `Pending` row, as before, and every transition that replaces the credential clears the stamp again.
  - **What this trades away, stated at its real size.** `LastVerifiedAt` is stamped only by a provider act that demonstrably accepted the credential — a validated LiqPay callback, a minted Monobank invoice, or a confirmed PrivatBank Terminal charge (#4606) — so on a working-but-not-yet-proven key an unbounded number of checkouts can be in flight unguarded, not one — and since `RotateCredential`/`Reconnect` null the stamp, the window re-opens after *every* rotation, not only at first connect. Against that: a lockout of up to a day on the only action that fixes a broken key, arriving exactly when the key is what is broken.
  - **One edge the stamp does not cover**, resting on the markers instead. (The PrivatBank Terminal rail was the second such edge until #4606: nothing called `MarkVerified` for it, so it read as permanently unproven however much the terminal had taken. `MarkPosChargeCompletedHandler` now stamps it on a confirmed check.php result — the bank accepting the tenant's own clid and signing key — leaving the POS token plus the refund clause as its guard only until the first successful charge. A *failed* charge deliberately does not stamp: a failure code is also what a rejected credential returns.) A Monobank invoice whose *response* was lost left a Pending row with no invoice id on an unproven credential: that row blocked before #4601 and did not after it — narrow (first invoice after a connect or rotate, response lost, host rotating inside the hour the invoice stays alive at the provider). **Closed in #4605 at its source**, as that issue said it should be: `CreateMonobankInvoiceHandler` now mints the invoice *before* writing anything, so a lost response — and equally a token monobank refuses — leaves no row at all, and every Monobank row on an unproven credential carries the invoice id this count reads. Widening the count back was rejected in both issues. Two costs come with the reorder and are named rather than left implicit: while the invoice is being minted no `Pending` row exists, so for the length of that one call a rotate/disconnect is not blocked even on a *proven* credential — strictly narrower than the hole closed, which stayed open until the invoice expired at the provider; and a duplicate OrderId submitted twice inside the round trip now mints twice, the loser's insert failing on `uq_payments_tenant_order_id` and leaving an unreachable invoice to expire unpaid (money **not** taken, against money taken and invisible; the loser's unhandled `DbUpdateException` is #4612). Everything past the mint runs on `CancellationToken.None`: the request's own `RequestAborted` must not abandon the write for an invoice monobank has already minted.

- Note (#6407): the "POS operation token it issued" marker above now also counts a monobank Tap-to-Phone attempt, whose handle FlowOS mints itself (the PaymentId, sent as the deeplink `id`) — so on an unproven monobank-terminal credential a row monobank may never have seen still blocks. Kept deliberately: it only over-blocks, and #6408/#6409 resolve such a row by asking monobank's status read within minutes rather than waiting out INV-PAY-016's TTL.

### INV-PAY-013
- Context: Payments
- Aggregate: PaymentProviderConnection (repository-scoped by (TenantId, Provider) — never TenantId alone — #2345)
- Rule: A `PaymentProviderConnection` belongs to exactly one `(TenantId, Provider)` pair; cross-tenant read/mutate is forbidden.
- Severity: Critical
- Error Code: n/a — structural, not thrown: every read goes through `PaymentProviderConnectionRepository`, which compares both halves of the owner and the provider, so another owner's row is simply not found. (`tenant.isolation_violation` was named here and is thrown nowhere — AUD-PAYM-024.)

### INV-PAY-014
- Context: Payments
- Aggregate: PaymentProviderConnection (domain implemented — #2344)
- Rule: Disconnecting an already-`Disconnected` connection is a safe idempotent no-op, not an error (mirrors INV-PAY-008 / `ExternalAccount.Disconnect`).
- Severity: Medium
- Error Code: n/a (no-op, not an error)

### INV-PAY-015
- Context: Payments
- Aggregate: PaymentProviderConnection (domain implemented — #2344)
- Rule: `PayoutDestination` stores only a masked, human-recognizable display descriptor (e.g. "IBAN •• 4821 · ФОП Іванов І.І.") — never a full IBAN, card/account number, or PAN. FlowOS neither executes nor reconciles payout; the real account is configured at the bank's own merchant cabinet.
- Enforcement (#8693): a positive format, not a digit-run heuristic — `^(?:\p{L}{2,16} )?[•*]{2,8} ?[0-9]{4}(?: · [\p{L} .'\-]{1,64})?$` (`PayoutDestination.IsValidDisplay`, checked by `Connect` and `SetPayoutDestination`). The whole string has exactly one digit run, of four ASCII digits, always after mask characters, so a spaced or unspaced IBAN, a PAN, digits before the mask and digits in the note are all refused. Not covered: `RecipientDisplayName` is free text and business names legitimately carry digits.
- Severity: High
- Error Code: `payment.payout_destination_invalid`

### INV-PAY-016
- Context: Payments
- Aggregate: Payment (domain implemented — `Payment.Expire` + `PaymentExpiryWorker`, #3417)
- Rule: `Pending` is a transient state, never an absorbing one — a payment whose callback never arrives is presumed abandoned once it has been `Pending` longer than the expiry TTL, and moves to `Expired`. Expiry is a **presumption about the checkout, not a fact about the money**: the provider remains the sole authority, so every authoritative settlement path (`MarkCompleted`/`MarkFailed`, the Monobank and POS variants, and the host's manual `Accept`) must still act on an `Expired` payment — see `Payment.IsSettleable`, which the application layer must ask rather than testing for `Pending` itself. Starting a *new* charge on an expired row (`AttachMonobankInvoice`, `InitiatePosCharge`) stays forbidden.
- Severity: High
- Error Code: `payment.invalid_transition` (on an attempt to expire an already-settled payment)
- Note (ADR-0017, #3442): stated against a **settlement row**, which is what a `Payment` now is. Expiry is a property of one attempt, never of the order it settles: an expired row leaves the order's balance untouched (an unsettled row contributes nothing), so a second attempt against the same order is the normal recovery and needs no state change on the order.
- Note (#5053): the TTL is a **local clock, and the last resort** — a presumption, per the rule above. Where the provider offers a read-only status query, the outcome must be settled by asking it rather than by waiting the TTL out: on the monobank rail `ReconcileMonobankInvoicesCommand` re-queries a Pending invoice ~70 minutes in (just past `validity = 3600`), because an `expired` invoice is never announced by webhook at all and a swallowed callback is never resent past three attempts. A provider-confirmed `expired` resolves to **this invariant's own `Expired`**, not to a failure — it is the same fact the TTL was guessing at, now measured rather than presumed — and the transition is asked (`Status is Pending or Expired`) before it is applied, because `Expire` refuses a settled row where `MarkFailed`/`MarkCompleted` return silently. That asymmetry is this invariant: a settlement is authoritative, an expiry is only a presumption, so an expiry must never overwrite one. Expiring such a row on the local clock alone presumed abandonment for payments that had already succeeded, and held INV-PAY-012's block shut for 23 hours on invoices that were already dead at the provider. The TTL still bounds every row the query cannot resolve.
- Note (#6409): the monobank Tap-to-Phone rail has the same query-before-timeout sweep on a far shorter clock. `ReconcileTerminalChargesCommand` (`TerminalChargeReconciliationWorker`, every minute) asks monobank's status read, through `ConfirmTerminalChargeHandler`, about every Pending T2P charge older than two minutes, so a lost callback settles while the client is still at the desk. It adds one presumption of its own: monobank answers 404 for an id it has never seen, and a 404 that persists 30 minutes after the link was opened means the operator never started the charge in the terminal app. That row moves to this invariant's `Expired`, not to a failure, because it is measured as never-started rather than refused. A late `success` for it still settles (`ConfirmTerminalChargeHandler` asks about Expired rows as well), and if a new attempt has paid the order in the meantime, both rows stand and the order reads over-settled; the money is never hidden. A `pending` answer is never expired by the sweep, because the bank has confirmed the operation exists, so only the 24h TTL ends it.
- Note: This exists because INV-PAY-012 (correct, and unchanged) blocks credential rotation while any `Pending` payment exists tenant-wide. With no expiry, one stranded row — an abandoned checkout, a provider outage, a swallowed webhook — blocked that rotation forever, and in #3408 the rotation was the only thing that would ever have let the payment complete. The guard could not tell an in-flight charge from one that would never resolve; INV-PAY-016 makes the second kind resolve rather than weakening the guard.
- Note (#5060, DEC-112): the authority principle extends to a **contradicting terminal callback**, not only to expiry-vs-settlement. Monobank's webhook delivery is unordered, so a stale `failure` can be processed before a fresher `success` for the same invoice; `MarkFailedByMonobank` and `MarkCompletedByMonobank` both no-op on an already-terminal row, which used to swallow the genuine success outright. But `MonobankPaymentFailed` already has live consumers (seat release, membership-purchase cancellation) that acted by the time the late success arrives, so this is **not** solved by simply widening `IsSettleable` to also flip `Failed`→`Completed` — the seat/membership slot may already be gone, and telling the studio otherwise would be a lie. `Payment.MarkCompletedByMonobankAfterFailure` instead moves the row straight to `RefundOwed`: the money is acknowledged as real, the compensations already run are not walked back. `modifiedDate` is deliberately not tracked — the compensation-safe answer is the same regardless of which callback monobank's own clock says was later. Applied inside `MonobankInvoiceStatus.Apply` — the same whitelist `ReconcileMonobankInvoicesCommand`'s re-query shares with the webhook (#5053's note above) — so the sweep can hit this exact race too (a stale webhook `failure` followed by a re-queried `success` past the validity window) and gets the compensation for free rather than needing its own copy.
- Note (#10908, owner ruling 2026-11-19, amends the note above): the compensations of a refusal do **not** run when the row goes `Failed` — since #6426 they wait for `PaymentAbandonmentLapsed`, raised by `LapseAfterFailure` after a 30-minute grace, and nothing else consumes `MonobankPaymentFailed`/`PaymentFailed`. So a `success` on a `Failed` row with `FailureLapsedAt == null` (either rail, and the lapse sweep's own provider re-query) is an ordinary success: the row is re-opened and completed through `MarkCompletedByMonobank` / `MarkCompleted`, with the voided-order and over-settlement guards on that path, and the failure-to-success interval is logged. `RefundOwed` with `LateSettlementAfterFailure` stays for a success **after** the lapse. Prod 19.11 (flowos-ops#2855): Monobank let the payer retry on the same invoice after errCode 63 and the retry settled four minutes later.

### INV-PAY-017
- Context: Payments
- Aggregate: Order (domain implemented — `Order.OutstandingKopecks` / `Order.IsSettled`, #3442)
- Rule: Paid-state is **derived** from an order's balance — the amount due minus the settled contribution of its settlement rows — and is stored on neither side. No field on `Order`, `Payment` or `Booking` records "this is paid". A row settles only once it is `Completed`/`Accepted`/`RefundOwed`; `Pending`/`Failed`/`Expired` settle nothing, a `Refunded` row nets to zero, and a `Refund`-kind row subtracts. `Comp` and `WriteOff` settle without money, which is what makes an absent row mean one thing only (#3416). `CreditOwed` (#3447) never contributes to the balance regardless of status — it documents an explicit, unpaid-out obligation on money that never moved, the way `Comp` documents a waiver rather than a payment.
- Severity: Critical
- Error Code: n/a (a derivation, not a guard)
- Note: The alternative — a settlement marker on `Booking` reconciled against the presence of a payment row — was considered and rejected in ADR-0017 option A: it is a second source of truth about money, and therefore needs a reconciliation to detect when the two disagree.

### INV-PAY-018
- Context: Payments
- Aggregate: Order (domain implemented — `Order.RepointSubject`, #3442)
- Rule: An order's subject-reference list is **append-only**. A reschedule appends the new booking's opaque key; the previous one stays resolvable, and the order itself does not move. The provider-facing reference on a settlement row (`Payment.ProviderOrderRef`) is a different field and is **never** rewritten — DEC-070 rejected re-pointing it because an in-flight callback is matched on it.
- Severity: High
- Error Code: n/a (append is idempotent; repointing to the current subject is a no-op)

### INV-PAY-019
- Context: Payments
- Aggregate: Order (domain implemented — `Order.RepointSubject` restates `AmountDueKopecks`/`Description`, #3447)
- Rule: What an order owes is **never silently wrong after a reschedule**. Repointing onto a differently-priced subject restates `AmountDueKopecks`/`Description` to the new subject's own price/title, rather than leaving the order reading as settled (or owing) against a class it no longer stands for. A move to a MORE expensive class needs nothing further — the restated amount reopens the Pay key through the ordinary `OutstandingKopecks`/`CanOpenCheckout` mechanism. A move to a CHEAPER class never lets the studio keep money held beyond the new price in silence. Every move — a host's, an accepted transfer proposal, and a person's own, also after the free-cancellation deadline (owner, 2026-12-07) — **returns** the difference the way it was paid: the charge is marked `RefundOwed` for that amount (D52-X69 item 4, #12188, #12298), and returning it leaves the charge paid for the new price. Only a part no charge can give back is recorded as an explicit `SettlementKind.CreditOwed` row (INV-PAY-017). An unsettled order moving to a cheaper class simply owes less — nothing is owed back, since nothing was received. A pure at-least-once redelivery (same current subject) is a full no-op, including no amount/description churn.
- Severity: Critical
- Error Code: `payment.amount_invalid` (negative amount guard, shared with `Order.Create`)
- Note: Decided 2026-07-31 (Zenbook↔Tesseract, issue #3447 comment thread) as option 1 of four considered ("recalculate" vs. "forgive silently" vs. "forbid the reschedule" vs. "tenant policy"): recalculating is the only option where the order's own number always equals what is actually owed, and a comp/waiver stays a deliberate human act rather than a side effect of moving a booking.

### INV-PAY-020
- Context: Payments
- Aggregate: Payment (application-enforced — `ProcessMonobankCallbackHandler` status classification, #5052)
- Rule: A payment is settled only by a **terminal** provider outcome. A provider's non-terminal status — monobank's `created`, `processing` and `hold` — leaves the payment `Pending` and is never treated as money received. The classification lives in the application layer by necessity: the aggregate is told an *intent* (`MarkCompletedByMonobank`) and never sees the provider's vocabulary, so it cannot enforce this itself.
- Severity: Critical
- Note (#5052): settling on `processing` grants the membership and confirms the seat before the money is confirmed, and it cannot be walked back — the row is `Completed`, so `IsSettleable` is false and the `failure` that follows returns without touching it. That is the mirror image of the #3830 trap in the same method, where an intermediate status was read as a *refusal* instead. Both directions have the same root: an in-flight status is not an outcome.
- Note: This invariant governs **which** callback may settle, not **which of several** callbacks wins. Monobank does not guarantee webhook ordering and names `modifiedDate` as the tiebreaker; FlowOS reads neither, so today the first terminal callback wins permanently. Tracked separately as #5060, because correcting a terminal state means re-granting a membership and re-taking a possibly-resold seat — a compensation path, not a status flip.

### INV-PAY-021
- Context: Payments
- Aggregate: QueuedMonobankCallback (domain implemented — `QueuedMonobankCallback`, `ReconcileMonobankInvoicesHandler.ReplayOneAsync`, #5887)
- Rule: A callback held because its payee's credential could not be resolved at delivery time is never applied on trust. Deferring verification is not weakening it — the replay sweep re-runs the exact `IMonobankSignatureService.VerifySignatureAsync` call a live delivery would have, against the stored raw body and a freshly-resolved credential, and only a payload that still verifies is ever applied. Once a row leaves `Pending` (`Replayed`, `Expired`, or `VerificationFailed`) it is terminal — no further transition, mirrored by `QueuedMonobankCallback.RequirePending`.
- Severity: Critical
- Error Code: `payment.queued_callback_invalid_transition` (on an attempt to transition an already-terminal row)
- Note (ADR-0009): the endpoint that creates a queued row is unauthenticated pre-signature, so the queue is bounded for an attacker who merely knows a stale `invoiceId`: at most `QueuedMonobankCallback.MaxPerInvoiceKind` (4) rows per `(tenant, invoice, kind)`, and a verbatim redelivery (same body hash) is a no-op, never one row per delivery attempt. This is the same IP-ban-avoidance reasoning that keeps the live handler's credential-resolve failure at HTTP 200 rather than propagating to a throw (see `ProcessMonobankCallbackHandler`'s own comment at that branch).
- Note (#5887 review, amended by #10905 B1): a captured row is immutable and never an "latest delivery wins" upsert — that would let an unauthenticated redelivery both reset the expiry clock below (holding it open indefinitely) and silently overwrite an already-queued fact with a stale, contradicting one, and monobank's delivery carries no ordering guarantee (the hazard `#5060`/`#5886` name for the live path). What changed is that the queue is no longer ONE row per key: the first delivery used to shut out every later one, so a `success` arriving behind a queued `failure` or `processing` was dropped, the replay applied only the failure, and the `Pending`-only status sweep never asked monobank again. Each distinct body is queued (unique on `(tenant, invoice, kind, body_hash)`, the hash of the plaintext body) up to the cap, and the replay sweep applies the verified ones in arrival order exactly as live deliveries would have been — so a `success` after a `failure` is recorded as a late settlement (`RefundOwed`), not lost. Past the cap a delivery is dropped with a Warning: it is indistinguishable from a flood. Known limit (review of #10925): the cap counts rows in every status, so an unauthenticated caller who knows an invoice id can fill it with distinct junk bodies and shut a genuine delivery out — the same hole the old one-row rule had with a single junk body; signature verification cannot arbitrate while the credential is unresolvable.
- Note: `RawBodyCipherText` is encrypted via `ICredentialEncryptionService` keyed to the same `ConnectionOwner` the credential itself resolves against — a wallet-creation callback's body carries the same card token `INV-PAY-010` already protects one call away, and a queue table is not a lower bar for the identical secret.
- Note: Bounded by the replay sweep's own `MaxAge`, independent of `PaymentExpiryWorker`'s TTL — a payee that never reconnects accumulates no more than `QueuedMonobankCallback.MaxPerInvoiceKind` queued rows per invoice and callback kind, aged out as `Expired` rather than retried forever (mirrors INV-PAY-016's `ReconcileMonobankInvoicesCommand` bounding, #5073). The clock is set once, at first capture, and is never reset by a redelivery.
- Note (#5887 review): a queued row is marked `Replayed` only once its payment write actually commits — a lost concurrency race on both the first attempt and its one bounded retry leaves the row `Pending` for the next sweep tick rather than recording a false success, because unlike the live handler's equivalent branch (where monobank's own redelivery or the independent status sweep is still coming) this callback is the only place the fact is held.
- Note (#12396): a row whose `BodyHash` starts with `recheck:` holds no delivery. It is written by FlowOS when a status-query answer that moves money (`success`, `reversed`) lost every save; there is no signature to verify, so the replay asks monobank again with the payee's credential and applies only that fresh answer. It stays `Pending` until the answer is on the ledger or `MaxAge` passes, and does not count against `MaxPerInvoiceKind`.
- Note (#8695): a terminal row holds no body. `MarkReplayed`, `MarkExpired` and `MarkVerificationFailed` clear `RawBodyCipherText` and `XSignBase64` (to empty strings, no schema change) in the same transition — once nothing can replay a row, the ciphertext of a body that can carry the wallet card token (`INV-PAY-010`) has no purpose, and `MaxAge` bounds retries, not retention. Rows that went terminal before this change were cleared once by the migration `ClearTerminalQueuedMonobankCallbackBodies` (owner ruling 2026-10-27): body and signature of every non-`Pending` row set to empty strings, exactly as the transition writes them; `Pending` rows are untouched because replay still needs them. Covered by `QueuedMonobankCallbackTests` and, for the migration over pre-existing rows, `QueuedCallbackBodyClearMigrationTests`.

- Note (#10937 B6): the LiqPay rail holds the same invariant through its own aggregate, `QueuedLiqPayCallback` (`ProcessLiqPayCallbackHandler` queues, `ReplayQueuedLiqPayCallbacksHandler` replays, `LiqPayCallbackReplayWorker` ticks every 15 minutes). Until then a LiqPay callback that met an unresolvable credential was answered 200 and forgotten — there was no queue and no sweep, so a real success was lost and the payment expired after 24 h with the money taken. Same rules, same bounds: one immutable row per distinct body (unique on `(tenant, provider_order_ref, body_hash)`), at most `QueuedLiqPayCallback.MaxPerOrderRef` (4) per `(tenant, order reference)`, the `data` field encrypted at rest and discarded on every terminal transition, expiry by the sweep's own `MaxAge`. The replay hands the stored `data` and signature back to `ProcessLiqPayCallbackHandler` itself, so it verifies again and applies the same transition a live delivery would. Covered by `QueuedLiqPayCallbackTests` and the `ReplayQueuedLiqPayCallbacks_*` / `ProcessCallback_PayeeCredentialUnresolvable_*` tests in `PaymentApplicationTests`.

### INV-PAY-022
- Context: Payments (enforced in the Web composition layer — `SelfServiceBookingCheckout`, `EventDetailClient`, `BookingPage.razor`; door register in `src/Web/FlowOS.Web/Payments/BookingPaymentFlow.cs`, #6336)
- Rule: Every **self-service** booking door honours the studio's `PaymentTimingPolicy`. A booking the policy routes online (`OnlineRequired`, or `Choice` where the door offers it) is handed a checkout for the owner's connected rail — rendered on a page, or returned as the provider's hosted-checkout link on a door that cannot render one (the Telegram bot, `POST /public/{slug}/book/{slotId}`). Booking stays book-then-pay: the policy never refuses the seat, it routes it. Host/admin-recorded bookings and reschedules are exempt by design; a venue-less slot has no venue and so no policy.
- Severity: High
- Error Code: n/a (a checkout that cannot be opened degrades to a confirmed, unpaid booking and is logged — never a failed booking)
- Note: Written as an invariant because it had lived only in code comments twice — #5569 fixed the in-app door and named the bot and the JSON API as out of scope; #6336 closed them.

### INV-PAY-023
- Context: Payments (enforced — `ConfirmTerminalChargeHandler`, #6408; DEC-151)
- Rule: A monobank Tap-to-Phone payment settles or fails **only** on monobank's own answer to `GET /api/merchant/t2p/terminal/payment/external/status`, asked with the merchant token of **the order's payee** (D52-X49, #11727) for **that payment's** id (the deeplink `id`, which is the PaymentId). A callback body is never evidence — it only triggers the read. `success` → Completed on the bank's `transactionId` (else monobank's `internalPaymentId`; with neither the answer is inconclusive); `rejected`, `failed` or any `*_not_completed` → Failed with a code only (`responseCode`, else the code before `:` in `errorMessage`); `pending`, a 404, an undocumented status, or any unreadable answer → no change. A confirmed amount that differs from the payment's still settles and is flagged `RefundOwed(amount_mismatch)` in the same commit (#5889). Settlement never requires `rrn`/`approvalCode`/`maskedPan`, which monobank fills only once its statement is built.
- Severity: Critical
- Error Code: n/a (a refused or unreadable status is an unchanged row, never an error to the caller)
- Note: Why not the callback. monobank signs its callback with a key it hands out only through support and does not document the scheme (#6410, blocked). Until that key exists the callback is exactly as trustworthy as any anonymous POST, so it is treated as a wake-up signal: a forged "success" makes FlowOS ask the bank and hear the truth, and the per-payment read limit monobank asks for (one per 5 s) bounds what a flood of forged callbacks can cost. Verifying the signature later hardens the trigger; it does not replace this rule.
- Note: Tenant isolation (INV-PAY-013) holds without a cross-tenant lookup: the callback URL carries the tenant and payment FlowOS generated, the payment is read tenant-scoped from that pair, and the status read is authenticated with the token of that order's payee — so a mismatched pair finds nothing here and monobank answers 404 for another merchant's payment.
- Note: A new link for an order whose last attempt is still Pending first asks the bank about that attempt (`StartMonobankTerminalChargeHandler`, #6408). Only a conclusive `pending`/404 on an attempt older than two minutes lets the new link replace it, the old one expired in the same commit; an inconclusive read refuses (`payment.terminal_charge_in_progress`) and expires nothing, because that payment may have just succeeded.

### INV-PAY-024
- Context: Payments (enforced — `ConfirmMonobankTerminalRefundHandler`, #6425; DEC-151)
- Rule: A monobank Tap-to-Phone **refund** settles or fails the same way the charge does (INV-PAY-023) — only on the bank's own status answer, asked about the **refund attempt's own** external id, never the original charge's (they are separate T2P operations). On `success` **for the attempt's own amount** the attempt is `MarkRefundConfirmed` (a `success` for another amount, for none, or in another currency settles nothing: the attempt stays open and an Error names it, #12390); the original charge row moves to `Refunded` only once the ledger, recomputed with this attempt's confirmed amount included, shows nothing left owed (DEC-069-A ruling #1) — there is no `PartiallyRefunded` status. On a rejection the attempt alone becomes `RefundFailed`; the original charge stays untouched (`RefundOwed`) so the host can retry.
- Severity: Critical
- Error Code: n/a (a refused or unreadable status leaves the attempt unchanged, never an error to the caller)
- Note: The refund's deeplink is keyed on the **original charge's** `rrn` (monobank's `paymentType=refund&rrn=…`), which is filled in only once the statement is built — the same field INV-PAY-023 explicitly says settlement never depends on. `StartMonobankTerminalRefundHandler` fetches it fresh at refund-initiation time and refuses inline (`payment.terminal_refund_rrn_unavailable`) if it is not yet available, rather than polling for it or persisting it speculatively — there is no documented SLA for when monobank fills it.

### INV-PAY-025
- Context: Payments (enforced — `OrderPayBy`, raised on `OrderCreated` by `OrderOnBookingConfirmedHandler`, #7323; D14-P1)
- Rule: An order for a confirmed booking carries a **pay-by deadline** (`OrderCreated.PayByUtc`) only when the tenant's `PaymentTimingPolicy` is `Required`, something is owed (amount > 0) and the class has not started. The deadline is **the auto-cancel check moment** when the class has the «few are booked — cancel» rule (D52-B1) and that moment is still ahead (owner 2026-12-25, #13513), and otherwise **the class start minus 30 minutes** (owner C-1, 2026-10-17: the lower bound of the D50 offer window, so a seat released at the deadline can still be offered on from the queue). The seat is released when the online attempt lapses — the held-seat policies of #3639 were removed (DEC-387, #9065). A class that starts in less than 30 minutes has its deadline at the start, never at a moment already past. Under `Off` and `Optional` there is none — an unpaid booking is a legal state there (pay at the studio), so a deadline would invent an obligation the studio never imposed. A free class, a membership visit, a trial and an unreadable slot have none either.
- Severity: Medium
- Error Code: n/a (a missing deadline is a state, never an error)
- Note: The deadline is a ceiling, not a promise. An online attempt that lapses earlier still ends the action through `PaymentExpired`, and the seat is released on a lapse (DEC-387); the attempt's own lapse is not folded in because no attempt exists when the obligation arises. It rides the event and is not stored on the order. Resolution and lapse already exist (`PaymentCompleted`/`PaymentAccepted`, `PaymentExpired`).

### INV-PAY-026
- Context: Payments (enforced — `Order.RequestReminder`, #7329; A7)
- Rule: The host's manual reminder to a payer is asked **at most once per order per 24 hours**, and only while something is still owed: not for a paid order (or one that owes nothing), a voided one, one whose window lapsed, one with money returned (a refund row, `RefundOwed` or `Refunded`), or one whose every online attempt expired with none live (the link the payer was given is dead). A refused request does not use up the interval. The request records the instant on the order (`LastReminderRequestedAt`) and announces it (`PaymentReminderRequested`); it sends nothing and moves no money.
- Severity: Medium
- Error Code: `payment.order_already_settled`, `payment.order_voided`, `payment.order_lapsed`, `payment.order_refunded`, `payment.order_attempt_expired`, `payment.reminder_too_soon`, `payment.reminder_requester_required`
- Note: The 24 h interval and the "every attempt expired" refusal are the author's choices, not owner rulings - to be confirmed. The automatic sweep (`PaymentReminderSweeper`) has its own schedule and does not count against this limit. The limit is a read followed by a write, so `RemindToPayHandler` takes a per-order advisory lock (`IOrderRepository.LockSubjectAsync`) before it reads; two requests at the same moment take turns, and exactly one asks (tested against PostgreSQL, 8 concurrent requests x 3 rounds). The order is read in the host's own tenant (the tenant comes from the session), so another studio's host reaches nothing.

### INV-PAY-027
- Context: Payments (enforced — `StoredPaymentMethod.Save`, #8694; AUD-PAYM-004; the shape rule of INV-PAY-005)
- Rule: The masked display a stored payment method is saved with is a mask, never card data: `Brand` is not blank, `Last4` is what the provider gave — **2 to 4 characters** — or **empty** when it gave no mask (never a made-up «0000», #8701; the screen then shows the brand alone), and an expiry, when present, has a month 1-12 and a year 2000-2100. Anything else is refused at `Save`, before the row exists.
- Severity: Critical
- Error Code: `payment_method.raw_card_data_forbidden`
- Note: Two characters is allowed on purpose: LiqPay's `sender_card_mask2` yields a two-character suffix, Monobank's `maskedPan` a four-character one, and both callers fall back to the `"0000"` placeholder when the mask is missing. The author's choice, not an owner ruling: the rule bounds length, it does not require digits, so a provider mask that ends in a non-digit still saves. Before this, only `display_last4 varchar(4)` stopped a full number, as an unhandled `DbUpdateException` after the aggregate had accepted it.

### INV-PAY-028
- Context: Payments (enforced — `Payment.RequireChargeKind`, `Payment.AttachMonobankInvoice` (#9077), `Payment.CreateRefundAttempt`, `Payment.CreateRecordedRefund`, `ConfirmTerminalChargeHandler`, #8692; AUD-PAYM-001/002)
- Aggregate: Payment
- Rule: A `Refund`-kind row sends money OUT and accepts only the refund lifecycle (`MarkRefundConfirmed`, `MarkRefundRejected`, `InitiatePosRefund`; `Expire` stays, since the sweep reaps a stuck attempt). Every transition that records money IN or the refusal of a charge (`Accept`, `MarkCompleted`, `MarkFailed`, `MarkCompletedByMonobank`, `MarkFailedByMonobank`, `InitiatePosCharge`, `MarkPosChargeCompleted`, `MarkPosChargeFailed`) is refused on one, before any idempotent early-return. A refund row is minted only against a `Charge`/`Cash` row that settled, and for no more than that row's own amount (INV-PAY-017's "refund ≤ paid", per charge).
- Severity: Critical
- Error Code: `payment.invalid_transition` (charge transition on a Refund row), `payment.invoice_attach_requires_charge_kind` (a Monobank invoice attached to a Refund row, #9077), `payment.refund_requires_completed` (the charge never settled, or is not a `Charge`/`Cash`), `payment.refund_amount_invalid` (amount above the charge's own)
- Note: Without it a refund attempt's id fed to a charge callback (`POST /payments/mono-terminal/callback/{tenantId}/{paymentId}` selects by provider and token only) settled the refund as a charge: `PaymentCompleted` (money received) instead of `PaymentRefundConfirmed`, with the original charge left `RefundOwed`. `ConfirmTerminalChargeHandler` answers `NotApplicable` for a Refund row before it asks the bank. The aggregate cannot see the ledger, so what the charge has ALREADY returned (the sum over earlier refund rows) is still the handlers' bound (`SettleRefundHandler`, `StartMonobankTerminalRefundHandler`, `RecordRefundHandler`, via `RefundLedger`).

### INV-PAY-029
- Context: Payments (enforced in the handlers — `SettleRefundHandler`, `StartMonobankTerminalRefundHandler`, `RecordRefundHandler`; AUD-PAYM U01)
- Aggregate: Payment
- Rule: A refund may not exceed what is still refundable of the charge it targets: the charge's amount less the refunds already recorded against it. The factories (`Payment.CreateRefundAttempt`, `Payment.CreateRecordedRefund`) bound the amount by the charge's own amount only; the remaining-refundable check lives in the handlers, so a new caller of a factory must repeat it (INV-PAY-028 covers the amount above the charge's own).
- Severity: Critical
- Error Code: `payment.refund_amount_invalid`
- Note: Covered by `SettleRefundHandlerTests` and `RecordRefundHandlerTests`.

### INV-PAY-030
- Context: Payments (enforced — partial unique index `uq_payments_pending_refund`, plus a fast path in `SettleRefundHandler`; AUD-PAYM U02)
- Aggregate: Payment
- Rule: At most one `Pending` refund attempt per order. The index is the authoritative guard; the fast path only answers the common case early.
- Severity: High
- Error Code: `payment.refund_already_pending` — thrown by the fast paths in `SettleRefundHandler` and `StartMonobankTerminalRefundHandler`, and by `PaymentRepository.SaveChangesAsync`, which translates a violation of `uq_payments_pending_refund` into the same key, so the loser of a race gets the documented key rather than a raw database exception.
- Note: Covered by `SettleRefundHandlerTests` and `RefundIdempotencyIndexTests`.

### INV-PAY-031
- Context: Payments (enforced — `Order`, called by `GenerateLiqPayCheckoutHandler`, `CreateMonobankInvoiceHandler`, `InitiatePosChargeHandler`; a desk cash receipt has its own check in `RecordOfflinePaymentHandler`; AUD-PAYM U03)
- Aggregate: Order
- Rule: A charge may not exceed what is still owed on the order, and an order that is already settled takes no further charge.
- Severity: Critical
- Error Code: `payment.order_already_settled` (nothing owed), `payment.amount_exceeds_outstanding` (more than is owed)

### INV-PAY-032
- Context: Payments (enforced — `Order.Create`; AUD-PAYM U04)
- Aggregate: Order
- Rule: An order has a payee, never a default, and a **studio** payee is the order's own tenant (DEC-094): an order owed to another studio is refused. A **practitioner** payee is unconstrained by design — a platform actor has no tenant (DEC-011), and being paid while teaching in someone else's space is what hoteling is.
- Severity: Critical
- Error Code: `payment.order_payee_missing`, `payment.order_payee_foreign_studio`
- Note: Covered by `OrderTests`.

### INV-PAY-033
- Context: Payments (enforced — `Order`; AUD-PAYM U05)
- Aggregate: Order
- Rule: An order that has settled rows cannot be voided.
- Severity: High
- Error Code: `payment.order_has_settlements`
- Note: Covered by `OrderTests`.

### INV-PAY-034
- Context: Payments (enforced — `Payment.Create`; AUD-PAYM U06)
- Aggregate: Payment
- Rule: A zero amount is allowed only for a settlement kind that moves no money; every other kind needs a positive amount.
- Severity: High
- Error Code: `payment.amount_invalid`
- Note: Covered by `PaymentSettlementKindTests`.

### INV-PAY-035
- Context: Payments (enforced — `Payment.Accept`; AUD-PAYM U07)
- Aggregate: Payment
- Rule: A `Refund`-kind row cannot be `Accept`ed: acceptance records a receipt, and a refund sends money out (the other transitions a refund row refuses are INV-PAY-028).
- Severity: High
- Error Code: `payment.refund_not_acceptable`
- Note: Covered by `PaymentRefundAttemptTests`.

### INV-PAY-036
- Context: Payments (enforced — `ProviderReportedAmount`, `Application/Commands`; AUD-PAYM U08)
- Aggregate: Payment
- Rule: When the amount a provider reports for a settled charge differs from the amount the row expected, the row is flagged `RefundOwed` with the reason `payment.amount_mismatch` rather than completed as if it matched.
- Severity: Critical
- Error Code: n/a — the key is a **reason** recorded on the `RefundOwed` transition (a member of the closed set of INV-PAY-038), not something thrown.
- Note: Covered by `PaymentApplicationTests`.

### INV-PAY-037
- Context: Payments (enforced — `PaymentsDbContext` maps `Payment.Version` to `xmin` as the row version; `PaymentRepository`; AUD-PAYM U09)
- Aggregate: Payment
- Rule: Two writers of one `Payment` do not both win: the row carries Postgres's `xmin` as an optimistic-concurrency token, and the loser is refused rather than overwriting the winner. This is what makes duplicate webhook processing safe (INV-PAY-003).
- Severity: Critical
- Error Code: `payment.concurrent_modification`
- Note: Covered by `PaymentConcurrencyRaceTests`.

### INV-PAY-038
- Context: Payments (enforced — `Payment.MarkRefundOwed`; AUD-PAYM U10)
- Aggregate: Payment
- Rule: The reason a payment is flagged `RefundOwed` is a member of a closed set; an unrecognised reason is refused, and replaying the transition on a row that is already `RefundOwed` is a no-op.
- Severity: High
- Error Code: `payment.refund_owed_reason_not_recognised`
- Note: Covered by `PaymentRefundOwedReasonTests`.

### INV-PAY-039
- Context: Payments (enforced — unique index on the active stored method per (tenant, client, provider, token hash) and `StoredPaymentMethodRepository`; AUD-PAYM U11)
- Aggregate: StoredPaymentMethod
- Rule: There is at most one `Active` stored method per (tenant, client, provider, token hash): saving the same token again is idempotent and does not create a second `Active` row.
- Severity: Medium
- Error Code: n/a — idempotent, not an error.
- Note: Covered by `StoredPaymentMethodHandlerTests`.

### INV-PAY-040
- Context: Payments (enforced — `Order.EnsureActedOnBy`, called by `AcceptPaymentHandler`, `RefundPaymentHandler`, `SettleRefundHandler`, `RecordRefundHandler`, `RecordOfflinePaymentHandler`, `InitiatePosChargeHandler` and `StartMonobankTerminalChargeHandler`, and the same comparison in `StartMonobankTerminalRefundHandler`; AUD-PAYM-021, #9066, #11727, DEC-094 rule 1/6)
- Aggregate: Order
- Rule: Money is accepted, recorded and refunded only by the party it belongs to: the command's acting party (`ConnectionOwner`) must equal the order's `Payee`. A venue's admin acts on orders whose payee is that studio and on nothing else; an order whose payee is a hoteling practitioner (it carries the venue's `TenantId` but is the practitioner's money, moved through the practitioner's merchant credential) is acted on by that practitioner. The studio's payment and debt windows list only the orders the studio is the payee of. The check runs before any row is written or any provider is called.
- Severity: High
- Error Code: `payment.actor_not_payee`
- Note: Covered by `PayeeAuthorizationTests` (venue admin, payee and a third party, per command). On the class sheet's pay step the person is asked too (#11722, `WalkInPaymentClient`): money a practitioner is the payee of is taken by that practitioner alone — no venue host or conductor — in cash whatever the studio's own cash setting (D52-X48); `WalkInPaymentClientRentedPayeeTests`. A terminal is the payee's too (D52-X49, #11727): charge, refund and the bank's status read use the payee's own connection, so the studio's phone or desk terminal never takes a practitioner's money. The status of a charge by its id is told to the payee alone (#11731, `HostPaymentClient.GetTerminalChargeStatusAsync`): that practitioner, or a host of the payee studio; `HostPaymentClientTerminalStatusTests`. The return page of the terminal reads the same way (`TerminalReturnClient`, #11731): a practitioner's attempt is found by payee, with no claim of the studio, so their handoff names that page; `TerminalReturnClientTests`.


### INV-PAY-041
- Context: Payments (enforced — `Order.Erase`, `Payment.Erase`, `ErasePaymentRecordsForClientHandler` and `StoredPaymentMethod.EraseToken` / `EraseStoredPaymentTokensHandler`; ruled in `docs/architecture/data-retention.md` → *Payments ruling (#8697)*; AUD-PAYM-024)
- Aggregate: Order, Payment, StoredPaymentMethod
- Rule: Erasing a client anonymises their payment rows in place and never deletes one. `Order` and `Payment` lose `ClientId` (a per-row placeholder), the display name, the free text that can carry a name and the raw provider payload, and keep every amount, status, provider reference and timestamp, so `OutstandingKopecks` and the settlement arithmetic read the same before and after. `StoredPaymentMethod.EraseToken` clears the charge-capable `ProviderToken` and revokes the method, keeping `TokenHash` and `Display` as the audit trail. Only the requesting studio's rows are erased. Repeating the erasure is a no-op; the outbox log is not rewritten.
- Severity: High
- Error Code: n/a — idempotent, not an error.
- Note: Covered by `PaymentEraseTests`, `OrderEraseTests`, `ErasePaymentRecordsPersistenceTests` and `ErasePersonClientsHandlerTests`.
### INV-PAY-042
- Context: Payments (enforced — `DiscountCoupon`, `CouponOrderProvisioner`, unique index `uq_discount_coupons_tenant_grant`, row version; #8074, DEC-455)
- Aggregate: DiscountCoupon
- Rule: A coupon takes 1-100 percent off **one** order, within 90 days of its issue, in its own studio and for its own client. One reward grant makes one coupon. The order is created already less the percent, and the coupon is spent in the same save; an existing order never takes one. It is returned only when its order is voided, with the expiry it had.
- Severity: High
- Error Code: `payment.coupon_percent_invalid`, `payment.coupon_already_used`, `payment.coupon_expired`
- Note: Two bookings at one moment cannot both take it: the second save fails on the row version, and the outbox delivers that booking again. Covered by `DiscountCouponTests` and `DiscountCouponPersistenceTests`.

---

## Notifications

### INV-NTF-001
- Context: Notifications
- Aggregate: NotificationRequest
- Rule: A repeat of a request still waiting to be delivered is refused. The check is deliberately narrow: only a `Requested` row with the same correlation key blocks a repeat, plus an in-app row and a template registered as one-shot. A row that has already been `Sent` or `Failed` does not block one more request, so the accepted cost of a failure between the send and its record is **one duplicate email, never a lost alert** (`domain-event-outbox.md`, at-least-once delivery). Two backstops: the handler and the aggregate gate (`duplicateRequest`, supplied by the caller), and the partial unique indexes of `notifications.notification_requests`.
- Severity: High
- Error Code: `notification.duplicate_request`
- Note: reworded from «duplicate delivery must be prevented» (AUD-NOTI-010, #8688): the test `NotificationsHandlerTests` that asserts a repeat after `Sent`/`Failed` is NOT blocked pins the narrow behaviour.

### INV-NTF-002
- Context: Notifications
- Aggregate: NotificationRequest
- Rule: A request is accepted only when the recipient and the studio allow the channel. The gate (`RequestNotificationCommand`) reads, in order: the recipient's own preference, then the studio's default, then the platform floor; a Transactional type bypasses both and is always on. When the channel is not allowed the request is refused and nothing is stored. There is **no check of a channel's configuration and none of a template**: an unknown template key is classified Operational/Normal by design (`NotificationTaxonomy`).
- Severity: High
- Error Code: `notification.channel_not_configured` (means «the recipient or the studio opted out», not «the channel is not set up» — kept by the owner's decision)
- Note: corrected from «valid configured channel and template» (AUD-NOTI-009, #8688). `notification.template_not_found` is not thrown anywhere. The owner decided (2026-12-15, #8688) to keep the key as it is: it is not renamed or split, and its meaning stays «the recipient or the studio opted out».

### INV-NTF-003
- Context: Notifications
- Aggregate: NotificationRequest
- Rule: `Undeliverable` is terminal. A request marked undeliverable (no address on the channel) is never moved back to `Failed`: `MarkFailed` on it is refused (returns `false`, no state change, no `NotificationFailed` event), so `WillRetry` stays `false` and the row is never re-polled for delivery. (#8683)
- Severity: Medium
- Error Code: none (refusal returns `false`)

### INV-NTF-004
- Context: Notifications
- Aggregate: NotificationPreference, PlatformNotificationPreference
- Rule: A Transactional notification type (`NotificationTaxonomy.Classify(type).IsOptOutable == false`) is always-on and cannot be opted out of. The handlers derive "mandatory" from the taxonomy, so a caller's `IsMandatory: false` cannot lift it; the caller flag can only add a restriction. Nothing is stored on refusal. Opting back in (enabled) stays allowed.
- Severity: Medium
- Error Code: `notification.preference_update_denied`

### INV-NTF-005
- Context: Notifications
- Aggregate: PushSubscription
- Rule: A Web Push endpoint is an https URL of a public host, checked when it is registered or refreshed and again at connection time. It is refused if it is not https, carries credentials, names `localhost` or an internal-style name, or is or resolves to a loopback, link-local, private, shared (100.64/10), reserved, multicast or documentation address (IPv4, IPv6 and IPv4-mapped IPv6).
- Severity: Critical
- Error Code: `push_subscription.endpoint_invalid`
- Note: The endpoint is a URL the server later POSTs to, so an unchecked one is an SSRF probe of the internal network (#8653, AUD-NOTI-003). One definition of "public" (`PushEndpointPolicy`) serves both checks. The connection-time check (`PushConnectionGuard`, the `SocketsHttpHandler.ConnectCallback` of the push client) resolves the host itself, refuses if any answer is non-public and connects to the address it validated, so DNS rebinding cannot pass; redirects and proxies are off. The sender maps a refused endpoint or connection to `WebPushOutcome.Gone`, so a stored bad row is deleted rather than retried. No allow-list of known push-service hosts (the issue's optional layer 4).


### INV-NTF-006
- Context: Notifications — a request with no studio (DEC-366)
- Aggregate: NotificationRequest
- Rule: A request with no studio is addressed to an `actor:` recipient; any other recipient kind is refused. The `TenantId` view of such a request throws instead of answering, so no reader mistakes «no studio» for a tenant.
- Severity: High
- Error Code: `notification.studio_less_requires_actor_recipient`, `notification.tenant_id_not_applicable_for_studioless_request`

### INV-NTF-007
- Context: Notifications — who a request is for
- Aggregate: NotificationRequest (handler gate)
- Rule: A recipient reference names somebody: `RequestNotificationCommand` parses it and refuses one that does not parse. The aggregate itself accepts any string on the tenant path, so the gate is the handler's, not the aggregate's.
- Severity: Medium
- Error Code: `notification.invalid_recipient_ref`, `notification.push_not_allowed`

### INV-NTF-008
- Context: Notifications — the life of a delivery
- Aggregate: NotificationRequest
- Rule: (a) A `Sent` row never regresses: `MarkSent`, `MarkFailed` and `MarkUndeliverable` on it change nothing and return `false`. (b) A repeat of an attempt with the same attempt key is ignored — the keys are kept in memory per loaded instance, not stored, so across two loads they do not protect (AUD-NOTI-013, a known limit). (c) An in-app request is `Sent` at creation. (d) A captured recipient address is forgotten once delivery is over (`data-retention.md`). `Undeliverable` is terminal: INV-NTF-003.
- Severity: High
- Error Code: none (a refusal returns `false`)

### INV-NTF-009
- Context: Notifications — quiet hours
- Aggregate: QuietHoursWindow (value object), PlatformQuietHours, TenantDefaultQuietHours
- Rule: A quiet-hours window has a valid time zone and a non-empty span. A Critical notification bypasses quiet hours; digest eligibility is decided by `DigestPolicy`.
- Severity: Medium
- Error Code: `notification.quiet_hours_invalid_timezone`, `notification.quiet_hours_empty_window`

### INV-NTF-010
- Context: Notifications — action items («Потребує дії», DEC-361)
- Aggregate: ActionItem
- Rule: An action item has a recipient and a subject; its deadline is not before it becomes visible; a `space:` recipient is the item's own tenant; an item with no studio goes only to an `actor:` — a `client:` is a studio's row for a person and cannot be addressed without the studio (#8690, as DEC-366 for a request). A closed item (`Done` or `Expired`) never reopens. One item exists per (tenant, recipient, type, subject), the tenant compared with NULLS NOT DISTINCT because a person with no studio has none. `ActionItem` is `INullableTenantOwned`. The DEC-366 refusal of a `client:` recipient with no studio is NOT applied to an item (AUD-NOTI-011, undecided).
- Severity: High
- Error Code: `action_item.recipient_required`, `action_item.subject_required`, `action_item.deadline_before_visible`, `action_item.space_recipient_tenant_mismatch`, `action_item.studio_less_requires_actor_recipient`

### INV-NTF-011
- Context: Notifications — Web Push registration
- Aggregate: PushSubscription
- Rule: One row per endpoint (a unique index; registering an endpoint that belongs to another person moves it). The subscription has an owner and its fields are within their length limits. The endpoint's own validity is INV-NTF-005. Two tabs registering one endpoint at the same moment can still reach the unique index (AUD-NOTI-012, a known limit).
- Severity: Medium
- Error Code: `push_subscription.actor_required`, `push_subscription.field_too_long`

---

## Integrations

### INV-INT-001
- Context: Integrations
- Aggregate: TenantIntegration
- Rule: External provider configuration must always be scoped to exactly one tenant and cannot be read or mutated through another tenant's normal flow.
- Severity: Critical
- Error Code: `tenant.isolation_violation`

### INV-INT-002
- Context: Integrations
- Aggregate: TenantIntegration
- Rule: Provider capabilities must be allowed by the provider registry before they can be enabled, synced, or exposed to tenant admins.
- Severity: High
- Error Code: `integration.provider_capability_mismatch`

### INV-INT-003
- Context: Integrations
- Aggregate: ExternalAccount
- Rule: Access tokens, refresh tokens, provider secrets, and credential references must never be exposed in user-facing queries, audit details, logs, or domain events.
- Severity: Critical
- Error Code: `integration.credential_exposure_forbidden`

### INV-INT-004
- Context: Integrations
- Aggregate: IntegrationWebhook
- Rule: Provider webhook payloads must pass provider authenticity validation before any tenant-owned state mutation or downstream event emission.
- Severity: Critical
- Error Code: `integration.signature_invalid`

### INV-INT-005
- Context: Integrations
- Aggregate: IntegrationWebhook
- Rule: Webhook processing must be idempotent per tenant, provider, capability, and provider-derived idempotency key.
- Severity: Critical
- Error Code: `integration.webhook_already_processed`

### INV-INT-006
- Context: Integrations
- Aggregate: ExternalAccount
- Rule: Credential storage, rotation, revocation, auth failure, and tenant admin disable actions must be auditable with tenant, provider, capability, actor/system, and timestamp context without credential values.
- Severity: Critical
- Error Code: `audit.required_event_missing`

### INV-INT-007
- Context: Integrations
- Aggregate: PractitionerFeedToken, TenantFeedToken
- Rule: A feed token value must be opaque — URL-safe base64 decoding to at least 32 bytes of entropy — and unique among every token ever issued in its own scope (practitioner or tenant). No two rows, active or disabled, ever share a value.
- Severity: Critical
- Error Code: `feed_token.value_not_url_safe_base64`, `feed_token.value_too_short`

### INV-INT-008
- Context: Integrations
- Aggregate: PractitionerFeedToken, TenantFeedToken
- Rule: Regenerating a feed token replaces its value in place; the prior value must stop resolving any actor the instant the new value is stored — there is no window in which both the old and new token resolve.
- Severity: High
- Error Code: `practitioner_feed_token.cannot_rotate_disabled`, `tenant_feed_token.cannot_rotate_disabled`

### INV-INT-009
- Context: Integrations
- Aggregate: PractitionerFeedToken, TenantFeedToken
- Rule: A disabled or never-issued feed token must resolve identically (not found) with no timing or response-shape difference — the unauthenticated feed-fetch path must not let a caller distinguish "revoked" from "never existed" by probing token values.
- Severity: Critical
- Error Code: `feed_token.not_found`

---

## Commerce

### INV-COM-001
- Context: Commerce
- Aggregate: Order
- Rule: Order can be marked paid only after valid payment confirmation.
- Severity: Critical
- Error Code: `order.payment_not_confirmed`

### INV-COM-002
- Context: Commerce
- Aggregate: Order
- Rule: Cancelled order cannot be fulfilled.
- Severity: High
- Error Code: `order.invalid_transition`

### INV-COM-003
- Context: Commerce
- Aggregate: GiftCertificate
- Rule: Expired certificate cannot be redeemed.
- Severity: High
- Error Code: `gift_certificate.expired`

### INV-COM-004
- Context: Commerce
- Aggregate: GiftCertificate
- Rule: Redemption must be idempotent and prevent double-spend.
- Severity: Critical
- Error Code: `gift_certificate.already_redeemed`

---

## Gamification

### INV-GAM-001
- Context: Gamification
- Aggregate: ClientAchievement
- Rule: Same achievement cannot be unlocked twice for same client unless explicitly repeatable.
- Severity: High
- Error Code: `gamification.achievement_already_unlocked`

### INV-GAM-002
- Context: Gamification
- Aggregate: RewardGrant
- Rule: Reward grant must be idempotent per qualifying business fact.
- Severity: Critical
- Error Code: `gamification.reward_already_granted`

### INV-GAM-003
- Context: Gamification
- Aggregate: RewardRule
- Rule: A reward rule is created, edited and deactivated only by its owner (Kind AND Id — a tenant's Guid may equal an actor's, ADR-0019); its trigger and kind never change; a teacher with no studio may give only points and badges until Memberships and Payments can name a tenant-less subject. An owner has at most 20 active rules (DEC-369 addendum); a badge icon is one of a fixed set of twelve.
- Severity: High
- Error Code: `gamification.rule_not_found`, `gamification.rule_reward_kind_not_allowed_for_owner`, `gamification.rule_limit_reached`, `gamification.badge_icon_invalid`

### INV-GAM-004
- Context: Gamification
- Aggregate: RewardRule
- Rule: A trust signal is never a reward trigger (DEC-248 D20-R7, RES-007). The trigger set is closed and names none; Gamification references no Attendance, Relationships or Trust type.
- Severity: Critical
- Error Code: `gamification.rule_trigger_not_allowed`

### INV-GAM-005
- Context: Gamification
- Aggregate: RewardRule
- Rule: What a rule gives is idempotent per (rule, subject, qualifying fact): the rule's id is part of the award's source. An owner's rules replace the default for their trigger, and the default applies only while the owner has never made a rule for it.
- Severity: High
- Error Code: —

### INV-GAM-006
- Context: Gamification
- Aggregate: RewardGrant
- Rule: A teacher's reward (owner kind `Practitioner`) is granted only to that teacher's own student — a platform actor enrolled in one of the teacher's plans, or with an attended class of theirs — because a platform actor has one ledger across every teacher (DEC-154) and the tenant scope cannot tell two teachers apart (DEC-248 D20-R4, #10290). Gamification asks through the kernel port `IPractitionerStudentFact`, which LearningPaths and Relationships each answer for their own fact; any one saying yes is enough, and none registered means no. Anyone else is refused as not available, with nothing granted or spent.
- Severity: High
- Error Code: `gamification.reward_not_available`

---

## Learning Paths

### INV-LP-001
- Context: Learning Paths
- Aggregate: Enrollment
- Rule: Enrollment can only be created against a Published learning path.
- Severity: High
- Error Code: `enrollment.path_not_published`

### INV-LP-002
- Context: Learning Paths
- Aggregate: Enrollment
- Rule: A client may not hold more than one Active enrollment per learning path per tenant.
- Severity: High
- Error Code: `enrollment.already_enrolled`

### INV-LP-003
- Context: Learning Paths
- Aggregate: Enrollment
- Rule: Step progress mutations (MarkStepComplete, Withdraw) require Status = Active.
- Severity: High
- Error Code: `enrollment.not_active`

### INV-LP-004
- Context: Learning Paths
- Aggregate: Enrollment
- Rule: MarkStepComplete must reference a StepId that exists in the enrollment's progress list.
- Severity: High
- Error Code: `enrollment.step_not_in_path`

### INV-LP-005
- Context: Learning Paths
- Aggregate: Enrollment
- Rule: Enrollment transitions to Completed when all required steps are marked complete; optional steps do not block completion.
- Severity: High
- Error Code: n/a (automatic state transition)

### INV-LP-006
- Context: Learning Paths
- Aggregate: LearningPath (checked in the Web composition root, which alone may read ContentHub — DEC-146 (item 5 is DEC-154's) rule 3, #6305)
- Rule: A step's lesson belongs to the plan's owner — a studio plan's step names one of that studio's `ContentPage`s, a teacher plan's step one of that teacher's own `PlatformContentPage`s.
- Severity: High
- Error Code: `learning_path.step_content_out_of_scope`

### INV-LP-007
- Context: Learning Paths
- Aggregate: LearningPath, Enrollment
- Rule: An account merge (DEC-137) moves a teacher plan, the owner snapshot on its enrolments, and an actor-subject enrolment onto the survivor; it never touches a studio plan or a client subject, and a second Active enrolment of the survivor in one plan is skipped, not refused; an enrolment that would leave the merged person enrolled in their own plan still moves and is withdrawn. A moved plan whose slug the survivor already holds is re-slugged (`<slug>-<first 8 of its id>`, the base truncated to keep within 200 characters).
- Severity: High
- Error Code: `learning_path.owner_not_merged_actor`, `enrollment.not_held_by_merged_actor` (caller guards)

---

## Trust (Довіра)

Trace: `TRC-TRUST-LEDGER-001` · `TRC-TRUST-MECH-SPEC-001`. The `TrustLedger` aggregate is
**platform-scoped** (`IPlatformOwned`, no `TenantId`). These map the blueprint §6 invariant table to
executable tests; the **§6 row → test** column is the M6 evidence layer (#1099).

### INV-TRUST-001
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: Entries are append-only and immutable — no update/delete/decay path (inv 6 / RES-007).
- Severity: Critical
- Error Code: n/a (structural)
- Tests: `TrustLedgerInvariantTests.TrustLedgerEntry_IsImmutableSealedRecord`, `TrustLedgerGuardTests.TrustLedger_AppendActEntry_IsTheOnlyStateMutator`

### INV-TRUST-002
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: Balance is derived (`max(0, Σ EffectiveDelta)`), never stored (inv 6 / DEC-017).
- Severity: Critical
- Error Code: n/a (structural)
- Tests: `TrustLedgerInvariantTests.TrustLedger_DerivedTotals_MustNotBePublicMutableFields("Balance")`, `TrustLedgerTenantIsolationTests.TrustLedger_HasNoStoredBalanceColumn`

### INV-TRUST-003
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: The signaller must be one of the act's subjects (inv 2 / DEC-023).
- Severity: Critical
- Error Code: `trust.signaller_must_be_participant`
- Tests: `TrustLedgerTests.AppendActEntry_SignallerNotInSubjects_Throws`

### INV-TRUST-004
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: A shared act requires ≥ 2 distinct subjects (inv 2 / DEC-023).
- Severity: Critical
- Error Code: `trust.shared_act_requires_two_participants`
- Tests: `TrustLedgerTests.AppendActEntry_SingleSubject_Throws`, `…_DuplicateSubjectsCountAsOne_Throws`

### INV-TRUST-005
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: The system is not an actor — no automated/background append (inv 3). Every caller must be
  reachable from a participant's own action; `TrustReflectionClient` (a student's Save on the closing
  form, #2723) is the one sanctioned production caller and is named in an allowlist. The literal
  `trust.system_actor_prohibited` thrown-guard lands at the M7 application boundary, where a request
  principal exists to reject.
- **Scope — the invariant binds the request PRINCIPAL, not the .NET caller (DEC-080).** It forbids the
  platform manufacturing a delta no participant signalled, thereby moving a **real** person's earned
  reputation. Demo/seed-time appends (`DemoStudentReturningScenario`,
  `DemoTeacherRegularCycleScenario`) are therefore **out of scope**, not an exception granted to it:
  a seeder runs at startup with no principal to reject and serves nobody, and both the signaller and
  the beneficiary are fabricated platform actors. They stay on `AppendActEntryHandler` deliberately —
  a direct-EF seeding path would bypass inv 2 / DEC-022 / DEC-027 and falsify the "AppendActEntry is
  the only write path" guarantee while its test stayed green (DEC-080, rejected alternative A).
- **The containment this rests on is one throw**: `SeedRunner.RunAsync` refuses to seed a Production
  environment (`seed.forbidden_in_production`), and `Program.cs` is its only call site. It carries more
  weight here than elsewhere because INV-TRUST-007 leaves `TrustLedgerEntry` with no `TenantId` — the
  ledger is platform-scoped, so nothing else would contain a seeded entry. Weakening that throw voids
  the scope ruling above.
- **Guard placement (M7):** at the request boundary, never inside `AppendActEntryHandler`. On the
  handler it would reject the seeders and require a runtime allowlist, which is how an invariant decays
  into a list of names; at the boundary the seeders are out of scope by construction and must **not** be
  allowlisted there.
- Severity: Critical
- Error Code: `trust.system_actor_prohibited` (M7 runtime guard)
- Tests: `TrustLedgerGuardTests.AppendActEntry_HasOnlySanctionedParticipantInitiatedCallers`,
  `SeedingTests.SeedRunner_Production_WithProfile_Throws` (the containment above)
- **The guard above only enumerates callers of `AppendActEntryHandler`/`Command` directly**, and
  `TrustEligibilityLedgerComposer` (Web, the cross-module Attendance→Practitioner bridge) is already on
  its sanctioned list — so a new caller of the COMPOSER, rather than of `AppendActEntry` itself, is
  invisible to it. `TrustLedgerGuardTests.TrustEligibilityLedgerComposer_HasOnlySanctionedCallers` (#4385)
  closes that one level up: it enumerates the composer's own callers instead, and still refuses anything
  outside the participant-initiated Web set (`AttendanceAdminClient`, `TrustReflectionClient`).

### INV-TRUST-006
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: The **balance** is floored at 0 — `Balance => Math.Max(0m, entries.Sum(EffectiveDelta))`
  (inv 5). The floor is on the aggregate, not on the individual entry: a negative `EffectiveDelta`
  is recorded in full and reduces an accumulated balance.
- Below the floor the sum is **carried, not absorbed** — a sum driven below zero is repaid by later
  positive acts before the balance moves again. Ruled deliberate (2026-08-13): carry is commutative,
  whereas a running floor would make the balance depend on the order entries were *saved* in
  (`OccurredAt` is stamped at append time), and the same multiset of reflections would score
  differently by who opened their phone first. `trust-economy.md` inv 5 said such deltas are
  "absorbed"; that wording predated the question and meant only that the balance never renders
  negative — **reworded by DEC-079/#4030** to say carry outright, since read as discharge it
  described a system nobody built.
- The floor is on **Довіра — `Balance`, the one public number — and on nothing else** (DEC-079).
  `SignedSum` is the unfloored total, self-only (inv 7) and **enforced as `decimal?` that is null on
  every DTO not built for the ledger's own owner** — the reflection flow reads a *subject's* ledger
  from the *signaller's* circuit, so self-only had to be a property of the type rather than of the
  callers. The two self-only lenses over the entry stream (`GetTrustByRoleQuery`, and
  the since-removed `PracticeQualitiesDeriver` — DEC-164) likewise sum **signed**, without a clamp of their own. Clamping them was the visibility half of #4030: `DirectionOf` cannot return
  Weakened for an input already clamped to 0, so a ledger carrying debt rendered "Neutral" while
  every kept act moved nothing and no surface could say why. Per-group sums therefore do **not**
  reconcile to `Balance`, by design — `Balance` floors once, over the whole ledger, after the
  lenses are done with it. A new lens over these entries floors only if it feeds a **public**
  surface.
- Severity: Critical
- Error Code: n/a (structural)
- Tests: `TrustLedgerTests.AppendActEntry_NegativeDelta_BalanceFloorIsZero`, `…_NegativeDeltaAfterPositive_BalanceNeverGoesNegative`, `…_SignedSumCarriesBelowFloorAndIsRepaidBeforeBalanceMoves`, `TrustLedgerHandlerTests.GetTrustByRole_AllWeakenedGroup_ReturnsNegativeSumSoDirectionCanReadWeakened`

### INV-TRUST-007
- Context: Trust / Довіра
- Aggregate: TrustSubjectRef
- Rule: Subjects are opaque, PII-free refs — never a person-joinable key; the erasure sentinel is rejected for live subjects (DEC-022 / DEC-029).
- Severity: Critical
- Error Code: `trust.subject_must_be_opaque`
- Tests: `TrustSubjectRefTests.From_EmptyActor_Throws`, `TrustLedgerTests.AppendActEntry_EmptySubject_Throws`

### INV-TRUST-008
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: The multiplier is neutral (1.0) until community governance (DEC-027).
- Severity: Critical
- Error Code: `trust.multiplier_not_neutral`
- Tests: `TrustLedgerTests.AppendActEntry_NonNeutralMultiplier_Throws`, `TrustLedgerHandlerTests.AppendActEntry_ForcesNeutralMultiplier_EvenIfConfigAssertsOtherwise`

### INV-TRUST-009
- Context: Trust / Довіра
- Aggregate: TrustLedgerEntry
- Rule: Weighting is forward-only — each entry freezes the `WeightConfigVersion` that priced it; no re-price path (DEC-027 / inv 6).
- Severity: High
- Error Code: n/a (structural)
- Tests: `TrustLedgerTests.AppendActEntry_PinsNonEmptyWeightVersionOnEveryEntry`, `TrustLedgerPersistenceTests.TrustLedgerEntry_RoundTripsOpaqueSubjects`, `TrustLedgerGuardTests.TrustLedger_HasNoRepricePath`

### INV-TRUST-010
- Context: Trust / Довіра
- Aggregate: TrustLedger (application)
- Rule: `base_delta` is resolved from governed config by act type, never caller-supplied (DEC-024 / DEC-027 / DEC-030).
- Severity: Critical
- Error Code: `trust.weight_not_configured_for_act`
- Tests: `TrustLedgerHandlerTests.AppendActEntry_WhenActTypeNotConfigured_Throws`, `JsonTrustWeightConfigTests.*`

### INV-TRUST-011
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: Non-convertibility — no method turns balance into money or services (inv 4 / DEC-019).
- Severity: Critical
- Error Code: n/a (structural)
- Tests: `TrustLedgerGuardTests.TrustLedger_HasNoBalanceToMoneyConversion`

### INV-TRUST-012
- Context: Trust / Довіра
- Aggregate: TrustLedger
- Rule: One ledger per platform actor; open rejects duplicates, append requires an existing ledger.
- Severity: High
- Error Code: `trust.ledger_already_exists` / `trust.ledger_not_found`
- Tests: `TrustLedgerHandlerTests.OpenTrustLedger_WhenAlreadyExists_Throws`, `…AppendActEntry_WhenLedgerNotFound_Throws`

### INV-TRUST-013
- Context: Trust / Довіра
- Aggregate: TrustLedger / TrustLedgerEntry
- Rule: Tenant isolation — no `TenantId` on ledger or entry; one actor's entries are never read through another's ledger (inv 7 / §7).
- Severity: Critical
- Error Code: n/a (structural / read-self-only)
- Tests: `PlatformScopeInvariantTests.*`, `TrustLedgerGuardTests.TrustLedgerEntry_HasNoTenantId`, `TrustLedgerTenantIsolationTests.Entries_AreIsolatedPerActor`

---

## Automation

### INV-AUTO-001
- Context: Automation
- Aggregate: WorkflowExecution
- Rule: Execution transition must follow valid lifecycle (`Triggered -> Running -> Completed/Failed`).
- Severity: High
- Error Code: `automation.execution_invalid_state`

### INV-AUTO-002
- Context: Automation
- Aggregate: WorkflowExecution
- Rule: Retry must preserve correlation identity and avoid duplicate side effects.
- Severity: Critical
- Error Code: `automation.retry_idempotency_violation`

---

## Cross-Cutting Invariants

## Practitioner

### INV-PRAC-001
- Context: Practitioner
- Aggregate: PractitionerProfile
- Rule: A PractitionerProfile cannot transition from Draft to Active without at least one discipline declared.
- Severity: High
- Error Code: `practitioner.at_least_one_discipline_required`

### INV-PRAC-002
- Context: Practitioner
- Aggregate: PractitionerProfile
- Rule: The last discipline cannot be removed from an Active profile.
- Severity: High
- Error Code: `practitioner.cannot_remove_last_discipline_while_active`

### INV-PRAC-003
- Context: Practitioner
- Aggregate: PractitionerProfile
- Rule: A discipline with the same name cannot be added to a profile more than once.
- Severity: Medium
- Error Code: `practitioner.discipline_already_added`

---

### INV-X-001 (Tenant Isolation)
- Context: Cross-cutting
- Aggregate: All tenant-owned aggregates
- Rule: Tenant A must never read/mutate tenant B data via normal tenant-scoped flows.
- Severity: Critical
- Error Code: `tenant.isolation_violation`

### INV-X-002 (Localization Boundary)
- Context: Cross-cutting
- Aggregate: All domain/application error producers
- Rule: Domain layer returns stable codes only; no localized user text.
- Severity: High
- Error Code: `error.localization_boundary_violation`

### INV-X-003 (Event Tenant Context)
- Context: Cross-cutting
- Aggregate: Tenant-owned event producers
- Rule: Tenant-owned events must include `TenantId`.
- Severity: Critical
- Error Code: `event.tenant_id_missing`

### INV-X-004 (Auditability)
- Context: Cross-cutting
- Aggregate: Critical state-transition aggregates
- Rule: Critical transitions must be auditable with actor/time/correlation context.
- Severity: Critical
- Error Code: `audit.required_event_missing`

---

## ContentHub

### INV-CONTENT-001
- Context: ContentHub
- Aggregate: ContentPage
- Rule: A ContentPage cannot be published when its Blocks collection is empty.
- Severity: High
- Error Code: `content.blocks_required`

### INV-CONTENT-002
- Context: ContentHub
- Aggregate: ContentPage
- Rule: A ContentPage may only transition to states permitted by its current status (Draft→Published, Published→Draft, Published/Draft→Archived, Archived→Published).
- Severity: High
- Error Code: `content.invalid_status_transition`

### INV-CONTENT-003
- Context: ContentHub
- Aggregate: ContentPage
- Rule: Slug must match `^[a-z0-9]+(?:-[a-z0-9]+)*$` and be unique per tenant.
- Severity: High
- Error Codes: `content.slug_invalid`, `content.slug_taken`

### INV-CONTENT-004
- Context: ContentHub
- Aggregate: ContentBlock (via CtaPayload)
- Rule: A CTA's literal href may not use the `tel:` scheme. A phone target must be expressed as
  `CtaHrefKind.TenantFact(TenantFact.Telephone)`, resolved at render time — never stored as a literal
  string. Enforced in `CtaPayload.Literal`'s factory, the one chokepoint every write path (composition,
  the admin editor's save, a future importer) goes through. A row persisted before this invariant
  existed is reconstituted as-is on read (never re-validated on view) and is only re-checked the next
  time that page is saved.
- Severity: High
- Error Code: `content.block.cta_literal_tel_forbidden`
- Related: DEC-100, #4590, #4593

---

## Usage Guidance

- Link invariants to command handler acceptance criteria.
- Build domain and application tests directly from invariant IDs.
- Track invariant changes through ADRs when rules materially change behavior.
