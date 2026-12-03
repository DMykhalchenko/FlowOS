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
        DateTimeOffset sentAt,
        MessageContext? context,
        MessageKind kind)
    {
        Id = id;
        ConversationId = conversationId;
        Author = author;
        OnBehalfOf = onBehalfOf;
        Text = text.Value;
        SentAt = sentAt;
        ContextKind = context?.Kind;
        ContextId = context?.Id;
        Kind = kind;
    }

    public MessageId Id { get; private set; }
    public ConversationId ConversationId { get; private set; }
    public PlatformActorId Author { get; private set; }
    public ConversationParty OnBehalfOf { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset SentAt { get; private set; }

    /// <summary>
    /// The author erased their account (D24-Q7, D38-D1): the text is gone and nothing replaces it here — the words «Повідомлення
    /// видалено» are what a screen shows for a redacted message, not what is stored. The record stays: when it was sent, by whom
    /// (a reference to an account that no longer has a name) and on behalf of whom, because the other side's thread must still
    /// make sense.
    /// </summary>
    public bool IsRedacted { get; private set; }

    /// <summary>A welcome is the founder's, posted for a new person (D52-X60); every other message is <see cref="MessageKind.Regular"/>.</summary>
    public MessageKind Kind { get; private set; }

    // What the message is about (D24-C1): two columns, both set or both null. Stored as given and never resolved here.
    public string? ContextKind { get; private set; }
    public Guid? ContextId { get; private set; }

    /// <summary>The reference the sender attached, or null. Gone with the text when the message is redacted.</summary>
    public MessageContext? Context =>
        ContextKind is { } kind && ContextId is { } id ? new MessageContext(kind, id) : null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>Removes the text. Idempotent: an erasure is delivered at least once.</summary>
    public void Redact()
    {
        Text = string.Empty;
        IsRedacted = true;

        // The class a message pointed at says what its author was writing about; it goes with the words (D38-D1).
        ContextKind = null;
        ContextId = null;
    }

    // Only a conversation stores a message: every rule about who may write, and when, is checked there.
    internal static Message Create(
        ConversationId conversationId,
        PlatformActorId author,
        ConversationParty onBehalfOf,
        ConversationParty recipient,
        MessageText text,
        DateTimeOffset sentAt,
        MessageContext? context = null,
        MessageKind kind = MessageKind.Regular)
    {
        var message = new Message(MessageId.New(), conversationId, author, onBehalfOf, text, sentAt, context, kind);
        message._domainEvents.Add(new MessageSent(conversationId, message.Id, author, onBehalfOf, recipient, sentAt, context, kind));
        return message;
    }
}
