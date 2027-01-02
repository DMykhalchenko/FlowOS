// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;

namespace FlowOS.ClientHttp;

// A page of a teacher or a space over /api/me/catalogue/{teachers|spaces}/{slug}/pages/{page} (#14059). The viewer is the token's person, so the id is not sent.
public sealed class HttpContentPageReader(HttpClient http) : IContentPageReader
{
    public async Task<WrittenPage?> ReadAsync(ContentPageAddress address, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/me/catalogue/{(address.OfTeacher ? "teachers" : "spaces")}/{Uri.EscapeDataString(address.Author)}/pages/{Uri.EscapeDataString(address.Page)}");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<WrittenPage>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The written page answered with nothing.");
    }
}
