// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Student;

namespace FlowOS.ClientHttp;

// «Дисципліни» over /api/me/disciplines (#13938). The person is the token's, so the id is not sent.
public sealed class HttpMyDisciplinesClient(HttpClient http) : IMyDisciplinesClient
{
    private const string Address = "/api/me/disciplines";

    public async Task<MyDisciplinesDto> ReadAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, null, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<MyDisciplinesDto>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{Address} answered with nothing.");
    }

    public async Task SaveAsync(PlatformActorId person, IReadOnlyList<string> chosen, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Put, JsonContent.Create(new { chosen }, options: FirstPartyJson.Options), cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, HttpContent? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, Address) { Content = body };
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            // The page reads a refusal of the domain as the server throws it.
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Status: HttpStatusCode.Conflict } e when DomainErrorLocalizer.IsDomainErrorCode(e.Error) => new InvalidOperationException(e.Error),
                var other => other,
            };
        }
    }
}
