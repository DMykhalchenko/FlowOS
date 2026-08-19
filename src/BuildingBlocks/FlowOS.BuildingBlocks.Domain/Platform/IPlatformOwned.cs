// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// Marker for aggregates that are platform-scoped — they belong to an actor on the
/// platform, not to any tenant. Implementing types must NOT carry a TenantId.
/// Enforced by PlatformScopeInvariantTests.
/// </summary>
public interface IPlatformOwned
{
    PlatformActorId ActorId { get; }
}
