// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.WhatsNew;

// «Що нового» for a screen with no server behind it (#13970).
public interface IMyWhatsNewClient
{
    /// <summary>Reads and marks nothing: the day of the last visit is of the visit before this one.</summary>
    Task<MyWhatsNew> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task MarkViewedAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
