// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Notifications;

// #7371, DEC-273 — the person's own «Показувати відлік за»: how near a class must be for «Актуальне» to count it down.
public interface ICountdownClient
{
    Task<CountdownThreshold> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SetAsync(PlatformActorId actorId, CountdownThreshold threshold, CancellationToken cancellationToken);
}
