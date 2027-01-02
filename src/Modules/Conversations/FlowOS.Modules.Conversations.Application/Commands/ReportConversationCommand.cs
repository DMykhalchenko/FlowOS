// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>
/// <paramref name="Actor"/>, acting as <paramref name="As"/>, complains to «Підтримка FlowOS» about a message of the other side, or with no message about the other side itself
/// (#14135). <paramref name="Heading"/> is the line that opens the complaint in the support thread, in the person's language.
/// </summary>
public sealed record ReportConversationCommand(
    PlatformActorId Actor, ConversationParty As, ConversationId ConversationId, MessageId? MessageId, MessageReportReason Reason, string? Details, string Heading);

public sealed class ReportConversationHandler
{
    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;
    private readonly SendMessageHandler _send;
    private readonly TimeProvider _time;

    public ReportConversationHandler(IConversationRepository conversations, PartyAccess access, SendMessageHandler send, TimeProvider time)
    {
        _conversations = conversations;
        _access = access;
        _send = send;
        _time = time;
    }

    /// <summary>Answers the support thread the complaint went into: that is where the answer comes.</summary>
    public async Task<ConversationId> HandleAsync(ReportConversationCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Actor, command.As, cancellationToken).ConfigureAwait(false);

        // Not found and «not yours» read the same.
        var conversation = await _conversations.FindForParticipantAsync(command.ConversationId, command.As, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        Message? message = null;
        if (command.MessageId is { } id)
            message = await _conversations.FindMessageAsync(conversation.Id, id, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.ReportInvalid);

        MessageReport.ReportedSide(conversation, command.As, message);
        var details = MessageReport.Checked(command.Reason, command.Details);

        // The words and the record are stored in one save: the operator never gets one without the other.
        var sent = await _send.HandleAsync(
            new SendMessageCommand(command.Actor, command.As, ConversationParty.Platform, details is null ? command.Heading : $"{command.Heading}\n{details}"),
            (written, ct) => _conversations.AddReportAsync(
                MessageReport.Create(command.Actor, conversation, command.As, message, command.Reason, written, _time.GetUtcNow()), ct),
            cancellationToken).ConfigureAwait(false);
        return sent.ConversationId;
    }
}
