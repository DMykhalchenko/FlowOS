// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

public sealed record CloseSupportThreadCommand(ConversationId ConversationId);

public sealed record LinkSupportTaskCommand(ConversationId ConversationId, int? Number);

/// <summary>
/// An operator closes a support thread (D52-X41). Who may is the caller's: a Platform handler that has checked the role, required a reason and written the audit entry.
/// Idempotent — the first close keeps its time — and the counterpart's next message opens the thread again.
/// </summary>
public sealed class CloseSupportThreadHandler
{
    private readonly IConversationRepository _conversations;
    private readonly TimeProvider _time;

    public CloseSupportThreadHandler(IConversationRepository conversations, TimeProvider time)
    {
        _conversations = conversations;
        _time = time;
    }

    public async Task HandleAsync(CloseSupportThreadCommand command, CancellationToken cancellationToken)
    {
        var thread = await _conversations.FindSupportAsync(command.ConversationId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);
        thread.CloseSupport(_time.GetUtcNow());
        await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Sets or clears the number of the issue made from a support thread (D52-X41). Same door as <see cref="CloseSupportThreadHandler"/>.</summary>
public sealed class LinkSupportTaskHandler
{
    private readonly IConversationRepository _conversations;

    public LinkSupportTaskHandler(IConversationRepository conversations) => _conversations = conversations;

    public async Task HandleAsync(LinkSupportTaskCommand command, CancellationToken cancellationToken)
    {
        var thread = await _conversations.FindSupportAsync(command.ConversationId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);
        thread.LinkSupportTask(command.Number);
        await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
