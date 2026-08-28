// SPDX-License-Identifier: Apache-2.0
global using SharedPostgresContainer = FlowOS.Tests.TestKit.SharedPostgresContainer;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it, which is why each
// container-backed project declares its own rather than sharing one from the test kit.
[CollectionDefinition(Name)]
public sealed class PlatformPrivacyPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "platform-privacy-postgres";
}
