// SPDX-License-Identifier: Apache-2.0
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Relationships.Domain;

[CollectionDefinition(Name)]
public sealed class RelationshipsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "relationships-postgres";
}
