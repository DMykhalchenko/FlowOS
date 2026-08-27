// #4236 — this project's own copy of SharedPostgresContainer was one of several near-identical copies
// across integration-test projects. The real implementation lives once in
// FlowOS.Tests.TestKit.SharedPostgresContainer (reuse-enabled, so it collapses to the SAME physical
// container across every project that asks for it) — this alias keeps every consumer file in this
// project unchanged.
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it.
[CollectionDefinition(Name)]
public sealed class TelegramPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "telegram-postgres";
}
