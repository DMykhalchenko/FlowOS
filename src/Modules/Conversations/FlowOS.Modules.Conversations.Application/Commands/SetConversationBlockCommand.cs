// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary><paramref name="Actor"/>, acting as <paramref name="As"/>, stops the other side's messages in the conversation, or lets them in again (#14135).</summary>
public sealed record SetConversationBlockCommand(PlatformActorId Actor, ConversationParty As, ConversationId ConversationId, bool Blocked);

public sealed class SetConversationBlockHandler
{
    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;
    private readonly TimeProvider _time;

    public SetConversationBlockHandler(IConversationRepository conversations, PartyAccess access, TimeProvider time)
    {
        _conversations = conversations;
        _access = access;
        _time = time;
    }

    public async Task HandleAsync(SetConversationBlockCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Actor, command.As, cancellationToken).ConfigureAwait(false);

        // Not found and «not yours» read the same.
        var conversation = await _conversations
            .FindForParticipantAsync(command.ConversationId, command.As, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        if (command.Blocked)
            conversation.Block(command.As, _time.GetUtcNow());
        else
            conversation.Unblock(command.As);

        await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
