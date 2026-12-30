// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// IBookedClassClient over /api/me/classes/{slotId}/booking (#13825). The person is the token's, so the actor is not sent; no booking of theirs is a 404, which this interface answers as null.
public sealed class HttpBookedClassClient(HttpClient http) : IBookedClassClient
{
    public async Task<BookedClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"/api/me/classes/{slotId}/booking", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<BookedClassDto>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }
}
