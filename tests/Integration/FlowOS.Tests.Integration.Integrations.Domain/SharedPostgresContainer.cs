// SPDX-License-Identifier: Apache-2.0
// The real implementation lives once in FlowOS.Tests.TestKit.SharedPostgresContainer (reuse-enabled, so it
// collapses to the SAME physical container across every project that asks for it); this alias keeps the
// consumer files in this project short, exactly as FlowOS.Tests.Integration.Payments.Domain does.
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it.
[CollectionDefinition(Name)]
public sealed class IntegrationsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "integrations-postgres";
}
