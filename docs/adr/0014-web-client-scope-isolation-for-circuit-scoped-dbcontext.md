# ADR-0014: Web-Client Scope Isolation for the Circuit-Scoped DbContext Hazard

- Status: Accepted
- Date: 2026-07-11
- Trace ID: TRC-ADR-0014
- Related: FlowOS#2453 (instance fix), FlowOS#2454 (this decision; closed), FlowOS#3406 (second rollout tracker; closed with three feed sources still listed), FlowOS#3586 (finished the rollout — both allowlists are now empty), FlowOS#2015 (prior, narrower instance of the same hazard class — `EntityPickerLoadGate`), ADR-0001 (modular monolith)

## Context

Every EF `DbContext` in FlowOS is registered `Scoped`. In Blazor Server, one DI scope is
the **circuit** — the lifetime of a user's live connection — so one `DbContext` instance is
shared by every component on screen for as long as the circuit lives. Blazor does not run
components on parallel threads, but their async lifecycles interleave: the moment component A
awaits a query and component B starts one before A resolves, two operations are live on one
context and EF throws `InvalidOperationException: A second operation was started on this
context instance`.

#2453 hit this for real: `/admin/settings` crashed for every Host because the page's
`AdminDisciplineGateState` gate check and its child body both called through the same
`IStudioSettingsClient` — and thus the same `PlatformDbContext` — concurrently. #2453 fixed
the *instance* (the page now holds its children back until the gate resolves); it did nothing
about the *hazard*, which is structural and reproduces on any other page where two components
do overlapping EF work through the same client. #2015 already hit an adjacent case
(`EntityPickerLoadGate`, a semaphore serializing concurrent entity-picker loads) — evidence
this class of bug recurs rather than being a one-off.

## Decision

**Web-layer `I*Client` implementations isolate each public operation in its own DI child
scope**, resolving their Application handlers/repositories from that scope instead of
constructor-injecting them (which binds them to the ambient circuit scope). Precedent for the
mechanism already exists in this codebase for background services isolating a Scoped
dependency graph from a longer-lived ambient scope (`OccurrenceTimeoutService`,
`TelegramNotificationDispatchWorker`, `TelegramProcessedUpdateCleanupService`):

```csharp
public sealed class StudioSettingsClient : IStudioSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public async Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        // ... one unit of work, one fresh DbContext, disposed at the end of this call.
    }
}
```

Each client method creates exactly one child scope for the whole operation (unit-of-work
granularity), not one per repository call — see *Rejected: `IDbContextFactory` per repository
call* below for why granularity matters here.

**Rollout is staged, first slice is `IStudioSettingsClient`** (the type that actually broke in
#2453), not a big-bang migration of all ~36 registered `I*Client` types. A regression guard
(`WebClientScopeIsolationGuardTests`, `tests/Architecture/FlowOS.Tests.Architecture/Web/`)
asserts that every *migrated* client's constructor takes no circuit-lifetime Scoped dependency
(no `*Repository`, `*Handler`, or `*DbContext` parameter) — checked against an explicit
allowlist of not-yet-migrated client names that shrinks as each is migrated. The guard goes
live immediately rather than blocking on full migration.

A staged rollout only works while someone can see what is left, so the allowlist is the ledger and
it has to be honest about two things (both corrected in #3406). First, **the tracker the file names
must be open**, or the next reader lands on a finished issue and reads the remainder as done — which
happened twice: #2454 closed with 17 clients still listed, then #3406 itself closed with three feed
sources still listed, found only by re-reading the file (#3586). Both allowlists are now empty, so the
file names no tracker at all: the guards ARE the ledger, and an empty allowlist is a fact a test enforces
rather than a claim a comment makes.

Read that completeness precisely: **every client and feed source THIS DETECTOR CAN SEE is migrated**, which
is a weaker claim than "the hazard is gone" and must not be quoted as the stronger one. Second, **the check
must recognise the hazard however it is packaged**: matching the `*Repository`/`*Handler`/`*DbContext`
suffix misses an unmigrated *client*, which is a Scoped object holding exactly those handlers behind
a name ending in `Client` — `PaymentsFeedSource` and `SpacesFeedSource` were reported clean on that
technicality while carrying the race onto the `/me/feed` ring. The detector therefore also treats an
`I<Name>` whose `<Name>` is on the allowlist as circuit-lifetime.

That rule has now been broken **three times by the same mechanism**, so it is worth stating what the
pattern is rather than patching it again. `Client` slipped past in #3440; `Query` slipped past until
#3586, where `AchievementsFeedSource` was found holding `IProEntitlementQuery` (`AddScoped` over
`ISubscriptionRepository`) on the `/me/feed` ring while the guard reported it clean — and while the ring
build three files away read that same dependency from a child scope (#3200). A name is not a lifetime,
and every fix so far had been to add one more name.

**#3587 replaces the standing prose obligation with a mechanical rule**, because asking every author to
remember to extend `IsCircuitLifetimeDependency` did not hold three times. The detector now captures the
REAL `ServiceCollection` Program.cs fills (`WebApplicationFactory<Program>`, the same technique
`ProductionServiceGraphTests` uses, #3450) and asks the real question directly: is this constructor
parameter registered `Scoped`, and does it live outside `FlowOS.Web` — i.e. is it an Application/
Infrastructure dependency (repository, handler, query, `DbContext`, whatever it is named) reached
straight from the circuit rather than composition between two already-covered Web types? No suffix list
survives this; there is nothing left to extend.

The set of types checked is derived the same way, not guessed from a name: every Scoped Web type
registered behind an interface that a `.razor` file actually `@inject`s (the shape every `I*Client`
implementation has), plus every concrete type `DefaultActiveFeedStore`'s own constructor names (the
shape every feed lens has). The `@inject` filter is what keeps the population bounded to types a
component's circuit can actually resolve — a Scoped Web-assembly interface with no `@inject` site
(`ITelegramSchedulePort`, the `IOutboxEventHandler` consumers, `IAchievementUnlockPort`/
`IPointsAwardPort`) is resolved only inside a minimal-API endpoint's per-request scope or a hosted
worker's per-tick scope, neither of which is the circuit this ADR is about.

`GamificationTriggerService` — the case that named this gap — is a direct instance of that: it is
registered Scoped and constructor-injects `IProEntitlementQuery`, but it is resolved only as a
minimal-API endpoint delegate parameter (`AttendanceEndpoints`, `BookingEndpoints`), never `@inject`ed
into a component, so it never shares a circuit's `DbContext` with anything. It is reasonedly outside the
guard now, not invisible to it — see `WebClientScopeIsolationGuardTests` for where that reasoning is
recorded next to the code it explains.

## Considered Options

- **(a-as-written) `IDbContextFactory<T>` per repository/operation call** (selected direction,
  rejected mechanism — see below).
- **(a-revised, selected) DI child-scope-per-client-method**, as decided above.
- **(b) A circuit-scoped `SemaphoreSlim` around DbContext access** (rejected as the general
  fix — turns a concurrency bug into a queue; a slow query would block the whole circuit. Kept
  as a narrow, already-shipped exception for `EntityPickerLoadGate` (#2015), not generalized).
- **(c) Keep `Scoped`, enforce discipline by test alone** (rejected as the *sole* fix — a
  cross-component race between a parent's gate check and a child's independent data call, the
  actual shape of #2453, is not something a single-file text/reflection guard can see. Retained
  as the regression guard *once the structural fix lands*, retargeted to assert the structural
  invariant — see Decision — rather than trying to detect the race pattern itself).

### Rejected: `IDbContextFactory` per repository call

The issue's original text for option (a) — "repositories take a factory, create a context per
call" — is ambiguous between two granularities, and the wrong one is a live data-loss risk, not
just a style preference. Every write handler in this codebase follows the same idiom: load an
aggregate via a repository, mutate it in memory through a domain method, then call
`SaveChangesAsync` through the *same* repository/context — relying on EF change-tracking
continuity across the whole handler, with no explicit `Attach`/`Update` call anywhere (verified:
`grep` for `Update(`/`Attach(`/`Entry(...).State` across every module's Infrastructure layer
returns no repository hits). If `IDbContextFactory` were applied at *method* granularity — a
fresh context inside `FindAsync`, another fresh one inside `SaveChangesAsync` — the mutated
entity would never be tracked by the context that calls `SaveChangesAsync`: the call succeeds,
returns success, and **persists nothing**. That is a worse failure mode than #2453's crash (a
crash is loud; this is silent). Applying `IDbContextFactory` inside repositories at all — even
at correct unit-of-work granularity — would still touch every repository across every module for
no behavioral gain over child-scope isolation at the client boundary, since the latter achieves
the same isolation with zero repository changes.

## Consequences

Positive:
- Repositories, Application handlers, and the load-mutate-`SaveChangesAsync` idiom are
  untouched — zero behavioral change to persistence semantics, zero regression risk to existing
  unit-of-work correctness.
- Matches Microsoft's own Blazor Server guidance (isolate Scoped EF work from the circuit scope)
  without adopting `IDbContextFactory` repo-wide.
- The guard test makes the migration state visible and mechanically checkable per client,
  instead of a rule that only lives in prose.

Trade-offs:
- ~36 `I*Client` types eventually need this treatment; only one migrates with this ADR. Each
  remaining migration is a small, independently shippable follow-up (remove a name from the
  guard's allowlist, convert the constructor).
- A child scope per operation means Application handlers/repositories are resolved fresh per
  call rather than once per circuit — a minor allocation cost, not a correctness concern (DI
  scope creation is cheap; this is the same cost every ASP.NET Core HTTP request already pays
  per-request).
- Full `IDbContextFactory`-in-repositories remains a possible *future*, separately-scoped ADR if
  profiling ever shows client-boundary isolation insufficient (e.g. a streaming/long-poll
  scenario needing isolation shorter than one client-method call) — not committed to here.
