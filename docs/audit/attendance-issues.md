# Attendance audit — final issue bodies (not created)

Source: `docs/audit/attendance-audit.md` (HEAD `eb74c5d`), issue #8611 under #8594. Issues are created locally by the owner (GraphQL is blocked in the cloud session; this session opened none). Field names follow `.github/ISSUE_TEMPLATE/{bug,task}.yml`. **Priorities and severities are proposals; the decisions taken at STOP 1 are applied below (I1 first in line; 002 raised to S1; 004 refuse; 009 a defect).**

Defaults used where the audit cannot know: **Milestone** `M5 - Practitioner Platform` (the milestone of #8611); **Project** `FlowOS Roadmap`; **Parent relation** for Tasks `#8594` (a Bug needs none, `bug.yml`). Reproduction tests live on `fix/attendance-repro-tests-8611` (`ActOccurrenceAuditReproTests` in the Domain unit project and in the Postgres integration project, `Trait("Repro", "AUD-ATT-…")`); they are expected to fail until the matching fix lands and move into the fix PRs. The test-gap tests (I9) are written on `task/attendance-test-gaps-8611` only after the decisions at STOP 1.

| Draft | Type | Pri | Covers | Status |
|---|---|---|---|---|
| I1 | Bug S1 | P1 | AUD-ATT-001 | draft below |
| I2 | Bug **S1** | P1 | AUD-ATT-002 | draft below (raised from S2: the ledger does not dedup) |
| I3 | Bug S2 | P2 | AUD-ATT-003 | draft below — **kept separate from I2** (reason in the draft) |
| I4 | Bug S2 | P2 | AUD-ATT-005, 007 | draft below |
| I5 | Bug S2 | P2 | AUD-ATT-004 | draft below — refuse (decided); the dispute variant is recorded as the alternative |
| I6 | Bug S2 | P3 | AUD-ATT-006 | draft below |
| I7 | — | — | AUD-ATT-008 | **dropped: already tracked in #7428 (open)** |
| I8 | Bug S2 | P2 | AUD-ATT-009 | draft below — a defect (no documented rationale found) |
| I9 | Task | P2 | matrix M03, M20, M23, M24, M26; AUD-ATT-015 | draft below; tests only, after STOP 1 |
| I10 | Task | P3 | AUD-ATT-010, 011 | draft below — three copies listed with path:line and the #3089 text |
| I11 | Task | P3 | AUD-ATT-013 | draft below (doc-fix) |
| I12 | Task | P3 | AUD-ATT-014 | draft below (trivial) |
| — | — | — | AUD-ATT-012 | **already tracked in part: #8469** — approved comment, drafted at the end of this file for you to post |
| — | — | — | AUD-ATT-016 | **not proposed**; evidence in the audit |

---

## I1 — [Bug] A teacher or host confirming after the seal raises a trust edge from an unlinked (surrogate) student

**Priority:** P1 - Critical  **Severity:** S1  **Environment:** all (code-level; reproduced by a domain test)
**Module/feature:** Attendance / `ActOccurrence` — post-seal self-attestation (#3155), trust-edge eligibility (DEC-057/058)
**Affected issue / relation:** none found. Related: INV-ACT-002 (`docs/domain/invariants.md:594-599`), #4385 (deferred settlement), DEC-057, DEC-058.
**Tenant context:** any studio class with an unlinked client (CRM `LinkedActorId` null) marked Present.

**Steps to reproduce**
1. Open a class; the host is Present. Expect a teacher (`ExpectPart(Teacher, t)`). Record a surrogate student Present (`TrustSubjectRef.From(tenant, clientId)`).
2. The teacher never confirms; the timeout seals (`ResolvePendingPartsAsNotFulfilled` + `SealOnTimeout`) — the class assembles (host + the student).
3. Inside the reflection window the teacher self-attests (`SelfAttestAfterSeal`).

**Expected behavior:** no `TrustEdgeEligibilityRaised` has a non-platform-rooted `From` or `To` (INV-ACT-002: «never emitted … at seal or on any later reconciliation»).
**Actual behavior:** `RaiseEligibilitiesAfterPostSealPresence`, `wasAssembled` branch (`ActOccurrence.cs:620-649`), builds the list of present students without the `IsPlatformRooted` test `ComputeEligibleEdges` applies (`:953`) and emits `TrustEdgeEligibilityRaised(From = surrogate, To = teacher)`. The Web composer reads it as `PlatformActorId.From(from.Opaque)` with no kind check (`TrustEligibilityLedgerComposer.cs:61-62`), so a CRM client id is written into the teacher's ledger entry as if it were a platform actor, and `MarkLedgerEdgesComposed` persists the edge through a converter that relabels any `From` as `PlatformActor` (`AttendanceDbContext.cs:129-134`). The same branch handles the host and student self-attest cases.

**Data check (read-only; you run it on staging and prod, `SELECT` only inside a `READ ONLY` transaction).** Tested here against hand-made tables built from the EF mappings (`AttendanceDbContext.cs`, `TrustLedgerConfiguration.cs`) — it returned only the surrogate rows and none of the platform ones — but **not** against the real schemas. The post-seal path stores the client id as the entry's `signaller_subject_ref` and in `subject_refs`, and as `from_subject` of a composed edge.

```sql
BEGIN READ ONLY;

-- Q1 ledger side (the harm): ledger entries signed by a CRM client id that is a surrogate part somewhere.
SELECT l.actor_id AS credited_actor, e.id AS entry_id, e.occurred_at,
       e.signaller_subject_ref AS surrogate_client_id,
       o.id AS occurrence_id, o.tenant_id, o.slot_id
FROM attendance.occurrence_parts p
JOIN attendance.act_occurrences o ON o.id = p.occurrence_id
JOIN practitioner.trust_ledger_entries e ON e.signaller_subject_ref = substring(p.subject FROM 17)::uuid
JOIN practitioner.trust_ledgers l ON l.id = e.trust_ledger_id
WHERE p.subject LIKE 'TenantSurrogate:%'
ORDER BY e.occurred_at;

-- Q2 attendance side: composed edges that name a surrogate (From or To).
SELECT c.occurrence_id, c.from_subject, c.to_subject, c.edge_kind
FROM attendance.occurrence_composed_ledger_edges c
JOIN attendance.occurrence_parts p
  ON p.occurrence_id = c.occurrence_id
 AND p.subject IN ('TenantSurrogate:' || c.from_subject::text, 'TenantSurrogate:' || c.to_subject::text);

ROLLBACK;
```

Reading the result: any Q1 row is an affected ledger entry (the `credited_actor` got trust from a person with no platform account); Q2 rows without a Q1 row mean the edge was marked composed but the append was refused or failed. Zero rows in both means the defect has not fired yet. `subject` is stored as `Kind:guid` (`AttendanceDbContext.cs:211`), hence `substring(… FROM 17)` (the length of `TenantSurrogate:` is 16).

**Fix direction (proposal):** one `IsPlatformRooted` filter applied to the parts the post-seal branch reads (the same predicate as `ComputeEligibleEdges`, ideally the same method), no composer guard is needed once the aggregate never emits one. Check whether any `ComposedLedgerEdges` or ledger entries already carry a surrogate `From` in staging/prod (read-only query) before closing.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-001; INV-ACT-002; DEC-057, DEC-058
**Broken Invariant:** INV-ACT-002
**Regression Test Needed:** **Yes** — domain: `ATeacherSelfAttestingAfterTheSeal_RaisesNoEdgeFromASurrogateStudent` (on `fix/attendance-repro-tests-8611`, fails today; control `Control_Seal_RaisesNoEdgeFromASurrogateStudent` passes); add the host-confirms-after-seal and student-joins-after-seal variants.
**Design sources reviewed:** `ActOccurrence.cs` (all), `invariants.md` INV-ACT-002, `TrustEligibilityLedgerComposer.cs`, `AttendanceDbContext.cs`; the Attendance class diagram (`flowos diagram generate Attendance`) could not be run in the cloud session.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-001)

---

## I2 — [Bug] A sealed occurrence can be sealed twice by concurrent writers, and the ledger appends every edge twice (no row version on `ActOccurrence`; no dedup in `TrustLedger`)

**Priority:** P1 - Critical (proposed)  **Severity:** S1 (raised from S2 at STOP 1)  **Environment:** all (seal reproduced against Postgres 16; ledger duplication read from code)
**Module/feature:** Attendance / `ActOccurrence` persistence — host «Завершити» vs `OccurrenceTimeoutService`; Practitioner / `TrustLedger.AppendActEntry`
**Affected issue / relation:** none found. The repository documents the gap: `ActOccurrenceRepository.cs:21-25`.
**Tenant context:** any.

**Steps to reproduce:** two contexts load the same Open occurrence; each calls `Seal`; both call `SaveChanges`. In the app: a double submit of «Завершити» or two tabs.
**Expected behavior:** the second save is refused (and surfaces as `act.occurrence_already_sealed` or a retry), as the sequential case is.
**Actual behavior:** both succeed; the second `UPDATE` overwrites the first; two batches of `OccurrenceSealed`, `AttendanceMarked` and `TrustEdgeEligibilityRaised` reach the outbox. **The ledger does not dedup:** `TrustLedger.AppendActEntry` (`TrustLedger.cs:65-119`) validates signaller, subject count, multiplier and the erasure sentinel, then appends a new entry with a fresh id; `AppendActEntryHandler` has no idempotency key (`AppendActEntryCommand.cs:48-77`); the only unique index is one ledger per actor (`TrustLedgerConfiguration.cs:108-110`). Each host-side seal returns its own `RaisedEligibilities` and the Web layer appends them (`AttendanceAdminClient.cs:236`), so every edge is credited twice. Visit consumption is idempotent by unique index (#3099), the ledger is not.

**Fix direction (proposal):** a row version (`xmin`) on the root and the conflict translated in the seal handlers; separately worth a ledger-side idempotency key (occurrence + edge), but that is a Practitioner decision. **Not bundled with I3** — see I3.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-002; DEC-059 (timeout seal); `act.occurrence_already_sealed`; TrustLedger §1 (balance changes only by acts)
**Broken Invariant:** none documented as a numbered invariant — add one with the fix
**Regression Test Needed:** **Yes** — integration, Postgres: `TwoWritersSealingTheSameOpenOccurrence_TheSecondSaveIsRefused` (on the fix branch, fails today; control passes); plus a test that two concurrent host seals append each edge once.
**Design sources reviewed:** `ActOccurrence.cs`, `ActOccurrenceRepository.cs`, `AttendanceDbContext.cs`, the migration snapshot (no `xmin`/`RowVersion`), `OccurrenceTimeoutService.cs`, `TrustLedger.cs`, `AppendActEntryCommand.cs`, `TrustLedgerConfiguration.cs`.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-002)

---

## I3 — [Bug] Opening an occurrence for a slot that is opened at the same moment throws a raw `DbUpdateException`

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (reproduced against Postgres 16)
**Module/feature:** Attendance / `OpenOccurrenceOnScheduleHandler`, `OpenActOccurrenceHandler`, `ClassLifecycleSweeper`
**Affected issue / relation:** #3142 (clock-driven open), #3099-style unique-index precedent; CRM equivalent: AUD-CRM-005 / `crm.client_duplicate`.
**Tenant context:** any, and the studio-less case (`NULLS NOT DISTINCT` key).

**Steps to reproduce:** two openers for one slot both read «no occurrence» and both insert (arranged in the repro with a barrier before `SaveChanges`).
**Expected behavior:** the sweep path returns `AlreadyOpen` (its documented idempotence, `OpenOccurrenceOnScheduleCommand.cs:13-17`); the manual path throws `act.occurrence_already_open`, which `AttendanceAdminClient.cs:199` already maps.
**Actual behavior:** the loser gets `DbUpdateException … 23505 uq_act_occurrences_tenant_slot`; for the host that is an unhandled exception in the circuit.

**Fix direction (proposal):** catch the unique violation on that index in both handlers and re-read; no schema change.

**Why not bundled with I2 (decision 7):** the fixes differ. I2 needs a row version on an *existing* row and a conflict translation in the seal/self-attest handlers; here there is no row yet to version — the conflict is an INSERT hitting a unique index, fixed by catching that violation in two open handlers. A row version does nothing for I3, and the I3 catch does nothing for I2. Same theme, two fixes, so two issues.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-003; `act.occurrence_already_open`; DEC-364 (null-tenant key)
**Broken Invariant:** none documented — one occurrence per (tenant, slot) is not in `invariants.md`; add with the fix
**Regression Test Needed:** **Yes** — integration: `TwoSweepsOpeningTheSameSlotAtOnce_BothComplete_AndOneOccurrenceExists`, `TwoHostsOpeningTheSameSlotAtOnce_TheLoserGetsTheDomainKey_NotAnInfrastructureException` (fail today); plus an Application test asserting the key (matrix M20).
**Design sources reviewed:** `OpenOccurrenceOnScheduleCommand.cs`, `OpenActOccurrenceCommand.cs`, `AttendanceDbContext.cs:142-145`, `AttendanceAdminClient.cs`, `ClassLifecycleSweeper.cs`.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-003)

---

## I4 — [Bug] `ActOccurrence` does not keep one part per subject: `RecordPartNotFulfilled` and `ExpectPart` can lay a second, contradicting part

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (reproduced by domain tests)
**Module/feature:** Attendance / `ActOccurrence` roster (`RecordPartNotFulfilled`, `ExpectPart`)
**Affected issue / relation:** none found. The Web client documents the first half: `AttendanceAdminClient.cs:75-77`.
**Tenant context:** any.

**Steps to reproduce**
- (005) Record a student Present, then `RecordPartNotFulfilled(host, Student, student)` — or call it twice for an absent student.
- (007) `ExpectPart(Student, hostSubject)`, or `ExpectPart(Student, s)` twice.

**Expected behavior:** a second part for a subject is refused (`act.subject_already_holds_role`, as `RecordStudentPresent` does) or the call is idempotent.
**Actual behavior:** the student holds a `Present` and a `NotFulfilled` part (or two `NotFulfilled`; or a Student part for the host); `OwnPartOf` and `HostResolvePresence` act on the first part only (`ActOccurrence.cs:680-682`); the rule is kept by one caller's filter (`AttendanceAdminClient.cs:174-178`) and one UI branch (`RetractPresenceAsync`). `EventDetail.razor:3439` still calls `RecordPartNotFulfilledAsync` for any non-host row.

**Fix direction (proposal):** one private «lay a part» path that runs `EnsureSubjectNotInDifferentRole` and the duplicate check, used by `ExpectPart`, `RecordPartNotFulfilled` and the check-in paths; `RecordPartNotFulfilled` on a resolved part → refuse or resolve in place.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-005, AUD-ATT-007; role-in-act independence (`ActOccurrence.cs:12-13`); `act.subject_already_holds_role`
**Broken Invariant:** none documented — add «one part per subject per occurrence» to `invariants.md` with the fix
**Regression Test Needed:** **Yes** — domain, four tests on the fix branch: `RecordPartNotFulfilled_ForAStudentAlreadyPresent_DoesNotLayASecondPart`, `RecordPartNotFulfilled_Twice_ForTheSameAbsentStudent_IsIdempotent`, `ExpectPart_ForTheHost_AsAStudent_IsRefused`, `ExpectPart_ForTheSameStudentTwice_LaysOnePart`.
**Design sources reviewed:** `ActOccurrence.cs`, `ParticipantPart.cs`, `AttendanceAdminClient.cs`, `EventDetail.razor` (conduct calls).
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-005, AUD-ATT-007)

---

## I5 — [Bug] A participant's `ConfirmOwnPresence` overwrites the host's ruling of absence before the seal

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (reproduced by a domain test)
**Module/feature:** Attendance / `ActOccurrence` — host as arbiter (#3088)
**Affected issue / relation:** none found. Same rule, enforced elsewhere: `TrySelfAttestFromOnlineJoin` (`ActOccurrence.cs:478`), `SelfAttestAfterSeal` (`ActOccurrence.cs:524-525`, owner ruling 2026-07-21).
**Tenant context:** any.

**Steps to reproduce:** an expected student; `HostResolvePresence(student, NotFulfilled, host)`; then `ConfirmOwnPresence(student)`.
**Expected behavior (decided at STOP 1):** the participant's confirmation is **refused** after a host ruling of absence, with `act.non_fulfilment_not_self_correctable` (the key the post-seal path already uses). The host's ruling stands; no new state and no `PresenceDisputed` is involved.
**Actual behavior:** the part becomes `Present` with evidence `Corroborated` (the strongest state, so its trust edges are not dormant), no event is raised, and the host's ruling is gone unless the host rules again.

**Fix direction:** in `ConfirmOwnPresence`, after `OwnPartOf`, refuse when `Fulfilment == NotFulfilled && NonFulfilmentSource == Host` — the same predicate as `TrySelfAttestFromOnlineJoin`. Scope note: `DeclineOwnPresence` after a host ruling of *presence* is the mirror case and is not part of this decision; say if it should follow.

**Alternative, for your decision (not taken):** keep the participant's last word but raise `PresenceDisputed` and keep the host's value, as `HostResolvePresence` does when the host contradicts the participant (`ActOccurrence.cs:674-675`). It would add a dispute state in the opposite direction.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-004; #3088; `ParticipantPart.cs:204-211`
**Broken Invariant:** none documented — the host-as-arbiter rule lives in comments only; write it into `invariants.md` with the fix
**Regression Test Needed:** **Yes** — domain: `ConfirmOwnPresence_AfterTheHostRuledAbsent_DoesNotOverwriteTheHostsWord` (fails today; control `Control_OnlineJoin_DoesNotOverrideTheHostsRulingOfAbsence` passes). With the decision taken, tighten it to assert the exact key.
**Design sources reviewed:** `ActOccurrence.cs:182-231,454-497,659-676`, `ParticipantPart.cs`, `ActOccurrenceOnlineJoinTests.cs`.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-004)

---

## I6 — [Bug] The account-merge step misses an occurrence where the retired account is only the conductor or only a recorder

**Priority:** P3 - Medium  **Severity:** S2  **Environment:** all (reproduced against Postgres 16 and by a domain test)
**Module/feature:** Attendance / `ReassignAttendanceParticipantSubjectsOnMergeHandler` (DEC-137 §4/§6, #6092)
**Affected issue / relation:** #6092 (the step), DEC-147 (conductor).
**Tenant context:** any.

**Steps to reproduce**
1. A clock-opened class names teacher T as conductor and lays no teacher part. Merge T's account into S. → the handler never gets the occurrence (`ActOccurrenceRepository.cs:271-275` selects on `Parts.Subject`); S gets `act.not_conductor`.
2. A second host H2 (no part) records a student Present; merge H2 into S. → `ReassignParticipantSubject` returns at `ActOccurrence.cs:720-726` before the `RecordedBy` loop; the retired id stays on the part.

**Expected behavior:** `Conductor` and every `RecordedBy` equal to the retired account move to the survivor (the aggregate test `AnAccountMerge_KeepsTheConductor_EvenWithoutAPart` already states it).
**Actual behavior:** neither moves.

**Fix direction (proposal):** the query also matches `Conductor` and `RecordedBy`; the early return moves below the `RecordedBy` loop.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-006; DEC-137; DEC-147
**Broken Invariant:** none documented
**Regression Test Needed:** **Yes** — `Merge_RepointsTheRetiredAccountWhoIsOnlyTheConductor` (Postgres) and `Merge_MovesRecordedBy_EvenWhenTheRetiredAccountHoldsNoPartHere` (domain), both fail today.
**Design sources reviewed:** `ActOccurrence.cs:716-747`, `ActOccurrenceRepository.cs`, `ReassignAttendanceParticipantSubjectsOnMergeCommand.cs`, `ClassLifecycleSweeper.cs`.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-006)

---

## I7 — dropped: already tracked in #7428

Re-search at STOP 1 (full dump of 8,595 issues and PRs, local grep on title and body): `DEC-255` 15 hits, `D21-K9` 2 hits, `Teacher part` 5 hits, `ExpectPart teacher` 0 hits. **Found:** #7428 «[Task] Attendance: move the Teacher part to the actual leader after the occurrence is open (host only)» — open — and its Scheduling sibling #7427 (open). AUD-ATT-008 is exactly that issue; no new one. Matrix row M32 now cites #7428.

---

## I8 — [Bug] A committed seal can lose its ledger edges: edges are marked composed before the ledger append, and refusals are swallowed

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (read from code; not reproduced — needs the Web composition)
**Module/feature:** Attendance / seal and self-attest handlers; Web / `TrustEligibilityLedgerComposer`
**Affected issue / relation:** #4385, #4378. **Rationale search (decision 4):** none found. `grep` for `never retried|sanction-withheld|MarkLedgerEdgesComposed|at-most-once` over `docs/` returns no text about ledger edges; the code comments justify marking in the same `SaveChanges` only «to stop a later sealed-roster reopen from re-offering the same edges» (`SealActOccurrenceCommand.cs:61-63`, `ActOccurrence.cs:1026-1030`) and the swallowed refusals only because the seal «is the source of truth» (`TrustEligibilityLedgerComposer.cs:98-102`). The explicit best-effort-once statement exists for visit consumption alone (`ISealedVisitConsumptionPort.cs:54-66`). Treated as a defect.
**Tenant context:** any.

**Steps to reproduce:** seal a class as host; make the ledger append throw after the seal committed (any infrastructure exception, or a process stop between the two steps).
**Expected behavior:** the edges are still offered later (`PendingLedgerEdges`), as the timeout path's are.
**Actual behavior:** `MarkLedgerEdgesComposed` was persisted with the seal (`SealActOccurrenceCommand.cs:64-66`; same in the three self-attest handlers), `PendingLedgerEdges` excludes composed edges (`ActOccurrence.cs:987-995`), so the edges are never offered again; domain refusals of the append are swallowed (`TrustEligibilityLedgerComposer.cs:94-102`).

**Fix direction (proposal):** mark an edge composed only after its append succeeded (a second `SaveChanges` from the composing layer), keeping the re-offer protection; mind I2 (a ledger idempotency key would make a retry safe).

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-009; INV-ACT-008; #4385
**Broken Invariant:** INV-ACT-008 states «each edge is composed at most once» and not «at least once»; add the missing half with the fix
**Regression Test Needed:** **Yes** — a Web-level test with a failing ledger port (the failure window), written with the fix.
**Design sources reviewed:** `SealActOccurrenceCommand.cs`, `PostSealSelfAttestCommands.cs`, `TrustEligibilityLedgerComposer.cs`, `ISealedVisitConsumptionPort.cs`, `docs/` greps above.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-009)

---

## I9 — [Task] Attendance: close the `enforced-untested` invariant gaps — **done on `task/attendance-test-gaps-8611`, remainder here**

**Parent relation:** #8594  **Priority:** P2 - High
**Task objective:** Tests for guards the code enforces and no test names.
**Done (branch `task/attendance-test-gaps-8611`, nine tests, each guard verified by temporary removal):** M24 `act.cannot_resolve_to_pending`; M23 `ConfirmOwnPresence`/`DeclineOwnPresence` on a sealed and an abandoned occurrence; M26 `JoinBySelfAttest` before the seal and outside the window, plus the 48 h boundary. This branch is the PR for those rows.
**Definition of done for what remains**
- [ ] M20 the key `act.occurrence_already_open` asserted at the handler — written with the I3 fix (it changes that handler).
- [x] M03 `uq_attendance_records_tenant_booking` — accepted untested (#10592, 2026-12-15): the frozen `AttendanceRecord` is written by nothing (`AttendanceRecord.Create`'s only caller went in #5767), so no path can break its index, and a domain test is not possible; it is still READ (`AttendanceRecordEmptinessProbe`, `PersonalDataProjectionBackfillJob`), so dropping the table is a production migration with readers to retire first, the owner's call, and belongs to DEC-145's follow-up, not here.
- [ ] `ReassignParticipantSubject` on an Abandoned occurrence → `act.occurrence_abandoned` — with the I6 fix.
- [ ] Tidy-ups from AUD-ATT-015: drop `ConductedAttendedCountFilterTests` (a copy of the predicate), move or rename `AttendanceTenantIsolationIntegrationTests`, one shared `AlwaysAssembled` for the Domain tests.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-015; matrix rows M03, M20, M23, M24, M26
**Design sources reviewed:** the Attendance test projects (all 298 unit test names), `ActOccurrence.cs`.
**Command/Query Scope:** HostResolvePresence, ConfirmOwnPresence, DeclineOwnPresence, JoinBySelfAttest (tests only)

---

## I10 — [Task] Attendance: one definition of the reflection rule and of the no-show window

**Parent relation:** #8594  **Priority:** P3 - Medium
**Task objective:** The reflection rule exists in three copies that disagree. No decision is asked of me here; the owner's text (#3089) and the copies are listed so the fix can follow it.

*The #3089 text (issue body, quoted):* «an edge (S -> T) is signallable once BOTH endpoints are Present, nature-matched, never student-to-student (DEC-042), within the window, not already issued». Its definition of done: «Edge eligibility is computed from both endpoints being Present, not from OccurrenceStatus == Sealed» and «TrustEdgeEligibilityRaised moves from Seal() to the moment the second endpoint reaches Present». Its design note adds that `IsPlatformRooted` suppression «must be handled here rather than rediscovered» (see I1).

*The three copies:*
1. **Aggregate window and inbox** — `ActOccurrence.cs:1094-1095` `IsReflectionWindowOpen` (not `Abandoned`, `now <= ExpectedEndAt + 48 h`; no `Sealed`), used by `PendingReflectionEdgesFor` (`:869-892`, no `Sealed`), `IsSelfAttestableBy` (`:911-918`) and, with `Sealed` added, `IsWalkInCorroborableBy` (`:927-934`).
2. **Signal issuance** — `ActOccurrence.cs:829-830` requires `Status == Sealed` and throws `act.presence_key_not_assembled`, a key that names the DEC-043 presence-key rule, which is not checked there (no `TryAssemble`); `:832-833` then applies the same window as copy 1.
3. **Repository pre-filter** — `ActOccurrenceRepository.cs:85-92` (`FindSealedWithinReflectionWindowAsync`) and `:100-111` (`...ForSubjectAsync`): `Status == Sealed` and `SealedAt >= now − 48 h`, anchored on the seal, not on `ExpectedEndAt`.

*Where they disagree with #3089's text:* copy 2 still needs `Sealed` (the DoD says it must not), and copy 3 drops an unsealed class from the inbox and shortens an early-sealed class's window by up to the class length. The no-show window (AUD-ATT-011) is a fourth place of the same kind: `RecordPartNotFulfilledCommand.cs:26-27` only; `HostResolvePresence` (`ActOccurrence.cs:659-676`) has no window.
**Definition of done for this task**
- [ ] The aggregate holds the reflection rule once; copy 2 and copy 3 follow it; `act.presence_key_not_assembled` is renamed to what it checks (or the check added).
- [ ] The no-show window moves into the aggregate or is recorded as an Application rule in `invariants.md`.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-010, AUD-ATT-011; #3089; DEC-043; DEC-027
**Design sources reviewed:** `ActOccurrence.cs:827-934,1094-1095`, `ActOccurrenceRepository.cs:85-115`, `RecordPartNotFulfilledCommand.cs`, `TrustEligibilityDecouplingTests.cs`, issue #3089.
**Command/Query Scope:** IssueTrustSignal, PendingReflectionEdgesFor, RecordPartNotFulfilled

---

## I11 — [Task] Docs: Attendance drift (legacy `AttendanceRecord`, undocumented keys, stale comments)

**Parent relation:** #8594  **Priority:** P3 - Low
**Task objective:** doc-fix for AUD-ATT-013.
**Definition of done for this task**
- [ ] `aggregates.md:296-308`, `events.md:512-519`, `context-map.md:62-67`, `commands-and-queries.md:235-236,1131-1132`: mark `AttendanceRecord` as frozen legacy (DEC-145) and remove the events and keys that do not exist (`AttendanceRemoved`, `NoShowRecorded`, `AttendanceCorrected`, `attendance.record_not_found`, `attendance.invalid_transition`, `attendance.invalid_status`, `attendance.booking_not_confirmed`, `act.witness_cannot_be_self`, `act.part_not_fulfilled`); INV-ATT-001's `attendance.already_marked` restated as the idempotency it is.
- [ ] `invariants.md`: the 28 thrown keys it lacks (list in the audit) get a home; INV-ACT-004 names all 9 guarded writes; «proposed» removed from INV-ACT-004/005 if DEC-147 is ratified.
- [ ] Code comments: `ActOccurrence.cs:14-16`, `:684-686`, `ISealedVisitConsumptionPort.cs:61-62`.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-013; DEC-145; DEC-147
**Design sources reviewed:** the docs and comments named above.
**Command/Query Scope:** docs only (plus three comments)

---

## I12 — [Task] Attendance: write out the values of the enums persisted by ordinal

**Parent relation:** #8594  **Priority:** P3 - Low
**Task objective:** `PartFulfilment`, `CommitKind`, `ActRole`, `TrustSentiment` are stored as integers (`AttendanceDbContextModelSnapshot.cs:299,303,331,364,395,403`) without explicit values; `AGENTS.md` requires them. Add the numbers that today's ordinals already give (`Pending = 0, Present = 1, NotFulfilled = 2`, …); no migration, no data change.
**Definition of done for this task**
- [ ] The four enums carry explicit values equal to their current ordinals.
- [ ] A test pins them (`(int)` of each member), so a reorder fails the build.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-014; `AGENTS.md` → Code Conventions
**Design sources reviewed:** the four enum files, the snapshot.
**Command/Query Scope:** none (value objects)

---

## AUD-ATT-012 — comment on #8469 (approved at STOP 1; drafted here, **you post it**)

Open **#8469** («Platform + Scheduling: decide whether SlotChanged is needed …») already asks, in its definition of done, «who should call `Abandon` when a class is cancelled after its occurrence opened, or why nobody needs to». No new issue. Comment text:

> Audit of the Attendance module (#8611, `docs/audit/attendance-audit.md`, AUD-ATT-012) confirms the premise and widens it. By grep over `src` and `pro`, `ActOccurrence.Abandon` **and** `ActOccurrence.AdvanceToClosing` have no production caller (only tests): `OccurrenceStatus.Closing` and `Abandoned` are never written, `OccurrenceClosing` is never consumed, and `OccurrenceAbandonedActionItemHandler` (`Program.cs:690`) listens for an event that cannot be raised. So the question here is wider than `Abandon`: wire both (who calls them, on what trigger — a cancelled class with an open occurrence is today timeout-sealed 25 h after its end and its participants get the «class closed» prompt), or delete the two states with their handler, tests and migration comments (the enum values must stay, the numbering is persisted).
