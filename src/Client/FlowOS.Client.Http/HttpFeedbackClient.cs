// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Support;

namespace FlowOS.ClientHttp;

// «Відгук про FlowOS» over /api/me/feedback (#13942). The person is not sent: the server takes them from the token.
public sealed class HttpFeedbackClient(HttpClient http)
{
    private const string Root = "/api/me/feedback";

    public async Task<FeedbackReceipt> SendAsync(FeedbackDraft draft, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root) { Content = JsonContent.Create(draft, options: FirstPartyJson.Options) };
        // The report opens the person's conversation with words of the server («Помилка · …»), so they are in the language of the interface.
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<FeedbackReceipt>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{Root} answered with nothing.");
    }
}
