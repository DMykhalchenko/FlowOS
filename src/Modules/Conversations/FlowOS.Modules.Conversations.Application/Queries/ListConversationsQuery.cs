// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>The conversations <paramref name="As"/> is in, read by <paramref name="Reader"/> — by participant, never globally.</summary>
public sealed record ListConversationsQuery(PlatformActorId Reader, ConversationParty As, int Skip = 0, int Take = 50);

/// <summary>
/// The newest message of a conversation, as the list shows it. <see cref="Text"/> is cut to <see cref="PreviewLength"/> text
/// elements — a row is one line and the screen is not given a message it will not draw. A redacted message (its author's
/// account was deleted) has no text and says so, so the screen can write «Повідомлення видалено» without guessing from an
/// empty string. <see cref="Author"/> is the person, <see cref="OnBehalfOf"/> the party they wrote as: a message written for a
/// space names who wrote it (D24-I4).
/// </summary>
public sealed record LastMessage(
    PlatformActorId Author,
    ConversationParty OnBehalfOf,
    string Text,
    bool IsRedacted,
    DateTimeOffset SentAt)
{
    public const int PreviewLength = 140;
}

public sealed record ConversationSummary(
    ConversationId Id,
    ConversationParty Counterpart,
    DateTimeOffset? LastMessageAt,
    int UnreadCount,
    bool IsReadOnly,
    LastMessage? Last = null,
    bool IsBlockedByReader = false);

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

        var last = await _conversations
            .GetLastMessagesAsync(rows.Select(c => c.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);

        var summaries = new List<ConversationSummary>(rows.Count);
        foreach (var conversation in rows)
        {
            var counterpart = conversation.PartyA == query.As ? conversation.PartyB : conversation.PartyA;
            summaries.Add(new ConversationSummary(
                conversation.Id,
                counterpart,
                conversation.LastMessageAt,
                // A conversation the reader blocked asks for nothing: it is in the list, and out of every count.
                conversation.IsBlockedBy(query.As) ? 0 : unread.GetValueOrDefault(conversation.Id),
                conversation.IsReadOnly,
                last.TryGetValue(conversation.Id, out var message) ? Preview(message) : null,
                conversation.IsBlockedBy(query.As)));
        }

        return summaries;
    }

    private static LastMessage Preview(Message message)
    {
        var text = message.IsRedacted ? string.Empty : message.Text;
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        var cut = 0;
        var count = 0;
        while (count < LastMessage.PreviewLength && elements.MoveNext())
        {
            cut = elements.ElementIndex + elements.GetTextElement().Length;
            count++;
        }

        return new LastMessage(message.Author, message.OnBehalfOf, cut == text.Length ? text : text[..cut], message.IsRedacted, message.SentAt);
    }
}
