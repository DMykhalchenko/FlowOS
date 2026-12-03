// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>
/// The founder's welcome of <paramref name="Kind"/> to <paramref name="Person"/>, written by <paramref name="Founder"/> into the person's «Підтримка FlowOS»
/// (D52-X60). Who is new, which moment it is and whether the release flag is on are the caller's: this only stores it, once.
/// </summary>
public sealed record PostWelcomeCommand(PlatformActorId Person, PlatformActorId Founder, WelcomeKind Kind, string Text);

public enum WelcomeOutcome
{
    Posted = 0,

    /// <summary>The thread already holds this welcome: a repeated delivery, which changes nothing.</summary>
    AlreadyPosted = 1,

    /// <summary>The person deleted their account and the thread takes no message: nothing to welcome.</summary>
    ThreadClosed = 2,
}

/// <summary>
/// Idempotent per thread and kind, because more than one door asks for the same welcome (D52-X60a: the teaching one at <c>/activate</c> and
/// again when the person makes a space) and a request may repeat: a welcome already there is answered <see cref="WelcomeOutcome.AlreadyPosted"/>,
/// and two calls that race both pass the read and one loses on the unique index — that one discards its own writes and answers the same.
/// </summary>
public sealed class PostWelcomeHandler
{
    private readonly IConversationRepository _conversations;
    private readonly TimeProvider _time;

    public PostWelcomeHandler(IConversationRepository conversations, TimeProvider time)
    {
        _conversations = conversations;
        _time = time;
    }

    public async Task<WelcomeOutcome> HandleAsync(PostWelcomeCommand command, CancellationToken cancellationToken)
    {
        var platform = ConversationParty.Platform;
        var person = ConversationParty.Person(command.Person);
        var kind = command.Kind.ToMessageKind();
        for (var attempt = 0; ; attempt++)
        {
            var now = _time.GetUtcNow();
            var existing = await _conversations.FindByPairAsync(platform, person, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                if (existing.IsReadOnly)
                    return WelcomeOutcome.ThreadClosed;
                if (await _conversations.HasMessageOfKindAsync(existing.Id, kind, cancellationToken).ConfigureAwait(false))
                    return WelcomeOutcome.AlreadyPosted;
            }

            var conversation = existing ?? Conversation.Start(platform, person, now);
            var message = conversation.Welcome(command.Founder, command.Kind, command.Text, now);
            if (existing is null)
                await _conversations.AddAsync(conversation, cancellationToken).ConfigureAwait(false);
            await _conversations.AddMessageAsync(message, cancellationToken).ConfigureAwait(false);
            try
            {
                await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return WelcomeOutcome.Posted;
            }
            catch (WelcomeAlreadyPostedException)
            {
                return WelcomeOutcome.AlreadyPosted;
            }
            catch (ConversationPairAlreadyExistsException) when (existing is null && attempt == 0)
            {
                // The person's first message and this welcome made the thread at once and this one lost: welcome into the winner.
            }
        }
    }
}
