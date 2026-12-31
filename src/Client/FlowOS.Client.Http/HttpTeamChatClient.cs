// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.Web.Conversations;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// ITeamChatClient over /api/me/team-chats (#13892): the rows of the list. A team chat itself opens on the web, and the API says so when its address is opened (ConversationOpensOnWeb).
public sealed class HttpTeamChatClient(HttpClient http) : ITeamChatClient
{
    public async Task<ConversationsResult<IReadOnlyList<TeamChatRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("/api/me/team-chats", cancellationToken).ConfigureAwait(false);
        var read = await ConversationAnswers.ReadAsync<IReadOnlyList<TeamChatRow>>(response, cancellationToken).ConfigureAwait(false);
        return read.Value is { } rows ? read with { Value = [.. rows.Select(Whole)] } : read;
    }

    public async Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid spaceId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"/api/me/team-chats/{spaceId}/read", new { upTo = readUpTo }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadDoneAsync(response, cancellationToken).ConfigureAwait(false);
    }

    // The page asks this to choose what to draw. Here it is always the conversation of two, and its own read tells a team chat apart, so no question is asked twice.
    public Task<bool> IsMemberOfChatAsync(Guid actorId, Guid chatId, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<ConversationsResult<TeamChatThread>> OpenAsync(Guid actorId, Guid chatId, string? olderThanToken, CancellationToken cancellationToken) => NoRoute<TeamChatThread>();

    public Task<ConversationsResult<TeamChatThread>> OpenForSpaceAsync(Guid actorId, Guid spaceId, CancellationToken cancellationToken) => NoRoute<TeamChatThread>();

    public Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, Guid chatId, string? text, CancellationToken cancellationToken) => NoRoute<IReadOnlyList<ChatSearchHit>>();

    public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid spaceId, string text, IReadOnlyCollection<Guid> mentions, CancellationToken cancellationToken) => NoRoute<Guid>();

    private TeamChatRow Whole(TeamChatRow row) =>
        row.LogoRef is { Length: > 0 } logo && http.BaseAddress is { } host ? row with { LogoRef = new Uri(host, $"/media/{logo}").AbsoluteUri } : row;

    private static Task<ConversationsResult<T>> NoRoute<T>() => throw new NotSupportedException("The first-party API has no route for an open team chat.");
}
