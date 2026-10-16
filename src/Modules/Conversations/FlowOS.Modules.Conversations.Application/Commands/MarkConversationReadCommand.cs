// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary><paramref name="Reader"/> marks the conversation read up to <paramref name="ReadUpTo"/> as <paramref name="As"/>.</summary>
public sealed record MarkConversationReadCommand(
    PlatformActorId Reader,
    ConversationParty As,
    ConversationId ConversationId,
    DateTimeOffset ReadUpTo);

public sealed class MarkConversationReadHandler
{
    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;
    private readonly TimeProvider _time;

    public MarkConversationReadHandler(IConversationRepository conversations, PartyAccess access, TimeProvider time)
    {
        _conversations = conversations;
        _access = access;
        _time = time;
    }

    public async Task HandleAsync(MarkConversationReadCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Reader, command.As, cancellationToken).ConfigureAwait(false);

        // Not found and «not yours» read the same: a stranger cannot learn that a conversation exists.
        var conversation = await _conversations
            .FindForParticipantAsync(command.ConversationId, command.As, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);

        // The mark only moves forward, so a future instant (clock skew, a bug) would silence every later message for this party
        // for good — and for a space, for every administrator. It can never be later than now.
        var now = _time.GetUtcNow();
        conversation.MarkRead(command.As, command.ReadUpTo > now ? now : command.ReadUpTo, now);
        await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
