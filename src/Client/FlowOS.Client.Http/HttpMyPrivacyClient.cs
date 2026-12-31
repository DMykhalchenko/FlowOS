// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Privacy;

namespace FlowOS.ClientHttp;

// «Приватність» over /api/me/privacy (#13964). The person is the token's, so the id is not sent.
public sealed class HttpMyPrivacyClient(HttpClient http) : IMyPrivacyClient
{
    private const string Address = "/api/me/privacy";

    public Task<MyPrivacy> GetAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        AskAsync<MyPrivacy>(new HttpRequestMessage(HttpMethod.Get, Address), cancellationToken);

    public Task<MyPrivacy> RequestCopyAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        AskAsync<MyPrivacy>(new HttpRequestMessage(HttpMethod.Post, Address + "/copy"), cancellationToken);

    public Task<MyPrivacyCorrection> CorrectAsync(PlatformActorId actor, string text, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Address + "/correction") { Content = JsonContent.Create(new { text }, options: FirstPartyJson.Options) };
        // The text opens the person's conversation after a word of the server, so that word is in the language of the interface.
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        return AskAsync<MyPrivacyCorrection>(request, cancellationToken);
    }

    private async Task<T> AskAsync<T>(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        using var request = message;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // The page reads a refusal of the domain as the server throws it.
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Status: HttpStatusCode.Conflict } e when DomainErrorLocalizer.IsDomainErrorCode(e.Error) => new InvalidOperationException(e.Error),
                var other => other,
            };
        }

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{request.RequestUri} answered with nothing.");
    }
}
