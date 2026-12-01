# Fast architecture guards — `./dev.ps1 guards`

Trace ID: TRC-PROC-FAST-GUARDS-001

A subset of the Architecture project that answers in seconds, for the moment after a commit and before the PR. It exists because the whole project is
the slow part of a pre-PR check: measured 2026-11-28 on a 4-core agent host (flowos-ops#3198), one session ran it about eight times at 2 min 15 s each.

## What it is, measured

| Run (same host, same checkout) | Tests | Wall time |
|---|---|---|
| The whole Architecture project, built, `--no-build` | 1627 | 2 min 16 s |
| `./dev.ps1 guards`, test project fresh | 126 (18 classes) | 24 s |
| `./dev.ps1 guards`, test project missing or older than its sources | 126 | 80 s (52 s to build only that project, no rebuild of `src`) |

The list is `tests/Architecture/FlowOS.Tests.Architecture/FastGuards.txt`, one class name per line. `FastGuardsListTests` holds it to three claims: each name is a class of the
project, none reflects over the built application, and this document names every one.

**A green `guards` is not a green project.** It is for the guards a reader can name in advance and a text read answers. Run the whole project once, right before opening the PR
(`dotnet test tests/Architecture/FlowOS.Tests.Architecture`), or leave that to CI.

## Covered — they read source text, never the built application

| Class | What it holds |
|---|---|
| `ListReadOrderGuardTests` | a new `ToListAsync` has an order or an `order-free:` reason (ratchet baseline) |
| `OrphanedHandlerGuardTests` | a handler is registered, or listed as a known orphan |
| `WallClockReadGuardTests` | no new direct `DateTime(Offset).UtcNow/Now/Today` (ratchet baseline) |
| `UnguardedJsImportGuardTests` | no new direct `JS.InvokeAsync<IJSObjectReference>("import", …)` in `src/Web`; use `OptionalJsModule.ImportAsync` (ratchet baseline, #8103) |
| `AnonymousAccountDoorsCarryARateLimitTests` | an anonymous account door carries a rate limit |
| `EveryClassEditConcludesGuardTests` | a class edit ends in a conclusion step |
| `LicenseHeaderBoundaryGuardTests` | the SPDX line matches the licence of the directory |
| `EditorConfigLineEndingTests` | line endings follow `.editorconfig` |
| `PageSpecRouteGuardTests` | page routes and their specs agree |
| `NavTargetsResolveToPagesGuardTests` | a navigation target resolves to a page |
| `DockKeyLimitGuardTests` | the dock key limit |
| `MigrationSqlDoesNotCrossModuleSchemaGuardTests` | migration SQL stays inside its module's schema |
| `ScheduleSlotCreationSitesGuardTests` | the places a `ScheduleSlot` is created |
| `ClientOriginCallSiteCensusTests` | the census of client-origin call sites |
| `DecisionLogIdGuardTests` | decision log ids |
| `DocsInternalLinkGuardTests` | internal links in docs resolve |
| `FontAttributionGuardTests` | font attribution is present |
| `ProjectDependencyRulesTests` | project references respect the module boundary |
| `NuGetSourceShieldTests` | NuGet sources are the allowed ones |

## Not covered — read this before trusting a green

- **The guards that reflect over the built application or build its DI container.** They answer from the compiled build, so they need it fresh and are slow, which is why they are
  not here. Among them: `HandlerScopeGuardTests` (the handler lifetimes — a new handler without a `HandlerScopeAllowlist.txt` line is found only here),
  `WebClientScopeIsolationGuardTests`, `TenantOwnershipCoverageTests`, `TenantIsolationEnforcementTests`, `PlatformScopeRatificationGuardTests`,
  `PlatformScopeInvariantTests`, `PlatformGlobalScopeTests`, `MembershipGrantCoversEverySettlementEventTests` and the other settlement and outcome coverage guards,
  `PaymentOutcomeConsumerCensusTests`, `DomainEventOutboxGuardTests`, `DomainErrorLocalizerTests`, `DomainErrorHttpStatusTableTests`,
  `StudentFacingReadModelsCarryNoOtherPersonGuardTests`, `MigrationsAreAppliedForEveryRegisteredContextTests`, `EveryMigrationHasDesignerGuardTests` and about thirty more
  (the reflecting classes of the project: `grep -rlE "Assembly\.|typeof\(|GetTypes\(\)|ServiceCollection" tests/Architecture --include=*.cs`).
- **The text-reading guards that are not on the list** — the docs, UI-canon and copy guards, the migration-header and clock-baseline checks of other files. They read text too, but
  are not the ones a pre-PR check has been seen to need; adding one is a line in `FastGuards.txt` and in the table above.
- **Anything the strict build finds** (`-p:FlowOsStrictWarnings=true`), the Component and Unit projects, and the integration suites.
- **A guard that reads a file you have not saved** reads the working tree: it answers for what is on disk, not for the staged diff.

## When

After `git commit`, before `git push`: the `stage-hint` after a commit names this command. Before the PR opens, run the whole Architecture project once.
