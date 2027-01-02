// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// A complaint about a message, or about the other side of a conversation as a whole (#14135, DEC-460). It belongs to the person who sent it, not to a
/// space, and never changes. The words went into their conversation with «Підтримка FlowOS» (<see cref="SupportThreadId"/>); this record is what lets the operator open
/// the one message complained about and nothing else of that conversation. It holds no copy of the message, so an erased message is gone from here too.
/// </summary>
public sealed class MessageReport : IPlatformOwned
{
    public const int MaxDetailsLength = 1000;

    private MessageReport() { }

    public MessageReportId Id { get; private set; }

    /// <summary>The person who complained.</summary>
    public PlatformActorId ActorId { get; private set; }

    public ConversationId ConversationId { get; private set; }

    /// <summary>The message complained about, or null for a complaint about the other side as a whole.</summary>
    public MessageId? MessageId { get; private set; }

    /// <summary>The side complained about.</summary>
    public ConversationParty Reported { get; private set; }

    public MessageReportReason Reason { get; private set; }

    public ConversationId SupportThreadId { get; private set; }

    /// <summary>The message of the support thread that carries the complaint's words.</summary>
    public MessageId SupportMessageId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The side a complaint of <paramref name="by"/> is about. Refuses what nobody complains about: a stranger's conversation, «Підтримка FlowOS», a message of one's own or of another conversation.</summary>
    public static ConversationParty ReportedSide(Conversation conversation, ConversationParty by, Message? message)
    {
        if (!conversation.Includes(by))
            throw new InvalidOperationException("conversations.not_a_participant");

        var other = conversation.PartyA == by ? conversation.PartyB : conversation.PartyA;
        if (other.IsPlatform || (message is not null && (message.ConversationId != conversation.Id || message.OnBehalfOf != other)))
            throw new InvalidOperationException("conversations.report_invalid");

        return other;
    }

    /// <summary>What the person added, trimmed, or null. The reason is checked here too, so both are refused before anything is written.</summary>
    public static string? Checked(MessageReportReason reason, string? details)
    {
        if (!Enum.IsDefined(reason))
            throw new InvalidOperationException("conversations.report_reason_required");

        var trimmed = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        return trimmed is { Length: > MaxDetailsLength } ? throw new InvalidOperationException("conversations.report_details_too_long") : trimmed;
    }

    public static MessageReport Create(
        PlatformActorId person, Conversation conversation, ConversationParty by, Message? message, MessageReportReason reason, Message supportMessage, DateTimeOffset now)
    {
        var reported = ReportedSide(conversation, by, message);
        Checked(reason, null);
        return new MessageReport
        {
            Id = MessageReportId.New(),
            ActorId = person,
            ConversationId = conversation.Id,
            MessageId = message?.Id,
            Reported = reported,
            Reason = reason,
            SupportThreadId = supportMessage.ConversationId,
            SupportMessageId = supportMessage.Id,
            CreatedAt = now,
        };
    }
}
