// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Relationships;

namespace FlowOS.ClientHttp;

// «Мої запити» and its form over /api/me/requests (#13932). The person is not sent: the server takes them from the token.
public sealed class HttpMySeekRequestsClient(HttpClient http) : IMySeekRequestsClient, ISeekRequestSender
{
    private const string Root = "/api/me/requests";

    public async Task<IReadOnlyList<MySeekRequestRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, Root, null, cancellationToken).ConfigureAwait(false);
        return await ReadAsync<IReadOnlyList<MySeekRequestRow>>(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> SendAsync(PlatformActorId student, SeekRequestDraft draft, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, Root, JsonContent.Create(draft, options: FirstPartyJson.Options), cancellationToken).ConfigureAwait(false);
        return (await ReadAsync<Sent>(response, cancellationToken).ConfigureAwait(false)).Id;
    }

    public async Task RenewAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"{Root}/{requestId}/renew", null, cancellationToken).ConfigureAwait(false)).Dispose();

    public async Task WithdrawAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"{Root}/{requestId}/withdraw", null, cancellationToken).ConfigureAwait(false)).Dispose();

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body };
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
        ?? throw new HttpRequestException($"{Root} answered with nothing.");

    private sealed record Sent(Guid Id);
}
