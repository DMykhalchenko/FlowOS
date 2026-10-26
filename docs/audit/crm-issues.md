# CRM audit — final issue bodies (not created)

Source: `docs/audit/crm-audit.md` (HEAD `960ad13`), decisions of the owner 2026-10-26. Issues are created locally by the owner (GraphQL is blocked in the agent environment). Field names follow `.github/ISSUE_TEMPLATE/{bug,task}.yml`.

Defaults used where the audit cannot know: **Milestone** `M5 - Practitioner Platform` (same as FlowOS#7465, the open CRM issues, and the only open CRM-adjacent milestone with Practitioner scope — change if you prefer `M4 - SaaS Hardening`); **Project** `FlowOS Roadmap`; **Parent relation** for Tasks: no open CRM Feature/Epic exists (all CRM Features #275, #1481, #1620, #2168, #4546, #6123, #6228 are closed), so each Task names a *suggested* parent for you to confirm — `#7402` (the open D25 "host sees" parent that carries FlowOS#7465). Bugs need no parent (`bug.yml`).

Repro tests for I1, I2, I4 live on `fix/crm-repro-tests` and are expected to fail until the fix lands; I5 tests live on `task/crm-test-gaps`.

| Draft | Type | Pri | Covers | Status |
|---|---|---|---|---|
| I1 | Bug S1 | P1 | AUD-CRM-001 | draft below |
| I2 | — | P1 | AUD-CRM-002 | **already tracked: FlowOS#7465** (see below) — no new issue |
| I3 | Bug S2 | P2 | AUD-CRM-003, 004 | draft below |
| I4 | Bug S2 | P2 | AUD-CRM-005 | draft below |
| I5 | Task | P2 | M05, M07, M09, M18, AUD-CRM-011 | draft below (invite-eligibility tests moved to I3) |
| I6 | Task | P3 | AUD-CRM-007..010 | draft below; Lead marked *planned* in this branch |
| I7a | Task | P2 | AUD-CRM-013 | draft below |
| I7b | Task | P3 | AUD-CRM-006 | draft below |
| — | — | — | AUD-CRM-012 | **not approved**; evidence in `docs/audit/crm-web-layer-references.md` |

---

## I1 — [Bug] `Client.Erase` fails for the second erased client in a tenant

**Priority:** P1 - Critical  **Severity:** S1  **Environment:** all (code-level; to be confirmed by the repro test on `fix/crm-repro-tests`)
**Module/feature:** CRM / GDPR erasure (`POST /admin/gdpr/erase/{clientId}`)
**Affected issue / relation:** none found. Related: FlowOS#7465 (erasure of `PrivateNote`), `docs/architecture/data-retention.md` (names `Client.Erase()` as the anonymise-in-place precedent).
**Tenant context:** any tenant with two or more clients erased.

**Steps to reproduce**
1. In one tenant create two clients with different emails (`Client.Create`, gdpr consent given) and save both.
2. Erase the first (`EraseClientDataHandler`) — succeeds.
3. Erase the second.

**Expected behavior:** both clients are anonymised; `erasure-status` answers `isErased: true` for both.
**Actual behavior (hypothesis, to be confirmed by the repro test):** `Client.Erase` writes the same literal `erased@flowos.invalid` to every client (`src/Modules/CRM/.../Aggregates/Client.cs:388`) while `uq_clients_tenant_email` is an unconditional unique index on `(tenant_id, email)` (`CrmDbContext.cs:71-74`; snapshot `:278-280`; `20260602192611_InitialSchema.cs:42-47`). The second `SaveChanges` should raise a unique violation (23505) and the erase request fails, so erasure is possible once per tenant only.

**Fix direction (owner decision):** per-client placeholder that includes the `ClientId` (e.g. `erased+<ClientId:N>@flowos.invalid`); **no schema change**. Update `ClientTests::Erase_AnonymisesPii_AndRaisesEvent` (currently pins the literal, `ClientTests.cs:313`); no other code references the literal.

**Target milestone:** M5 - Practitioner Platform  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-001; INV-CRM-002 (identity key unique per tenant); `docs/architecture/data-retention.md` (anonymise-in-place precedent); no DEC names this defect
**Broken Invariant:** INV-CRM-002 (the erasure sentinel collides with the uniqueness rule)
**Regression Test Needed:** **Yes** — integration test, real Postgres, two clients one tenant (`fix/crm-repro-tests`, `ClientEraseUniquenessReproTests`); plus a domain unit test that two erased clients in one tenant have different `Email` values.
**Design sources reviewed:** CRM class diagram generated with `flowos diagram generate CRM` (not runnable in the audit environment — read `Client.cs`, `CrmDbContext.cs`, snapshot and `InitialSchema` directly); `docs/architecture/data-retention.md`; `docs/domain/invariants.md` INV-CRM-002.
**Attachments:** `docs/audit/crm-audit.md` (AUD-CRM-001)

---

## I2 — already tracked: FlowOS#7465

REST scan of all 8 568 issues/PRs in `DMykhalchenko/FlowOS` (`GET repos/.../issues?state=all`, title+body matched for `PrivateNote|private note|private_note`; `search/issues` is blocked in this environment) found **FlowOS#7465** — *[Task] CRM + Privacy: PrivateNote in the export of personal data on request* (open, M5, `priority:P2`, `domain:crm`). Its body carries the **D27 delta (2026-10-13), DEC-276**: *«`Client.Erase` does not clear `PrivateNote` — clear it on erase as well as include it in the export»*, and its DoD has *«Erasure removes the note; tests»*. No other issue mentions erasure of the note.

Action: **no new issue.** Suggested comment on #7465: (1) AUD-CRM-002 confirms the gap at `Client.cs:381-393` and that `CrmClientDetail.razor:216-222` still renders the note for an erased client while `erasure-status` answers `isErased:true`; (2) the repro test is `fix/crm-repro-tests` → `ClientErasePrivateNoteReproTests` and should be the regression test for the DoD line; (3) the owner asked for **P1** — #7465 is currently P2, raise it or split the erasure line out.

---

## I3 — [Bug] A blocked client's pending invitation can still be accepted; invite eligibility lives outside the aggregate

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (code-level)
**Module/feature:** CRM / client → student invitation (DEC-032 link, #2168)
**Affected issue / relation:** #2168 (invitation flow, closed).
**Steps to reproduce:** invite an active client (`InviteClientAsStudentHandler`); block the client (`BlockClientHandler`); accept the token (`AcceptClientInvitationHandler`).
**Expected behavior (owner decision):** accepting an invitation for a blocked client is **refused**.
**Actual behavior:** accepted and linked. The blocked check exists only at issue time (`InviteClientAsStudentCommand.cs:35-36`); `AcceptClientInvitationCommand.cs:46-47` calls `invitation.Accept` + `client.Link`, and `Client.Link` (`Client.cs:356-367`) has no status check. The erased/blocked/already-linked eligibility rules are Application code, not domain (`InviteClientAsStudentCommand.cs:33-38`), against AGENTS.md *Development Rules*.

**Fix direction (owner decision):**
- Enforce **in the `Client` aggregate at link time**, not in the Application handler: `Client.Link` throws `InvalidOperationException("crm.client_blocked")` when the client is blocked. Proposed scope: only when it would create a *new* link (`LinkedActorId is null`); idempotent re-link to the same actor stays allowed so the phone-backfill path (`BackfillClientPhoneHandler`) is not broken for a blocked, already-linked client.
- Move the erased / blocked / already-linked invitation guards into one `Client` method used by `InviteClientAsStudentHandler` (a method, not a new abstraction).
- **Do not** add revoke-on-block.
- Known callers affected by the new `Link` guard: `ResolveOrCreateLinkedClientHandler` step 2 (`byEmail.Link`) will now refuse booking-time binding of a blocked pre-existing record, `AcceptClientInvitationHandler`, `BackfillClientPhoneHandler` (already inside try/catch for `InvalidOperationException` in `CrmAdminClient.cs:211`). State the intended Web behaviour for the booking case in the PR.

**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-003, AUD-CRM-004; DEC-032 (link by actor's own action, anti-capture); matrix rows M19, M20
**Broken Invariant:** none documented (undocumented guard; add `INV-CRM-004` in the same change)
**Regression Test Needed:** **Yes** — domain: `Link_BlockedUnlinkedClient_Throws_client_blocked`, `Link_BlockedClientSameActor_IsIdempotent`, plus the moved invite-eligibility guards (`crm.client_erased`, `crm.client_blocked`, `crm.client_already_linked`) as domain tests (these replace the Application-level tests dropped from I5); application: accept-after-block refused.
**Design sources reviewed:** `Client.cs`, `ClientInvitation.cs`, the two handlers, `docs/domain/decision-log.md` DEC-032.
**Attachments:** `docs/audit/crm-audit.md`

---

## I4 — [Bug] Duplicate client email surfaces as a raw `DbUpdateException`; `crm.client_duplicate` is never thrown

**Priority:** P2 - High  **Severity:** S2  **Environment:** all (to be confirmed by the repro test)
**Module/feature:** CRM / create & update client (`POST /clients`, `PUT /clients/{id}`, host UI)
**Affected issue / relation:** `docs/domain/invariants.md` INV-CRM-002 and `docs/domain/first-vertical-slice.md:131,487` document the key.
**Steps to reproduce:** create client A with `a@x.com`; create client B with `a@x.com` (or `UpdateProfile` B to A's email) in the same tenant.
**Expected behavior:** `InvalidOperationException("crm.client_duplicate")`, mapped to a user-facing error.
**Actual behavior:** neither handler pre-checks or catches; the unique index `uq_clients_tenant_email` throws `DbUpdateException` (caught only in the phone backfill, `CrmAdminClient.cs:211`). The documented key exists nowhere in code.

**Fix direction (owner decision):** in **Infrastructure**, translate the *specific* unique-constraint violation (`PostgresException` 23505 with constraint name `uq_clients_tenant_email`) into `InvalidOperationException("crm.client_duplicate")` in `ClientRepository.SaveChangesAsync`. Other violations (e.g. `uq_clients_tenant_linked_actor`) are not translated by this change.

**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-005; INV-CRM-002
**Broken Invariant:** INV-CRM-002 (error contract)
**Regression Test Needed:** **Yes** — integration (container): duplicate create and duplicate update both throw `crm.client_duplicate`; a different constraint is not translated (`fix/crm-repro-tests`, `ClientDuplicateEmailReproTests`).
**Design sources reviewed:** `ClientRepository.cs`, `CrmDbContext.cs`, `CreateClientCommand.cs`, `UpdateClientProfileCommand.cs`, `ClientEndpoints.cs`.
**Attachments:** `docs/audit/crm-audit.md`

---

## I5 — [Task] CRM domain test gaps: UpdateProfile guards, phone validation entry points, MoveLinkedActorOnMerge, weak tests

**Priority:** P2 - High
**Parent relation:** suggested `#7402` — owner to confirm.
**Task objective:** close the `enforced-untested` rows of the CRM matrix with synchronous domain unit tests in `tests/Unit/FlowOS.Tests.Unit.CRM.Domain/` (real aggregates, no fakes, no mocking framework, exact error-key assertions). Each test must fail when its guard is removed (verified locally by removing and restoring the guard, never committed). **Scope excludes** invite-eligibility guards (moved to I3) and anything that needs production changes.
**Definition of done for this task**
- [ ] M05 `UpdateProfile` blank first name / blank last name → `crm.client_name_required`
- [ ] M07 `UpdateProfile` invalid email → `crm.client_email_invalid`, invalid phone → `crm.client_phone_invalid`
- [ ] M09 invalid phone via `CreateLinked`, via `Link` (client with no phone), via `CanonicalizePhone` (client with a phone) → `crm.client_phone_invalid`
- [ ] M18 `MoveLinkedActorOnMerge`: re-points the link, raises `ClientLinkedActorMovedOnMerge` with new + previous actor; when the client was unlinked, previous = new
- [ ] AUD-CRM-011: `UpdateProfile_ErasedClient_Throws` asserts `crm.client_erased`; `SetNote_NoteIsOnlyOnTenantOwnedAggregate` and `AnInvitation_IsTenantOwned` are replaced by assertions that can fail (`Assert.IsAssignableFrom<ITenantOwned>` for `Client` and `ClientInvitation`)
- [ ] `./dev.ps1 fast` before every commit and `./dev.ps1 ci` at the end; PR lists AUD-CRM IDs closed
**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-011; INV-CRM-003 (matrix M05, M07, M09); DEC-137 §4/§6 (M18)
**Design sources reviewed:** `Client.cs`; existing `ClientTests.cs`; `docs/domain/invariants.md` INV-CRM-003.
**Command/Query Scope:** `Client.UpdateProfile`, `Client.CreateLinked`, `Client.Link`, `Client.CanonicalizePhone`, `Client.MoveLinkedActorOnMerge` (tests only, no production change)

---

## I6 — [Task] CRM docs drift

**Priority:** P3 - Medium
**Parent relation:** suggested `#7402` — owner to confirm.
**Task objective:** make the CRM docs describe the code.
**Definition of done for this task**
- [ ] **Lead — decision applied on `chore/audit-crm`:** the owner's rule was «read `docs/process/project-management/milestones-roadmap.md`; planned → mark, else remove». **That file does not exist**; no roadmap/milestone doc (`docs/planning/development-roadmap.md`, `docs/product/platform-hardening-roadmap.md`, `trust-hardening-milestones.md`, `docs/process/project-management/*`) mentions Lead. Lead *is* described as intent elsewhere (`docs/product/growth-and-external-integrations.md:223-235,351` «Convert social leads into tenant-scoped CRM leads», `information-architecture.md` route `/admin/crm/leads` which has no route in `src`, `docs/architecture/meta-integration-blueprint.md` with 32 Lead references in `integrations/meta-social-blueprint.md`). I therefore chose the **reversible** option — *marked "planned — not implemented"* in `invariants.md` (INV-CRM-001), `aggregates.md`, `events.md`, `workflows.md`, `context-map.md`. Switch to removal by reverting that commit if you prefer.
- [ ] `traceability-matrix.md:43-46` (TRC-002 Lead Lifecycle) and `module-boundaries.md:40` still list Lead artefacts — mark planned in the same way or remove, per the final decision
- [ ] AUD-CRM-008: `first-vertical-slice.md:599` index `(TenantId, IdentityKey)` → `(tenant_id, email)` + partial `(tenant_id, linked_actor_id)`; `crm.client_duplicate` note per I4
- [ ] AUD-CRM-009: `src/Modules/CRM/README.md` placeholder text; `solution-structure.md` layout lacks `Compliance`, `Leasing`, `Messenger` and the «placeholder in M0» sentence
- [ ] AUD-CRM-010: document the 11 undocumented `crm.*` keys and add invariants for erased-client freeze, blocked-client rules, one-actor-one-client, invitation state machine
**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-007, -008, -009, -010; INV-CRM-001..003
**Design sources reviewed:** N/A — documentation-only change; sources are the CRM code and `docs/audit/crm-audit.md`.
**Command/Query Scope:** N/A (docs only)

---

## I7a — [Task] `ClientStatus`: explicit numeric values matching today's ordinals + pinning test

**Priority:** P2 - High
**Parent relation:** suggested `#7402` — owner to confirm.
**Task objective:** `ClientStatus` is persisted as int (`CrmDbContextModelSnapshot.cs:265`, no conversion in `CrmDbContext.cs`) with implicit values, against AGENTS.md *Code Conventions* (ordinal enums are append-only and written out). Write the numbers down **without changing any stored value**.
**Definition of done for this task**
- [ ] `Active = 0, Inactive = 1, Blocked = 2` in `ClientStatus.cs`
- [ ] a unit test pins the three numeric values (`(int)ClientStatus.Blocked == 2` …), so a reorder fails
- [ ] no migration is generated (`flowos`/`dotnet ef migrations has-pending-model-changes` clean)
**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-013
**Design sources reviewed:** `ClientStatus.cs`, `CrmDbContext.cs`, snapshot; AGENTS.md *Code Conventions*.
**Command/Query Scope:** N/A (no behaviour change)

## I7b — [Task] Delete `ClientInvitation.Revoke` (no caller, no requirement)

**Priority:** P3 - Medium
**Parent relation:** suggested `#7402` — owner to confirm.
**Task objective:** remove dead code confirmed by repo-wide search: `ClientInvitation.Revoke` is referenced only by `ClientInvitationTests.cs` (lines 100, 124, 133-134).
**Definition of done for this task**
- [ ] delete `Revoke`, `ClientInvitationRevoked` and its `Describe`, the `Revoked` branches in `ClientInvitation.Accept` and `GetInvitationByTokenQuery`, and the tests that exist only to exercise them (`Accept_RefusesARevokedInvitation`, `Revoke_*`)
- [ ] **precondition, owner on staging/prod data:** no row has `status = 2` in `crm.client_invitations` (none can have been written by code; this confirms it). If none, remove the enum member `Revoked = 2` too (do not reuse the value); if any, keep the member
- [ ] `crm.invitation_revoked` removed from the key list in the docs (I6)
**Target milestone:** M5  **Project:** FlowOS Roadmap
**Trace IDs:** AUD-CRM-006
**Design sources reviewed:** `ClientInvitation.cs`, `GetInvitationByTokenQuery.cs`, repo-wide grep (recorded in the audit).
**Command/Query Scope:** `ClientInvitation.Accept`, `GetInvitationByTokenQuery` (branch removal only)

---

## Not drafted — AUD-CRM-012 (awaiting decision)

Exact Web→CRM layer references are in `docs/audit/crm-web-layer-references.md`: 112 files; 62 Application-only (by design); 37 add `Domain.ValueObjects`, 5 `Domain.Aggregates`, 2 `Domain.Events`, **4 use `Infrastructure.Persistence` (`CrmDbContext`) outside the composition root** — `CRM/ClientOriginBackfillJob.cs`, `CRM/CrmClientPhoneNormalization.cs`, `MigrationHistoryBackfill.cs`, `Privacy/PersonalDataProjectionBackfillJob.cs`. Those four are the only plausible bug-level items.
