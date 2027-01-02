// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

internal sealed class HttpShellMe(HttpClient http) : IShellMe
{
    public async Task<ShellMe> ReadAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(new Uri("/api/me", UriKind.Relative), cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
        return new ShellMe(body.RootElement.GetProperty("actor_id").GetGuid(), body.RootElement.GetProperty("device_id").GetGuid(),
            body.RootElement.TryGetProperty("saved_schedule", out var saved) && saved.ValueKind == JsonValueKind.True);
    }
}
