// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.WhatsNew;

namespace FlowOS.ClientHttp;

// «Що нового» over /api/me/whats-new (#13970). The person is the token's, so the id is not sent.
public sealed class HttpMyWhatsNewClient(HttpClient http) : IMyWhatsNewClient
{
    private const string Address = "/api/me/whats-new";

    public async Task<MyWhatsNew> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<MyWhatsNew>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{Address} answered with nothing.");
    }

    public async Task MarkViewedAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync(Address + "/viewed", null, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }
}
