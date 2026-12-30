// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// INextClassClient over /api/me/next-class (#13836). Nothing to offer is a 204.
public sealed class HttpNextClassClient(HttpClient http) : INextClassClient
{
    public async Task<NextClass?> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("/api/me/next-class", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NoContent)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<NextClass>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }

    public async Task HideAsync(PlatformActorId actor, Guid afterSlotId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync($"/api/me/next-class/{afterSlotId}", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }
}
