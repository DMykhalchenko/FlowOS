// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

/// <summary>The classes of a person whose «Як пройшло?» is still open, sealed inside the window asked for.</summary>
public interface ITrustReflectionSource
{
    Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to);
}
