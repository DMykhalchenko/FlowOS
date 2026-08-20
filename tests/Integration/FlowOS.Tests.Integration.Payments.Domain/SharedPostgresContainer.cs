// #4236 — this project's own copy of SharedPostgresContainer was one of three identical copies
// (Migrations, Payments.Domain, ContentHub) that could drift apart. The real implementation now lives
// once in FlowOS.Tests.TestKit.SharedPostgresContainer (reuse-enabled, so it collapses to the SAME
// physical container across every project that asks for it, not just within this one) — this alias
// keeps every consumer file in this project unchanged (`SharedPostgresContainer` still resolves here).
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it — same reason
// FlowOS.Tests.Integration.Migrations declares its own rather than sharing one from a test kit.
[CollectionDefinition(Name)]
public sealed class PaymentsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "payments-postgres";
}
