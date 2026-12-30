// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// IOpenClassClient over /api/me/classes/{slotId} (#13836). The person is the token's, so the actor is not sent.
public sealed class HttpOpenClassClient(HttpClient http) : IOpenClassClient
{
    public async Task<OpenClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"/api/me/classes/{slotId}", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<OpenClassDto>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }
}
