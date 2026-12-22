// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.DeviceSessions;

internal sealed class DeviceSessionRepository(PlatformDbContext db) : IDeviceSessionRepository
{
    public Task<FirstPartyToken?> FindTokenByHashAsync(string hash, CancellationToken cancellationToken)
        => db.Set<FirstPartyToken>().FirstOrDefaultAsync(t => t.Hash == hash, cancellationToken);

    public Task<DeviceSession?> FindAsync(Guid sessionId, CancellationToken cancellationToken)
        => db.Set<DeviceSession>().FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

    public async Task<IReadOnlyList<DeviceSession>> ListLiveForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await db.Set<DeviceSession>()
            .Where(s => s.ActorId == actorId && s.RevokedAt == null)
            .OrderByDescending(s => s.LastUsedAt)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(DeviceSession session, FirstPartyTokenPair tokens, CancellationToken cancellationToken)
    {
        await db.Set<DeviceSession>().AddAsync(session, cancellationToken).ConfigureAwait(false);
        await AddTokensAsync(tokens, cancellationToken).ConfigureAwait(false);
    }

    public async Task AddTokensAsync(FirstPartyTokenPair tokens, CancellationToken cancellationToken)
        => await db.Set<FirstPartyToken>().AddRangeAsync([tokens.Access, tokens.Refresh], cancellationToken).ConfigureAwait(false);

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public Task<int> DeleteTokensOfSessionAsync(Guid sessionId, CancellationToken cancellationToken)
        => db.Set<FirstPartyToken>().Where(t => t.SessionId == sessionId).ExecuteDeleteAsync(cancellationToken);

    public async Task<int> DeleteAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await db.Set<FirstPartyToken>().Where(t => t.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return await db.Set<DeviceSession>().Where(s => s.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
