// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;

namespace FlowOS.ClientHttp;

// The full schedule of a space over /api/me/catalogue/spaces/{slug}/classes (#14047). The viewer is the token's person, so the id is not sent.
public sealed class HttpSpaceClassesReader(HttpClient http) : ISpaceClassesReader
{
    public async Task<SpaceClasses?> ReadAsync(string slug, DateTimeOffset from, DateTimeOffset to, bool withHead, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/me/catalogue/spaces/{Uri.EscapeDataString(slug)}/classes?from={Moment(from)}&to={Moment(to)}&head={(withHead ? "true" : "false")}");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<SpaceClasses>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The schedule of the space answered with nothing.");
    }

    private static string Moment(DateTimeOffset at) => Uri.EscapeDataString(at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
}
