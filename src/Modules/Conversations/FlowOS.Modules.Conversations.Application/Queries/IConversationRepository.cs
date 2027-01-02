// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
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

    /// <summary>
    /// The newest <paramref name="take"/> support threads (one side is the platform) that hold at least one message that is not a welcome (D52-X60: a thread the
    /// founder only welcomed is nobody's request and takes no place in the window), most recently active first. **Not scoped to a participant** — it is the operator's read
    /// (D52-X41): the caller is a Platform handler that has checked the role, and never a person's or a space's door.
    /// </summary>
    Task<IReadOnlyList<Conversation>> ListSupportAsync(int take, CancellationToken cancellationToken);

    /// <summary>A support thread by id alone, or null when there is none or the conversation is not a support one. The operator's read, like <see cref="ListSupportAsync"/>.</summary>
    Task<Conversation?> FindSupportAsync(ConversationId id, CancellationToken cancellationToken);

    /// <summary>Which of these conversations hold at least one message written on behalf of the platform that is not a welcome — one query, for the queue's «new» state (a welcome is not the platform's answer, D52-X60).</summary>
    Task<IReadOnlySet<ConversationId>> GetPlatformWrittenAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken);

    /// <summary>A page of messages, newest first, strictly older than the <paramref name="before"/> cursor when given.</summary>
    Task<IReadOnlyList<Message>> GetMessagesAsync(ConversationId id, MessageCursor? before, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Where <paramref name="text"/> occurs in the WHOLE thread (D52-H1, #9746): the position (instant, id) of every message that contains it, newest first, at most <paramref name="take"/>.
    /// The match ignores case and the text is a literal — a <c>%</c> or <c>_</c> in it means itself. A redacted message has no text and is never a match. Like <see cref="GetMessagesAsync"/> it
    /// is by conversation id alone: the caller has ALREADY read the conversation by participant (<see cref="FindForParticipantAsync"/>) and must not call it otherwise.
    /// </summary>
    Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(ConversationId id, string text, int take, CancellationToken cancellationToken);

    /// <summary>
    /// The newest message of each of these conversations, in ONE query (the list's «last message» line): by (SentAt, Id), the
    /// same total order the pages use, so two messages in one instant give a stable answer. A conversation with no message
    /// is absent from the result.
    /// <para>
    /// <b>Not scoped to a reader.</b> Unlike the reads above it takes no participant: the caller passes the ids of conversations it
    /// has ALREADY read by participant (<c>ListForParticipantAsync</c>), and must pass nothing else. The guarantee of INV-PRIV-003
    /// is kept by the handler, not by this method. The whole message is read and the preview is cut by the caller, by text
    /// elements — a few kilobytes at most per row (the 8000-unit ceiling), traded for not splitting a sequence in SQL.
    /// </para>
    /// </summary>
    Task<IReadOnlyDictionary<ConversationId, Message>> GetLastMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken);

    /// <summary>
    /// As <see cref="GetLastMessagesAsync"/>, with the welcomes left out (D52-X60): the operator's queue reads the exchange, so a second welcome that arrives after
    /// the person wrote does not make the thread read as answered. A conversation with only welcomes is absent. Not scoped to a reader either: the operator's read.
    /// </summary>
    Task<IReadOnlyDictionary<ConversationId, Message>> GetLastExchangedMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken);

    /// <summary>
    /// Unread per conversation, in ONE query: messages after the reader's read mark that the reader did not write — unread is
    /// computed, never stored. A conversation with nothing unread may be absent from the result (read it as 0).
    /// </summary>
    Task<IReadOnlyDictionary<ConversationId, int>> CountUnreadAsync(
        ConversationParty reader,
        IReadOnlyCollection<ConversationId> conversations,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes the text of every message written on behalf of <paramref name="party"/>, in every conversation, in one statement
    /// (D24-Q7). Idempotent; returns how many messages changed. It acts on the party's OWN data — it is the erasure path, never
    /// a read by someone else.
    /// </summary>
    Task<int> RedactMessagesOnBehalfOfAsync(ConversationParty party, CancellationToken cancellationToken);

    /// <summary>A page of the messages a person AUTHORED (on behalf of anyone), oldest first — what that person may take with them.</summary>
    Task<IReadOnlyList<Message>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Whether the conversation holds a message of this kind — the welcome's «once per thread and kind» (D52-X60).</summary>
    Task<bool> HasMessageOfKindAsync(ConversationId id, MessageKind kind, CancellationToken cancellationToken);

    Task AddAsync(Conversation conversation, CancellationToken cancellationToken);

    Task AddMessageAsync(Message message, CancellationToken cancellationToken);

    /// <summary>A message of this conversation, or null.</summary>
    Task<Message?> FindMessageAsync(ConversationId conversation, MessageId id, CancellationToken cancellationToken);

    /// <summary>A complaint (#14135): added with the message that carries its words and discarded with it when the save loses the race on the pair.</summary>
    Task AddReportAsync(MessageReport report, CancellationToken cancellationToken);

    /// <summary>The newest complaint written into each of these support threads; a thread with none is absent.</summary>
    Task<IReadOnlyDictionary<ConversationId, MessageReport>> GetNewestReportsAsync(IReadOnlyCollection<ConversationId> supportThreads, CancellationToken cancellationToken);

    /// <summary>The complaints a person sent, oldest first — what they may take with them.</summary>
    Task<IReadOnlyList<MessageReport>> GetReportsByAsync(PlatformActorId person, CancellationToken cancellationToken);

    /// <summary>Deletes the complaints a person sent: part of their erasure. Idempotent.</summary>
    Task<int> RemoveReportsByAsync(PlatformActorId person, CancellationToken cancellationToken);

    /// <summary>
    /// Stores what was added. When another writer stored the same pair first, the unique index on the canonical pair fires
    /// and this throws <see cref="ConversationPairAlreadyExistsException"/> **after discarding everything this save was about to
    /// write — the pending conversation and message AND the outbox rows the interceptor drained for their events**, so the
    /// caller can read the winner and send into it. Dropping only the entities would leave those outbox rows tracked as added,
    /// and the retry's successful save would write a phantom <c>ConversationStarted</c> and <c>MessageSent</c> for things that
    /// never existed. Detach exactly the delta this save added (a snapshot of the added entries taken before it), not every
    /// added entry: the scoped context is shared by other components in a circuit. A second welcome of one kind in one thread is
    /// discarded the same way and throws <see cref="WelcomeAlreadyPostedException"/> (D52-X60).
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
