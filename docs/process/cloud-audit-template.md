# Cloud module audit — MODULE (issue ISSUE)

Environment facts and prohibitions: see docs/process/cloud-agents.md. In short: do NOT run
`activate.ps1`, `flowos`, `gh issue`, `gh pr`; do NOT attach other repositories; REST via `gh api` is fine.
Build with `pwsh -c "./dev.ps1 fast"`, test with `./dev.ps1 test`. Do not run `./dev.ps1 ci` in cloud
(9 lint steps need blocked hosts); `ci` runs locally and in GitHub CI.
Verify every path before citing it; docs may be stale. State in the report which tools were present at
session start (`scripts/cloud/setup.sh` prints them). Check the final exit code in the log, not the wrapper.

## Rules
Read-only through the report; evidence (path:line) for every finding; no production code changes;
no features, abstractions or error handling beyond what the task requires; domain unit tests synchronous with no mocking frameworks; no commented-out code;
every domain error is InvalidOperationException with a dot-namespaced key; ITenantOwned everywhere.
Test layout: tests/Unit/FlowOS.Tests.Unit.<Module>.{Domain,Application}/.

## Stage 0–1 — Discovery + traceability matrix
Read the invariants and context-map docs, the module source and its tests. Matrix columns:
Invariant (doc ref) | Enforced where (path:line) | Error key | Test(s) | Status
Status: covered | enforced-untested | not-enforced | undocumented-enforced | ambiguous.
Verify ITenantOwned on every aggregate/entity.

## Stage 2 — Audit (categories only)
1. Anonymise/erase-in-place vs unique indexes: does an anonymised value collide with a unique key?
   Does erase clear ALL personal data (notes, free text, projections, outbox events)?
2. DB constraints that never become domain errors: is every documented error key actually thrown?
   What does the caller see on each unique/FK violation?
3. Guards enforced only in Application/Infrastructure that belong in the aggregate (rules checked
   at one entry point but not at the one that matters).
4. Boundaries: cross-module references; Web using DbContext or internals outside the composition
   root (report per file and layer; Web → Application is by design).
5. Dead code (prove zero references), test hygiene (async/mocks in domain tests, tests that assert
   nothing), docs drift (including stale names).
6. Money modules only: amounts in kopecks, currency, refund ≤ paid, idempotency, status transitions.
7. States declared but not reachable: for every status/enum value and every "until X"/"while X"
   invariant, name the production transition and its caller (path:line), or report the gap
   (e.g. an expiry method called only from tests, a Suspend with no Resume).
Severity: S1 breaks an invariant/tenancy/boundary · S2 real debt with concrete cost · S3 cosmetic/doc.

## Verify before reporting
For every S1/S2 finding that can be reproduced, write a failing reproduction test on
`fix/<module>-repro-tests-ISSUE` (domain level first; integration with Testcontainers when needed;
start Docker via the SessionStart hook or `dockerd > /tmp/dockerd.log 2>&1 &`). Mark them
expected-failing clearly; never skip or delete them. Findings not reproduced are reported as unverified.

## Deliverables (push branches, open NO PRs)
1. `chore/audit-<module>-ISSUE`: docs/audit/<module>-audit.md (summary counts, matrix, findings
   AUD-<MOD>-NNN with proposed action, calibration notes: files read, effort, false-positive risks).
2. docs/audit/<module>-issues.md: final issue bodies per docs/process requirements, ready to create
   locally. Priorities are proposals; Danylo decides.

## ⛔ STOP 1
Print summary, proposed issues, reproduction results. Wait for decisions before Stage 4.

## Stage 4 — Close test gaps (enforced-untested rows only)
Branch `task/<module>-test-gaps-ISSUE`. Domain-level, synchronous, no fakes; assert exact error keys.
Verify each new guard test by temporarily removing the guard locally and confirming it fails, then
restore. Run `./dev.ps1 fast` before each commit and `./dev.ps1 test` at the end. No production code.

## ⛔ STOP 2
Report: baseline, reproduction results, tests added per invariant, what could not run in cloud
and why, and a recommendation for the next module.
