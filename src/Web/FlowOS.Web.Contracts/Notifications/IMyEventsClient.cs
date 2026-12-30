// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Notifications;

/// <summary>«Події» of one person, newest first, ready to be drawn (#13850).</summary>
public interface IMyEventsClient
{
    Task<IReadOnlyList<MyEvent>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>The number on the bell: events not read yet.</summary>
    Task<int> CountNewAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task ReadAllAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task ReadAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken);

    Task HideAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken);
}
