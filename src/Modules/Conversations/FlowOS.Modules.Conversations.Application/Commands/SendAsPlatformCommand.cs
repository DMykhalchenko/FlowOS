// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>
/// An operator writes to <paramref name="Counterpart"/> as the platform — into the thread «Підтримка FlowOS» of that person or space (DEC-425, D52-X28). The
/// operator is stored as the author with <c>OnBehalfOf = Platform</c> and is never shown to the counterpart by id or surname.
/// </summary>
public sealed record SendAsPlatformCommand(PlatformActorId Operator, ConversationParty Counterpart, string? Text);

/// <summary>
/// Who may write as the platform is NOT decided here: roles are not this module's knowledge, so the caller — a Platform operator handler that has checked the
/// role, required a reason and written the audit entry (ADR-0022) — is the only door, and <see cref="PartyAccess"/> deliberately refuses the platform as a party
/// a person's or a space's door may act as. The support basis is nobody's to refuse; the first message makes the thread, later ones go into it.
/// </summary>
public sealed class SendAsPlatformHandler
{
    private readonly IConversationRepository _conversations;
    private readonly WriteBasisPolicy _policy;
    private readonly TimeProvider _time;

    public SendAsPlatformHandler(IConversationRepository conversations, WriteBasisPolicy policy, TimeProvider time)
    {
        _conversations = conversations;
        _policy = policy;
        _time = time;
    }

    public async Task<SendMessageResult> HandleAsync(SendAsPlatformCommand command, CancellationToken cancellationToken)
    {
        var platform = ConversationParty.Platform;
        var basis = await _policy.DecideAsync(platform, command.Counterpart, cancellationToken).ConfigureAwait(false);

        for (var attempt = 0; ; attempt++)
        {
            var now = _time.GetUtcNow();
            var existing = await _conversations.FindByPairAsync(platform, command.Counterpart, cancellationToken).ConfigureAwait(false);

            // A refused send stores nothing: Start and Send throw before anything is added (the platform with a platform, an empty text, an erased counterpart).
            var conversation = existing ?? Conversation.Start(platform, command.Counterpart, now);
            var message = conversation.Send(command.Operator, platform, command.Text, basis, now);
            if (existing is null)
                await _conversations.AddAsync(conversation, cancellationToken).ConfigureAwait(false);
            await _conversations.AddMessageAsync(message, cancellationToken).ConfigureAwait(false);

            try
            {
                await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return new SendMessageResult(conversation.Id, message.Id);
            }
            catch (ConversationPairAlreadyExistsException) when (existing is null && attempt == 0)
            {
                // Two first sends of one pair raced and this one lost: send into the winner, as SendMessageHandler does.
            }
        }
    }
}
