using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.TestKit;

// #2986 — the kit's own scenario collection. See the twin in FlowOS.Tests.Integration.Web for why this
// file is duplicated rather than shared: xUnit discovers a collection definition only in the assembly
// that declares it, so a definition living in the kit itself is silently invisible to both.
[CollectionDefinition(Name)]
public sealed class ScenarioCollection : ICollectionFixture<ScenarioWorld>
{
    public const string Name = "scenario-world";
}
