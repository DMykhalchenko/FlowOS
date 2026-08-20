// #4236 — this project's own copy of SharedPostgresContainer was one of three identical copies
// (Migrations, Payments.Domain, ContentHub) that could drift apart. The real implementation now lives
// once in FlowOS.Tests.TestKit.SharedPostgresContainer (reuse-enabled, so it collapses to the SAME
// physical container across every project that asks for it, not just within this one) — this alias
// keeps every consumer file in this project unchanged (`SharedPostgresContainer` still resolves here).
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it — same reason
// FlowOS.Tests.Integration.Web/ScenarioCollection.cs exists per-assembly rather than once in a shared kit.
[CollectionDefinition(Name)]
public sealed class MigrationsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "migrations-postgres";
}
