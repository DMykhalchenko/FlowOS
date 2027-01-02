// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Web.Conversations;

// DEC-425: `Platform` is «Підтримка FlowOS» — a counterpart with no name and no face of its own here; the screen titles it.
public enum ConversationCounterpartKind { Person, Space, Platform }

// What the reader is to the space the counterpart belongs to, as far as a row's context line needs it. The word that names it is
// the screen's — «учень», «учениця» and the rest are copy and gender, not data.
public enum ConversationRelation { None, StudentOfThisSpace, LeadsInThisSpace }

public sealed record ConversationLastMessage(
    Guid AuthorActorId, string? AuthorName, bool IsMine, Guid? WrittenForSpaceId, string Text, bool IsRedacted, DateTimeOffset SentAt);

// A row of «Повідомлення». `ActingForSpaceId` is the space whose list the row came from (null: the reader's own conversations),
// so a person who is also a host can tell their two threads with one student apart (D24-Q13).
public sealed record ConversationRow(
    Guid ConversationId,
    ConversationCounterpartKind CounterpartKind,
    Guid CounterpartId,
    string? CounterpartName,
    ConversationRelation Relation,
    Guid? ActingForSpaceId,
    string? ActingForSpaceName,
    DateTimeOffset? LastMessageAt,
    int UnreadCount,
    bool IsReadOnly,
    ConversationLastMessage? Last,
    string? CounterpartAvatarRef = null,
    bool IsBlockedByMe = false);

public sealed record ConversationMessage(
    Guid Id, Guid AuthorActorId, string? AuthorName, bool IsMine, bool FromMySide, Guid? WrittenForSpaceId, string? WrittenForSpaceName,
    string Text, bool IsRedacted, DateTimeOffset SentAt, MessageCard? Card = null, MessageKind Kind = MessageKind.Regular);

// `CounterpartReadUpTo`: how far the OTHER side has read (their mark in a conversation of two) — what turns the one tick of an own message into two.
public sealed record ConversationThread(
    ConversationRow Header, IReadOnlyList<ConversationMessage> Messages, bool HasOlder, string? OlderBeforeToken, DateTimeOffset? CounterpartReadUpTo = null);

// D52-H1 (#9746) — where a search inside a chat found its text: the message and the instant it was sent, newest first. The screen counts the hits, steps through them and loads what lies between.
public sealed record ChatSearchHit(Guid MessageId, DateTimeOffset SentAt);

public enum ConversationsResultKind { Success, Refused, NotFound }

// `Message` is a domain key (`conversations.no_basis`, …) for a Refused result — the page localizes it through the same
// DomainErrorLocalizer every other surface uses; it is never shown raw.
public sealed record ConversationsResult<T>(ConversationsResultKind Kind, T? Value = default, string? Message = null)
{
    public static ConversationsResult<T> Success(T value) => new(ConversationsResultKind.Success, value);

    public static ConversationsResult<T> Refused(string key) => new(ConversationsResultKind.Refused, Message: key);

    public static ConversationsResult<T> NotFound() => new(ConversationsResultKind.NotFound);
}

// #7459 (A6). Everything the «Вхідні» screens ask of Conversations, composed with what only Web may join: the counterpart's name
// (a profile — Conversations references the kernel and knows ids), the space's name (Platform), and whether the counterpart is a
// student of the space the reader acts for (CRM).
//
// The reader is always a PERSON. A person who is an owner or administrator of a space also reads that space's conversations, as
// the space — and the spaces are NEVER taken on the caller's word: each one the caller names is checked once per operation through
// ISpaceAuthority, and one the person is not in is simply not listed (D24-Q9a, Q14).
//
// Resolved per operation from a fresh scope (ADR-0014, #2453): the page, the bell and the live signal all read on one circuit, and
// they would share one DbContext otherwise.
public interface IConversationsClient
{
    Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);

    // What the tab title and the bell show: the unread conversations across the person's own list and each space they act for.
    // The SAME authority-filtered reads as ListAsync, so the number cannot exceed the list (A0 note, Q14).
    Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);

    // `olderThanToken` is the token a previous page returned; null is the newest page, and so is a token that is not one (it is client
    // input). NotFound is also what «not yours» answers.
    Task<ConversationsResult<ConversationThread>> OpenAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken);

    // D52-H1 (#9746) — where `text` occurs in the WHOLE thread, not only in the loaded page: the hits, newest first. Blank text finds nothing. NotFound is also what «not yours» answers
    // (INV-PRIV-003): the first party the reader acts as that the conversation belongs to searches it.
    Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken);

    // Sends into an existing conversation, as the side the reader is on (`actingForSpaceId` null: as themselves). `context` is what the
    // message is about (a class): it is attached only when the sender has a right to it, and refused with one key — whether or not the
    // class exists — when not (#7874, INV-PRIV-003).
    Task<ConversationsResult<Guid>> SendAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, ConversationContextRef? context, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> MarkReadAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken);

    // #14135: the reader (or the space they act for) stops the other side's messages, or lets them in again. The other side is never told: a send of theirs is refused as not delivered.
    Task<ConversationsResult<bool>> SetBlockedAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken);

    // #14135 — a complaint to «Підтримка FlowOS» about a message of the other side, or with no message about the other side itself. The answer is the support conversation: the reply comes there.
    Task<ConversationsResult<Guid>> ReportAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, MessageReportReason reason, string? details, CancellationToken cancellationToken);

    // #7450 slice 3 — «Написати» from a card: what the screen needs to start a conversation that may not exist yet. `actingForSpaceId` is only
    // a HINT from the URL: a space the reader is not an owner or administrator of, a counterpart who is the reader, and a pair with no basis
    // to write and no thread are ONE answer, NotFound (INV-PRIV-003) — nothing says whether the person exists. A pair that already has a thread
    // answers with its id, so the card opens it and never starts a second one (D24-Q3).
    Task<ConversationsResult<NewConversationView>> PrepareNewAsync(
        Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken);

    // The first message of a pair: SendMessage by counterpart, which checks the right to act as the side, the basis, and creates the thread
    // only when the message is accepted. Returns the conversation's id; a refusal comes back as its key and stores nothing.
    Task<ConversationsResult<Guid>> StartAsync(
        Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken);

    // #9400 layer 9 — the other direction of «Написати»: a teacher writes to a SPACE they collaborate with (DEC-397 item 1), as themselves. The
    // reader acts as a person, never for a space; a space that does not exist, one the reader owns or administers, and one with no basis to
    // write and no thread are ONE answer, NotFound (INV-PRIV-003). The name on the empty stream is the space's.
    Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(
        Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken);

    // `context` is what the first message is about (the teacher's own profile, when they answer a space's request — #12156): attached under the same sender rule as SendAsync.
    Task<ConversationsResult<Guid>> StartWithSpaceAsync(
        Guid actorId, Guid counterpartSpaceId, string? text, ConversationContextRef? context, CancellationToken cancellationToken);

    // The teacher's own profile as the card they would attach; null when they have none that can be shown (#12156 layer 5b).
    Task<TeacherCard?> GetOwnTeacherCardAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult<TeacherCard?>(null);

    // DEC-425 (D52-X28) — a person, or the owner or administrator of a space, writes to «Підтримка FlowOS»: the first message makes the thread, later ones
    // go into it. `actingForSpaceId` writes as the space and is checked through the authority every time — a space the reader is not in is NotFound
    // (INV-PRIV-003). The platform side is never written here: only an operator writes as the platform (the operator side, #11550 layer 4).
    Task<ConversationsResult<Guid>> SendToSupportAsync(
        Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken);

    // DEC-425 — the pane before the first message to «Підтримка FlowOS»: the thread of this person (or of the space they act for) when it already exists, to be opened
    // instead of a second one (D24-Q3), otherwise the space's name for the empty stream. A space the reader is not in is NotFound (INV-PRIV-003).
    Task<ConversationsResult<NewConversationView>> PrepareNewSupportAsync(
        Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken);

    // #9400 (board NewChat) — the people a reader acting for a space has a basis to write to: its teachers (an active collaboration, or they lead in it) and its
    // students (linked clients), each once, a person with no account never. `spaceIds` is only a HINT — each one is checked through ISpaceAuthority and one the
    // reader is not in is simply not asked, so a reader who is in none gets an empty list, not an error. The send asks the basis again.
    Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);
}

// One row of the «новий чат» picker: the person, what they are to the space, the name the space knows them by, and the space written for.
// `Name` is the name the chat head shows for the same person (the profile's; else the space's own record); null when there is none, and then `Email` — the record's — is the picker's last fallback, as a second
// line and never as the name (owner 2026-11-03). `AvatarRef` is the photo, or null (the initial stands in).
public sealed record NewChatCandidate(Guid PersonId, SpaceWriteCandidateKind Kind, string? Name, string? Email, string? AvatarRef, Guid SpaceId);

// What the «new conversation» pane shows: the existing thread to open instead (when there is one), or the counterpart's name and the
// space written for, for the header of an empty stream.
public sealed record NewConversationView(Guid? ExistingConversationId, string? CounterpartName, string? SpaceName, string? CounterpartAvatarRef = null);
