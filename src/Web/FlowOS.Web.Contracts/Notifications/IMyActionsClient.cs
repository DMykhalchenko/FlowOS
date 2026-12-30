// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Notifications;

/// <summary>«Потребує дії» of one person, in the order it is drawn (#13856).</summary>
public interface IMyActionsClient
{
    Task<IReadOnlyList<MyAction>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
