// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// One message of a space's team chat (DEC-397). Its own aggregate root, like <see cref="Message"/> (a thread grows without bound and is read a page at a time), and tenant-owned
/// like its chat. Immutable apart from the redaction of an erased author. A message STAYS when its author leaves the team: it stays with the name, as in Telegram.
/// </summary>
public sealed class TeamMessage : ITenantOwned
{
    private TeamMessage() { }

    /// <summary>The most people one message may mention: a team is a handful of people, and a ping to everyone is not a mention.</summary>
    public const int MaxMentions = 20;

    private TeamMessage(MessageId id, TeamConversationId conversationId, TenantId tenantId, PlatformActorId author, bool onBehalfOfSpace, MessageText text, DateTimeOffset sentAt, MessageContext? context, Guid[] mentions)
    {
        Id = id;
        ConversationId = conversationId;
        TenantId = tenantId;
        Author = author;
        OnBehalfOfSpace = onBehalfOfSpace;
        Text = text.Value;
        SentAt = sentAt;
        ContextKind = context?.Kind;
        ContextId = context?.Id;
        MentionedActorIds = mentions;
    }

    public MessageId Id { get; private set; }
    public TeamConversationId ConversationId { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId Author { get; private set; }

    /// <summary>True when an owner or administrator wrote for the space; false when a teacher wrote as themselves.</summary>
    public bool OnBehalfOfSpace { get; private set; }

    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset SentAt { get; private set; }

    /// <summary>The author erased their account: the text is gone, the record stays so the thread still makes sense (as <see cref="Message.IsRedacted"/>).</summary>
    public bool IsRedacted { get; private set; }

    public string? ContextKind { get; private set; }
    public Guid? ContextId { get; private set; }

    /// <summary>
    /// The people the author chose to mention (DEC-397 item 6, owner 2026-11-03): ids picked from the chat's members, never parsed out of the text. Each once, never the author. A mention is what
    /// pushes the team chat to a person; it is the author's choice, so it is stored with the message and not derived from it. Cleared with the text when the author is erased.
    /// </summary>
    public Guid[] MentionedActorIds { get; private set; } = [];

    public MessageContext? Context => ContextKind is { } kind && ContextId is { } id ? new MessageContext(kind, id) : null;

    /// <summary>Removes the text. Idempotent: an erasure is delivered at least once.</summary>
    public void Redact()
    {
        Text = string.Empty;
        IsRedacted = true;
        ContextKind = null;
        ContextId = null;
        MentionedActorIds = [];
    }

    internal static TeamMessage Create(TeamConversationId conversationId, TenantId tenantId, PlatformActorId author, bool onBehalfOfSpace, MessageText text, DateTimeOffset sentAt, MessageContext? context, IReadOnlyList<PlatformActorId> mentions)
        => new(MessageId.New(), conversationId, tenantId, author, onBehalfOfSpace, text, sentAt, context, [.. mentions.Select(m => m.Value)]);
}
