// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Help;

namespace FlowOS.ClientHttp;

// The help over /api/me/help (#14041).
public sealed class HttpHelpLibraryClient(HttpClient http) : IHelpLibraryClient
{
    private const string Address = "/api/me/help";

    public async Task<HelpLibrary> ReadAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<HelpLibrary>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{Address} answered with nothing.");
    }

    public async Task VoteAsync(string slug, bool helpful, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"{Address}/{Uri.EscapeDataString(slug)}/vote", new { helpful }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }
}
