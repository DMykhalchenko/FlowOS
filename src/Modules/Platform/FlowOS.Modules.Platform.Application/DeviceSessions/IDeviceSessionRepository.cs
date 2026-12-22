// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 — the store of a person's native-shell sessions and their tokens. A token is looked up by the hash of the value the shell presents,
// never by the value.
public interface IDeviceSessionRepository
{
    Task<FirstPartyToken?> FindTokenByHashAsync(string hash, CancellationToken cancellationToken);

    Task<DeviceSession?> FindAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The sessions of one person that have not been revoked, newest use first — the «My devices» list.</summary>
    Task<IReadOnlyList<DeviceSession>> ListLiveForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>A new session with the first pair of tokens.</summary>
    Task AddAsync(DeviceSession session, FirstPartyTokenPair tokens, CancellationToken cancellationToken);

    /// <summary>The pair a refresh issued; the spent refresh token is saved with the session by <see cref="SaveChangesAsync"/>.</summary>
    Task AddTokensAsync(FirstPartyTokenPair tokens, CancellationToken cancellationToken);

    /// <summary>
    /// Saves what the session and the tokens changed. Returns false when another request spent the same refresh token between our read and our save
    /// (the row version differs): the loser must be treated as a reuse of a spent token, never as a second grant.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Removes the token rows of one session (it was revoked, so no token of it may work); the session row stays for the audit trail.</summary>
    Task<int> DeleteTokensOfSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Removes every token and every session of one person (the account was deleted); returns how many sessions.</summary>
    Task<int> DeleteAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<FirstPartyAuthorizationCode?> FindCodeByHashAsync(string hash, CancellationToken cancellationToken);

    Task AddCodeAsync(FirstPartyAuthorizationCode code, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a session whose changes could not be saved (the refresh race was lost): drops what the context tracked, reloads the session, revokes it
    /// and removes its tokens. The reason is stored with the revocation.
    /// </summary>
    Task RevokeAfterLostRaceAsync(Guid sessionId, DeviceSessionRevokeReason reason, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes the codes that expired before <paramref name="cutoff"/>; returns how many.</summary>
    Task<int> DeleteCodesExpiredBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
