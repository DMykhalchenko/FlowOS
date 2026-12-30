// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Feed;

/// <summary>#13836 — «Наступне заняття» for a caller that is not the web's own feed: the same offer, already without the ones the person has hidden.</summary>
public interface INextClassClient
{
    /// <summary>Null when there is nothing to offer, the offer is hidden, or the feature is off.</summary>
    Task<NextClass?> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>Hides the offer that follows this attended class, on every device of the person. An offer that is not theirs or is no longer made is left alone.</summary>
    Task HideAsync(PlatformActorId actor, Guid afterSlotId, CancellationToken cancellationToken);
}
