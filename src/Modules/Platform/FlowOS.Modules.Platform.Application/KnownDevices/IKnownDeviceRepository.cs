// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.KnownDevices;

public interface IKnownDeviceRepository
{
    Task<KnownDevice?> FindAsync(PlatformActorId actorId, string deviceHash, CancellationToken cancellationToken);

    Task<bool> AnyAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(KnownDevice device, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Deletes every row whose last_seen is at or before <paramref name="cutoff"/>; returns how many.</summary>
    Task<int> DeleteLastSeenAtOrBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    /// <summary>Deletes every device of one person (the account was deleted); returns how many.</summary>
    Task<int> DeleteAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
