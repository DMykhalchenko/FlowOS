// SPDX-License-Identifier: Apache-2.0
// #4236 — the real implementation lives once in FlowOS.Tests.TestKit.SharedPostgresContainer
// (reuse-enabled, so it collapses to the SAME physical container across every project that asks for
// it); this alias keeps consumer files in this project referring to the short name.
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.LearningPaths.Domain;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it — same reason every
// other container-backed project (Payments.Domain, Leasing.Domain, ...) declares its own.
[CollectionDefinition(Name)]
public sealed class LearningPathsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "learning-paths-postgres";
}
