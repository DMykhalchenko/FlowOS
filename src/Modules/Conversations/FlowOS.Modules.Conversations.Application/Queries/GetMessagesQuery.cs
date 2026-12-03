// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>A page of messages of a conversation <paramref name="As"/> is in, newest first.</summary>
public sealed record GetMessagesQuery(
    PlatformActorId Reader,
    ConversationParty As,
    ConversationId ConversationId,
    MessageCursor? Before = null,
    int Take = 50);

/// <summary>
/// A message as the conversation shows it: the author is always present, and on behalf of whom it was written. <see cref="Kind"/> tells a screen the founder's welcome
/// (D52-X60), which it draws without an author line.
/// </summary>
public sealed record MessageView(
    MessageId Id,
    PlatformActorId Author,
    ConversationParty OnBehalfOf,
    string Text,
    DateTimeOffset SentAt,
    bool IsRedacted = false,
    MessageContext? Context = null,
    MessageKind Kind = MessageKind.Regular)
{
    /// <summary>The cursor of the next (older) page when this is the last message of a page.</summary>
    public MessageCursor Cursor => new(SentAt, Id);
}

public sealed class GetMessagesHandler
{
    private const int MaxTake = 100;

    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;

    public GetMessagesHandler(IConversationRepository conversations, PartyAccess access)
    {
        _conversations = conversations;
        _access = access;
    }

    public async Task<IReadOnlyList<MessageView>> HandleAsync(GetMessagesQuery query, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(query.Reader, query.As, cancellationToken).ConfigureAwait(false);

        // Not found and «not yours» read the same.
        _ = await _conversations
            .FindForParticipantAsync(query.ConversationId, query.As, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        var messages = await _conversations
            .GetMessagesAsync(query.ConversationId, query.Before, Math.Clamp(query.Take, 1, MaxTake), cancellationToken)
            .ConfigureAwait(false);

        return messages
            .Select(m => new MessageView(m.Id, m.Author, m.OnBehalfOf, m.Text, m.SentAt, m.IsRedacted, m.Context, m.Kind))
            .ToList();
    }
}
