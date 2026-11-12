// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Ports;

public interface IPractitionerInstagramConnectionRepository
{
    /// <summary>The person's connection, connected or not — one per person.</summary>
    Task<PractitionerInstagramConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>The live connection of an Instagram account, whoever holds it.</summary>
    Task<PractitionerInstagramConnection?> FindConnectedByInstagramUserIdAsync(string instagramUserId, CancellationToken cancellationToken);

    Task AddAsync(PractitionerInstagramConnection connection, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
