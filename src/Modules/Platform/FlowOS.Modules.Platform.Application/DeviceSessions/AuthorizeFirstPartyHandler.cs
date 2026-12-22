// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §1-2: the person is already signed in on the web; the system browser asks for a code to carry back to the shell. The code is bound to
// the account's stamp as it is now, so a code made before a password change is worth nothing after it.
public sealed class AuthorizeFirstPartyHandler(
    IFirstPartyClientRegistry clients, IFirstPartyAccountReader accounts, IDeviceSessionRepository sessions, TimeProvider clock)
{
    /// <summary>The plain code to put in the redirect, or null when the request is refused (the caller shows no reason).</summary>
    public async Task<string?> AuthorizeAsync(
        PlatformActorId actorId, string clientId, string redirectUri, string codeChallenge, CancellationToken cancellationToken)
    {
        if (!clients.IsRegistered(clientId, redirectUri) || codeChallenge?.Length != FirstPartyAuthorizationCode.ChallengeLength)
            return null;

        var account = await accounts.ReadAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (account is not { MaySignIn: true })
            return null;

        var (code, value) = FirstPartyAuthorizationCode.Issue(actorId, clientId, redirectUri, codeChallenge, account.SecurityStamp, clock.GetUtcNow());
        await sessions.AddCodeAsync(code, cancellationToken).ConfigureAwait(false);
        await sessions.DeleteCodesExpiredBeforeAsync(clock.GetUtcNow() - TimeSpan.FromMinutes(10), cancellationToken).ConfigureAwait(false);
        return await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false) ? value : null;
    }
}
