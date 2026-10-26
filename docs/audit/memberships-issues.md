# Memberships audit — issue drafts

Source: `docs/audit/memberships-audit.md` (issue #8610, parent epic #8594). Not yet created: a cloud session cannot run `flowos` or `gh issue`; create them locally, in this order, and replace the `I<n>` cross-references with the real numbers.
Common fields for every issue unless stated: milestone **M5 - Practitioner Platform**, project **FlowOS Roadmap**, parent relation **#8594**, labels `status:open` and `domain:memberships` (verify the label exists; `domain:crm` does). **Priorities are proposals; Danylo decides.**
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

Labels: `type:bug`, `priority:P2`, `severity:S2`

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
`Membership.MarkExpired` has no production caller (grep over `src/` and `tests/`, 2026-10-26: only `MembershipTests` and `WaitlistPromotionEligibilityTests.cs:64,76`), so `Status` stays `Active` forever and `MembershipExpired` is never raised (no consumer either). `IsEligibleForPromotionAsync` returns `result.Items.Any(m => m.Status == "Active")` (`:95`) → `true`. `MembershipFeedItem.IsActive` (`:13`) and `MembershipsFeedSource.cs:54` show a date-lapsed membership as «N visits left». The newer reads use `IsValidOn` (#3090; `MembershipApplicationTests.cs:543` pins «status still reads Active»). Decide: (a) an expiry sweep that calls `MarkExpired` (then `membership.already_expired` guards become reachable and `MembershipExpired` gets a consumer or is deleted), or (b) every reader asks `IsValidOn` and `MarkExpired`/`Expired`/`MembershipExpired` are removed. Test sketch (in `tests/Component`, outside the audit's paths): `WaitlistPromotionEligibilityTests` — a membership with `ValidUntil` yesterday and no `MarkExpired` call → `IsEligibleForPromotionAsync` must be `false`.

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

## I3 — `[Task] Memberships: a suspended membership cannot be restored — decide unfreeze vs terminal Suspend`

Labels: `type:task`, `priority:P3`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594

### Task objective
Resolve the gap between INV-MEM-002 («frozen membership cannot consume visits **until unfrozen**», key `membership.frozen`), aggregates.md:329 / events.md (freeze/unfreeze, `MembershipFrozen`, `MembershipCancelled`) and the code: `Suspend` only (`Membership.cs:226-238`), no way back to `Active`, key `membership.inactive`. Owner decision first: (a) add `Resume` (event, handler, UI), or (b) declare `Suspend` terminal and amend the docs. Today a mistaken suspend can only be replaced by creating a new membership; `UpdateDetails` leaves a suspended membership suspended.

### Definition of done for this task
- [ ] Owner decision recorded in docs/domain/decision-log.md
- [ ] (a) `Membership.Resume` + `MembershipResumed` event + command/handler + unit tests with keys asserted; or (b) INV-MEM-002, aggregates.md, events.md amended and `membership.frozen` replaced by `membership.inactive`
- [ ] No doc names a state transition the code lacks

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-MEMB-003, AUD-MEMB-010

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; invariants.md:654-659, aggregates.md:319-338, events.md:634-679; Membership.cs

### Command/Query Scope
Possibly `ResumeMembershipCommand`; otherwise docs only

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

Labels: `type:bug`, `priority:P1`, `severity:S2`

### Severity
S2

### Environment
dev (runtime unverified)

### Module/feature
Attendance → Memberships visit consumption (`MembershipConsumeAdapter`, `SealedVisitConsumptionAdapter`)

### Steps to reproduce
1. A client books a class on the last valid day of a membership; the host never confirms the occurrence.
2. `OccurrenceTimeoutService` seals it after the 24h grace window (`TimeoutSealActOccurrenceCommand.cs:10`).
3. `SealedVisitConsumptionAdapter` draws the visit with `StudioToday` = the day of the seal (`MembershipConsumeAdapter.cs:29`).

### Expected behavior
The visit is drawn against the **class's** date, so a class held inside the validity window is charged. A failure to draw is visible to a person, not one log line.

### Actual behavior
`TryConsumeVisit` throws `membership.expired` (`Membership.cs:262`, `studioDate > ValidUntilDate`); `DrawAsync` (`SealedVisitConsumptionAdapter.cs:168-186`) catches everything, logs «FAILED to draw … Manual repair required», and nothing retries (`:157-167`). The class was attended and is never charged. The same path loses a draw when the membership was suspended or exhausted between booking and seal. Also: when the failure is the unique-index duplicate (AUD-MEMB-008) the log claims a failed draw for a visit that was already drawn. **To verify first:** the sweep period and a timeout-sealed occurrence on a last-valid-day class (component test over `MembershipConsumeAdapter` with a class date earlier than `StudioToday`). Fix: carry the occurrence date through `IMembershipConsumePort` into `ConsumeVisitCommand.StudioToday`; give failed draws a durable record (event or table) the studio can see.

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

Labels: `type:task`, `priority:P2`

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

## I7 — `[Bug] Memberships: /memberships endpoints require only authentication`

Labels: `type:bug`, `priority:P2`, `severity:S2`

### Severity
S2

### Environment
dev (authorization outcome unverified)

### Module/feature
Memberships / `MembershipEndpoints` (`POST /memberships`, `POST /memberships/{id}/suspend`, `GET /memberships`)

### Steps to reproduce
1. Sign in as a user that carries a `tenant_id` claim but is not studio staff (which roles can — to be checked: Teacher, Student with a tenant).
2. `POST /memberships` with `visits: 2147483647` for any client id of that tenant; `POST /memberships/{id}/suspend`.

### Expected behavior
403 for non-staff: the admin surfaces use `AuthorizationPolicies.StudioStaff` (`FlowOSAuthorizationPolicies.cs:20-24`) or `TenantIntegrationAdminEndpoints.PolicyName` (`GdprEndpoints.cs:16`).

### Actual behavior
`MembershipEndpoints.cs:16`: `MapGroup("/memberships").RequireAuthorization()` — any authenticated user with a tenant claim (`FlowOsUserClaimsPrincipalFactory.cs:36-37`). `/clients`, `/payments`, `/bookings` use the same plain form, so this may be the accepted pattern; check it with an endpoint test per role before deciding. The Blazor admin does not call these endpoints (it uses `MembershipAdminClient` in-process), so deleting them is also an option. `Visits` has no upper bound (AUD-MEMB-014).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Any tenant

### Trace IDs
AUD-MEMB-007

### Broken Invariant
None documented

### Regression Test Needed
yes

### Design sources reviewed
Design sources reviewed: docs/audit/memberships-audit.md; MembershipEndpoints.cs, FlowOSAuthorizationPolicies.cs, FlowOsUserClaimsPrincipalFactory.cs, FlowOSRoles.cs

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
