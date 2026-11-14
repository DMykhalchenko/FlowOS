// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// Hands out a usable access token for a connection, refreshing it when it is about to expire. Zoom rotates the
// refresh token on every refresh, so two refreshes racing on one connection would make the second fail with an
// invalid grant and look like a revocation; the handlers that use this are per-request and one person's creates
// are serial in practice — if that stops being true, serialise per connection here before anything else.
public sealed class ZoomAccessTokenProvider
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    private readonly IZoomApiClient _api;
    private readonly IZoomConnectionRepository _connections;
    private readonly IPersonCredentialEncryptionService _encryption;

    public ZoomAccessTokenProvider(IZoomApiClient api, IZoomConnectionRepository connections, IPersonCredentialEncryptionService encryption)
    {
        _api = api;
        _connections = connections;
        _encryption = encryption;
    }

    public async Task<string> GetAsync(ZoomConnection connection, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!connection.IsConnected)
            throw new InvalidOperationException(connection.Status == ZoomConnectionStatus.Revoked ? ZoomErrors.ConnectionRevoked : ZoomErrors.NotConnected);

        ZoomTokens tokens;
        try
        {
            if (connection.AccessTokenExpiresAt is { } expiresAt && expiresAt - now > RefreshMargin)
                return _encryption.Decrypt(connection.AccessTokenRef!, connection.ActorId);

            tokens = await _api.RefreshAsync(_encryption.Decrypt(connection.RefreshTokenRef!, connection.ActorId), cancellationToken).ConfigureAwait(false);
        }
        catch (ZoomApiException ex) when (ex.Failure == ZoomApiFailure.Unauthorized)
        {
            await RevokeAsync(connection, now, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(ZoomErrors.ConnectionRevoked, ex);
        }
        catch (CryptographicException ex)
        {
            // The stored token cannot be read (the key ring was replaced or lost): it is as good as revoked — the person connects again, and nothing is retried against an unreadable credential.
            await RevokeAsync(connection, now, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(ZoomErrors.ConnectionRevoked, ex);
        }

        connection.RotateCredential(
            _encryption.Encrypt(tokens.AccessToken, connection.ActorId),
            _encryption.Encrypt(tokens.RefreshToken, connection.ActorId),
            now.AddSeconds(tokens.ExpiresInSeconds),
            now);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return tokens.AccessToken;
    }

    // Zoom refused a token it had issued: the tokens are deleted and the person has to connect again.
    public async Task RevokeAsync(ZoomConnection connection, DateTimeOffset now, CancellationToken cancellationToken)
    {
        connection.Revoke(now);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
