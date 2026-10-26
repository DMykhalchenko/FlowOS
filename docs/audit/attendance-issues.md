# Attendance audit — final issue bodies (not created)

Source: `docs/audit/attendance-audit.md` (HEAD `eb74c5d`), issue #8611 under #8594. Issues are created locally by the owner (GraphQL is blocked in the cloud session; this session opened none). Field names follow `.github/ISSUE_TEMPLATE/{bug,task}.yml`. **Priorities and severities are proposals — Danylo decides.**

Defaults used where the audit cannot know: **Milestone** `M5 - Practitioner Platform` (the milestone of #8611); **Project** `FlowOS Roadmap`; **Parent relation** for Tasks `#8594` (a Bug needs none, `bug.yml`). Reproduction tests live on `fix/attendance-repro-tests-8611` (`ActOccurrenceAuditReproTests` in the Domain unit project and in the Postgres integration project, `Trait("Repro", "AUD-ATT-…")`); they are expected to fail until the matching fix lands and move into the fix PRs. The test-gap tests (I9) are written on `task/attendance-test-gaps-8611` only after the decisions at STOP 1.

| Draft | Type | Pri | Covers | Status |
|---|---|---|---|---|
| I1 | Bug S1 | P1 | AUD-ATT-001 | draft below |
| I2 | Bug S2 | P2 | AUD-ATT-002 | draft below |
| I3 | Bug S2 | P2 | AUD-ATT-003 | draft below (may be bundled with I2 — owner choice) |
| I4 | Bug S2 | P2 | AUD-ATT-005, 007 | draft below |
| I5 | Bug S2 | P2 | AUD-ATT-004 | draft below — **needs the owner's reading first** |
| I6 | Bug S2 | P3 | AUD-ATT-006 | draft below |
| I7 | Task | P2 | AUD-ATT-008 | draft below — check the tracker first |
| I8 | Task | P3 | AUD-ATT-009 | draft below — decision, not a fix |
| I9 | Task | P2 | matrix M03, M20, M23, M24, M26; AUD-ATT-015 | draft below; tests only, after STOP 1 |
| I10 | Task | P3 | AUD-ATT-010, 011 | draft below — **needs the owner's reading of #3089** |
| I11 | Task | P3 | AUD-ATT-013 | draft below (doc-fix) |
| I12 | Task | P3 | AUD-ATT-014 | draft below (trivial) |
| — | — | — | AUD-ATT-012 | **already tracked in part: #8469** — comment, no new issue (below) |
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

**Fix direction (proposal):** one `IsPlatformRooted` filter applied to the parts the post-seal branch reads (the same predicate as `ComputeEligibleEdges`, ideally the same method), no composer guard is needed once the aggregate never emits one. Check whether any `ComposedLedgerEdges` or ledger entries already carry a surrogate `From` in staging/prod (read-only query) before closing.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-001; INV-ACT-002; DEC-057, DEC-058
**Broken Invariant:** INV-ACT-002
**Regression Test Needed:** **Yes** — domain: `ATeacherSelfAttestingAfterTheSeal_RaisesNoEdgeFromASurrogateStudent` (on `fix/attendance-repro-tests-8611`, fails today; control `Control_Seal_RaisesNoEdgeFromASurrogateStudent` passes); add the host-confirms-after-seal and student-joins-after-seal variants.
**Design sources reviewed:** `ActOccurrence.cs` (all), `invariants.md` INV-ACT-002, `TrustEligibilityLedgerComposer.cs`, `AttendanceDbContext.cs`; the Attendance class diagram (`flowos diagram generate Attendance`) could not be run in the cloud session.
**Attachments:** `docs/audit/attendance-audit.md` (AUD-ATT-001)

---

## I2 — [Bug] A sealed occurrence can be sealed twice by concurrent writers (no row version on `ActOccurrence`)

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (reproduced against Postgres 16)
**Module/feature:** Attendance / `ActOccurrence` persistence — host «Завершити» vs `OccurrenceTimeoutService`
**Affected issue / relation:** none found. The repository documents the gap: `ActOccurrenceRepository.cs:21-25`.
**Tenant context:** any.

**Steps to reproduce:** two contexts load the same Open occurrence; each calls `Seal`; both call `SaveChanges`.
**Expected behavior:** the second save is refused (and surfaces as `act.occurrence_already_sealed` or a retry), as the sequential case is (`act.occurrence_already_sealed`).
**Actual behavior:** both succeed; the second `UPDATE` overwrites the first. Two batches of `OccurrenceSealed`, `AttendanceMarked` and `TrustEdgeEligibilityRaised` reach the outbox. Visit consumption is idempotent by unique index (#3099); whether the ledger append is not checked (S1 if it duplicates).

**Fix direction (proposal):** a row version (`xmin`) on the root; translate the conflict in the seal handlers; decide the same for the other multi-writer paths (self-attest vs host rule). Bundle with I3 if one concurrency PR is preferred.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-002; DEC-059 (timeout seal); INV-ACT precondition «a sealed act is final» (`act.occurrence_already_sealed`)
**Broken Invariant:** none documented as a numbered invariant — add one with the fix
**Regression Test Needed:** **Yes** — integration, Postgres: `TwoWritersSealingTheSameOpenOccurrence_TheSecondSaveIsRefused` (on the fix branch, fails today; control passes).
**Design sources reviewed:** `ActOccurrence.cs`, `ActOccurrenceRepository.cs`, `AttendanceDbContext.cs`, the migration snapshot (no `xmin`/`RowVersion`), `OccurrenceTimeoutService.cs`.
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
**Expected behavior (owner decision needed):** the host's ruling is not silently replaced — refuse with `act.non_fulfilment_not_self_correctable` as after the seal, or keep it and raise `PresenceDisputed`.
**Actual behavior:** the part becomes `Present` with evidence `Corroborated` (the strongest state, so its trust edges are not dormant), no event is raised, and the host's ruling is gone unless the host rules again.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-004; #3088; `ParticipantPart.cs:204-211`
**Broken Invariant:** none documented — the host-as-arbiter rule lives in comments only; write it down with the fix
**Regression Test Needed:** **Yes** — domain: `ConfirmOwnPresence_AfterTheHostRuledAbsent_DoesNotOverwriteTheHostsWord` (fails today; control `Control_OnlineJoin_DoesNotOverrideTheHostsRulingOfAbsence` passes). Adjust it if the owner chooses the dispute variant.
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

## I7 — [Task] Attendance: the host-only command that moves the Teacher part after the occurrence is open (DEC-255 D21-K9) does not exist

**Parent relation:** #8594  **Priority:** P2 - High
**Task objective:** DEC-255 D21-K9 (ratified 2026-10-13) says that once the occurrence is open (the conductor fixed at the start, DEC-147) a separate command moves the Teacher part in Attendance, only the host. `ActOccurrence` has no such method and nothing changes `Conductor` except the account merge. With a named conductor who does not come, the host is refused every conduct write (INV-ACT-004) and the class falls to the timeout seal. **First check the tracker** — the audit's duplicate scan did not search for this term, and the redesign epics #7286/#7402 may carry it.
**Definition of done for this task**
- [ ] The tracker is searched; if it is tracked, this draft is dropped and the audit row M32 links to it.
- [ ] Otherwise: the owner confirms the command's shape (new conductor + Teacher part moved, who may call it, what happens to a Present teacher), and the aggregate method, handler and tests exist; or DEC-255 K9 is amended.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-008; DEC-255 D21-K9; DEC-147; INV-ACT-004
**Design sources reviewed:** `ActOccurrence.cs` (all 35 public methods), `decision-log.md` DEC-147/DEC-255.
**Command/Query Scope:** ActOccurrence (new host-only replace-teacher command)

---

## I8 — [Task] Attendance: decide whether a lost ledger append after a committed seal is acceptable

**Parent relation:** #8594  **Priority:** P3 - Medium
**Task objective:** The seal and self-attest handlers commit the seal and mark the edges composed in one transaction (`SealActOccurrenceCommand.cs:64-66`), then the Web layer appends to the ledger (`TrustEligibilityLedgerComposer.cs`), swallowing domain refusals. `PendingLedgerEdges` never offers a composed edge again, so a failure between the commit and the append loses the edge. Visit consumption has the same shape and declares it «best-effort-once» (`ISealedVisitConsumptionPort.cs:54-66`). Not reproduced; an owner decision, not a defect claim.
**Definition of done for this task**
- [ ] The owner rules: accepted (record it next to INV-ACT-008) or fix (mark composed after the append / retry from `PendingLedgerEdges`).
- [ ] If fix: the change and a test of the failure window exist.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-009; INV-ACT-008; #4385, #4378
**Design sources reviewed:** `SealActOccurrenceCommand.cs`, `PostSealSelfAttestCommands.cs`, `TrustEligibilityLedgerComposer.cs`, `ISealedVisitConsumptionPort.cs`.
**Command/Query Scope:** SealActOccurrence, SelfAttestAfterSeal, JoinBySelfAttest, CorroborateWalkInAfterSeal, SettleTrustLedgerEdges

---

## I9 — [Task] Attendance: close the `enforced-untested` invariant gaps

**Parent relation:** #8594  **Priority:** P2 - High
**Task objective:** Tests for guards the code enforces and no test names (matrix `enforced-untested` rows). Domain-level, synchronous, no fakes, exact error keys; each guard test verified by removing the guard locally.
**Definition of done for this task**
- [ ] M24 `HostResolvePresence(…, Pending, …)` → `act.cannot_resolve_to_pending`.
- [ ] M23 `ConfirmOwnPresence` / `DeclineOwnPresence` on a Sealed → `act.occurrence_already_sealed` and on an Abandoned → `act.occurrence_abandoned` occurrence.
- [ ] M26 `JoinBySelfAttest` on an unsealed act → `act.occurrence_not_sealed` and outside the window → `act.reflection_window_closed`.
- [ ] `ReassignParticipantSubject` on an Abandoned occurrence → `act.occurrence_abandoned` (not covered by the Sealed/Closing tests).
- [ ] M20 the key `act.occurrence_already_open` asserted (Application) — with I3 if it lands first.
- [ ] M03 the `uq_attendance_records_tenant_booking` index asserted, or the legacy aggregate and its index retired with the DEC-145 follow-up (owner's choice).
- [ ] Tidy-ups from AUD-ATT-015: replace `ConductedAttendedCountFilterTests` (a copy of the predicate) with nothing or a real assertion; move or rename `AttendanceTenantIsolationIntegrationTests`; one shared `AlwaysAssembled` for the Domain tests.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-015; matrix rows M03, M20, M23, M24, M26
**Design sources reviewed:** the Attendance test projects (all 298 unit test names), `ActOccurrence.cs`.
**Command/Query Scope:** HostResolvePresence, ConfirmOwnPresence, DeclineOwnPresence, JoinBySelfAttest, ReassignParticipantSubject (tests only)

---

## I10 — [Task] Attendance: one definition of the reflection rule and of the no-show window

**Parent relation:** #8594  **Priority:** P3 - Medium
**Task objective:** The reflection rule exists in three shapes (`IsReflectionWindowOpen` and `PendingReflectionEdgesFor` do not need `Sealed`; `IssueTrustSignal` does, throwing `act.presence_key_not_assembled`, a key that names a rule it does not check; the repository filters on `Sealed` and `SealedAt` instead of `ExpectedEndAt`). The no-show window is checked in the Application handler only, while `HostResolvePresence` can rule a Pending part absent without it. **Needs the owner's reading of #3089** («trust does not wait for the settled class») before any code.
**Definition of done for this task**
- [ ] The owner states what a reflection needs (sealed? assembled key? window anchor).
- [ ] The aggregate holds the answer once; the repository filter and the error key follow it; `act.presence_key_not_assembled` is renamed or the check added.
- [ ] The no-show window moves into the aggregate or is documented as an Application rule.
**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-ATT-010, AUD-ATT-011; #3089; DEC-043; DEC-027
**Design sources reviewed:** `ActOccurrence.cs:827-892,1094-1095`, `ActOccurrenceRepository.cs:85-115`, `RecordPartNotFulfilledCommand.cs`, `TrustEligibilityDecouplingTests.cs`.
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

## AUD-ATT-012 — already tracked in part: #8469

Open **#8469** («Platform + Scheduling: decide whether SlotChanged is needed … ») already asks, in its definition of done, «who should call `Abandon` when a class is cancelled after its occurrence opened, or why nobody needs to». No new issue. Suggested comment on #8469 (not posted): the audit confirms by grep over `src` and `pro` that `ActOccurrence.Abandon` **and** `AdvanceToClosing` have no production caller, so `OccurrenceStatus.Closing`/`Abandoned` are never written, `OccurrenceClosing` is never consumed, and `OccurrenceAbandonedActionItemHandler` (`Program.cs:690`) listens for an event that cannot be raised; the question is therefore wider than `Abandon` — wire both, or delete the closing/abandon states with their tests, handler and enum values (the values stay in the enum, the numbering is persisted). Evidence: `docs/audit/attendance-audit.md` AUD-ATT-012.
