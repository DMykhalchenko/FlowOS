// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>
/// <paramref name="Author"/> writes <paramref name="Text"/> on behalf of <paramref name="OnBehalfOf"/> to
/// <paramref name="Counterpart"/>: a person writes as themselves, a space is written for by its owner or an administrator,
/// or, for a class broadcast only, by the leader of that class to the people booked on it (DEC-416).
/// <paramref name="Context"/> is what the message is about (a class, D24-C1), set by the sender and stored unresolved.
/// </summary>
public sealed record SendMessageCommand(
    PlatformActorId Author,
    ConversationParty OnBehalfOf,
    ConversationParty Counterpart,
    string? Text,
    MessageContext? Context = null);

public sealed record SendMessageResult(ConversationId ConversationId, MessageId MessageId);

public sealed class SendMessageHandler
{
    private readonly IConversationRepository _conversations;
    private readonly PartyAccess _access;
    private readonly WriteBasisPolicy _policy;
    private readonly TimeProvider _time;

    public SendMessageHandler(IConversationRepository conversations, PartyAccess access, WriteBasisPolicy policy, TimeProvider time)
    {
        _conversations = conversations;
        _access = access;
        _policy = policy;
        _time = time;
    }

    public Task<SendMessageResult> HandleAsync(SendMessageCommand command, CancellationToken cancellationToken) =>
        HandleAsync(command, alongside: null, cancellationToken);

    /// <summary><paramref name="alongside"/> adds to the repository what must be stored in the same save as the message. It is asked again when a first send lost the race and is sent once more.</summary>
    internal async Task<SendMessageResult> HandleAsync(
        SendMessageCommand command, Func<Message, CancellationToken, Task>? alongside, CancellationToken cancellationToken)
    {
        // Who may act as this party is answered before anything about the pair is looked up.
        await _access.EnsureMaySendAsAsync(command.Author, command.OnBehalfOf, command.Counterpart, command.Context, cancellationToken).ConfigureAwait(false);

        // Asked on every send, whichever side sends; the aggregate decides what to do with the answer (it checks an erased
        // participant before it looks at the basis, D24-Q7).
        var basis = await _policy.DecideAsync(command.OnBehalfOf, command.Counterpart, cancellationToken).ConfigureAwait(false);

        for (var attempt = 0; ; attempt++)
        {
            var now = _time.GetUtcNow();
            var existing = await _conversations
                .FindByPairAsync(command.OnBehalfOf, command.Counterpart, cancellationToken)
                .ConfigureAwait(false);

            // A refused send stores nothing: Send throws before anything is added, so a refused first message leaves no
            // empty conversation behind.
            var conversation = existing ?? Conversation.Start(command.OnBehalfOf, command.Counterpart, now);
            var message = conversation.Send(command.Author, command.OnBehalfOf, command.Text, basis, now, command.Context);

            if (existing is null)
                await _conversations.AddAsync(conversation, cancellationToken).ConfigureAwait(false);
            await _conversations.AddMessageAsync(message, cancellationToken).ConfigureAwait(false);
            if (alongside is not null)
                await alongside(message, cancellationToken).ConfigureAwait(false);

            try
            {
                await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return new SendMessageResult(conversation.Id, message.Id);
            }
            catch (ConversationPairAlreadyExistsException) when (existing is null && attempt == 0)
            {
                // Two first sends of one pair raced and this one lost (A0 note, 4.1): send into the winner. The pending adds
                // were discarded by the repository, and ConversationStarted is raised only by the insert that won.
            }
        }
    }
}
