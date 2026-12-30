// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Shell;

namespace FlowOS.ClientHttp;

// IPersonFactsReader over /api/me/person (#13842). The photo is the server's own path, and the page that shows it here is not the server's, so it is made whole.
public sealed class HttpPersonFactsReader(HttpClient http) : IPersonFactsReader
{
    public async Task<PersonFacts> ReadAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("/api/me/person", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        var person = await response.Content.ReadFromJsonAsync<PersonFacts>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("/api/me/person answered with nothing.");
        return person.PhotoSrc is { } photo && http.BaseAddress is { } host ? person with { PhotoSrc = new Uri(host, photo).AbsoluteUri } : person;
    }
}
