// SPDX-License-Identifier: Apache-2.0
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it.
[CollectionDefinition(Name)]
public sealed class NotificationsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "notifications-postgres";
}
