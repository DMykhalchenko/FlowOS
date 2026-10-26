# CRM audit — pilot (Stages 0–2, read-only)

Repo HEAD audited: `960ad13` (main). Nothing in the repo was changed; this file is excluded via `.git/info/exclude`.
Test projects actually live at `tests/Unit/FlowOS.Tests.Unit.CRM.{Domain,Application}/` (the brief's `tests/Unit/CRM/` does not exist). There is no `tests/Integration/CRM`; CRM integration tests sit in `tests/Integration/FlowOS.Tests.Integration.Outbox/` and `...Integration.Web/`.

## 1. Summary

**CRM model (Stage 0).** Aggregates: `Client` (`ITenantOwned`), `ClientInvitation` (`ITenantOwned`). VOs: `ClientId`, `ClientInvitationId`, `ClientStatus`, `ClientInvitationStatus`, `ClientOrigin`, `InvitationToken`. Events (9): `ClientCreated/Inactivated/Reactivated/Blocked/Unblocked/DataErased/LinkedActorMovedOnMerge`, `ClientInvited/InvitationAccepted/InvitationRevoked`. Infra-only: `BackfillRun`. Documented CRM invariants: 3 (`INV-CRM-001..003`). `Lead` does not exist in code.

| Invariant-matrix status | Count |
|---|---|
| covered | 7 |
| enforced-untested | 6 |
| ambiguous | 1 |
| not-enforced | 2 |
| undocumented-enforced | 6 |
| **rows** | **22** |

| Finding severity | Count |
|---|---|
| S1 | 2 |
| S2 | 3 |
| S3 | 8 |
| **findings** | **13** |

Tenancy/error-type checks: both aggregates implement `ITenantOwned` (`Client.cs:13`, `ClientInvitation.cs:21`; reflection guard `TenantOwnershipCoverageTests`). Every `throw` in `src/Modules/CRM` is `InvalidOperationException("crm.*")` except the connection-string guard (`CrmInfrastructureExtensions.cs:21`, config boundary, fine). No commented-out code found (regex sweep). Domain unit tests are synchronous with no mocking framework; Application tests use hand-written fakes.

## 2. Traceability matrix

| # | Invariant (doc ref) | Enforced where | Error key | Test(s) | Status |
|---|---|---|---|---|---|
| M01 | INV-CRM-001 «Lead conversion can occur once» (invariants.md:124) | none — no `Lead` type in repo (`grep class Lead` = 0) | `crm.lead_already_converted` (never thrown) | — | not-enforced |
| M02 | INV-CRM-002 «identity keys must be unique per tenant policy» (invariants.md:131-136) | wording does not say which key | `crm.client_duplicate` (never thrown) | — | ambiguous |
| M02b | INV-CRM-002, email key | DB unique index only: `CrmDbContext.cs:71-74` (`uq_clients_tenant_email`, no filter — snapshot:278-280) | none (surfaces as `DbUpdateException`) | none for the index (grep `uq_clients_tenant_email` in tests = 0) | enforced-untested |
| M03 | INV-CRM-002 canonical lowercase email | `Client.cs:222-224` via `Email.TryCreate` (BuildingBlocks `Email.cs`) | — | `ClientTests::Create_NormalizesEmailToLowercase`, `UpdateProfile_ChangesContactDetails` | covered |
| M04 | INV-CRM-003 name required (Create) | `Client.cs:92-95` | `crm.client_name_required` | `ClientTests::Create_MissingName_Throws`, `Create_LastNameOptional_StillRequiresFirstName` | covered |
| M05 | INV-CRM-003 name required (UpdateProfile) | `Client.cs:185-188` | `crm.client_name_required` | none | enforced-untested |
| M06 | INV-CRM-003 non-blank email must parse (Create, CreateLinked) | `Client.cs:217-225` | `crm.client_email_invalid` | `Create_InvalidEmail_Throws`, `CreateLinked_InvalidEmail_Throws`, `CreateLinked_PhoneNumberPassedAsTheEmail_IsStillRefused` | covered |
| M07 | same, via UpdateProfile | `Client.cs:193` | `crm.client_email_invalid` | none | enforced-untested |
| M08 | INV-CRM-003 phone must parse (Create) | `Client.cs:239-246` | `crm.client_phone_invalid` | `Create_InvalidPhone_Throws` | covered* |
| M09 | same, via CreateLinked / UpdateProfile / Link / CanonicalizePhone | `Client.cs:190,213,292,366` | `crm.client_phone_invalid` | none | enforced-untested |
| M10 | INV-CRM-003 email-or-phone (UpdateProfile/CreateLinked only) | `Client.cs:230-236` | `crm.client_email_required` | `CreateLinked_NeitherEmailNorPhone_Throws`, `UpdateProfile_RemovingBothEmailAndPhone_Throws` | covered |
| M11 | INV-CRM-003 contact-less named client + anonymous-visitor exception | `Client.cs:82-153` | — | `Create_NeitherEmailNorPhone_ProducesNamedContactlessClient`, `CreateAnonymousVisitor_*` | covered |
| M12 | GDPR consent required on Create | `Client.cs:96-97` | `crm.gdpr_consent_required` | `Create_WithoutConsent_Throws` | undocumented-enforced (tested) |
| M13 | Erased client is frozen (UpdateProfile, SetNote, Link) | `Client.cs:183,251,358` | `crm.client_erased` | `SetNote_OnErasedClient_Throws`, `Link_ErasedClient_Throws` (key asserted); `UpdateProfile_ErasedClient_Throws` (no key asserted) | undocumented-enforced |
| M14 | Erase anonymises PII, idempotent | `Client.cs:381-393` | — | `Erase_AnonymisesPii_AndRaisesEvent`, `Erase_IsIdempotent`, `Erase_ClearsLinkedActorId` — none asserts `PrivateNote` (see AUD-CRM-002) | undocumented-enforced (defective) |
| M15 | Blocked client cannot be (re/in)activated | `Client.cs:160,174` | `crm.client_blocked` | `Inactivate_BlockedClient_Throws`, `Reactivate_BlockedClient_Throws` | undocumented-enforced (tested) |
| M16 | One actor ↔ one client per tenant; no relink to a different actor (anti-capture, DEC-032) | `Client.cs:360`, `CrmDbContext.cs:76-80` | `crm.client_already_linked_to_different_actor` | `Link_DifferentActor_WhenAlreadyLinked_Throws`; integration `MoveClientLinksOnMergeHandlerTests` | undocumented-enforced (tested) |
| M17 | Invitation state machine (accepted/revoked/expired, idempotent for same actor, no revoke after accept) | `ClientInvitation.cs:73-100` | `crm.invitation_already_accepted/_revoked/_expired` | `ClientInvitationTests` (12 tests) | undocumented-enforced (tested) |
| M18 | Merge re-point `MoveLinkedActorOnMerge` raises event with previous actor (DEC-137) | `Client.cs:374-379` | — | no domain test (grep `MoveLinkedActorOnMerge` in Domain tests = 0); handler path covered by `MoveClientLinksOnMergeHandlerTests` | enforced-untested |
| M19 | Invite eligibility: not erased / not blocked / not already linked | **Application**: `InviteClientAsStudentCommand.cs:33-38` | `crm.client_erased`, `crm.client_blocked`, `crm.client_already_linked` | none (no test references `InviteClientAsStudentHandler`) | enforced-untested |
| M20 | A blocked client's pending invitation cannot be accepted | nowhere (`AcceptClientInvitationCommand.cs:46-47`, `Client.Link` has no status check) | — | — | not-enforced |
| M21 | Tenancy: aggregates `ITenantOwned`; repo reads tenant-scoped | `Client.cs:13`, `ClientInvitation.cs:21`; `ClientRepository.cs` all queries filter `TenantId`. Deliberate cross-tenant reads (documented in code): `FindByTokenAsync`, `GetByLinkedActorAcrossTenantsAsync`, emptiness probes | — | `TenantOwnershipCoverageTests`; `SearchClients_ReturnsOnlyTenantClients`, `GetClient_WrongTenant_ReturnsNull`, `BlockClient_OtherTenant_Throws` | covered |
| M22 | Domain errors = `InvalidOperationException` with `crm.*` | whole module (grep) | — | — | covered |

\* M08 covers `Create` only; the remaining entry points are M09.

## 3. Findings

| ID | Cat | Sev | Evidence | Proposed action |
|---|---|---|---|---|
| AUD-CRM-001 | 3 invariant | S1 | `Client.Erase` sets `Email = "erased@flowos.invalid"` for every client (`Client.cs:388`) but `uq_clients_tenant_email` is an unconditional unique index on `(tenant_id, email)` (`CrmDbContext.cs:71-74`, `Migrations/CrmDbContextModelSnapshot.cs:278-280`, created `20260602192611_InitialSchema.cs:42-47`, no later migration changes it). A second erase in the same tenant should violate it, so GDPR erasure (`GdprEndpoints.cs` `/admin/gdpr/erase/{id}`) can only succeed once per tenant. No test erases two clients of one tenant (`PersonalDataErasureTests` use projection rows, not `crm.clients`). **Derived from reading; not yet reproduced against Postgres.** | issue (Bug, Regression Test Needed: yes); Stage 4 test would fail → record, do not fix |
| AUD-CRM-002 | 3 invariant | S1 | `Client.Erase` (`Client.cs:381-393`) clears name/email/phone/link but not `PrivateNote`; the card still renders it (`CrmClientDetail.razor:216-222`) while the status endpoint answers `isErased:true` (`GdprEndpoints.cs`, erasure-status). Already acknowledged in `docs/architecture/data-retention.md:234,254` («Gap found: PrivateNote is not cleared today»); I did not check whether an issue tracks it. | issue (Bug) after duplicate check; Stage 4 test would fail → record |
| AUD-CRM-003 | 2 logic | S2 | `Block` after `Invite`: the blocked check exists only at issue time (`InviteClientAsStudentCommand.cs:35-36`); `AcceptClientInvitationHandler` (`:46-47`) calls `invitation.Accept` + `client.Link` and neither checks `Status == Blocked`. A blocked client holding an earlier link becomes linked. Intent not documented — may be deliberate. | issue (Bug) — owner decision first |
| AUD-CRM-004 | 2 logic | S2 | Invitation-eligibility rules (erased / blocked / already linked) live in an Application handler, not on `Client` (`InviteClientAsStudentCommand.cs:33-38`); AGENTS.md: «Never add business logic to … application … layers that belongs in the domain». Same root as 003. | issue (Task), bundle with 003 |
| AUD-CRM-005 | 2 logic | S2 | `crm.client_duplicate` is documented (invariants.md:136, first-vertical-slice.md:131,487) but never thrown. Duplicate email in `CreateClientHandler`/`UpdateClientProfileHandler` has no pre-check or catch; `DbUpdateException` is caught only in the phone backfill (`CrmAdminClient.cs:211`), so the create/update API paths (`ClientEndpoints.cs`) should surface the raw exception. **Runtime behaviour not exercised.** | issue (Bug) after a live check; test = integration (needs container) |
| AUD-CRM-006 | 5 dead | S3 | `ClientInvitation.Revoke`, event `ClientInvitationRevoked`, and the `Revoked` branches have no production caller: references are only `ClientInvitationTests.cs:100,124,133-134` (the other `.Revoke(` hits belong to Relationships/Messenger). | issue (decide: add the revoke command or delete) |
| AUD-CRM-007 | 6 docs | S3 | Docs describe a `Lead` aggregate and events that don't exist: invariants.md:124-129 (INV-CRM-001), aggregates.md:141-154, events.md:199, workflows.md:92, module-boundaries.md:40, context-map.md:72 (`LeadCreated/LeadConvertedToClient/ClientUpdated`), traceability-matrix.md:45. Code has no `Lead`, no `ClientUpdated`. | doc-fix |
| AUD-CRM-008 | 6 docs | S3 | first-vertical-slice.md:599 says Client has «unique index on `(TenantId, IdentityKey)`»; actual: `(tenant_id, email)` plus a partial `(tenant_id, linked_actor_id)` (`CrmDbContext.cs:71-80`). `crm.client_duplicate` see 005. | doc-fix |
| AUD-CRM-009 | 6 docs | S3 | `src/Modules/CRM/README.md` still says «reserved for the $m module … placeholders only». solution-structure.md «Non-Platform modules may remain placeholder folders in M0» and its layout omit `Compliance`, `Leasing`, `Messenger` which exist in `src/Modules`. | doc-fix |
| AUD-CRM-010 | 6 docs | S3 | invariants.md lists 6 CRM keys (only 4 exist in code); code throws 15 distinct keys, 11 undocumented (e.g. `crm.gdpr_consent_required`, `crm.client_erased`, `crm.client_blocked`, `crm.client_already_linked(_to_different_actor)`, `crm.invitation_*`, `crm.client_link_conflict_on_merge`, `crm.client_not_found`). Rows M12-M17. | doc-fix |
| AUD-CRM-011 | 4 tests | S3 | Tests that assert little: `ClientTests::SetNote_NoteIsOnlyOnTenantOwnedAggregate` (~:721) is named for isolation but only reads back the note; `ClientInvitationTests::AnInvitation_IsTenantOwned` (:140) compares property values, not `ITenantOwned`; `UpdateProfile_ErasedClient_Throws` (:356) asserts no key, so any `InvalidOperationException` passes. | test (tighten key assertion; rename/remove the two) |
| AUD-CRM-012 | 1 boundary | S3 | Web reaches into CRM internals: `CrmDbContext` used directly by `CRM/CrmClientPhoneNormalization.cs`, `CRM/ClientOriginBackfillJob.cs`, `Privacy/PersonalDataProjectionBackfillJob.cs`, `MigrationHistoryBackfill.cs`; `CRM.Domain.Aggregates.Client` in 5 `Notifications/*` files; `FlowOS.Web.csproj:67-68` references CRM.Application+Infrastructure. solution-structure.md: «Web -> module contracts … (not module internals)». No architecture test enforces it and the pattern is widespread (≈60 Web files import `Modules.CRM`), so treat as doc/practice mismatch. | wontfix-reason or doc-fix (rule wording) — owner call |
| AUD-CRM-013 | 3 convention | S3 | `ClientStatus` (`Active, Inactive, Blocked`) is persisted as int (snapshot:265 `Property<int>("Status")`, `CrmDbContext.cs:42` no conversion) with no explicit values, contrary to AGENTS.md «enums persisted by ORDINAL … values written out explicitly». `ClientInvitationStatus` does it right. | issue (trivial Task) |

## 4. Proposed issues (drafts — NOT created)

| # | Title | Type / Pri | Covers |
|---|---|---|---|
| I1 | `Client.Erase` fails for the second erased client in a tenant (shared `erased@flowos.invalid` vs unique email index) | Bug · S1 · P1 | 001 |
| I2 | `Client.Erase` leaves `PrivateNote` — erased client still shows the studio's note | Bug · S1 · P1 (check existing tracker first) | 002 |
| I3 | Blocked client's pending invitation can still be accepted; move invite eligibility into `Client` | Bug · S2 · P2 | 003, 004 |
| I4 | Duplicate client email surfaces as raw `DbUpdateException`; `crm.client_duplicate` unreachable | Bug · S2 · P2 | 005 |
| I5 | CRM invariant test gaps: UpdateProfile guards, phone entry points, `MoveLinkedActorOnMerge`, invite handler guards, tighten weak tests | Task · P2 · `Command/Query Scope:` Client.UpdateProfile/Link/CreateLinked/MoveLinkedActorOnMerge, InviteClientAsStudent | M05, M07, M09, M18, M19, 011 |
| I6 | CRM docs drift: remove `Lead`, fix index/keys, README, solution-structure, document 11 undocumented `crm.*` keys | Task · P3 | 007-010 |
| I7 | Decide `ClientInvitation.Revoke`: wire a command or delete; give `ClientStatus` explicit ordinals | Task · P3 | 006, 013 |
| — | 012: no issue proposed unless the owner wants the Web→CRM rule tightened or reworded | — | 012 |

Stage 4 impact: tests for 001/002 would fail against current code, so they stay out of the test-gap PR and become Bug issues (I1/I2). I5 covers only `enforced-untested` rows.

## 5. Calibration notes

- **Read:** all 53 non-migration `.cs` under `src/Modules/CRM` (migrations only by name/grep), `CLAUDE.md`/`AGENTS.md`, `invariants.md` CRM section (+greps across 1355 lines), solution-structure, context-map CRM parts, targeted greps of architecture/testing/DoD/developer-workflow/blazor-patterns (no CRM behaviour there; only the stale 70.2% coverage baseline, testing-strategy.md:154, which I did not file), both CRM unit test projects (signatures, key assertions; bodies for erase/note/invitation), `CrmAdminClient`, `ClientEndpoints`, `GdprEndpoints`, `LinkedClientCommandLookup`. About 45 tool calls.
- **Environment gaps blocking Stage 4:** `dotnet`, `pwsh` and the `flowos` CLI are not installed in this container (SessionStart hook also warned). `./dev.ps1 fast` and "remove the guard, see it fail" cannot run until the toolchain is installed; the CLI is also needed for Stage 3. Nothing was built or run, so every finding is from static reading.
- **Not verified at runtime:** 001, 003, 005 (see evidence notes). Treat as hypotheses until reproduced.
- **Category fit:** 001/002 are invariant defects; the brief's six categories have no "invariant broken" slot, so I filed them under 3.
- **False-positive risks:** 003 may be intended (accepting an old invite could be a person's own choice); 012 is how the whole codebase works; `GetClientCardAsync` writes a phone backfill on a read path (`CrmAdminClient.cs` ~176-196) — documented design (#5608), not filed. `UpdateProfile` raises no event, so the personal-data projection copy (`ClientCreated.Describe`) may go stale on a profile edit — unverified, not filed. `flowos-github` appears in docs (`traceability-coverage-model.md`, `traceability-matrix.md`, `governance-operating-model.md`, `trust-hardening-milestones.md`) but none of them is CRM-specific, so left out.
- **Dead-code confirmation** used repo-wide grep; DI-registered handlers all have a Web or test caller except none found dead beyond 006.
