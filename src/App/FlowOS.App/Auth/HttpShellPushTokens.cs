// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

internal sealed class HttpShellPushTokens(HttpClient http) : IShellPushTokens
{
    private static readonly Uri Route = new("/api/me/push-token", UriKind.Relative);

    public async Task PutAsync(string provider, string token, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync(Route, new { provider, token }, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(Route, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }
}
