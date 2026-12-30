// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Notifications;

namespace FlowOS.ClientHttp;

// IMyEventsClient over /api/me/events (#13850). The words of a row are the server's, so the request names the language the interface is in.
public sealed class HttpMyEventsClient(HttpClient http) : IMyEventsClient
{
    public async Task<IReadOnlyList<MyEvent>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/events");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<MyEvent>>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false) ?? [];
    }

    public async Task<int> CountNewAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/events/unread");
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return (await response.Content.ReadFromJsonAsync<NewEvents>(cancellationToken).ConfigureAwait(false))?.Count ?? 0;
    }

    public Task ReadAllAsync(PlatformActorId actor, CancellationToken cancellationToken) => TellAsync(HttpMethod.Post, "/api/me/events/read", cancellationToken);

    public Task ReadAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) => TellAsync(HttpMethod.Post, $"/api/me/events/{eventId}/read", cancellationToken);

    public Task HideAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) => TellAsync(HttpMethod.Delete, $"/api/me/events/{eventId}", cancellationToken);

    private async Task TellAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private sealed record NewEvents([property: JsonPropertyName("count")] int Count);
}
