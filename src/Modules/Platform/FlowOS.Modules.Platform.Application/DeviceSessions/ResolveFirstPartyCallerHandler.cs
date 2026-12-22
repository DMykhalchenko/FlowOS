// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §5: every request of the shell. The token is looked up by its hash, and the session, its stamp and the account are read on each call, so a changed
// password, a locked or deleted account or a revoked device stops the next request — nothing is cached.
public sealed class ResolveFirstPartyCallerHandler(IDeviceSessionRepository sessions, IFirstPartyAccountReader accounts, TimeProvider clock)
{
    private static readonly TimeSpan LastUsedGranularity = TimeSpan.FromMinutes(1);

    public async Task<FirstPartyCaller?> HandleAsync(string presented, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(presented) || !presented.StartsWith(FirstPartySecret.AccessPrefix, StringComparison.Ordinal))
            return null;

        var token = await sessions.FindTokenByHashAsync(FirstPartySecret.HashOf(presented), cancellationToken).ConfigureAwait(false);
        if (token is not { Kind: FirstPartyTokenKind.Access })
            return null;

        var session = await sessions.FindAsync(token.SessionId, cancellationToken).ConfigureAwait(false);
        if (session is null)
            return null;

        var account = await accounts.ReadAsync(session.ActorId, cancellationToken).ConfigureAwait(false);
        var stamp = account is { MaySignIn: true } ? account.SecurityStamp : string.Empty;
        var now = clock.GetUtcNow();
        var lastUsed = session.LastUsedAt;
        if (session.CheckAccess(token, stamp, now) is not FirstPartyTokenCheck.Valid)
            return null;

        // «Last used» is shown in «My devices»; a write on every request of a busy shell would buy nothing, so it moves at most once a minute.
        if (now - lastUsed >= LastUsedGranularity)
            await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new FirstPartyCaller(session.ActorId, session.Id);
    }
}
