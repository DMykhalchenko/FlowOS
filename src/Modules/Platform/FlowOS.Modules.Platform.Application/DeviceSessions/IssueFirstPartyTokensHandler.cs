// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §3-5: the two grants of the token endpoint. A public client: no secret, so the PKCE verifier and the exact redirect address are what
// prove the caller is the one that asked.
public sealed class IssueFirstPartyTokensHandler(
    IFirstPartyClientRegistry clients, IFirstPartyAccountReader accounts, IDeviceSessionRepository sessions, TimeProvider clock)
{
    public const int MaxDeviceIdLength = 128;

    public async Task<FirstPartyTokenOutcome> ExchangeCodeAsync(
        string clientId, string code, string redirectUri, string codeVerifier, string deviceId, string deviceLabel, CancellationToken cancellationToken)
    {
        if (!clients.IsClient(clientId))
            return FirstPartyTokenOutcome.InvalidClient;
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > MaxDeviceIdLength)
            return FirstPartyTokenOutcome.InvalidGrant;

        var found = await sessions.FindCodeByHashAsync(FirstPartySecret.HashOf(code), cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (found is null || !found.TryRedeem(clientId, redirectUri, codeVerifier, now))
            return FirstPartyTokenOutcome.InvalidGrant;

        var account = await accounts.ReadAsync(found.ActorId, cancellationToken).ConfigureAwait(false);
        if (account is not { MaySignIn: true } || !string.Equals(account.SecurityStamp, found.SecurityStamp, StringComparison.Ordinal))
            return FirstPartyTokenOutcome.InvalidGrant;

        var (session, tokens) = DeviceSession.Grant(found.ActorId, clientId, deviceId, deviceLabel, account.SecurityStamp, now);
        await sessions.AddAsync(session, tokens, cancellationToken).ConfigureAwait(false);

        // The code's use and the new session are one save: of two requests redeeming the same code, the row version lets exactly one through.
        return await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false)
            ? FirstPartyTokenOutcome.Issued(FirstPartyIssuedTokens.From(tokens))
            : FirstPartyTokenOutcome.InvalidGrant;
    }

    public async Task<FirstPartyTokenOutcome> RefreshAsync(string clientId, string refreshToken, CancellationToken cancellationToken)
    {
        if (!clients.IsClient(clientId))
            return FirstPartyTokenOutcome.InvalidClient;
        if (string.IsNullOrWhiteSpace(refreshToken))
            return FirstPartyTokenOutcome.InvalidGrant;

        var token = await sessions.FindTokenByHashAsync(FirstPartySecret.HashOf(refreshToken), cancellationToken).ConfigureAwait(false);
        if (token is not { Kind: FirstPartyTokenKind.Refresh })
            return FirstPartyTokenOutcome.InvalidGrant;

        var session = await sessions.FindAsync(token.SessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || !string.Equals(session.ClientId, clientId, StringComparison.Ordinal))
            return FirstPartyTokenOutcome.InvalidGrant;

        // A locked or deleted account has no stamp to match: the session ends as it does for a changed password.
        var account = await accounts.ReadAsync(session.ActorId, cancellationToken).ConfigureAwait(false);
        var stamp = account is { MaySignIn: true } ? account.SecurityStamp : string.Empty;
        var now = clock.GetUtcNow();
        var (check, pair) = session.Refresh(token, stamp, now);

        if (check is FirstPartyTokenCheck.Valid)
        {
            await sessions.AddTokensAsync(pair!, cancellationToken).ConfigureAwait(false);
            if (await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
                return FirstPartyTokenOutcome.Issued(FirstPartyIssuedTokens.From(pair!));

            // Another request spent the same token between our read and our save: it is a reuse, and the session goes.
            await sessions.RevokeAfterLostRaceAsync(session.Id, DeviceSessionRevokeReason.RefreshReused, now, cancellationToken).ConfigureAwait(false);
            return FirstPartyTokenOutcome.InvalidGrant;
        }

        if (session.IsRevoked)
        {
            await sessions.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await sessions.DeleteTokensOfSessionAsync(session.Id, cancellationToken).ConfigureAwait(false);
        }

        return FirstPartyTokenOutcome.InvalidGrant;
    }
}
