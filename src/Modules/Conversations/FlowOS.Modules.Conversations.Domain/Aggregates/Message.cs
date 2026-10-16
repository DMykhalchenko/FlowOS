// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// One message of a conversation. Its own aggregate root, not a child collection of <see cref="Conversation"/>: a thread
/// grows without bound and is read a page at a time, and loading it through the root would make every read-mark update pay
/// for it (A0 note, 4.1). It takes its scope from its conversation — it declares no marker either (D24-Q15). Immutable.
/// The author is a person and is always stored: on behalf of a space it is whoever wrote for it (DEC-257, D24-I4).
/// </summary>
public sealed class Message : IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    private Message() { }

    private Message(
        MessageId id,
        ConversationId conversationId,
        PlatformActorId author,
        ConversationParty onBehalfOf,
        MessageText text,
        DateTimeOffset sentAt)
    {
        Id = id;
        ConversationId = conversationId;
        Author = author;
        OnBehalfOf = onBehalfOf;
        Text = text.Value;
        SentAt = sentAt;
    }

    public MessageId Id { get; private set; }
    public ConversationId ConversationId { get; private set; }
    public PlatformActorId Author { get; private set; }
    public ConversationParty OnBehalfOf { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset SentAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Only a conversation stores a message: every rule about who may write, and when, is checked there.
    internal static Message Create(
        ConversationId conversationId,
        PlatformActorId author,
        ConversationParty onBehalfOf,
        ConversationParty recipient,
        MessageText text,
        DateTimeOffset sentAt)
    {
        var message = new Message(MessageId.New(), conversationId, author, onBehalfOf, text, sentAt);
        message._domainEvents.Add(new MessageSent(conversationId, message.Id, author, onBehalfOf, recipient, sentAt));
        return message;
    }
}
