using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7449 (A2, slice 3) — Conversations against the real tables, the real unique index on the pair and the real outbox interceptor.
// Nothing here is a fake store: the point of this slice is what only PostgreSQL can say — the race on the pair, what a lost race
// leaves in the outbox, and that a read by participant really returns nothing for a stranger.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ConversationsPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private static readonly DateTimeOffset Instant = new(2026, 11, 7, 12, 0, 0, TimeSpan.Zero);
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studioA = TenantId.New();
    private readonly TenantId _studioB = TenantId.New();
    private readonly PlatformActorId _adminA = PlatformActorId.New();
    private readonly PlatformActorId _adminB = PlatformActorId.New();

    public ConversationsPersistenceTests(OutboxFixture db) => _db = db;

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty StudioA => ConversationParty.Space(_studioA);
    private ConversationParty StudioB => ConversationParty.Space(_studioB);

    private ConversationsDbContext NewContext() => new(new DbContextOptionsBuilder<ConversationsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private sealed class OpenPlatform : IPlatformWriteBasis
    {
        public Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelState.Open);
    }

    private sealed class LinkedTenant : ITenantWriteBasis
    {
        public Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class Authority(params (PlatformActorId Actor, TenantId Space)[] allowed) : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) =>
            Task.FromResult(allowed.Any(a => a.Actor == actor && a.Space == space));

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([.. allowed.Where(a => a.Space == space).Select(a => a.Actor)]);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TenantId>>([.. allowed.Where(a => a.Actor == actor).Select(a => a.Space)]);
    }

    // A repository whose FIRST find of a pair answers «nobody has it yet» although someone does — the stale read of the race:
    // both senders saw nothing, both start, one insert wins on the unique index.
    private sealed class StaleFirstFind(IConversationRepository inner) : IConversationRepository
    {
        private bool _served;

        public Task<Conversation?> FindByPairAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken)
        {
            if (_served)
                return inner.FindByPairAsync(one, other, cancellationToken);
            _served = true;
            return Task.FromResult<Conversation?>(null);
        }

        public Task<Conversation?> FindForParticipantAsync(ConversationId id, ConversationParty participant, CancellationToken cancellationToken) =>
            inner.FindForParticipantAsync(id, participant, cancellationToken);

        public Task<IReadOnlyList<Conversation>> ListForParticipantAsync(ConversationParty participant, int skip, int take, CancellationToken cancellationToken) =>
            inner.ListForParticipantAsync(participant, skip, take, cancellationToken);

        public Task<IReadOnlyList<Conversation>> ListSupportAsync(int take, CancellationToken cancellationToken) =>
            inner.ListSupportAsync(take, cancellationToken);

        public Task<Conversation?> FindSupportAsync(ConversationId id, CancellationToken cancellationToken) =>
            inner.FindSupportAsync(id, cancellationToken);

        public Task<IReadOnlySet<ConversationId>> GetPlatformWrittenAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
            inner.GetPlatformWrittenAsync(conversations, cancellationToken);

        public Task<IReadOnlyList<Message>> GetMessagesAsync(ConversationId id, MessageCursor? before, int take, CancellationToken cancellationToken) =>
            inner.GetMessagesAsync(id, before, take, cancellationToken);

        public Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(ConversationId id, string text, int take, CancellationToken cancellationToken) =>
            inner.SearchMessagesAsync(id, text, take, cancellationToken);

        public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastMessagesAsync(
            IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
            inner.GetLastMessagesAsync(conversations, cancellationToken);

        public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastExchangedMessagesAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
            inner.GetLastExchangedMessagesAsync(conversations, cancellationToken);

        public Task<IReadOnlyDictionary<ConversationId, int>> CountUnreadAsync(
            ConversationParty reader, IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
            inner.CountUnreadAsync(reader, conversations, cancellationToken);

        public Task<int> RedactMessagesOnBehalfOfAsync(ConversationParty party, CancellationToken cancellationToken) =>
            inner.RedactMessagesOnBehalfOfAsync(party, cancellationToken);

        public Task<IReadOnlyList<Message>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken) =>
            inner.GetMessagesByAuthorAsync(author, skip, take, cancellationToken);

        public Task AddAsync(Conversation conversation, CancellationToken cancellationToken) => inner.AddAsync(conversation, cancellationToken);

        public Task AddMessageAsync(Message message, CancellationToken cancellationToken) => inner.AddMessageAsync(message, cancellationToken);

        public Task<bool> HasMessageOfKindAsync(ConversationId id, MessageKind kind, CancellationToken cancellationToken) =>
            inner.HasMessageOfKindAsync(id, kind, cancellationToken);

        public Task<Message?> FindMessageAsync(ConversationId conversation, MessageId id, CancellationToken cancellationToken) =>
            inner.FindMessageAsync(conversation, id, cancellationToken);

        public Task AddReportAsync(MessageReport report, CancellationToken cancellationToken) => inner.AddReportAsync(report, cancellationToken);

        public Task<IReadOnlyDictionary<ConversationId, MessageReport>> GetNewestReportsAsync(
            IReadOnlyCollection<ConversationId> supportThreads, CancellationToken cancellationToken) =>
            inner.GetNewestReportsAsync(supportThreads, cancellationToken);

        public Task<IReadOnlyList<MessageReport>> GetReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) =>
            inner.GetReportsByAsync(person, cancellationToken);

        public Task<int> RemoveReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) => inner.RemoveReportsByAsync(person, cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
    }

    private SendMessageHandler Sender(ConversationsDbContext db, Func<IConversationRepository, IConversationRepository>? wrap = null)
    {
        IConversationRepository repo = new EfConversationRepository(db);
        if (wrap is not null)
            repo = wrap(repo);
        return new SendMessageHandler(
            repo,
            new PartyAccess(new Authority((_adminA, _studioA), (_adminB, _studioB))),
            new WriteBasisPolicy(new OpenPlatform(), new LinkedTenant()),
            TimeProvider.System);
    }

    // Counted by the PEOPLE of the pair, not by a conversation id: a phantom event left by a lost race names the conversation that
    // was DISCARDED, with an id nobody else holds, so a count by the winner's id could never see it.
    private async Task<(int Started, int Sent)> OutboxCountsAsync()
    {
        await using var log = Log();
        var rows = await log.Messages
            .Where(m => m.EventType == typeof(ConversationStarted).FullName || m.EventType == typeof(MessageSent).FullName)
            .ToListAsync();
        var people = new[] { _teacher.Value.ToString(), _student.Value.ToString() };
        var mine = rows.Where(r => people.Any(p => r.Payload.Contains(p, StringComparison.OrdinalIgnoreCase))).ToList();
        return (mine.Count(r => r.EventType == typeof(ConversationStarted).FullName), mine.Count(r => r.EventType == typeof(MessageSent).FullName));
    }

    [Fact]
    public async Task AFirstSend_RoundTrips_AndPublishesOneStartedAndOneSent()
    {
        await using var db = NewContext();

        var sent = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "  Hello  "), default);

        await using var read = NewContext();
        var conversation = await read.Conversations.SingleAsync(c => c.Id == sent.ConversationId);
        var message = await read.Messages.SingleAsync(m => m.Id == sent.MessageId);
        Assert.Equal("Hello", message.Text);
        Assert.Equal(_teacher, message.Author);
        Assert.Equal(Teacher, message.OnBehalfOf);
        Assert.True(conversation.Includes(Teacher) && conversation.Includes(Student));
        Assert.Equal((1, 1), await OutboxCountsAsync());
    }

    private ReportConversationHandler Reporter(ConversationsDbContext db, Func<IConversationRepository, IConversationRepository>? wrap = null)
    {
        IConversationRepository repo = new EfConversationRepository(db);
        if (wrap is not null)
            repo = wrap(repo);
        var access = new PartyAccess(new Authority());
        return new ReportConversationHandler(
            repo, access, new SendMessageHandler(repo, access, new WriteBasisPolicy(new OpenPlatform(), new LinkedTenant()), TimeProvider.System), TimeProvider.System);
    }

    // #14135 — the complaint and its words are stored together, the newest of a thread is the one the desk reads, and an erased person's go.
    [Fact]
    public async Task AComplaint_RoundTrips_TheNewestIsRead_AndErasureRemovesThePersonsOwn()
    {
        await using var db = NewContext();
        var insult = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Fool"), default);
        ReportConversationCommand Complain(MessageId? message, MessageReportReason reason) => new(_student, Student, insult.ConversationId, message, reason, null, "Complaint");
        await Reporter(db).HandleAsync(Complain(null, MessageReportReason.Other), default);
        var thread = await Reporter(db).HandleAsync(Complain(insult.MessageId, MessageReportReason.Insult), default);

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);
        var newest = (await repo.GetNewestReportsAsync([thread], default))[thread];
        Assert.Equal((insult.MessageId, MessageReportReason.Insult, Teacher), (newest.MessageId!.Value, newest.Reason, newest.Reported));
        Assert.Equal("Fool", (await repo.FindMessageAsync(newest.ConversationId, insult.MessageId, default))!.Text);
        Assert.Equal([null, insult.MessageId], (await repo.GetReportsByAsync(_student, default)).Select(r => r.MessageId));
        Assert.Equal("Insult", await read.Database.SqlQuery<string>(
            $"SELECT reason AS \"Value\" FROM conversations.message_reports WHERE id = {newest.Id.Value}").SingleAsync());

        Assert.Equal(0, await repo.RemoveReportsByAsync(_teacher, default));
        Assert.Equal(2, await repo.RemoveReportsByAsync(_student, default));
        Assert.Empty(await repo.GetNewestReportsAsync([thread], default));
    }

    // The first complaint also opens the support thread; when another writer opened it first, one complaint is stored and not two.
    [Fact]
    public async Task AComplaintThatLosesTheRaceOnTheSupportThread_IsStoredOnce()
    {
        await using var db = NewContext();
        var first = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Fool"), default);
        var support = await Sender(db).HandleAsync(new SendMessageCommand(_student, Student, ConversationParty.Platform, "Hello"), default);

        await using var late = NewContext();
        var thread = await Reporter(late, repo => new StaleFirstFind(repo)).HandleAsync(
            new ReportConversationCommand(_student, Student, first.ConversationId, first.MessageId, MessageReportReason.Insult, null, "Complaint"), default);

        Assert.Equal(support.ConversationId, thread);
        await using var read = NewContext();
        Assert.Single(await new EfConversationRepository(read).GetReportsByAsync(_student, default));
    }

    // #14135 — the block is a column of the side that set it: it comes back from the database and refuses the other side's next message.
    [Fact]
    public async Task ABlock_RoundTrips_AndRefusesTheOtherSide()
    {
        await using var db = NewContext();
        var sent = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hello"), default);
        (await db.Conversations.SingleAsync(c => c.Id == sent.ConversationId)).Block(Student, new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));
        await db.SaveChangesAsync();

        await using var read = NewContext();
        var stored = await read.Conversations.SingleAsync(c => c.Id == sent.ConversationId);
        Assert.True(stored.IsBlockedBy(Student));
        Assert.False(stored.IsBlockedBy(Teacher));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Sender(read).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Again"), default));
        Assert.Equal("conversations.not_delivered", refused.Message);
        Assert.Equal(1, await read.Messages.CountAsync(m => m.ConversationId == sent.ConversationId));
    }

    // #7865 / D24-C1 — the reference a message carries is stored in its own two columns, comes back from the database, and rides the
    // MessageSent row in the outbox; a message without one stores NULLs and its event reads null.
    [Fact]
    public async Task AMessageContext_RoundTripsThroughTheDatabase_AndTheOutbox()
    {
        var context = new MessageContext("class", Guid.NewGuid());
        await using var db = NewContext();

        var withContext = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "About the class", context), default);
        var without = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Nothing attached"), default);

        await using var read = NewContext();
        var stored = await read.Messages.SingleAsync(m => m.Id == withContext.MessageId);
        Assert.Equal("class", stored.ContextKind);
        Assert.Equal(context.Id, stored.ContextId);
        Assert.Equal(context, stored.Context);
        Assert.Null((await read.Messages.SingleAsync(m => m.Id == without.MessageId)).Context);

        await using var log = Log();
        var events = (await log.Messages.Where(m => m.EventType == typeof(MessageSent).FullName).ToListAsync())
            .Select(m => System.Text.Json.JsonSerializer.Deserialize<MessageSent>(m.Payload)!)
            .ToList();
        Assert.Equal(context, events.Single(e => e.MessageId == withContext.MessageId).Context);
        Assert.Null(events.Single(e => e.MessageId == without.MessageId).Context);
    }

    // The two context columns are set together or not at all; the domain builds them that way and the database holds it too, so a
    // hand-written UPDATE that sets one cannot leave a half reference behind.
    [Fact]
    public async Task HalfAContext_IsRefusedByTheDatabase()
    {
        await using var db = NewContext();
        var sent = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Plain"), default);

        await using var write = NewContext();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => write.Database.ExecuteSqlAsync(
            $"UPDATE conversations.messages SET context_kind = 'class' WHERE id = {sent.MessageId.Value}"));

        Assert.Contains("ck_messages_context_both_or_neither", ex.ToString(), StringComparison.Ordinal);
    }

    // Zenbook's review of #7838: «discarding the pending adds» must mean the OUTBOX ROWS too. The loser's save fails on the unique
    // index AFTER the interceptor has already drained its events into the tracker as Added outbox rows; if they stay, the retry's
    // successful save writes a phantom ConversationStarted and MessageSent for things that never existed.
    [Fact]
    public async Task ALostFirstSendRace_LeavesExactlyOneStarted_AndOneSentPerStoredMessage()
    {
        await using var winnerDb = NewContext();
        var first = await Sender(winnerDb).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "From the winner"), default);

        // The loser read «nothing yet» (the stale read), starts its own conversation and loses on the pair index.
        await using var loserDb = NewContext();
        var second = await Sender(loserDb, repo => new StaleFirstFind(repo))
            .HandleAsync(new SendMessageCommand(_student, Student, Teacher, "From the loser"), default);

        Assert.Equal(first.ConversationId, second.ConversationId);

        await using var read = NewContext();
        Assert.Equal(1, await read.Conversations.CountAsync(c => c.Id == first.ConversationId));
        Assert.Equal(2, await read.Messages.CountAsync(m => m.ConversationId == first.ConversationId));
        // exactly one ConversationStarted (the winner's) and one MessageSent per STORED message — no phantom from the lost save
        Assert.Equal((1, 2), await OutboxCountsAsync());
    }

    [Fact]
    public async Task ThePairIsOneConversation_WhicheverSideAsks()
    {
        await using var db = NewContext();
        var sent = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);
        Assert.Equal(sent.ConversationId, (await repo.FindByPairAsync(Teacher, Student, default))!.Id);
        Assert.Equal(sent.ConversationId, (await repo.FindByPairAsync(Student, Teacher, default))!.Id);
    }

    // The database holds the rule even when the application's read does not: a second conversation for the same pair is refused.
    [Fact]
    public async Task TheUniqueIndexRefusesASecondConversationForThePair()
    {
        await using var db = NewContext();
        db.Conversations.Add(Conversation.Start(Teacher, Student, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        await using var again = NewContext();
        again.Conversations.Add(Conversation.Start(Student, Teacher, DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync());
        Assert.Contains(ConversationsDbContext.PairIndexName, ex.InnerException?.Message ?? "", StringComparison.Ordinal);
    }

    // DEC-425 (D52-X28): the platform party is stored in the same one column as the others («Platform:<id>»), reads back as the same party, and the pair
    // stays ONE conversation under the unique index — for a person and for a space, whichever side asks.
    [Fact]
    public async Task ASupportConversation_RoundTripsThePlatformParty_AndItsPairIsUnique()
    {
        await using var db = NewContext();
        var forPerson = Conversation.Start(Student, ConversationParty.Platform, Instant);
        var forSpace = Conversation.Start(ConversationParty.Platform, StudioA, Instant);
        db.Conversations.AddRange(forPerson, forSpace);
        await db.SaveChangesAsync();

        await using var read = NewContext();
        var person = await read.Conversations.SingleAsync(c => c.Id == forPerson.Id);
        var space = await read.Conversations.SingleAsync(c => c.Id == forSpace.Id);
        Assert.Equal(ConversationParty.Platform, person.PartyB);
        Assert.Equal(ConversationParty.Platform, space.PartyB);
        Assert.True(person.IsSupport && space.IsSupport);
        Assert.Equal(Student, person.PartyA);
        Assert.Equal(StudioA, space.PartyA);

        await using var again = NewContext();
        again.Conversations.Add(Conversation.Start(ConversationParty.Platform, Student, Instant));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync());
        Assert.Contains(ConversationsDbContext.PairIndexName, ex.InnerException?.Message ?? "", StringComparison.Ordinal);
    }

    // INV-PRIV-003 against the real tables: a space reads only its own conversations; a stranger's read finds nothing.
    [Fact]
    public async Task ASpaceReadsOnlyItsOwnConversations_AndAStrangerFindsNothing()
    {
        await using var db = NewContext();
        var sentA = await Sender(db).HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "From A"), default);
        var sentB = await Sender(db).HandleAsync(new SendMessageCommand(_adminB, StudioB, Student, "From B"), default);

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);

        var forA = await repo.ListForParticipantAsync(StudioA, 0, 50, default);
        Assert.Equal(sentA.ConversationId, Assert.Single(forA).Id);
        Assert.Null(await repo.FindForParticipantAsync(sentA.ConversationId, StudioB, default));
        Assert.Null(await repo.FindForParticipantAsync(sentA.ConversationId, Teacher, default));
        Assert.Null(await repo.FindForParticipantAsync(ConversationId.New(), StudioA, default));
        Assert.NotNull(await repo.FindForParticipantAsync(sentB.ConversationId, StudioB, default));
    }

    [Fact]
    public async Task LastMessages_AreTheNewestPerConversation_NotTheFirst()
    {
        var other = PlatformActorId.New();
        await using var db = NewContext();
        var c1 = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);
        await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default);
        var c2 = await Sender(db).HandleAsync(new SendMessageCommand(other, ConversationParty.Person(other), Student, "Three"), default);
        var c1Reply = await Sender(db).HandleAsync(new SendMessageCommand(_student, Student, Teacher, "Reply"), default);

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);

        var last = await repo.GetLastMessagesAsync([c1.ConversationId, c2.ConversationId], default);

        Assert.Equal(2, last.Count);
        Assert.Equal(c1Reply.MessageId, last[c1.ConversationId].Id);   // the newest of that thread, not the first
        Assert.Equal("Reply", last[c1.ConversationId].Text);
        Assert.Equal("Three", last[c2.ConversationId].Text);

        Assert.Empty(await repo.GetLastMessagesAsync([], default));
        Assert.Empty(await repo.GetLastMessagesAsync([ConversationId.New()], default));
    }

    [Fact]
    public async Task SupportThreads_AreReadByTheOperatorAlone_AndTheClosureAndTheTaskSurviveTheStore_UntilTheCounterpartWrites()
    {
        var person = PlatformActorId.New();
        var op = PlatformActorId.New();
        await using var db = NewContext();
        var asPlatform = new SendAsPlatformHandler(new EfConversationRepository(db), new WriteBasisPolicy(new OpenPlatform(), new LinkedTenant()), TimeProvider.System);
        var support = await asPlatform.HandleAsync(new SendAsPlatformCommand(op, ConversationParty.Person(person), "Добрий день"), default);
        var people = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Привіт"), default);

        await using (var read = NewContext())
        {
            var repo = new EfConversationRepository(read);
            Assert.Contains(support.ConversationId, (await repo.ListSupportAsync(500, default)).Select(c => c.Id));
            Assert.DoesNotContain(people.ConversationId, (await repo.ListSupportAsync(500, default)).Select(c => c.Id));
            Assert.NotNull(await repo.FindSupportAsync(support.ConversationId, default));
            Assert.Null(await repo.FindSupportAsync(people.ConversationId, default));
            var written = await repo.GetPlatformWrittenAsync([support.ConversationId, people.ConversationId], default);
            Assert.Equal([support.ConversationId], written);
        }

        await using (var write = NewContext())
        {
            var repo = new EfConversationRepository(write);
            await new CloseSupportThreadHandler(repo, TimeProvider.System).HandleAsync(new CloseSupportThreadCommand(support.ConversationId), default);
            await new LinkSupportTaskHandler(repo).HandleAsync(new LinkSupportTaskCommand(support.ConversationId, 11999), default);
        }

        await using (var read = NewContext())
        {
            var thread = await new EfConversationRepository(read).FindSupportAsync(support.ConversationId, default);
            Assert.NotNull(thread!.SupportClosedAt);
            Assert.Equal(11999, thread.SupportTaskNumber);
        }

        await using (var write = NewContext())
        {
            var repo = new EfConversationRepository(write);
            var thread = (await repo.FindSupportAsync(support.ConversationId, default))!;
            await repo.AddMessageAsync(thread.Send(person, ConversationParty.Person(person), "Ще питання", WriteBasis.Support, new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero)), default);
            await repo.SaveChangesAsync(default);
        }

        await using (var read = NewContext())
        {
            var thread = await new EfConversationRepository(read).FindSupportAsync(support.ConversationId, default);
            Assert.Null(thread!.SupportClosedAt);
            Assert.Equal(11999, thread.SupportTaskNumber);
        }
    }

    [Fact]
    public async Task Unread_IsOneQuery_AndRespectsTheReadersSideOfThePair()
    {
        var other = PlatformActorId.New();
        await using var db = NewContext();
        var c1 = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);
        await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default);
        var c2 = await Sender(db).HandleAsync(new SendMessageCommand(other, ConversationParty.Person(other), Student, "Three"), default);
        await Sender(db).HandleAsync(new SendMessageCommand(_student, Student, Teacher, "Reply"), default);

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);

        var forStudent = await repo.CountUnreadAsync(Student, [c1.ConversationId, c2.ConversationId], default);
        Assert.Equal(2, forStudent[c1.ConversationId]);   // the teacher's two; the student's own reply is not unread for the student
        Assert.Equal(1, forStudent[c2.ConversationId]);

        var forTeacher = await repo.CountUnreadAsync(Teacher, [c1.ConversationId], default);
        Assert.Equal(1, forTeacher[c1.ConversationId]);    // only the reply

        Assert.Empty(await repo.CountUnreadAsync(Student, [], default));
    }

    [Fact]
    public async Task AReadMark_CutsTheUnreadCount_ForThatPartyOnly()
    {
        await using var db = NewContext();
        var sent = await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);

        await using (var mark = NewContext())
        {
            var conversation = await new EfConversationRepository(mark).FindForParticipantAsync(sent.ConversationId, Student, default);
            conversation!.MarkRead(Student, DateTimeOffset.UtcNow.AddMinutes(1), DateTimeOffset.UtcNow);
            await mark.SaveChangesAsync();
        }

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);
        Assert.Empty(await repo.CountUnreadAsync(Student, [sent.ConversationId], default));
    }

    // Two messages at the SAME instant straddle the page boundary: a cursor of the instant alone would drop one.
    [Fact]
    public async Task APageBoundaryInsideOneInstant_LosesNoMessage()
    {
        await using var db = NewContext();
        var conversation = Conversation.Start(Teacher, Student, DateTimeOffset.UtcNow);
        db.Conversations.Add(conversation);
        var instant = DateTimeOffset.UtcNow;
        for (var i = 0; i < 5; i++)
            db.Messages.Add(conversation.Send(_teacher, Teacher, $"m{i}", WriteBasis.Platform, instant));
        await db.SaveChangesAsync();

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);
        var seen = new List<Guid>();
        MessageCursor? cursor = null;
        for (var page = 0; page < 5; page++)
        {
            var rows = await repo.GetMessagesAsync(conversation.Id, cursor, 2, default);
            if (rows.Count == 0)
                break;
            seen.AddRange(rows.Select(r => r.Id.Value));
            cursor = new MessageCursor(rows[^1].SentAt, rows[^1].Id);
        }

        Assert.Equal(5, seen.Count);
        Assert.Equal(5, seen.Distinct().Count());
    }

    // D52-H1 (#9746): what only PostgreSQL can say about the search — ILIKE folds Cyrillic case, the person's % and _ and \ are LITERALS (not wildcards), the match is
    // limited to ONE conversation, a redacted message is never a hit, and the answer is newest first.
    [Fact]
    public async Task TheSearch_IgnoresCase_TreatsWildcardsAsLiterals_StaysInOneConversation_AndSkipsRedacted()
    {
        await using var db = NewContext();
        var one = Conversation.Start(Teacher, Student, Instant);
        var other = Conversation.Start(Teacher, ConversationParty.Person(PlatformActorId.New()), Instant);
        db.Conversations.AddRange(one, other);
        var at = Instant;
        var oldest = one.Send(_teacher, Teacher, "Світлий зал завтра", WriteBasis.Platform, at.AddMinutes(-3));
        var newest = one.Send(_teacher, Teacher, "ЗАЛ Камерний вільний", WriteBasis.Platform, at.AddMinutes(-1));
        var percent = one.Send(_teacher, Teacher, "знижка 50% до п'ятниці", WriteBasis.Platform, at.AddMinutes(-2));
        var underscore = one.Send(_teacher, Teacher, "файл a_b.pdf", WriteBasis.Platform, at.AddMinutes(-2));
        var plain = one.Send(_teacher, Teacher, "файл aXb.pdf", WriteBasis.Platform, at.AddMinutes(-2));
        var slash = one.Send(_teacher, Teacher, @"шлях C:\зал", WriteBasis.Platform, at.AddMinutes(-2));
        var redacted = one.Send(_teacher, Teacher, "зал вилучено", WriteBasis.Platform, at.AddMinutes(-4));
        redacted.Redact();
        var elsewhere = other.Send(_teacher, Teacher, "зал в іншій розмові", WriteBasis.Platform, at);
        db.Messages.AddRange(oldest, newest, percent, underscore, plain, slash, redacted, elsewhere);
        await db.SaveChangesAsync();

        await using var read = NewContext();
        var repo = new EfConversationRepository(read);

        var zal = await repo.SearchMessagesAsync(one.Id, "зал", 50, default);
        Assert.Equal([newest.Id, slash.Id, oldest.Id], zal.Select(h => h.Id));

        Assert.Equal([percent.Id], (await repo.SearchMessagesAsync(one.Id, "50%", 50, default)).Select(h => h.Id));
        Assert.Equal([percent.Id], (await repo.SearchMessagesAsync(one.Id, "%", 50, default)).Select(h => h.Id));
        Assert.Equal([underscore.Id], (await repo.SearchMessagesAsync(one.Id, "a_b", 50, default)).Select(h => h.Id));
        Assert.Equal([slash.Id], (await repo.SearchMessagesAsync(one.Id, @"\зал", 50, default)).Select(h => h.Id));
        Assert.Single(await repo.SearchMessagesAsync(one.Id, "зал", 1, default));
    }

    // D52-H1 (#9746): the team-chat search in SQL — the same ILIKE over a literal, filtered by the SPACE and the chat first, so a chat id of another space reaches nothing.
    [Fact]
    public async Task TheTeamSearch_IgnoresCase_TreatsWildcardsAsLiterals_StaysInOneSpace_AndSkipsRedacted()
    {
        await using var db = NewContext();
        var spaceA = TenantId.New();
        var spaceB = TenantId.New();
        var chatA = TeamConversation.Open(spaceA, Instant);
        var chatB = TeamConversation.Open(spaceB, Instant);
        db.TeamConversations.AddRange(chatA, chatB);
        var at = Instant;
        var oldest = chatA.Post(_teacher, false, "Світлий зал завтра", at.AddMinutes(-3));
        var newest = chatA.Post(_adminA, false, "ЗАЛ Камерний вільний", at.AddMinutes(-1));
        var percent = chatA.Post(_teacher, false, "знижка 50% до п'ятниці", at.AddMinutes(-2));
        var redacted = chatA.Post(_teacher, false, "зал вилучено", at.AddMinutes(-4));
        redacted.Redact();
        var elsewhere = chatB.Post(_teacher, false, "зал в іншому просторі", at);
        db.TeamMessages.AddRange(oldest, newest, percent, redacted, elsewhere);
        await db.SaveChangesAsync();

        await using var read = NewContext();
        var repo = new EfTeamConversationRepository(read);

        Assert.Equal([newest.Id, oldest.Id], (await repo.SearchMessagesAsync(spaceA, chatA.Id, "зал", 50, default)).Select(h => h.Id));
        Assert.Equal([percent.Id], (await repo.SearchMessagesAsync(spaceA, chatA.Id, "%", 50, default)).Select(h => h.Id));
        Assert.Empty(await repo.SearchMessagesAsync(spaceB, chatA.Id, "зал", 50, default));
        Assert.Empty(await repo.SearchMessagesAsync(spaceA, chatB.Id, "зал", 50, default));
    }

    // The probe a person's account deletion asks: a person with a message, or a place in a conversation, is not empty.
    [Fact]
    public async Task TheProbe_ReadsAPersonWithMessagesAsNonZero_AndAStrangerAsZero()
    {
        await using var db = NewContext();
        await Sender(db).HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hi"), default);

        await using var read = NewContext();
        var probe = new ConversationsEmptinessProbe(read);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(_teacher, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(_student, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    // #7450 (DEC-363) — user templates against the real table: the unique (owner, title) index, reads BY OWNER, the probe, the erasure.
    private UserMessageTemplate NewTemplate(ConversationParty owner, string title, string body = "Привіт, {{name}}") =>
        UserMessageTemplate.Create(owner, title, body, DateTimeOffset.UtcNow);

    [Fact]
    public async Task ATemplate_RoundTrips_AndIsReadOnlyByItsOwner()
    {
        await using (var write = NewContext())
        {
            var repo = new EfUserMessageTemplateRepository(write);
            await repo.AddAsync(NewTemplate(Teacher, "Нагадування", "Чекаємо на {{class}}"), default);
            await repo.AddAsync(NewTemplate(StudioA, "Нагадування"), default);
            await repo.SaveChangesAsync(default);
        }

        await using var read = NewContext();
        var reader = new EfUserMessageTemplateRepository(read);
        var mine = Assert.Single(await reader.ListAsync(Teacher, default));
        var spaces = Assert.Single(await reader.ListAsync(StudioA, default));
        var nobody = await reader.ListAsync(Student, default);

        Assert.Equal("Чекаємо на {{class}}", mine.Body);
        Assert.NotEqual(mine.Id, spaces.Id);
        Assert.Empty(nobody);
        Assert.Null(await reader.FindAsync(mine.Id, StudioA, default));
        Assert.NotNull(await reader.FindAsync(mine.Id, Teacher, default));
    }

    [Fact]
    public async Task TheUniqueIndexRefusesASecondTitleForTheOwner_WithoutCase_AndTheContextStaysUsable()
    {
        await using (var first = NewContext())
        {
            var repo = new EfUserMessageTemplateRepository(first);
            await repo.AddAsync(NewTemplate(Teacher, "Нагадування"), default);
            await repo.SaveChangesAsync(default);
        }

        await using var second = NewContext();
        var repo2 = new EfUserMessageTemplateRepository(second);
        await repo2.AddAsync(NewTemplate(Teacher, "  нагадування"), default);

        await Assert.ThrowsAsync<TemplateTitleAlreadyTakenException>(() => repo2.SaveChangesAsync(default));

        Assert.Equal(1, await repo2.CountAsync(Teacher, default));
        Assert.True(await repo2.TitleTakenAsync(Teacher, TemplateTitle.Create("НАГАДУВАННЯ").Key, null, default));
    }

    [Fact]
    public async Task TheProbe_ReadsAPersonWithOnlyATemplateAsNonZero_UntilTheErasureHasDeletedIt()
    {
        var person = PlatformActorId.New();
        await using (var write = NewContext())
        {
            var repo = new EfUserMessageTemplateRepository(write);
            await repo.AddAsync(NewTemplate(ConversationParty.Person(person), "Моє"), default);
            await repo.AddAsync(NewTemplate(StudioA, "Простору"), default);
            await repo.SaveChangesAsync(default);
        }

        await using (var read = NewContext())
            Assert.Equal(ProbeAnswer.NonZero, await new ConversationsEmptinessProbe(read).ProbeAsync(person, default));

        await using (var erase = NewContext())
        {
            await new ErasePersonHandler(new EfConversationRepository(erase), new EfUserMessageTemplateRepository(erase))
                .HandleAsync(new ErasePersonCommand(person), default);
        }

        await using var after = NewContext();
        Assert.Equal(ProbeAnswer.Zero, await new ConversationsEmptinessProbe(after).ProbeAsync(person, default));
        Assert.Single(await new EfUserMessageTemplateRepository(after).ListAsync(StudioA, default));
    }

    // D52-X60 (#12102 layer 1) — the welcome against the real table: the kind is stored by name, the unique index holds one welcome of each kind
    // per thread while it lets a thread hold any number of ordinary messages, and a losing second delivery leaves no MessageSent behind.
    [Fact]
    public async Task AWelcome_IsStoredByItsKind_OncePerThreadAndKind_AndALosingDeliveryLeavesNoEvent()
    {
        var person = PlatformActorId.New();
        var founder = PlatformActorId.New();
        var handler = (ConversationsDbContext db) => new PostWelcomeHandler(new EfConversationRepository(db), TimeProvider.System);

        await using (var db = NewContext())
        {
            Assert.Equal(WelcomeOutcome.Posted, await handler(db).HandleAsync(new PostWelcomeCommand(person, founder, WelcomeKind.Student, "Вітаємо у FlowOS!"), default));
            Assert.Equal(WelcomeOutcome.Posted, await handler(db).HandleAsync(new PostWelcomeCommand(person, founder, WelcomeKind.Teaching, "Тепер у вас тут розклад"), default));
        }

        ConversationId thread;
        await using (var db = NewContext())
        {
            var repo = new EfConversationRepository(db);
            var support = (await repo.FindByPairAsync(ConversationParty.Person(person), ConversationParty.Platform, default))!;
            thread = support.Id;
            Assert.True(await repo.HasMessageOfKindAsync(thread, MessageKind.WelcomeStudent, default));
            Assert.True(await repo.HasMessageOfKindAsync(thread, MessageKind.WelcomeTeaching, default));
            Assert.False(await repo.HasMessageOfKindAsync(thread, MessageKind.Regular, default));
            Assert.Null(support.LastMessageAt);

            // Two ordinary messages in one thread: the index is filtered to the welcomes.
            await repo.AddMessageAsync(support.Send(person, ConversationParty.Person(person), "Питання", WriteBasis.Support, Instant), default);
            await repo.AddMessageAsync(support.Send(person, ConversationParty.Person(person), "Ще одне", WriteBasis.Support, Instant.AddMinutes(1)), default);
            await repo.SaveChangesAsync(default);
        }

        // A second delivery that passed the read (as a race does) and saves a second student welcome: the database refuses it.
        await using (var db = NewContext())
        {
            var repo = new EfConversationRepository(db);
            var support = (await repo.FindByPairAsync(ConversationParty.Person(person), ConversationParty.Platform, default))!;
            var duplicate = support.Welcome(founder, WelcomeKind.Student, "Вдруге", Instant);
            await repo.AddMessageAsync(duplicate, default);
            await Assert.ThrowsAsync<WelcomeAlreadyPostedException>(() => repo.SaveChangesAsync(default));

            await using var log = Log();
            var payloads = await log.Messages.Where(m => m.EventType == typeof(MessageSent).FullName).Select(m => m.Payload).ToListAsync();
            var events = payloads.Select(p => System.Text.Json.JsonSerializer.Deserialize<MessageSent>(p)!).Where(e => e.ConversationId == thread).ToList();
            Assert.DoesNotContain(events, e => e.MessageId == duplicate.Id);
            Assert.Equal(
                [MessageKind.Regular, MessageKind.Regular, MessageKind.WelcomeStudent, MessageKind.WelcomeTeaching],
                events.Select(e => e.Kind).Order());
        }

        await using (var db = NewContext())
        {
            var kinds = await db.Messages.Where(m => m.ConversationId == thread).Select(m => m.Kind).ToListAsync();
            Assert.Equal([MessageKind.Regular, MessageKind.Regular, MessageKind.WelcomeStudent, MessageKind.WelcomeTeaching], kinds.Order());
        }
    }

    // D52-X60 (#12102 layer 2) — the operator's readers in SQL ignore the welcome: a thread holding only it is not in the queue and is not «written
    // by the platform», and the last exchanged message skips it, while the plain last-message read (the person's own list) still returns it.
    [Fact]
    public async Task TheOperatorsReaders_IgnoreAWelcome_WhileThePersonsLastMessageReadReturnsIt()
    {
        var person = PlatformActorId.New();
        var founder = PlatformActorId.New();
        await using (var db = NewContext())
            Assert.Equal(WelcomeOutcome.Posted, await new PostWelcomeHandler(new EfConversationRepository(db), TimeProvider.System)
                .HandleAsync(new PostWelcomeCommand(person, founder, WelcomeKind.Student, "Вітаємо у FlowOS!"), default));

        ConversationId thread;
        await using (var read = NewContext())
        {
            var repo = new EfConversationRepository(read);
            thread = (await repo.FindByPairAsync(ConversationParty.Person(person), ConversationParty.Platform, default))!.Id;
            Assert.DoesNotContain(thread, (await repo.ListSupportAsync(500, default)).Select(c => c.Id));
            Assert.Empty(await repo.GetPlatformWrittenAsync([thread], default));
            Assert.Empty(await repo.GetLastExchangedMessagesAsync([thread], default));
            Assert.Equal(MessageKind.WelcomeStudent, (await repo.GetLastMessagesAsync([thread], default))[thread].Kind);
        }

        await using (var write = NewContext())
        {
            var repo = new EfConversationRepository(write);
            var support = (await repo.FindSupportAsync(thread, default))!;
            await repo.AddMessageAsync(support.Send(person, ConversationParty.Person(person), "Дякую!", WriteBasis.Support, Instant), default);
            await repo.SaveChangesAsync(default);
        }

        await using (var read = NewContext())
        {
            var repo = new EfConversationRepository(read);
            Assert.Contains(thread, (await repo.ListSupportAsync(500, default)).Select(c => c.Id));
            Assert.Empty(await repo.GetPlatformWrittenAsync([thread], default));
            Assert.Equal("Дякую!", (await repo.GetLastExchangedMessagesAsync([thread], default))[thread].Text);
        }

        var asPlatform = (ConversationsDbContext db) => new SendAsPlatformHandler(new EfConversationRepository(db), new WriteBasisPolicy(new OpenPlatform(), new LinkedTenant()), TimeProvider.System);
        await using (var db = NewContext())
            await asPlatform(db).HandleAsync(new SendAsPlatformCommand(founder, ConversationParty.Person(person), "Відповідь"), default);

        await using (var read = NewContext())
            Assert.Equal([thread], await new EfConversationRepository(read).GetPlatformWrittenAsync([thread], default));
    }
}
