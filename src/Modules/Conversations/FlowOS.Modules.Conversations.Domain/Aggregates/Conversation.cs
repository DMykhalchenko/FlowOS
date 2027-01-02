// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// A conversation between two parties, one per unordered pair (A0 note, Q3). It is an aggregate root with **no scope
/// marker**: one side is a person, the other may be a person or a space, so it is neither <c>ITenantOwned</c> nor
/// <c>IPlatformOwned</c> (ADR-0025 item 2, DEC-262 item 9, DEC-360). A space reads it by participant, never by a global
/// query. Domain refusals are <see cref="InvalidOperationException"/> with <c>conversations.*</c> keys.
/// </summary>
public sealed class Conversation : IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    private Conversation() { }

    private Conversation(ConversationId id, ConversationParty partyA, ConversationParty partyB, DateTimeOffset startedAt)
    {
        Id = id;
        PartyA = partyA;
        PartyB = partyB;
        StartedAt = startedAt;
    }

    public ConversationId Id { get; private set; }

    /// <summary>The first party in the canonical order (<see cref="ConversationParty.CompareTo"/>).</summary>
    public ConversationParty PartyA { get; private set; }

    public ConversationParty PartyB { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? LastMessageAt { get; private set; }

    /// <summary>What party A has read up to. For a space party the mark is shared by everyone who writes for it (Q2).</summary>
    public DateTimeOffset? ReadUpToA { get; private set; }

    public DateTimeOffset? ReadUpToB { get; private set; }

    /// <summary>
    /// Party A deleted their account (D24-Q7). One flag per party, not one «erased party»: when both delete, the aggregate
    /// remembers both — a single slot would keep the first and silently forget the second.
    /// </summary>
    public bool ErasedA { get; private set; }

    public bool ErasedB { get; private set; }

    /// <summary>
    /// When party A stopped the messages of party B (#14135), or null. One mark per party, like the read mark: each side blocks for itself, and
    /// taking one off never takes off the other. It stops messages only — bookings and the notices about them are not this module's.
    /// </summary>
    public DateTimeOffset? BlockedAtA { get; private set; }

    public DateTimeOffset? BlockedAtB { get; private set; }

    /// <summary>Once either party is erased the conversation is read-only for good.</summary>
    public bool IsReadOnly => ErasedA || ErasedB;

    /// <summary>
    /// An operator closed this support thread (D52-X41): set by <see cref="CloseSupport"/>, cleared by the next message of the counterpart. «New», «waiting»
    /// and «answered» are not stored — they are read off the last message — so this is the one fact about the queue that is.
    /// </summary>
    public DateTimeOffset? SupportClosedAt { get; private set; }

    /// <summary>The number of the FlowOS issue made from this thread (D52-X41, the mechanism of a feedback's linked issue), or null.</summary>
    public int? SupportTaskNumber { get; private set; }

    public bool IsErased(ConversationParty party) =>
        party == PartyA ? ErasedA : party == PartyB && ErasedB;

    /// <summary>Whether <paramref name="party"/> itself stopped the other side's messages. False for a stranger.</summary>
    public bool IsBlockedBy(ConversationParty party) =>
        party == PartyA ? BlockedAtA is not null : party == PartyB && BlockedAtB is not null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Two distinct parties, never a space with a space (D24-I3: only space-or-teacher ↔ student). The pair is stored in
    /// the canonical order, so a caller does not have to know which side is «first».
    /// </summary>
    public static Conversation Start(ConversationParty one, ConversationParty other, DateTimeOffset now)
    {
        if (one == other || (one.IsSpace && other.IsSpace))
            throw new InvalidOperationException("conversations.invalid_parties");
        // DEC-425: the platform is one fixed party, never an id somebody names (and never with itself: `one == other` above).
        if ((one.IsPlatform && one.Id != ConversationParty.PlatformId) || (other.IsPlatform && other.Id != ConversationParty.PlatformId))
            throw new InvalidOperationException("conversations.invalid_parties");

        var (a, b) = one.CompareTo(other) <= 0 ? (one, other) : (other, one);
        var conversation = new Conversation(ConversationId.New(), a, b, now);
        conversation._domainEvents.Add(new ConversationStarted(conversation.Id, a, b, now));
        return conversation;
    }

    public bool Includes(ConversationParty party) => party == PartyA || party == PartyB;

    /// <summary>«Підтримка FlowOS» (DEC-425): one side is the platform. In the canonical order the platform is always party B.</summary>
    public bool IsSupport => PartyA.IsPlatform || PartyB.IsPlatform;

    /// <summary>
    /// Stores a message written by <paramref name="author"/> on behalf of <paramref name="onBehalfOf"/>. The caller has
    /// already asked the two kernel contracts and passes the basis it found; a conversation does not ask, so the guarantee
    /// that no refused send is stored rests on the caller passing <see cref="WriteBasis.None"/> for a refusal — and on a
    /// test that holds the only place a basis is decided (A0 note, 4.2). Whether the author may write for a space (DEC-257)
    /// is checked by the caller too: roles are not this module's knowledge.
    /// </summary>
    public Message Send(
        PlatformActorId author,
        ConversationParty onBehalfOf,
        string? text,
        WriteBasis basis,
        DateTimeOffset now,
        MessageContext? context = null)
    {
        // D24-Q7: an erased participant closes the thread before any other answer — it is not a lost relationship.
        if (IsReadOnly)
            throw new InvalidOperationException("conversations.participant_deleted");

        if (!Includes(onBehalfOf))
            throw new InvalidOperationException("conversations.not_a_participant");

        // A person writes as themselves; only a space is written for by someone else.
        if (onBehalfOf.IsPerson && onBehalfOf.Id != author.Value)
            throw new InvalidOperationException("conversations.not_a_participant");

        if (basis == WriteBasis.None)
            throw new InvalidOperationException("conversations.no_basis");
        // DEC-425: the support basis belongs to a support pair and to nothing else — a made-up basis would let a person-to-person thread
        // skip its own, and a support thread must not rest on a relationship that is not there.
        if ((basis == WriteBasis.Support) != IsSupport)
            throw new InvalidOperationException("conversations.basis_mismatch");

        var recipient = onBehalfOf == PartyA ? PartyB : PartyA;
        // Whoever blocked writes again only after taking the block off; the other side is told that the message did not arrive, and not why.
        if (IsBlockedBy(onBehalfOf))
            throw new InvalidOperationException("conversations.blocked_by_you");
        if (IsBlockedBy(recipient))
            throw new InvalidOperationException("conversations.not_delivered");

        var messageText = MessageText.Create(text);

        LastMessageAt = now;
        // D52-X41: the counterpart writing again reopens a thread an operator closed; the operator writing into it does not.
        if (IsSupport && !onBehalfOf.IsPlatform)
            SupportClosedAt = null;
        return Message.Create(Id, author, onBehalfOf, recipient, messageText, now, context);
    }

    /// <summary>
    /// D52-X60: the founder's welcome in a person's «Підтримка FlowOS», written by the founder's account on behalf of the platform. It is
    /// not an exchange, so the thread's last-message time and its closure stay as they were — an operator's list does not move for it —
    /// and it needs no basis: the support pair is nobody's to refuse. Once per thread and kind is held by the caller and by a unique index,
    /// because a message is its own aggregate and this one cannot count them.
    /// </summary>
    public Message Welcome(PlatformActorId founder, WelcomeKind kind, string text, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
            throw new InvalidOperationException("conversations.welcome_kind_unknown");
        if (!IsSupport)
            throw new InvalidOperationException("conversations.not_a_support_thread");
        if (IsReadOnly)
            throw new InvalidOperationException("conversations.participant_deleted");

        // A welcome is to a person: a space's support thread is the space's, and the person who made it is welcomed in their own.
        var recipient = PartyA.IsPlatform ? PartyB : PartyA;
        if (!recipient.IsPerson)
            throw new InvalidOperationException("conversations.invalid_parties");

        var messageText = MessageText.Create(text);
        return Message.Create(Id, founder, ConversationParty.Platform, recipient, messageText, now, kind: kind.ToMessageKind());
    }

    /// <summary>An operator closes the support thread. Idempotent: the first close keeps its time.</summary>
    public void CloseSupport(DateTimeOffset now)
    {
        if (!IsSupport)
            throw new InvalidOperationException("conversations.not_a_support_thread");

        SupportClosedAt ??= now;
    }

    /// <summary>Sets the number of the issue made from this thread, or clears it with null.</summary>
    public void LinkSupportTask(int? number)
    {
        if (!IsSupport)
            throw new InvalidOperationException("conversations.not_a_support_thread");
        if (number is <= 0)
            throw new InvalidOperationException("conversations.invalid_task_number");

        SupportTaskNumber = number;
    }

    /// <summary>Advances a party's read mark. It only moves forward; an older mark changes nothing and raises nothing.</summary>
    public void MarkRead(ConversationParty party, DateTimeOffset readUpTo, DateTimeOffset now)
    {
        if (!Includes(party))
            throw new InvalidOperationException("conversations.not_a_participant");

        var current = party == PartyA ? ReadUpToA : ReadUpToB;
        if (current is { } mark && mark >= readUpTo)
            return;

        if (party == PartyA)
            ReadUpToA = readUpTo;
        else
            ReadUpToB = readUpTo;

        _domainEvents.Add(new ConversationRead(Id, party, readUpTo, now));
    }

    /// <summary><paramref name="party"/> stops the messages of the other side (#14135). Idempotent: the first block keeps its time. Nobody blocks «Підтримка FlowOS».</summary>
    public void Block(ConversationParty party, DateTimeOffset now)
    {
        if (!Includes(party))
            throw new InvalidOperationException("conversations.not_a_participant");
        if (IsSupport)
            throw new InvalidOperationException("conversations.support_cannot_be_blocked");

        if (party == PartyA)
            BlockedAtA ??= now;
        else
            BlockedAtB ??= now;
    }

    /// <summary>Takes off the block <paramref name="party"/> set; a block of the other side stays. Idempotent.</summary>
    public void Unblock(ConversationParty party)
    {
        if (!Includes(party))
            throw new InvalidOperationException("conversations.not_a_participant");

        if (party == PartyA)
            BlockedAtA = null;
        else
            BlockedAtB = null;
    }

    /// <summary>One participant deleted their account (D24-Q7): the thread stays readable and takes no new message.</summary>
    public void MarkParticipantErased(ConversationParty party)
    {
        if (!Includes(party))
            throw new InvalidOperationException("conversations.not_a_participant");

        if (party == PartyA)
            ErasedA = true;
        else
            ErasedB = true;
    }

    /// <summary>The read mark of a party, or null for a stranger. Unread is computed from it, never stored: a message after the mark that the party did not write.</summary>
    public DateTimeOffset? ReadUpTo(ConversationParty party) =>
        party == PartyA ? ReadUpToA : party == PartyB ? ReadUpToB : null;
}
