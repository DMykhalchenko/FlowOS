// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>The conversations <paramref name="As"/> is in, read by <paramref name="Reader"/> — by participant, never globally.</summary>
public sealed record ListConversationsQuery(PlatformActorId Reader, ConversationParty As, int Skip = 0, int Take = 50);

public sealed record ConversationSummary(
    ConversationId Id,
    ConversationParty Counterpart,
    DateTimeOffset? LastMessageAt,
    int UnreadCount,
    bool IsReadOnly);

public sealed class ListConversationsHandler
{
    private const int MaxTake = 100;

    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;

    public ListConversationsHandler(IConversationRepository conversations, PartyAccess access)
    {
        _conversations = conversations;
        _access = access;
    }

    public async Task<IReadOnlyList<ConversationSummary>> HandleAsync(ListConversationsQuery query, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(query.Reader, query.As, cancellationToken).ConfigureAwait(false);

        var take = Math.Clamp(query.Take, 1, MaxTake);
        var rows = await _conversations
            .ListForParticipantAsync(query.As, Math.Max(query.Skip, 0), take, cancellationToken)
            .ConfigureAwait(false);

        var unread = await _conversations
            .CountUnreadAsync(query.As, rows.Select(c => c.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);

        var summaries = new List<ConversationSummary>(rows.Count);
        foreach (var conversation in rows)
        {
            var counterpart = conversation.PartyA == query.As ? conversation.PartyB : conversation.PartyA;
            summaries.Add(new ConversationSummary(
                conversation.Id,
                counterpart,
                conversation.LastMessageAt,
                unread.GetValueOrDefault(conversation.Id),
                conversation.IsReadOnly));
        }

        return summaries;
    }
}
