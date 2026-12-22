// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

public sealed record MyDevice(Guid Id, string Label, DateTimeOffset GrantedAt, DateTimeOffset LastUsedAt, bool IsThisDevice);

// ADR-0032 §5: «My devices» — the person lists their own live sessions and ends one. An id of another person's session is the same answer as an id that does
// not exist, so the list cannot be probed.
public sealed class MyDevicesHandler(IDeviceSessionRepository sessions, TimeProvider clock)
{
    public async Task<IReadOnlyList<MyDevice>> ListAsync(FirstPartyCaller caller, CancellationToken cancellationToken)
    {
        var live = await sessions.ListLiveForActorAsync(caller.ActorId, cancellationToken).ConfigureAwait(false);
        return live.Select(s => new MyDevice(s.Id, s.Label, s.GrantedAt, s.LastUsedAt, s.Id == caller.SessionId)).ToList();
    }

    public async Task<bool> EndAsync(FirstPartyCaller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await sessions.FindAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || session.ActorId != caller.ActorId)
            return false;

        session.Revoke(DeviceSessionRevokeReason.EndedByPerson, clock.GetUtcNow());
        await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await sessions.DeleteTokensOfSessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
