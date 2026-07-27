using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// Each container-backed outbox suite keeps its OWN isolated database (its own IClassFixture<OutboxFixture>,
// its own Postgres container) — the drain suites assert exact pending-message counts, so they cannot share
// one outbox table. What they must NOT do is build their EF models concurrently: parallel first-time model
// creation of the same DbContext type (CrmDbContext, OutboxDbContext, …) races EF Core's lazy model
// finalization and throws "The model must be finalized and its runtime dependencies must be initialized
// before 'GetRelationalModel' can be used" — intermittently red on unrelated PRs (flowos-ops#804).
//
// This collection groups those suites so xUnit runs them serially (DisableParallelization) without sharing a
// fixture: the concurrency that triggers the race is gone, each suite still gets its own isolated database.
// The pure-logic OutboxMessageTests is deliberately NOT in the collection — it builds no model and stays free.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OutboxContainerCollection
{
    public const string Name = "Outbox Container";
}
