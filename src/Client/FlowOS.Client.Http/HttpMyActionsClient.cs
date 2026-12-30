// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Notifications;

namespace FlowOS.ClientHttp;

// IMyActionsClient over /api/me/actions (#13856). The words of a row are the server's, so the request names the language the interface is in.
public sealed class HttpMyActionsClient(HttpClient http) : IMyActionsClient
{
    public async Task<IReadOnlyList<MyAction>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/actions");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<MyAction>>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false) ?? [];
    }
}
