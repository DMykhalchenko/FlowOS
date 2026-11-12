// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

internal sealed class PractitionerInstagramConnectionRepository : IPractitionerInstagramConnectionRepository
{
    private readonly MessengerDbContext _context;

    public PractitionerInstagramConnectionRepository(MessengerDbContext context) => _context = context;

    public Task<PractitionerInstagramConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        _context.PractitionerInstagramConnections.FirstOrDefaultAsync(c => c.ActorId == actorId, cancellationToken);

    public Task<PractitionerInstagramConnection?> FindConnectedByInstagramUserIdAsync(string instagramUserId, CancellationToken cancellationToken) =>
        _context.PractitionerInstagramConnections.FirstOrDefaultAsync(
            c => c.InstagramUserId == instagramUserId && c.Status == PractitionerInstagramConnectionStatus.Connected, cancellationToken);

    public async Task AddAsync(PractitionerInstagramConnection connection, CancellationToken cancellationToken) =>
        await _context.PractitionerInstagramConnections.AddAsync(connection, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);
}
