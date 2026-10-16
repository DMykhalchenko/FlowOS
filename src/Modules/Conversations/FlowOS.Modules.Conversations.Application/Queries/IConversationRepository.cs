// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// The store of conversations and their messages — one unit of work, because a first send stores a conversation and its
/// first message together or not at all. **Reading is by participant, structurally:** every read takes the party the caller
/// acts as and returns nothing for a conversation that party is not in, so a space can never read another space's
/// conversation and a person never reads someone else's (ADR-0025 consequences, INV-PRIV-003) — there is deliberately no
/// «find by id alone».
/// </summary>
public interface IConversationRepository
{
    /// <summary>The conversation of this unordered pair, whichever side is given first, or null.</summary>
    Task<Conversation?> FindByPairAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken);

    /// <summary>The conversation, only when <paramref name="participant"/> is one of its two parties; null otherwise.</summary>
    Task<Conversation?> FindForParticipantAsync(ConversationId id, ConversationParty participant, CancellationToken cancellationToken);

    /// <summary>Conversations this party is in, most recently active first.</summary>
    Task<IReadOnlyList<Conversation>> ListForParticipantAsync(ConversationParty participant, int skip, int take, CancellationToken cancellationToken);

    /// <summary>A page of messages, newest first, older than <paramref name="before"/> when given.</summary>
    Task<IReadOnlyList<Message>> GetMessagesAsync(ConversationId id, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    /// <summary>Messages after <paramref name="readUpTo"/> that this party did not write — unread is computed, never stored.</summary>
    Task<int> CountUnreadAsync(ConversationId id, ConversationParty reader, DateTimeOffset? readUpTo, CancellationToken cancellationToken);

    Task AddAsync(Conversation conversation, CancellationToken cancellationToken);

    Task AddMessageAsync(Message message, CancellationToken cancellationToken);

    /// <summary>
    /// Stores what was added. When another writer stored the same pair first, the unique index on the canonical pair fires
    /// and this throws <see cref="ConversationPairAlreadyExistsException"/> **after discarding the pending adds**, so the
    /// caller can read the winner and send into it.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
