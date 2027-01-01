// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;

namespace FlowOS.ClientHttp;

// IGiftRedemptionClient over /api/me/gift/{code} (#14024). The person is the token's, so the viewer is not sent.
public sealed class HttpGiftRedemptionClient(HttpClient http) : IGiftRedemptionClient
{
    public Task<GiftSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Get, PathOf(code), cancellationToken);

    public Task<GiftSheet> ActivateAsync(string code, PlatformActorId recipient, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Post, PathOf(code) + "/activation", cancellationToken);

    private static string PathOf(string code) => "/api/me/gift/" + Uri.EscapeDataString(code);

    private async Task<GiftSheet> AskAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return GiftSheet.Unknown;
        if (!response.IsSuccessStatusCode)
        {
            var refused = await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
            return refused is FirstPartyApiException { Error: GiftLookupsSpent.Error } ? GiftSheet.TooMany : throw refused;
        }

        // The address is not named: it carries the code.
        return await response.Content.ReadFromJsonAsync<GiftSheet>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The gift was answered with nothing.");
    }
}
