// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.Events;

namespace FlowOS.Web.Notifications;

/// <summary>What a web push of a message shows (D52-X30, #11384): the sender as the title, the start of what they wrote as the line.</summary>
public sealed record MessagePushText(string Title, string Body);

/// <summary>
/// Reads a message through the conversation's own read model and says how its push reads — the event never carries the text (ADR-0026 item 2: that is about the live signals, not the push). Answers
/// null when it cannot say (the message is gone or erased, the sender has no name, the read failed): the push then says what its template says, and is never lost for it.
/// </summary>
public interface IMessagePushContent
{
    Task<MessagePushText?> ForMessageAsync(MessageSent sent, CancellationToken cancellationToken);

    Task<MessagePushText?> ForTeamMessageAsync(TeamMessagePosted posted, CancellationToken cancellationToken);
}
