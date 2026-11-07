// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Conversations;

namespace FlowOS.Tests.Component;

// A team-chat client for component tests (#9400): by default there is no team chat anywhere, so a page that pins a row or opens a pane sees nothing; a test sets what it needs.
public sealed class FakeTeamChatClient : ITeamChatClient
{
    public IReadOnlyList<TeamChatRow> Rows { get; set; } = [];

    // The chat ids the reader belongs to, each with the thread it opens.
    public Dictionary<Guid, TeamChatThread> Threads { get; } = [];

    // The space whose chat has no first message yet.
    public Dictionary<Guid, TeamChatThread> EmptySpaces { get; } = [];

    public List<(Guid Space, string Text)> Sent { get; } = [];

    public List<(Guid Space, DateTimeOffset UpTo)> Marked { get; } = [];

    public ConversationsResult<Guid>? SendResult { get; set; }

    public Task<ConversationsResult<IReadOnlyList<TeamChatRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
        Task.FromResult(ConversationsResult<IReadOnlyList<TeamChatRow>>.Success(Rows));

    public Task<bool> IsMemberOfChatAsync(Guid actorId, Guid chatId, CancellationToken cancellationToken) => Task.FromResult(Threads.ContainsKey(chatId));

    // D52-H1 (#9746): what a search inside the chat answers, and what was asked.
    public IReadOnlyList<ChatSearchHit> SearchHits { get; set; } = [];

    public List<string?> Searched { get; } = [];

    public Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, Guid chatId, string? text, CancellationToken cancellationToken)
    {
        Searched.Add(text);
        return Task.FromResult(ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success(SearchHits));
    }


    public Task<ConversationsResult<TeamChatThread>> OpenAsync(Guid actorId, Guid chatId, string? olderThanToken, CancellationToken cancellationToken) =>
        Task.FromResult(Threads.TryGetValue(chatId, out var thread) ? ConversationsResult<TeamChatThread>.Success(thread) : ConversationsResult<TeamChatThread>.NotFound());

    public Task<ConversationsResult<TeamChatThread>> OpenForSpaceAsync(Guid actorId, Guid spaceId, CancellationToken cancellationToken) =>
        Task.FromResult(EmptySpaces.TryGetValue(spaceId, out var thread) ? ConversationsResult<TeamChatThread>.Success(thread) : ConversationsResult<TeamChatThread>.NotFound());

    public IReadOnlyCollection<Guid> LastMentions { get; private set; } = [];

    public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid spaceId, string text, IReadOnlyCollection<Guid> mentions, CancellationToken cancellationToken)
    {
        LastMentions = mentions;
        Sent.Add((spaceId, text));
        return Task.FromResult(SendResult ?? ConversationsResult<Guid>.Success(Guid.NewGuid()));
    }

    public Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid spaceId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
    {
        Marked.Add((spaceId, readUpTo));
        return Task.FromResult(ConversationsResult<bool>.Success(true));
    }
}
