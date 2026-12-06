// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;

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
    string? CounterpartAvatarRef = null);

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
public sealed record NewConversationView(Guid? ExistingConversationId, string? CounterpartName, string? SpaceName);

public sealed class ConversationsClient : IConversationsClient
{
    private const int PageSize = 50;

    private readonly IServiceScopeFactory _scopeFactory;

    public ConversationsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var rows = await ListRowsAsync(sp, new PlatformActorId(actorId), spaceIds, cancellationToken).ConfigureAwait(false);
        return ConversationsResult<IReadOnlyList<ConversationRow>>.Success(rows);
    }

    public async Task<ConversationsResult<int>> UnreadAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var list = sp.GetRequiredService<ListConversationsHandler>();
        var unread = 0;
        foreach (var party in await ActingPartiesAsync(sp, actor, spaceIds, cancellationToken).ConfigureAwait(false))
        {
            var summaries = await list.HandleAsync(new ListConversationsQuery(actor, party, 0, 100), cancellationToken).ConfigureAwait(false);
            unread += summaries.Count(s => s.UnreadCount > 0);
        }

        // The team chats pinned in the list count too (DEC-397 item 6: muted, but counted): the SAME handler as the list, so the number never exceeds what the list shows.
        var team = await sp.GetRequiredService<FlowOS.Modules.Conversations.Application.Queries.ListTeamChatsHandler>()
            .HandleAsync(new FlowOS.Modules.Conversations.Application.Queries.ListTeamChatsQuery(actor, [.. spaceIds.Select(id => new TenantId(id))]), cancellationToken)
            .ConfigureAwait(false);
        unread += team.Count(t => t.Unread > 0);

        return ConversationsResult<int>.Success(unread);
    }

    public async Task<ConversationsResult<ConversationThread>> OpenAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var id = new ConversationId(conversationId);
        var repository = sp.GetRequiredService<IConversationRepository>();

        // «Not found» and «not yours» are the same answer (INV-PRIV-003): the first party the reader acts as that the conversation
        // belongs to opens it; if none does, nothing is said about whether it exists.
        foreach (var party in await ActingPartiesAsync(sp, actor, spaceIds, cancellationToken).ConfigureAwait(false))
        {
            var conversation = await repository.FindForParticipantAsync(id, party, cancellationToken).ConfigureAwait(false);
            if (conversation is null)
                continue;

            var cursor = DecodeCursor(olderThanToken);
            var page = await sp.GetRequiredService<GetMessagesHandler>()
                .HandleAsync(new GetMessagesQuery(actor, party, id, cursor, PageSize + 1), cancellationToken)
                .ConfigureAwait(false);

            var shown = page.Take(PageSize).ToList();
            var names = new NameBook(sp, cancellationToken);
            var header = await RowOfAsync(sp, names, actor, party, conversation, cancellationToken).ConfigureAwait(false);

            // One answer per distinct class, asked for THIS reader acting as `party` — never for the sender.
            var cards = new Dictionary<Guid, ClassCard?>();
            foreach (var classId in shown.Where(m => m.Context is { Kind: ClassCardAccess.ClassKind }).Select(m => m.Context!.Value.Id).Distinct())
                cards[classId] = await ClassCardAccess.ResolveForReaderAsync(sp, actor, party, classId, cancellationToken).ConfigureAwait(false);

            var teachers = new Dictionary<Guid, TeacherCard?>();
            foreach (var teacherId in shown.Where(m => m.Context is { Kind: TeacherCardAccess.TeacherKind }).Select(m => m.Context!.Value.Id).Distinct())
                teachers[teacherId] = await TeacherCardAccess.ResolveAsync(sp, teacherId, cancellationToken).ConfigureAwait(false);

            var messages = new List<ConversationMessage>(shown.Count);
            foreach (var m in shown.AsEnumerable().Reverse())
            {
                var (authorId, authorName) = await names.AuthorOfAsync(m.OnBehalfOf, m.Author).ConfigureAwait(false);
                messages.Add(new ConversationMessage(
                    m.Id.Value, authorId, authorName, !m.OnBehalfOf.IsPlatform && m.Author == actor,
                    m.OnBehalfOf == party,
                    m.OnBehalfOf.IsSpace ? m.OnBehalfOf.Id : null,
                    m.OnBehalfOf.IsSpace ? await names.SpaceAsync(new TenantId(m.OnBehalfOf.Id)).ConfigureAwait(false) : null,
                    m.Text, m.IsRedacted, m.SentAt, CardOf(m, cards, teachers), m.Kind));
            }

            var hasOlder = page.Count > PageSize;
            return ConversationsResult<ConversationThread>.Success(
                new ConversationThread(header, messages, hasOlder, hasOlder ? EncodeCursor(shown[^1].Cursor) : null,
                    conversation.ReadUpTo(conversation.PartyA == party ? conversation.PartyB : conversation.PartyA)));
        }

        return ConversationsResult<ConversationThread>.NotFound();
    }

    public async Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var id = new ConversationId(conversationId);
        var repository = sp.GetRequiredService<IConversationRepository>();

        // As OpenAsync: the first party the reader acts as that the conversation belongs to searches it; if none does, nothing is said about whether it exists.
        foreach (var party in await ActingPartiesAsync(sp, actor, spaceIds, cancellationToken).ConfigureAwait(false))
        {
            if (await repository.FindForParticipantAsync(id, party, cancellationToken).ConfigureAwait(false) is null)
                continue;

            var hits = await sp.GetRequiredService<SearchMessagesHandler>()
                .HandleAsync(new SearchMessagesQuery(actor, party, id, text), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success([.. hits.Select(h => new ChatSearchHit(h.Id.Value, h.SentAt))]);
        }

        return ConversationsResult<IReadOnlyList<ChatSearchHit>>.NotFound();
    }

    public async Task<ConversationsResult<Guid>> SendAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, ConversationContextRef? context, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var as_ = ActingAs(actor, actingForSpaceId);
        var conversation = await FindAsync(sp, actor, as_, conversationId, cancellationToken).ConfigureAwait(false);
        if (conversation is null)
            return ConversationsResult<Guid>.NotFound();

        var counterpart = conversation.PartyA == as_ ? conversation.PartyB : conversation.PartyA;

        MessageContext? about = null;
        if (context is { } named)
        {
            var (made, refusal) = await AttachAsync(sp, actor, as_, named, cancellationToken).ConfigureAwait(false);
            if (refusal is not null)
                return ConversationsResult<Guid>.Refused(refusal);

            about = made;
        }

        try
        {
            var sent = await sp.GetRequiredService<SendMessageHandler>()
                .HandleAsync(new SendMessageCommand(actor, as_, counterpart, text, about), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<Guid>.Success(sent.MessageId.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<Guid>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<bool>> MarkReadAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var as_ = ActingAs(actor, actingForSpaceId);
        var conversation = await FindAsync(sp, actor, as_, conversationId, cancellationToken).ConfigureAwait(false);
        if (conversation is null)
            return ConversationsResult<bool>.NotFound();

        try
        {
            await sp.GetRequiredService<MarkConversationReadHandler>()
                .HandleAsync(new MarkConversationReadCommand(actor, as_, conversation.Id, readUpTo), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<bool>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<NewConversationView>> PrepareNewAsync(
        Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var counterpart = ConversationParty.Person(new PlatformActorId(counterpartPersonId));
        var as_ = ActingAs(actor, actingForSpaceId);
        if (counterpart == as_ || !await MayActAsync(sp, actor, as_, cancellationToken).ConfigureAwait(false))
            return ConversationsResult<NewConversationView>.NotFound();

        return await PrepareAsync(sp, as_, counterpart, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(
        Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var counterpart = ConversationParty.Space(new TenantId(counterpartSpaceId));
        if (await MayActAsync(sp, actor, counterpart, cancellationToken).ConfigureAwait(false))
            return ConversationsResult<NewConversationView>.NotFound();

        return await PrepareAsync(sp, ConversationParty.Person(actor), counterpart, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var actor = new PlatformActorId(actorId);
        var sources = sp.GetServices<ISpaceWriteCandidates>().ToList();
        var rows = new List<(SpaceWriteCandidate Candidate, Guid Space)>();
        foreach (var party in await ActingPartiesAsync(sp, actor, spaceIds, cancellationToken).ConfigureAwait(false))
        {
            if (!party.IsSpace)
                continue;

            var space = new TenantId(party.Id);
            var merged = new Dictionary<Guid, SpaceWriteCandidate>();
            foreach (var source in sources)
            {
                foreach (var candidate in await source.ListAsync(space, cancellationToken).ConfigureAwait(false))
                {
                    // A person who is both a teacher and a student of the space is listed once, as a teacher.
                    if (candidate.Person != actor && (!merged.TryGetValue(candidate.Person.Value, out var known) || candidate.Kind < known.Kind))
                        merged[candidate.Person.Value] = candidate;
                }
            }

            rows.AddRange(merged.Values.Select(c => (Candidate: c, Space: space.Value)));
        }

        var names = await ProfileNamesAsync(sp, [.. rows.Select(r => r.Candidate.Person).Distinct()], cancellationToken).ConfigureAwait(false);
        var faces = rows.Count == 0
            ? new Dictionary<Guid, string>()
            : await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>().GetManyAsync([.. rows.Select(r => r.Candidate.Person).Distinct()], cancellationToken).ConfigureAwait(false);

        var candidates = rows.Select(r =>
        {
            var record = string.IsNullOrWhiteSpace(r.Candidate.Name) ? null : r.Candidate.Name.Trim();
            var name = names.TryGetValue(r.Candidate.Person.Value, out var profile) ? profile : record;
            return new NewChatCandidate(
                r.Candidate.Person.Value, r.Candidate.Kind, name, string.IsNullOrWhiteSpace(r.Candidate.Email) ? null : r.Candidate.Email.Trim(),
                faces.TryGetValue(r.Candidate.Person.Value, out var face) && !string.IsNullOrEmpty(face) ? face : null, r.Space);
        });

        return ConversationsResult<IReadOnlyList<NewChatCandidate>>.Success(
            [.. candidates.OrderBy(r => r.Kind).ThenBy(r => r.Name ?? r.Email ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)]);
    }

    // The name the chat head shows for a person is their PROFILE's: the student profile first, the practitioner profile as the fallback (NameBook.PersonAsync, the same order). Here for a whole list: the practitioner
    // profiles in one read, the student profiles one by one (the repository has no bulk read) — so a person has ONE name in every place (owner 2026-11-03). A person with neither is not in the answer.
    private static async Task<IReadOnlyDictionary<Guid, string>> ProfileNamesAsync(
        IServiceProvider sp, IReadOnlyList<PlatformActorId> people, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        if (people.Count == 0)
            return names;

        var students = sp.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.IStudentProfileRepository>();
        var practitioners = (await sp.GetRequiredService<FlowOS.Modules.Practitioner.Application.Queries.IPractitionerProfileRepository>()
            .GetByActorIdsAsync(people, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.ActorId.Value, p => p.DisplayName);

        foreach (var person in people)
        {
            var student = await students.FindByActorAsync(person, cancellationToken).ConfigureAwait(false);
            var name = !string.IsNullOrWhiteSpace(student?.DisplayName) ? student.DisplayName : practitioners.GetValueOrDefault(person.Value);
            if (!string.IsNullOrWhiteSpace(name))
                names[person.Value] = name;
        }

        return names;
    }

    // The pair that already has a thread answers with its id, so the card opens it and never starts a second one (D24-Q3).
    private static async Task<ConversationsResult<NewConversationView>> PrepareAsync(
        IServiceProvider sp, ConversationParty as_, ConversationParty counterpart, CancellationToken cancellationToken)
    {
        var existing = await sp.GetRequiredService<IConversationRepository>()
            .FindByPairAsync(as_, counterpart, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return ConversationsResult<NewConversationView>.Success(new NewConversationView(existing.Id.Value, null, null));

        if (await sp.GetRequiredService<WriteBasisPolicy>().DecideAsync(as_, counterpart, cancellationToken).ConfigureAwait(false) == WriteBasis.None)
            return ConversationsResult<NewConversationView>.NotFound();

        var names = new NameBook(sp, cancellationToken);
        return ConversationsResult<NewConversationView>.Success(new NewConversationView(
            null,
            counterpart.IsSpace
                ? await names.SpaceAsync(new TenantId(counterpart.Id)).ConfigureAwait(false)
                : await names.PersonAsync(new PlatformActorId(counterpart.Id)).ConfigureAwait(false),
            as_.IsSpace ? await names.SpaceAsync(new TenantId(as_.Id)).ConfigureAwait(false) : null));
    }

    public async Task<ConversationsResult<Guid>> StartAsync(
        Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken)
    {
        var actor = new PlatformActorId(actorId);
        var counterpart = ConversationParty.Person(new PlatformActorId(counterpartPersonId));
        var as_ = ActingAs(actor, actingForSpaceId);
        return counterpart == as_
            ? ConversationsResult<Guid>.NotFound()
            : await SendFirstAsync(actor, as_, counterpart, text, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<Guid>> StartWithSpaceAsync(
        Guid actorId, Guid counterpartSpaceId, string? text, ConversationContextRef? context, CancellationToken cancellationToken)
    {
        var actor = new PlatformActorId(actorId);
        var counterpart = ConversationParty.Space(new TenantId(counterpartSpaceId));
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (await MayActAsync(scope.ServiceProvider, actor, counterpart, cancellationToken).ConfigureAwait(false))
            return ConversationsResult<Guid>.NotFound();

        return await SendFirstAsync(actor, ConversationParty.Person(actor), counterpart, text, context, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TeacherCard?> GetOwnTeacherCardAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await TeacherCardAccess.ResolveAsync(scope.ServiceProvider, actorId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<NewConversationView>> PrepareNewSupportAsync(
        Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
    {
        var actor = new PlatformActorId(actorId);
        var as_ = ActingAs(actor, actingForSpaceId);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (!await MayActAsync(sp, actor, as_, cancellationToken).ConfigureAwait(false))
            return ConversationsResult<NewConversationView>.NotFound();

        var existing = await sp.GetRequiredService<IConversationRepository>()
            .FindByPairAsync(as_, ConversationParty.Platform, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return ConversationsResult<NewConversationView>.Success(new NewConversationView(existing.Id.Value, null, null));

        var names = new NameBook(sp, cancellationToken);
        return ConversationsResult<NewConversationView>.Success(new NewConversationView(
            null, null, as_.IsSpace ? await names.SpaceAsync(new TenantId(as_.Id)).ConfigureAwait(false) : null));
    }

    public async Task<ConversationsResult<Guid>> SendToSupportAsync(
        Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken)
    {
        var actor = new PlatformActorId(actorId);
        var as_ = ActingAs(actor, actingForSpaceId);
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            if (!await MayActAsync(scope.ServiceProvider, actor, as_, cancellationToken).ConfigureAwait(false))
                return ConversationsResult<Guid>.NotFound();
        }

        return await SendFirstAsync(actor, as_, ConversationParty.Platform, text, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ConversationsResult<Guid>> SendFirstAsync(
        PlatformActorId actor, ConversationParty as_, ConversationParty counterpart, string? text, CancellationToken cancellationToken) =>
        await SendFirstAsync(actor, as_, counterpart, text, null, cancellationToken).ConfigureAwait(false);

    private async Task<ConversationsResult<Guid>> SendFirstAsync(
        PlatformActorId actor, ConversationParty as_, ConversationParty counterpart, string? text, ConversationContextRef? context, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        MessageContext? about = null;
        if (context is { } named)
        {
            var (made, refusal) = await AttachAsync(scope.ServiceProvider, actor, as_, named, cancellationToken).ConfigureAwait(false);
            if (refusal is not null)
                return ConversationsResult<Guid>.Refused(refusal);

            about = made;
        }

        try
        {
            var sent = await scope.ServiceProvider.GetRequiredService<SendMessageHandler>()
                .HandleAsync(new SendMessageCommand(actor, as_, counterpart, text, about), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<Guid>.Success(sent.ConversationId.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<Guid>.Refused(ex.Message);
        }
    }

    private static async Task<bool> MayActAsync(IServiceProvider sp, PlatformActorId actor, ConversationParty as_, CancellationToken cancellationToken) =>
        !as_.IsSpace
        || await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actor, new TenantId(as_.Id), cancellationToken).ConfigureAwait(false);

    private static MessageCard? CardOf(MessageView m, IReadOnlyDictionary<Guid, ClassCard?> cards, IReadOnlyDictionary<Guid, TeacherCard?> teachers) =>
        m.Context is { } context
            ? new MessageCard(
                context.Kind,
                context.Kind == ClassCardAccess.ClassKind && cards.TryGetValue(context.Id, out var card) ? card : null,
                context.Kind == TeacherCardAccess.TeacherKind && teachers.TryGetValue(context.Id, out var teacher) ? teacher : null)
            : null;

    // What a sender names becomes a stored reference only when they have a right to it: a class by the class rule, a teacher's profile only their own. A missing thing and one the sender has no right to are one answer.
    private static async Task<(MessageContext? About, string? Refusal)> AttachAsync(
        IServiceProvider sp, PlatformActorId actor, ConversationParty as_, ConversationContextRef named, CancellationToken cancellationToken)
    {
        if (!MessageContext.TryCreate(named.Kind, named.Id, out var made) || named.Kind is not (ClassCardAccess.ClassKind or TeacherCardAccess.TeacherKind))
            return (null, DomainErrorCodes.Conversations.ContextInvalid);

        var allowed = named.Kind == ClassCardAccess.ClassKind
            ? await ClassCardAccess.SenderMayAttachAsync(sp, actor, as_, named.Id, cancellationToken).ConfigureAwait(false)
            : !as_.IsSpace && await TeacherCardAccess.SenderMayAttachAsync(sp, actor, named.Id, cancellationToken).ConfigureAwait(false);
        return allowed ? (made, null) : (null, DomainErrorCodes.Conversations.ContextNotPermitted);
    }

    private static ConversationParty ActingAs(PlatformActorId actor, Guid? spaceId) =>
        spaceId is { } space ? ConversationParty.Space(new TenantId(space)) : ConversationParty.Person(actor);

    // The conversation only when `as_` is one of its parties AND the reader may act as `as_` — a space is checked through the
    // authority every time, never taken from the caller.
    private static async Task<Conversation?> FindAsync(
        IServiceProvider sp, PlatformActorId actor, ConversationParty as_, Guid conversationId, CancellationToken cancellationToken)
    {
        if (as_.IsSpace
            && !await sp.GetRequiredService<ISpaceAuthority>()
                .IsOwnerOrAdminAsync(actor, new TenantId(as_.Id), cancellationToken).ConfigureAwait(false))
            return null;

        return await sp.GetRequiredService<IConversationRepository>()
            .FindForParticipantAsync(new ConversationId(conversationId), as_, cancellationToken)
            .ConfigureAwait(false);
    }

    // The parties the reader acts as: themselves, then each space they own or administer — read from the account, not from the tenant claim of the
    // active role (#8024), so the list, the unread count and a thread agree for a person whatever role they are in. `spaceIds` is only a hint.
    private static Task<IReadOnlyList<ConversationParty>> ActingPartiesAsync(
        IServiceProvider sp, PlatformActorId actor, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
        => sp.GetRequiredService<PartyAccess>().ActingPartiesAsync(actor, spaceIds, cancellationToken);

    private static async Task<IReadOnlyList<ConversationRow>> ListRowsAsync(
        IServiceProvider sp, PlatformActorId actor, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        var list = sp.GetRequiredService<ListConversationsHandler>();
        var names = new NameBook(sp, cancellationToken);
        var rows = new List<ConversationRow>();

        foreach (var party in await ActingPartiesAsync(sp, actor, spaceIds, cancellationToken).ConfigureAwait(false))
        {
            var summaries = await list.HandleAsync(new ListConversationsQuery(actor, party, 0, 100), cancellationToken).ConfigureAwait(false);
            foreach (var summary in summaries)
                rows.Add(await RowOfAsync(sp, names, actor, party, summary, cancellationToken).ConfigureAwait(false));
        }

        // Newest first across the person's own list and every space's, as one list; a conversation with no message sorts last.
        return [.. rows.OrderByDescending(r => r.LastMessageAt ?? DateTimeOffset.MinValue).ThenBy(r => r.ConversationId)];
    }

    private static async Task<ConversationRow> RowOfAsync(
        IServiceProvider sp, NameBook names, PlatformActorId actor, ConversationParty acting, ConversationSummary summary,
        CancellationToken cancellationToken)
    {
        ConversationLastMessage? last = null;
        if (summary.Last is { } l)
        {
            var (authorId, authorName) = await names.AuthorOfAsync(l.OnBehalfOf, l.Author).ConfigureAwait(false);
            last = new ConversationLastMessage(
                authorId, authorName, !l.OnBehalfOf.IsPlatform && l.Author == actor,
                l.OnBehalfOf.IsSpace ? l.OnBehalfOf.Id : null, l.Text, l.IsRedacted, l.SentAt);
        }

        return await BuildRowAsync(
            sp, names, acting, summary.Id, summary.Counterpart, summary.LastMessageAt, summary.UnreadCount, summary.IsReadOnly, last, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<ConversationRow> RowOfAsync(
        IServiceProvider sp, NameBook names, PlatformActorId actor, ConversationParty acting, Conversation conversation,
        CancellationToken cancellationToken)
    {
        var counterpart = conversation.PartyA == acting ? conversation.PartyB : conversation.PartyA;
        return await BuildRowAsync(
            sp, names, acting, conversation.Id, counterpart, conversation.LastMessageAt, 0, conversation.IsReadOnly, null, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<ConversationRow> BuildRowAsync(
        IServiceProvider sp, NameBook names, ConversationParty acting, ConversationId id, ConversationParty counterpart,
        DateTimeOffset? lastAt, int unread, bool readOnly, ConversationLastMessage? last, CancellationToken cancellationToken)
    {
        var kind = counterpart.IsPlatform ? ConversationCounterpartKind.Platform
            : counterpart.IsSpace ? ConversationCounterpartKind.Space : ConversationCounterpartKind.Person;
        var name = counterpart.IsPlatform ? null
            : counterpart.IsSpace
                ? await names.SpaceAsync(new TenantId(counterpart.Id)).ConfigureAwait(false)
                : await names.PersonAsync(new PlatformActorId(counterpart.Id)).ConfigureAwait(false);

        // A person the space has as a client: the counterpart is a student of the space the reader acts for. Only asked when the
        // reader acts for a space and the counterpart is a person, which is the one pair the label describes.
        var relation = ConversationRelation.None;
        if (acting.IsSpace && counterpart.IsPerson)
        {
            var clients = await sp.GetRequiredService<IClientRepository>()
                .GetByLinkedActorAcrossTenantsAsync(new PlatformActorId(counterpart.Id), cancellationToken)
                .ConfigureAwait(false);
            if (clients.Any(c => c.TenantId.Value == acting.Id))
                relation = ConversationRelation.StudentOfThisSpace;

            // A teacher the space works with (DEC-397): the counterpart leads in the space the reader acts for. A student and a teacher are told apart in the list by this word.
            if (relation == ConversationRelation.None)
                foreach (var source in sp.GetServices<ISpaceTeamMembers>())
                    if (await source.IsLeaderAsync(new TenantId(acting.Id), new PlatformActorId(counterpart.Id), cancellationToken).ConfigureAwait(false))
                    {
                        relation = ConversationRelation.LeadsInThisSpace;
                        break;
                    }
        }

        return new ConversationRow(
            id.Value, kind, counterpart.Id, name, relation,
            acting.IsSpace ? acting.Id : null,
            acting.IsSpace ? await names.SpaceAsync(new TenantId(acting.Id)).ConfigureAwait(false) : null,
            lastAt, unread, readOnly, last,
            await names.FaceAsync(counterpart).ConfigureAwait(false));
    }

    // The token is the (SentAt, Id) cursor of the oldest message shown, opaque to the page.
    private static string EncodeCursor(MessageCursor cursor) =>
        $"{cursor.SentAt.UtcTicks:x}.{cursor.Id.Value:N}";

    private static MessageCursor? DecodeCursor(string? token)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        // The token comes back from the client, so it is input: a value that is not a valid instant is no cursor, not an exception.
        var parts = token.Split('.', 2);
        return parts.Length == 2
            && long.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var ticks)
            && ticks >= 0 && ticks <= DateTimeOffset.MaxValue.Ticks
            && Guid.TryParseExact(parts[1], "N", out var id)
                ? new MessageCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new MessageId(id))
                : null;
    }

    // Names are looked up once per request however many times they appear.
    internal sealed class NameBook(IServiceProvider sp, CancellationToken cancellationToken)
    {
        private readonly Dictionary<Guid, string?> _people = [];
        private readonly Dictionary<Guid, string?> _spaces = [];
        private readonly Dictionary<Guid, string?> _faces = [];
        private readonly Dictionary<Guid, string?> _operators = [];

        // The photo of a person, or the logo of a space; null when it has none and the initial stands in.
        public async Task<string?> FaceAsync(ConversationParty party)
        {
            // The platform has no photo and no logo (DEC-425): the screen draws its own mark.
            if (party.IsPlatform)
                return null;

            if (_faces.TryGetValue(party.Id, out var known))
                return known;

            string? face;
            if (party.IsSpace)
                face = (await sp.GetRequiredService<ITenantRepository>().FindAsync(new TenantId(party.Id), cancellationToken).ConfigureAwait(false))?.LogoRef;
            else
                face = await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>().GetAsync(new PlatformActorId(party.Id), cancellationToken).ConfigureAwait(false);

            return _faces[party.Id] = string.IsNullOrEmpty(face) ? null : face;
        }

        // A person's display name is their own profile's (FlowOSUser carries none — the account key is the phone, DEC-126): the
        // student profile first, the practitioner profile as the fallback, as the other surfaces do. Null when neither has one.
        public async Task<string?> PersonAsync(PlatformActorId actor)
        {
            if (_people.TryGetValue(actor.Value, out var known))
                return known;

            var student = await sp.GetRequiredService<IStudentClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false);
            var name = student?.DisplayName;
            if (string.IsNullOrWhiteSpace(name))
                name = (await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;

            return _people[actor.Value] = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        // Who a message is shown as written by. A message on behalf of the platform is written by an operator, and a person on the other side
        // never gets the operator's id or surname (DEC-425): the id is the platform's own and the name is the FIRST name from their profile —
        // the screen adds «· Підтримка FlowOS». Everything else is the person's own name, as before.
        public async Task<(Guid Id, string? Name)> AuthorOfAsync(ConversationParty onBehalfOf, PlatformActorId author)
        {
            if (!onBehalfOf.IsPlatform)
                return (author.Value, await PersonAsync(author).ConfigureAwait(false));

            if (!_operators.TryGetValue(author.Value, out var first))
                _operators[author.Value] = first = await sp.GetRequiredService<ISupportOperatorNameReader>()
                    .ReadFirstNameAsync(author, cancellationToken).ConfigureAwait(false);

            return (ConversationParty.PlatformId, first);
        }

        public async Task<string?> SpaceAsync(TenantId space)
        {
            if (_spaces.TryGetValue(space.Value, out var known))
                return known;

            var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(space, cancellationToken).ConfigureAwait(false);
            return _spaces[space.Value] = tenant?.Name;
        }
    }
}
