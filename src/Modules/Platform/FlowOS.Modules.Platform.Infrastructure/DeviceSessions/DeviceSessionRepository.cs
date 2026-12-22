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
        await db.Set<FirstPartyAuthorizationCode>().Where(c => c.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Set<FirstPartyToken>().Where(t => t.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return await db.Set<DeviceSession>().Where(s => s.ActorId == actorId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<FirstPartyAuthorizationCode?> FindCodeByHashAsync(string hash, CancellationToken cancellationToken)
        => db.Set<FirstPartyAuthorizationCode>().FirstOrDefaultAsync(c => c.Hash == hash, cancellationToken);

    public async Task AddCodeAsync(FirstPartyAuthorizationCode code, CancellationToken cancellationToken)
        => await db.Set<FirstPartyAuthorizationCode>().AddAsync(code, cancellationToken).ConfigureAwait(false);

    public async Task RevokeAfterLostRaceAsync(Guid sessionId, DeviceSessionRevokeReason reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var session = await db.Set<DeviceSession>().FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null)
            return;

        session.Revoke(reason, now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await DeleteTokensOfSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
    }

    public Task<int> DeleteCodesExpiredBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => db.Set<FirstPartyAuthorizationCode>().Where(c => c.ExpiresAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}
