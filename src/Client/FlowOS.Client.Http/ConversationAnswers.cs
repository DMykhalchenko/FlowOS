// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.Web.Conversations;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// How an answer of the messages routes (#13892) becomes the result the screens read: 404 is «not found», a domain code is a refusal the screen says in words, anything else is a failure.
internal static class ConversationAnswers
{
    public static Task<ConversationsResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        AnswerAsync(response, async () => await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The server answered with nothing."), cancellationToken);

    public static Task<ConversationsResult<Guid>> ReadIdAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        AnswerAsync(response, async () => (await response.Content.ReadFromJsonAsync<Made>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The server answered with nothing.")).Id, cancellationToken);

    public static Task<ConversationsResult<bool>> ReadDoneAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        AnswerAsync(response, () => Task.FromResult(true), cancellationToken);

    private static async Task<ConversationsResult<T>> AnswerAsync<T>(HttpResponseMessage response, Func<Task<T>> read, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return ConversationsResult<T>.Success(await read().ConfigureAwait(false));

        var refusal = await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
        return refusal switch
        {
            FirstPartyApiException { Status: HttpStatusCode.NotFound, Error: "not_found" } => ConversationsResult<T>.NotFound(),
            // The codes of the domain are written with a dot; the words of the API itself are not.
            FirstPartyApiException { Status: HttpStatusCode.Conflict, Error: var code } when code.Contains('.', StringComparison.Ordinal) => ConversationsResult<T>.Refused(code),
            _ => throw refusal,
        };
    }

    private sealed record Made(Guid Id);
}
