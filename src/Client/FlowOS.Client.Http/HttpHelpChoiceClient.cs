// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Help;

namespace FlowOS.ClientHttp;

// What «Чим допомогти?» knows of the person over /api/me/help/choice (#14041).
public sealed class HttpHelpChoiceClient(HttpClient http) : IHelpChoiceClient
{
    private const string Address = "/api/me/help/choice";

    public async Task<HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<HelpChoice>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{Address} answered with nothing.");
    }
}
