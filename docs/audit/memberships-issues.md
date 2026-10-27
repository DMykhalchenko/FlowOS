# Memberships audit — issue drafts

Source: `docs/audit/memberships-audit.md` (issue #8610, parent epic #8594). Not yet created: a cloud session cannot run `flowos` or `gh issue`; create them locally, in this order, and replace the `I<n>` cross-references with the real numbers.
Common fields for every issue unless stated: milestone **M5 - Practitioner Platform**, project **FlowOS Roadmap**, parent relation **#8594**, labels `status:open` and `domain:memberships` (verify the label exists; `domain:crm` does). **Priorities are Danylo's rulings of 2026-10-26 (STOP 1) where marked; the rest are proposals.** Finding 013 is **not** a separate issue — see the #8602 comment at the end.
Where a body says «reproduction», the test is on `fix/memberships-repro-tests-8610` in `tests/Unit/FlowOS.Tests.Unit.Memberships.Domain/MembershipAuditReproductionTests.cs` and is expected to fail until the fix lands.

---

## I1 — `[Bug] Memberships: TryConsumeVisit accepts a day before ValidFrom`

Labels: `type:bug`, `priority:P2`, `severity:S2`

### Severity
S2

### Environment
dev

### Module/feature
Memberships / visit consumption (`Membership.TryConsumeVisit`)

### Steps to reproduce
1. Create a count-based membership whose window starts tomorrow (`Membership.Create(tenant, client, "Plan", 5, tomorrow, tomorrow.AddMonths(1))`).
2. Call `TryConsumeVisit(attendanceId, bookingId, studioDate: today, now)`.

### Expected behavior
The call is refused with a `membership.*` domain error: aggregates.md:324 says a membership «cannot be used outside validity window», and `IsValidOn` (`Membership.cs:288-292`) already treats a day before `ValidFromDate` as unusable.

### Actual behavior
`TryConsumeVisit` checks only `studioDate > ValidUntilDate` (`Membership.cs:262`); it returns `true`, decrements the balance and raises `VisitConsumed`. The booking path calls `IsValidOn` first (`MembershipValidationAdapter.cs:40-46`), which limits exposure; `ConsumeVisitHandler` (`ConsumeVisitCommand.cs:25`) and the walk-in draw (`SealedVisitConsumptionAdapter.cs:143-145`) do not. Fix: add the lower-bound guard to the aggregate (key to be chosen — suggest `membership.not_yet_valid`; add it to `DomainErrorCodes.Membership`, both localizer tables and `DomainErrorFields`), and add the invariant to docs/domain/invariants.md. Reproduction: `AUD_MEMB_001_TryConsumeVisit_BeforeValidFrom_IsRefused`.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Any tenant

### Trace IDs
AUD-MEMB-001

### Broken Invariant
aggregates.md:324 (no INV-MEM id yet; to be added)

### Regression Test Needed
yes

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; Membership.cs, ConsumeVisitCommand.cs, MembershipValidationAdapter.cs

---

## I2 — `[Bug] Memberships: Expired status is never set; promotion eligibility and feeds read the stale status`

Labels: `type:bug`, `priority:P1` (owner, after the search below), `severity:S2`

### Severity
S2

### Environment
dev

### Module/feature
Memberships / lifecycle; Booking waitlist promotion; «Абонементи» feed

### Steps to reproduce
1. A client on a waitlist holds one membership with `ValidUntil` in the past (nothing has called `MarkExpired`).
2. A seat opens and `PromoteFromWaitlistCommand` asks `IMembershipValidationPort.IsEligibleForPromotionAsync`.

### Expected behavior
The client is skipped: the adapter's own comment (`MembershipValidationAdapter.cs:92-94`) says a membership that lapsed while they waited must send the seat to the next person.

### Actual behavior
`Membership.MarkExpired` has no production caller (grep over `src/` and `tests/`, 2026-10-26: only `MembershipTests` and `WaitlistPromotionEligibilityTests.cs:64,76`), so `Status` stays `Active` forever and `MembershipExpired` is never raised (no consumer either). **Searched 2026-10-26, nothing found:** the 38 `PeriodicWorker` subclasses and the hosted services (none reads Memberships), the Memberships outbox handlers (only `MembershipPurchaseRequested` has one), every writer of `Status` (`MarkExpired` only in tests), raw SQL (one-off `UPDATE … purchased_at` in `20260810042548_AddMembershipPurchasedAt.cs:35`). Limit: nothing outside `src/` was searched. `IsEligibleForPromotionAsync` returns `result.Items.Any(m => m.Status == "Active")` (`:95`) → `true`. `MembershipFeedItem.IsActive` (`:13`) and `MembershipsFeedSource.cs:54` show a date-lapsed membership as «N visits left». The newer reads use `IsValidOn` (#3090; `MembershipApplicationTests.cs:543` pins «status still reads Active»). Decide: (a) an expiry sweep that calls `MarkExpired` (then `membership.already_expired` guards become reachable and `MembershipExpired` gets a consumer or is deleted), or (b) every reader asks `IsValidOn` and `MarkExpired`/`Expired`/`MembershipExpired` are removed. Test sketch (in `tests/Component`, outside the audit's paths): `WaitlistPromotionEligibilityTests` — a membership with `ValidUntil` yesterday and no `MarkExpired` call → `IsEligibleForPromotionAsync` must be `false`.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Any tenant

### Trace IDs
AUD-MEMB-002, AUD-MEMB-012

### Broken Invariant
INV-MEM-001 (lifecycle half); context-map.md:44 `MembershipExpired`

### Regression Test Needed
yes

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; Membership.cs, MembershipValidationAdapter.cs, MembershipsFeedSource.cs, WaitlistPromotionEligibilityTests.cs

---

## I3 — `[Task] Memberships: add Membership.Resume — INV-MEM-002 describes an unfreeze the code lacks`

Labels: `type:task`, `priority:P3`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
Owner ruling 2026-10-26: INV-MEM-002 says a frozen membership cannot consume «until unfrozen», so **the code catches up with the invariant; the docs are not amended.** Today `Suspend` (`Membership.cs:226-238`) has no way back to `Active`: a mistaken suspend can only be replaced, and `UpdateDetails` leaves a suspended membership suspended. Add `Resume` with the following behaviour (the transition table is the specification; every row gets a domain test asserting the exact key).

| From → operation | Result | Event / key |
|---|---|---|
| Active → `Suspend(reason)` | Suspended | `MembershipSuspended` (exists) |
| Suspended → `Suspend` | no-op (idempotent, exists) | — |
| Expired → `Suspend` | refused (exists) | `membership.already_expired` |
| Suspended → `Resume()` | Active | **new** `MembershipResumed(TenantId, MembershipId, at)` |
| Active → `Resume()` | no-op (idempotent, like `Suspend`/`Deactivate`) | — |
| Expired → `Resume()` | refused: Expired is terminal | `membership.already_expired` |
| Suspended → `MarkExpired(now)` | Expired (already allowed: `MarkExpired` has no status guard) | `MembershipExpired` |
| Suspended → `TryConsumeVisit` | refused | the INV-MEM-002 key (see O1) |
| Suspended → `UpdateDetails` | allowed, stays Suspended (exists, `UpdateDetails_SuspendedMembership_IsAllowed`) | — |
| Suspended → `IsValidOn` | false (needs `Status == Active`, `Membership.cs:289`), so `GetUsable*` skips it; after `Resume` it is selectable again | — |

Rules while suspended and on resume:
- **Expiry keeps running.** Suspension does not move `ValidUntil` and does not pause the clock; `Resume` does not extend the window. A membership resumed after its last valid day is `Active` by status and unusable by `IsValidOn` (and is picked up by whatever expiry mechanism I2 delivers — that mechanism must sweep **Suspended** memberships too, otherwise they never reach Expired). If the studio wants «frozen days are added back» (events.md:659 names a `FreezeUntilUtc`), that is a separate commercial rule, not part of this task — **O2**.
- **Consumption while suspended** is refused by the existing guard (`Membership.cs:265-266`) and `Resume` restores it; consumed visits and the balance are untouched by either transition.
- A resume does not revive visits or time: `RemainingVisits`, `ConsumedVisits` and the window are exactly what they were at the suspend.

Open questions for the PR (answer in the PR description, not in the docs): **O1** key — INV-MEM-002 names `membership.frozen`, the code and localizer use `membership.inactive`; with «docs are not amended» the proposal is that the code adopts `membership.frozen` (constant in `DomainErrorCodes.Membership`, both localizer tables, `DomainErrorFields`, `HttpStatusFor` if mapped) and `inactive` is removed once no caller depends on it (only `TryConsumeVisit` throws it). **O2** the freeze-until extension above.

Application and Web (the same PR or a stacked one per AGENTS.md → *finished by its PR, or by layers*): `ResumeMembershipCommand`/`ResumeMembershipHandler` (tenant-scoped `FindAsync`, `membership.not_found`; registered in `MembershipsInfrastructureExtensions` together with its first caller, #3096), `POST /memberships/{id}/resume` next to `suspend` (policy per I7), and a «Resume» action in `MembershipDetail.razor` beside the suspend form. Anything under `src/Web/**` is gated by the board index (`docs/ui/redesign/board-index.md`): find the board for the membership detail first; if it does not show a resume state, draw it first (`board-authoring.md`).

Docs: add `MembershipResumed` to events.md as a new event (an addition; no existing text amended) and the transition table to aggregates.md's Membership entry.

### Definition of done for this task
- [ ] `Membership.Resume` and `MembershipResumed`, every row of the table covered by a synchronous domain test with the key asserted
- [ ] O1 and O2 answered in the PR; the key aligned with INV-MEM-002 without editing invariants.md
- [ ] `ResumeMembershipHandler` with tenant-isolation test; endpoint and UI action (board first)
- [ ] I2's expiry mechanism, when it lands, covers Suspended memberships (cross-reference)

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-003

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; invariants.md:654-659, aggregates.md:319-338, events.md:654-662; Membership.cs, SuspendMembershipCommand.cs, MembershipDetail.razor

### Command/Query Scope
`ResumeMembershipCommand` (new); `SuspendMembershipCommand` unchanged

---

## I4 — `[Bug] Memberships: Membership plan name — blank is an ArgumentException, over-long fails in Npgsql`

Labels: `type:bug`, `priority:P2`, `severity:S2`

### Severity
S2

### Environment
dev

### Module/feature
Memberships / `Membership.Create`, `Membership.UpdateDetails`; `POST /memberships`

### Steps to reproduce
1. `POST /memberships` with `planName` of 129 characters → saves fail with Npgsql `22001` (`plan_name varchar(128)`, `MembershipsDbContext.cs:37`).
2. `POST /memberships` with `planName: "  "` → `ArgumentException` from `ThrowIfNullOrWhiteSpace` (`Membership.cs:160`).

### Expected behavior
Both are `InvalidOperationException` with a dot-namespaced key that `DomainProblemDetailsMiddleware` turns into a 4xx and the form can attribute to the name field (AGENTS.md: domain errors are `InvalidOperationException("module.key")`; INV-MEM-007 did this for `MembershipPlan`).

### Actual behavior
1 → unmapped infrastructure exception (500); 2 → `ArgumentException`, which `DomainProblemDetailsMiddleware.cs:32` does not catch (500). Same for `Suspend` (`:228`) and `MembershipPurchase.Cancel` (`:142`) blank reason, and `MembershipPlan.Create` blank name (`MembershipPlan.cs:173`; the localized text of `plan_name_invalid` — «Plan name is required» — is for exactly this case, but the key is thrown only for >128). `Membership.Create` also does not trim (`UpdateDetails` does, `:219`). The Blazor plan form is protected client-side (`CreateMembershipPlanPage.razor:282-283`); the REST endpoint is not. Fix: a shared name guard for `Membership` (blank and >128 after trim, key e.g. `membership.plan_name_invalid`), trim in `Create`; decide whether the blank-reason sites join. Existing tests `MembershipPlanTests::Create_BlankName_Throws` and `MembershipTests::UpdateDetails_EmptyPlanName_Throws` pin `ArgumentException` and change with the fix. Reproduction: `AUD_MEMB_004_Create_PlanNameLongerThanTheColumn_IsADomainError`, `AUD_MEMB_004_UpdateDetails_PlanNameLongerThanTheColumn_IsADomainError`, `AUD_MEMB_004_Create_BlankPlanName_IsADomainErrorWithAKey`.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Any tenant

### Trace IDs
AUD-MEMB-004

### Broken Invariant
INV-MEM-007 (extend to `Membership`)

### Regression Test Needed
yes

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; Membership.cs, MembershipPlan.cs, DomainProblemDetailsMiddleware.cs, MembershipEndpoints.cs

---

## I5 — `[Bug] Memberships: a class sealed after the last valid day is never charged; failed draws are only logged`

Labels: `type:bug`, `priority:P1` (owner), `severity:S2`

### Severity
S2

### Environment
dev (runtime unverified)

### Module/feature
Attendance → Memberships visit consumption (`MembershipConsumeAdapter`, `SealedVisitConsumptionAdapter`)

### Steps to reproduce
1. A client books a class on the last valid day of a membership; the host never confirms the occurrence.
2. `OccurrenceTimeoutService` (registered `AttendanceInfrastructureExtensions.cs:82-83`, hourly, `OccurrenceTimeoutService.cs:30`) seals it once `ExpectedEndAt` is 25 h old — 24 h grace + 1 h hand-off buffer (`OccurrenceTimeoutPolicy.cs:25-30`, `OccurrenceTimeoutService.cs:58`) — so always on a later calendar day.
3. `SealedVisitConsumptionAdapter` draws the visit with `StudioToday` = the day of the seal (`MembershipConsumeAdapter.cs:29`).

### Expected behavior
The visit is drawn against the **class's** date, so a class held inside the validity window is charged. A failure to draw is visible to a person, not one log line.

### Actual behavior
`TryConsumeVisit` throws `membership.expired` (`Membership.cs:262`, `studioDate > ValidUntilDate`); `DrawAsync` (`SealedVisitConsumptionAdapter.cs:168-186`) catches everything, logs «FAILED to draw … Manual repair required», and nothing retries (`:157-167`). The class was attended and is never charged. The same path loses a draw when the membership was suspended or exhausted between booking and seal. Also: when the failure is the unique-index duplicate (AUD-MEMB-008) the log claims a failed draw for a visit that was already drawn. **Verified by code reading 2026-10-26** (period, cutoff and the consume call at `TimeoutSealActOccurrenceCommand.cs:63-64`); not run. Narrow: only a class ending on the last valid day whose host never confirmed. **To prove at runtime:** a component test over `MembershipConsumeAdapter` with a class date earlier than `StudioToday`. Fix: carry the occurrence date through `IMembershipConsumePort` into `ConsumeVisitCommand.StudioToday`; give failed draws a durable record (event or table) the studio can see.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Any tenant

### Trace IDs
AUD-MEMB-005, AUD-MEMB-008

### Broken Invariant
None documented (TryConsumeVisit's `studioDate` is documented as «the day the visit is drawn on»; the caller picks the wrong day)

### Regression Test Needed
yes

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; Membership.cs, MembershipConsumeAdapter.cs, SealedVisitConsumptionAdapter.cs, TimeoutSealActOccurrenceCommand.cs

---

## I6 — `[Task] Memberships: money that lands on a cancelled membership purchase records no refund`

Labels: `type:task`, `priority:P1` (owner)

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
`MembershipGrantOnSettlementHandler.cs:119-125` handles «settlement arrived for an already `Cancelled` purchase» with a warning log only: no membership, and **no refund is recorded** («this client has paid for nothing until someone acts»). #3821's `PaymentRefundOwedOnSettlementOfVoidedOrder` covers the order-voided half; the remaining case is a purchase cancelled while its order stays standing. Decide with the owner: route it to `RefundOwed` (Payments' mechanism) or accept it and document an operator procedure. Verify the runtime path first (late LiqPay callback after `PaymentExpired`; the handler's comment says `Payment.IsSettleable` admits `Expired`).

### Definition of done for this task
- [ ] The path is reproduced in a component test (settle after `purchase.Cancel`, order not voided) and its outcome pinned
- [ ] Owner decision recorded; either a `RefundOwed` record is created and tested, or the limit is added to invariants.md with the operator procedure
- [ ] The warning log is no longer the only trace

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-006

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; MembershipGrantOnSettlementHandler.cs, MembershipPurchaseCancellationHandler.cs; docs/patterns/payment-patterns.md

### Command/Query Scope
Web outbox handler; possibly a Payments command

---

## I7 — `[Task] Memberships: authorize /memberships by the StudioStaff policy, not by the tenant_id claim (hardening)`

Labels: `type:task`, `priority:P3` (was proposed `type:bug` S2 P2; **refuted as a production privilege escalation** on 2026-10-26)

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
`MembershipEndpoints.cs:16` is `MapGroup("/memberships").RequireAuthorization()`; the tenant comes from the `tenant_id` claim (`TenantIntegrationAdminEndpoints.cs:48-54`). What was checked (static reading): in production code `FlowOSUser.TenantId` — hence the cookie `tenant_id` claim (`FlowOsUserClaimsPrincipalFactory.cs:36-37`) — is set only by `AccountEndpoints.ProvisionStudioForUserAsync` (`:927`, role `Host` added at `:944`) and `SyntezProductionProvisioner.cs:186`; `CreateTenantUser` has no caller outside `Seeding/`; students are `CreatePlatformUser` and carry no tenant. The Telegram Mini App JWT carries `tenant_id` for any Telegram user of a studio (`TelegramJwtService.cs:56`) but is an additional scheme (`SecurityExtensions.cs:52-57`), accepted only where an endpoint names it (`TelegramMiniAppReadEndpoints.cs:26`); `/memberships` names none. No `tenantId` claim issuer exists in `src/`. So today only a studio's Host reaches `/memberships` with a tenant, and `StudioStaff` (role `Host`, `FlowOSAuthorizationPolicies.cs:20-24`) would admit the same people. What is left is defence in depth: authorization by claim instead of by the policy every admin surface uses. Put `StudioStaff` on the group (or delete the endpoints — the Blazor admin does not call them, it uses `MembershipAdminClient` in-process), and bound `Visits` (AUD-MEMB-014).

### Definition of done for this task
- [ ] `RequireAuthorization(AuthorizationPolicies.StudioStaff)` on the group, or the endpoints removed with their tests
- [ ] An endpoint test per role (Host allowed; a tenant-bound Teacher and a Telegram-JWT principal refused)

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-007

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; MembershipEndpoints.cs, FlowOSAuthorizationPolicies.cs, FlowOsUserClaimsPrincipalFactory.cs, AccountEndpoints.cs, TelegramJwtService.cs, SecurityExtensions.cs

### Command/Query Scope
`/memberships` endpoint group

---

## I8 — `[Task] Memberships: idempotency backstops at the database — grant-once and duplicate-consume`

Labels: `type:task`, `priority:P3`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
Three places rely on application-level checks where a database constraint would hold under concurrency, or surface a raw exception: (1) `MembershipGrantOnSettlementHandler` reads `purchase.Status` then creates a membership (`:99-105`, `:147-169`) — `MembershipPurchase` has no concurrency token and `membership_purchases.membership_id` has no unique index (`MembershipsDbContext.cs:135-177`), so two replicas draining two settlement events for one purchase could grant twice (the outbox's `FOR UPDATE SKIP LOCKED`, `OutboxDrainer.cs:65-92`, separates rows, not purchases); one `web` container today, so latent. (2) A duplicate draw rejected by `ux_membership_consumed_visits_attendance` surfaces as `DbUpdateException` out of `ConsumeVisitHandler` (`ConsumeVisitCommand.cs:25-26`) instead of the idempotent `false`. (3) Sanity bounds: `Visits` and `PriceKopecks` have no upper bound; `RequestMembershipPurchaseHandler` allows two `Requested` purchases for one client and plan (double click).

### Definition of done for this task
- [ ] Testcontainers test with two contexts proving (1), then the fix (unique index on `membership_id` where not null, or `xmin` token), with a migration
- [ ] 23505 on the consumed-visit index translated to the idempotent outcome, with a test
- [ ] Decision on (3) recorded: bound constants, or an index on `(tenant_id, client_id, plan_id)` where `status = Requested`

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-008, AUD-MEMB-009, AUD-MEMB-014

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; MembershipsDbContext.cs, ConsumeVisitCommand.cs, MembershipGrantOnSettlementHandler.cs, OutboxDrainer.cs; docs/architecture/domain-event-outbox.md

### Command/Query Scope
`ConsumeVisitHandler`, `RequestMembershipPurchaseHandler`, one migration

---

## I9 — `[Task] Memberships: docs drift`

Labels: `type:task`, `priority:P3`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
Bring the docs to the code (or the reverse where the owner decides): (a) invariants.md:657-659 `membership.frozen` → `membership.inactive` (see I3); (b) aggregates.md:333-338 and events.md:636-679 list `MembershipCreated/Frozen/Cancelled`, the code raises `MembershipActivated/Suspended/Expired` and `VisitConsumed`; (c) context-map.md:44 `MembershipUsageDebited` → `VisitConsumed`; (d) events.md:528 dedupe key is `AttendanceId` alone; (e) add INV-MEM rows for `membership.visits_invalid`, `invalid_validity_period`, `already_expired`, `plan_not_available`, `purchase_already_completed`, `purchase_cancelled`, and a `MembershipPurchase` section in aggregates.md; (f) INV-MEM-005 states the 3650-day cap; (g) add the three purchase keys to `DomainErrorCodes.Membership`, both localizer tables and `DomainErrorFields`, and fix the stale comment at `DomainErrorCodes.cs:397-399`; (h) `plan_name_invalid` localized text says «required» while the key is thrown for >128 (after I4 it will cover both — word it for both).

### Definition of done for this task
- [ ] Every item (a)–(h) done or explicitly declined with a reason
- [ ] The docs checks run by `./dev.ps1 ci` pass locally

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-010

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; invariants.md, aggregates.md, events.md, context-map.md; DomainErrorCodes.cs, DomainErrorLocalizer.cs

### Command/Query Scope
docs and error-code tables only

---

## I10 — `[Task] Memberships: test gaps`

Labels: `type:task`, `priority:P2`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
Close the `enforced-untested` rows and tighten weak assertions: M02 (consume on `Status == Expired` inside the date window), M18 (`Suspend` blank reason), M26 (wrong-tenant `NotFound` for `Suspend`, `ConsumeVisit`, `UpdateMembershipPlan`, `SetMembershipPlanActive`; tenant isolation of `GetMembershipPlans`, `GetClientMemberships`, `GetTenantMembershipsInWindow`; unit tests for the three plan commands and `GetMembershipPlans`); assert the error key in the 11 `MembershipTests` throws that do not (M01, M05, M07 among them). Domain-level, synchronous, no fakes; verify each guard test by removing the guard locally. Branch `task/memberships-test-gaps-8610` carries the tests the maintainer approves at STOP 1.

### Definition of done for this task
- [ ] Tests added per the approved list, keys asserted
- [ ] Each new guard test seen failing with the guard removed, then restored
- [ ] `./dev.ps1 fast` before each commit and `./dev.ps1 test` at the end

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-011

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; tests/Unit/FlowOS.Tests.Unit.Memberships.*

### Command/Query Scope
tests only; no production code

---

## I11 — `[Task] Memberships: delete or wire StudentMembershipClient`

Labels: `type:task`, `priority:P3`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
`IStudentMembershipClient` / `StudentMembershipClient.GetActiveMembershipsAsync` has no production caller (DI line `Program.cs:411`, comments, and `StudentSeesTheirOwnMembershipScenario` only; the same grep finds callers of `IMembershipConsumePort`). Its only upstream is `GetClientMembershipsAcrossTenantsQueryHandler` and `TenantScopedMembershipDto`. Decide: delete the chain (client, handler, DTO, registration, the scenario test), or wire it to the student profile — in which case first fix its positional `MembershipDto` construction, which drops `IsUnlimited` and `CoversIndividualSessions` (an unlimited membership would read as «0 visits», #5608).

### Definition of done for this task
- [ ] Decision recorded
- [ ] Deleted with its tests, or wired with a test that an unlimited membership is shown as unlimited

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-012

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; StudentMembershipClient.cs, GetClientMembershipsAcrossTenantsQuery.cs, Program.cs

### Command/Query Scope
`GetClientMembershipsAcrossTenantsQuery` (delete or keep)

---

## #8602 — evidence to add (a comment on the existing issue; not a new issue — owner ruling 2026-10-26)

Memberships' share of «Web classes reach module internals outside the composition root». Measured 2026-10-26 on `eb74c5d`; the Memberships module itself is clean (no sibling `ProjectReference`; `Domain → BuildingBlocks.Domain`, `Application → Domain, BuildingBlocks.Application`, `Infrastructure → Application, Domain, BuildingBlocks.Infrastructure`).

| Layer reached from Web | File | What | Note |
|---|---|---|---|
| Infrastructure (`MembershipsDbContext`) | `src/Web/FlowOS.Web/CRM/ClientOriginBackfillJob.cs:36` | job reads `memberships.membership_purchases` through the context | justified in the file header (no migration may read another module's schema); a Web job, not the composition root |
| Infrastructure (`MembershipsDbContext`) | `src/Web/FlowOS.Web/Program.cs:1333,1384,1438` | health check, `MigrateAsync`, a resolve at `:1438` | composition root — by design |
| Domain (`Membership`, `MembershipPurchase`, status enums) | `Payments/MembershipGrantOnSettlementHandler.cs:6,147,162`, `Payments/MembershipPurchaseCancellationHandler.cs:6,162` | `Membership.Create`, `purchase.Complete/Cancel` called from Web | business orchestration in Web; the grant rule has no home in `tests/Unit/Memberships.Application` |
| Domain (value objects) | `Payments/PaymentSubjectLinkResolver.cs:5`, `Adapters/MembershipConsumeAdapter.cs:5`, `Adapters/MembershipValidationAdapter.cs:7`, `Booking/UsableMembershipLookup.cs:4`, `Memberships/MembershipPurchaseClient.cs:8`, `Memberships/StudentMembershipClient.cs:6`, `Memberships/MembershipEndpoints.cs:6`, `Memberships/MembershipAdminClient.cs:6`, `People/PeopleClient.cs:10`, `CRM/CrmAdminClient.cs:10` | `MembershipId`/`MembershipClientId`/… ids in signatures | ids only; the lightest form of the same reach |
| Domain (aggregates/events/enums in UI) | `Components/Pages/Public/MembershipPurchasePage.razor:8`, `Components/Shared/MembershipDetail.razor:11`, `Memberships/MembershipFeedItem.cs:13`, `Feed/MembershipsFeedSource.cs:54`, `Payments/OrderOnMembershipPurchaseRequestedHandler.cs:54` | `MembershipStatus` / `MembershipPurchaseRequested` named in UI and handlers | `MembershipStatus` compared by `nameof` against a DTO string in two places (see AUD-MEMB-002) |

Web → Application (`IMembershipRepository`, `IMembershipPurchaseRepository`, handlers) is by design and not listed. `FlowOS.Web.csproj:73-74` references `Memberships.Application` and `Memberships.Infrastructure`; the Domain reach is transitive.
