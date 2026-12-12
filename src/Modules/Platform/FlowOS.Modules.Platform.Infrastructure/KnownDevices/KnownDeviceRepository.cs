// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.KnownDevices;

internal sealed class KnownDeviceRepository(PlatformDbContext db) : IKnownDeviceRepository
{
    public Task<KnownDevice?> FindAsync(PlatformActorId actorId, string deviceHash, CancellationToken cancellationToken)
        => db.Set<KnownDevice>().FirstOrDefaultAsync(d => d.ActorId == actorId && d.DeviceHash == deviceHash, cancellationToken);

    public Task<bool> AnyAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => db.Set<KnownDevice>().AnyAsync(d => d.ActorId == actorId, cancellationToken);

    public async Task AddAsync(KnownDevice device, CancellationToken cancellationToken)
        => await db.Set<KnownDevice>().AddAsync(device, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public Task<int> DeleteLastSeenAtOrBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => db.Set<KnownDevice>().Where(d => d.LastSeenAt <= cutoff).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => db.Set<KnownDevice>().Where(d => d.ActorId == actorId).ExecuteDeleteAsync(cancellationToken);
}
