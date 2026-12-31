// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;

namespace FlowOS.ClientHttp;

// The page of a teacher over /api/me/catalogue/teachers/{slug} (#13988). The viewer is the token's person, so the id is not sent.
public sealed class HttpTeacherPageReader(HttpClient http) : ITeacherPageReader
{
    public async Task<TeacherPage?> ReadAsync(string slug, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/me/catalogue/teachers/{Uri.EscapeDataString(slug)}");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<TeacherPage>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The page of the teacher answered with nothing.");
    }
}
