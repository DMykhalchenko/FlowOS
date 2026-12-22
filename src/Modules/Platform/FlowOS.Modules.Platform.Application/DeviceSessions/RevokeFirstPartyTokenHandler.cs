// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §5 and RFC 7009: sign-out in the shell. Whichever of its tokens is presented, the whole session ends. Idempotent and silent about
// what it found: an unknown token, another client's token and an already-revoked session all answer as success.
public sealed class RevokeFirstPartyTokenHandler(IFirstPartyClientRegistry clients, IDeviceSessionRepository sessions, TimeProvider clock)
{
    /// <summary>False only when the client itself is not one of ours.</summary>
    public async Task<bool> RevokeAsync(string clientId, string token, CancellationToken cancellationToken)
    {
        if (!clients.IsClient(clientId))
            return false;
        if (string.IsNullOrWhiteSpace(token))
            return true;

        var found = await sessions.FindTokenByHashAsync(FirstPartySecret.HashOf(token), cancellationToken).ConfigureAwait(false);
        var session = found is null ? null : await sessions.FindAsync(found.SessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || !string.Equals(session.ClientId, clientId, StringComparison.Ordinal))
            return true;

        session.Revoke(DeviceSessionRevokeReason.SignedOut, clock.GetUtcNow());
        await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await sessions.DeleteTokensOfSessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
