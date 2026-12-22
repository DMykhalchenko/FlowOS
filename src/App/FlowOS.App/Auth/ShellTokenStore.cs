// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

// The tokens of the signed-in person, in the secret store and nowhere else (ADR-0032: the refresh token is the asset a thief wants). A value that cannot be read back — the device
// restored from a backup, a key lost with a changed lock screen, a value cut short — reads as «signed out» and is dropped, never as an error the person cannot get out of.
internal sealed class ShellTokenStore(IShellSecretStore secrets) : IFirstPartyTokenStore
{
    private const string Key = "flowos.tokens";

    public async Task<FirstPartyTokens?> ReadAsync(CancellationToken cancellationToken)
    {
        string? raw;
        try
        {
            raw = await secrets.GetAsync(Key).ConfigureAwait(false);
        }
        catch (Exception)
        {
            secrets.Remove(Key);
            return null;
        }

        if (raw is null)
            return null;

        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(raw);
            if (stored is { Access.Length: > 0, Refresh.Length: > 0 })
                return new FirstPartyTokens(stored.Access, stored.Refresh, stored.ExpiresAtUtc);
        }
        catch (JsonException)
        {
        }

        secrets.Remove(Key);
        return null;
    }

    public Task WriteAsync(FirstPartyTokens tokens, CancellationToken cancellationToken) =>
        secrets.SetAsync(Key, JsonSerializer.Serialize(new Stored(tokens.AccessToken, tokens.RefreshToken, tokens.AccessExpiresAtUtc)));

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        secrets.Remove(Key);
        return Task.CompletedTask;
    }

    private sealed record Stored(string Access, string Refresh, DateTimeOffset ExpiresAtUtc);
}
