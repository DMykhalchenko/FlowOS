// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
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
        // What the hall has is named by the server, so the language of the interface goes with the request.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/me/classes/{slotId}");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<OpenClassDto>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }
}
