// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.Web.Conversations;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// IUserTemplatesClient over /api/me/message-templates (#13892): the person's own templates. A space's are used in its conversations, which open on the web.
public sealed class HttpUserTemplatesClient(HttpClient http) : IUserTemplatesClient
{
    private const string Templates = "/api/me/message-templates";

    public async Task<ConversationsResult<IReadOnlyList<UserTemplateRow>>> ListAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Own(actingForSpaceId), cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadAsync<IReadOnlyList<UserTemplateRow>>(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<Guid>> CreateAsync(Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(Own(actingForSpaceId), new { title, body }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadIdAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<bool>> UpdateAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken)
    {
        using var response = await http.PutAsJsonAsync($"{Own(actingForSpaceId)}/{templateId}", new { title, body }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadDoneAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<bool>> DeleteAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync($"{Own(actingForSpaceId)}/{templateId}", cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadDoneAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static string Own(Guid? actingForSpaceId) =>
        actingForSpaceId is null ? Templates : throw new NotSupportedException("The first-party API has no route for the templates of a space.");
}
