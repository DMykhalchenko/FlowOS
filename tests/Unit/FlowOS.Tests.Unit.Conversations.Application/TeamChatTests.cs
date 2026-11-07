// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// DEC-397 — the team chat of a space: the membership is derived and asked on every read and send; a student is never in it; one space never reaches another's.
public sealed class TeamChatTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _owner = PlatformActorId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly FakeSpaceAuthority _authority = new();
    private readonly FakeTeamMembers _leaders = new();
    private readonly FakeTeamRepository _repo = new();
    private readonly MutableClock _clock = new(Now);

    public TeamChatTests()
    {
        _authority.Allow(_owner, _space);
        _leaders.Add(_space, _teacher);
    }

    private TeamAccess Access() => new(_authority, [_leaders]);

    private PostTeamMessageHandler Poster() => new(_repo, Access(), _clock);

    private GetTeamThreadHandler Reader() => new(_repo, Access());

    [Fact]
    public async Task ATeacher_WritesAsThemselves_AndTheOwnerForTheSpace_BothNamed()
    {
        var byTeacher = await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "Добрий день"), default);
        var byOwner = await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "Зал зайнятий у п'ятницю"), default);

        Assert.False(byTeacher.OnBehalfOfSpace);
        Assert.Equal(_teacher.Value, byTeacher.Author);
        Assert.True(byOwner.OnBehalfOfSpace);
        Assert.Equal(_owner.Value, byOwner.Author);
    }

    [Fact]
    public async Task TheFirstMessage_OpensTheOneChatOfTheSpace_AndTheNextJoinsIt()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "один"), default);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "два"), default);

        Assert.Equal(1, _repo.ChatCount(_space));
        Assert.Equal(2, (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).Messages.Count);
    }

    // INV-PRIV-003: a student reaches nothing, not as a writer and not as a reader — and learns nothing about whether the chat exists.
    [Fact]
    public async Task AStudent_CannotWriteOrRead_AndTheRefusalIsTheSameWhetherOrNotAChatExists()
    {
        var before = await Assert.ThrowsAsync<InvalidOperationException>(() => Reader().HandleAsync(new GetTeamThreadQuery(_student, _space), default));
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "привіт"), default);
        var after = await Assert.ThrowsAsync<InvalidOperationException>(() => Reader().HandleAsync(new GetTeamThreadQuery(_student, _space), default));
        var write = await Assert.ThrowsAsync<InvalidOperationException>(() => Poster().HandleAsync(new PostTeamMessageCommand(_student, _space, "я теж"), default));

        Assert.Equal("conversations.not_a_participant", before.Message);
        Assert.Equal(before.Message, after.Message);
        Assert.Equal(before.Message, write.Message);
        Assert.Equal(1, _repo.MessageCount(_space));
    }

    [Fact]
    public async Task ATeacherWhoLeft_SeesNothing_AndOneWhoCameBack_SeesTheWholeHistory()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "до виходу"), default);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "під час відсутності"), default);

        _leaders.Remove(_space, _teacher);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "ще раз"), default));

        _leaders.Add(_space, _teacher);
        var thread = await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default);
        Assert.Equal(["під час відсутності", "до виходу"], thread.Messages.Select(m => m.Text).ToArray());
    }

    [Fact]
    public async Task TheMessagesOfATeacherWhoLeft_StayForTheOthers_WithTheirName()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "залишається"), default);
        _leaders.Remove(_space, _teacher);

        var thread = await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default);

        var message = Assert.Single(thread.Messages);
        Assert.Equal(_teacher.Value, message.Author);
        Assert.Equal("залишається", message.Text);
    }

    [Fact]
    public async Task ASpaceNeverReachesAnotherSpacesChat()
    {
        var otherSpace = TenantId.New();
        var otherOwner = PlatformActorId.New();
        _authority.Allow(otherOwner, otherSpace);
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "лише наше"), default);

        var thread = await Reader().HandleAsync(new GetTeamThreadQuery(otherOwner, otherSpace), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reader().HandleAsync(new GetTeamThreadQuery(otherOwner, _space), default));

        Assert.False(thread.Exists);
        Assert.Empty(thread.Messages);
    }

    [Fact]
    public async Task Unread_IsPerReader_CountsOthersOnly_AndFollowsTheirOwnMark()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "1"), default);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "2"), default);

        var teacherSees = await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default);
        var ownerSees = await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default);
        Assert.Equal(2, teacherSees.Unread);
        Assert.Equal(0, ownerSees.Unread);   // one's own messages are never unread

        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(_teacher, _space, Now), default);
        Assert.Equal(1, (await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default)).Unread);
        Assert.Equal(0, (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).Unread);
    }

    [Fact]
    public async Task TwoFirstMarksOfOneReader_TheLoserAdvancesTheStoredMark()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "1"), default);
        _repo.LoseTheNextMarkRace(_teacher, Now);

        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(_teacher, _space, Now.AddMinutes(5)), default);

        var mark = await _repo.FindReadMarkAsync(_space, (await _repo.FindBySpaceAsync(_space, default))!.Id, _teacher, default);
        Assert.Equal(Now.AddMinutes(5), mark!.ReadUpTo);
    }

    private GetTeamThreadByIdHandler ReaderById() => new(_repo, Access(), Reader());

    private ListTeamChatsHandler Lister() => new(_repo, Access(), [_leaders]);

    private SearchTeamMessagesHandler Searcher() => new(_repo, Access());

    // D52-H1 (#9746): a member searches the whole team chat, ignoring case, newest first; a redacted message is never a match.
    [Fact]
    public async Task ATeamSearch_FindsEveryOccurrence_IgnoringCase_NewestFirst_AndNeverARedactedMessage()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "Світлий зал завтра на прибиранні"), default);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "Дякую"), default);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "ЗАЛ Камерний вільний"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        var hits = await Searcher().HandleAsync(new SearchTeamMessagesQuery(_owner, chatId, "зал"), default);

        Assert.Equal(2, hits.Count);
        Assert.True(hits[0].SentAt > hits[1].SentAt);

        await _repo.RedactMessagesByAuthorAsync(_owner, default);
        await _repo.RedactMessagesByAuthorAsync(_teacher, default);

        Assert.Empty(await Searcher().HandleAsync(new SearchTeamMessagesQuery(_owner, chatId, "зал"), default));
    }

    [Fact]
    public async Task ATeamSearch_ByANonMemberAndByAnUnknownId_AnswerTheSame_AndABlankSearchFindsNothing()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "привіт"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        var forStudent = await Assert.ThrowsAsync<InvalidOperationException>(() => Searcher().HandleAsync(new SearchTeamMessagesQuery(_student, chatId, "привіт"), default));
        var forUnknown = await Assert.ThrowsAsync<InvalidOperationException>(() => Searcher().HandleAsync(new SearchTeamMessagesQuery(_owner, TeamConversationId.New(), "привіт"), default));

        Assert.Equal("conversations.not_a_participant", forStudent.Message);
        Assert.Equal(forStudent.Message, forUnknown.Message);
        Assert.Empty(await Searcher().HandleAsync(new SearchTeamMessagesQuery(_owner, chatId, "  "), default));
    }

    [Fact]
    public async Task ATeacherWhoLeft_CanNoLongerSearch_AndOneWhoCameBackSearchesTheWholeHistory()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "історія залу"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        _leaders.Remove(_space, _teacher);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Searcher().HandleAsync(new SearchTeamMessagesQuery(_teacher, chatId, "залу"), default));

        _leaders.Add(_space, _teacher);
        Assert.Single(await Searcher().HandleAsync(new SearchTeamMessagesQuery(_teacher, chatId, "залу"), default));
    }

    [Fact]
    public async Task TheThreadByItsOwnId_ReadsForAMember()
    {
        var posted = await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "привіт"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        var thread = await ReaderById().HandleAsync(new GetTeamThreadByIdQuery(_teacher, chatId), default);

        Assert.Equal(_space, thread.Space);
        Assert.Equal(posted.Id, Assert.Single(thread.Messages).Id);
    }

    [Fact]
    public async Task AnUnknownId_AndAChatOfASpaceTheReaderIsNotIn_AnswerTheSame()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "привіт"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        var notMine = await Assert.ThrowsAsync<InvalidOperationException>(() => ReaderById().HandleAsync(new GetTeamThreadByIdQuery(_student, chatId), default));
        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(() => ReaderById().HandleAsync(new GetTeamThreadByIdQuery(_student, new TeamConversationId(Guid.NewGuid())), default));

        Assert.Equal(notMine.Message, unknown.Message);
        Assert.Equal(DomainErrorCodes.Conversations.NotAParticipant, unknown.Message);
    }

    [Fact]
    public async Task IsMember_IsTrueOnlyForAMemberOfThatChat_AndAnUnknownIdIsFalse()
    {
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "привіт"), default);
        var chatId = (await Reader().HandleAsync(new GetTeamThreadQuery(_owner, _space), default)).ChatId!.Value;

        Assert.True(await ReaderById().IsMemberAsync(_teacher, chatId, default));
        Assert.False(await ReaderById().IsMemberAsync(_student, chatId, default));
        Assert.False(await ReaderById().IsMemberAsync(_teacher, new TeamConversationId(Guid.NewGuid()), default));
    }

    [Fact]
    public async Task TwoMembers_TheSecondTickAppearsWhenAnotherMembersMarkReachesTheMessage()
    {
        var second = PlatformActorId.New();
        _leaders.Add(_space, second);
        var sent = await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "моє"), default);

        var before = await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default);
        Assert.Null(before.OthersReadUpTo);   // no one else has read anything: one tick

        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(second, _space, sent.SentAt), default);
        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(_teacher, _space, sent.SentAt.AddHours(1)), default);

        var after = await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default);
        Assert.True(after.OthersReadUpTo >= sent.SentAt);   // the author's own mark does not count: two ticks come from the other member
    }

    [Fact]
    public async Task TheReadersOwnMark_NeverMakesTheSecondTick()
    {
        var sent = await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "моє"), default);
        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(_teacher, _space, sent.SentAt.AddHours(1)), default);

        Assert.Null((await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default)).OthersReadUpTo);
    }

    [Fact]
    public async Task TheListPinsTheChatOfEverySpaceThePersonIsIn_NeverAStudentsOrAStrangers()
    {
        var otherSpace = TenantId.New();
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "привіт"), default);
        _authority.Allow(_owner, otherSpace);

        var asTeacher = await Lister().HandleAsync(new ListTeamChatsQuery(_teacher, []), default);
        var asOwner = await Lister().HandleAsync(new ListTeamChatsQuery(_owner, [_space, otherSpace]), default);
        var asStudent = await Lister().HandleAsync(new ListTeamChatsQuery(_student, [_space]), default);

        var mine = Assert.Single(asTeacher);
        Assert.Equal(_space, mine.Space);
        Assert.NotNull(mine.ChatId);
        Assert.Equal(1, mine.Unread);
        Assert.Equal(2, asOwner.Count);
        Assert.Null(asOwner.Single(r => r.Space == otherSpace).ChatId);   // the chat of a space is opened by its first message
        Assert.Empty(asStudent);   // a space named by the caller is only a candidate
    }

    [Fact]
    public async Task TheReadMark_OfOneReader_DoesNotMoveAnothers()
    {
        var second = PlatformActorId.New();
        _leaders.Add(_space, second);
        await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "1"), default);

        await new MarkTeamReadHandler(_repo, Access()).HandleAsync(new MarkTeamReadCommand(_teacher, _space, Now.AddMinutes(5)), default);

        Assert.Equal(0, (await Reader().HandleAsync(new GetTeamThreadQuery(_teacher, _space), default)).Unread);
        Assert.Equal(1, (await Reader().HandleAsync(new GetTeamThreadQuery(second, _space), default)).Unread);
    }

    [Fact]
    public async Task APostThatLostTheRaceForTheFirstMessage_JoinsTheChatTheOtherOneOpened()
    {
        _repo.LoseTheNextOpenRace(_space, _clock.GetUtcNow());

        await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "програв гонку"), default);

        Assert.Equal(1, _repo.ChatCount(_space));
        Assert.Equal(1, _repo.MessageCount(_space));
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    // DEC-397 item 6 — a mention is chosen from the chat's members: one who is not a member NOW (a student, a stranger, a teacher who left) is dropped, never an error, and the message is still sent.
    [Fact]
    public async Task AMention_OfANonMember_IsDropped_AndTheMessageStillGoes()
    {
        var stranger = PlatformActorId.New();

        var sent = await Poster().HandleAsync(new PostTeamMessageCommand(_owner, _space, "@Марія @Хтось", Mentions: [_teacher, _student, stranger]), default);

        Assert.Equal([_teacher.Value], sent.Mentions);
    }

    [Fact]
    public async Task TheAdministratorsAndLeaders_AreBothMembersToMention()
    {
        var other = PlatformActorId.New();
        _authority.Allow(other, _space);

        var sent = await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "@Олена @Марія", Mentions: [_owner, other, _teacher]), default);

        Assert.Equal([_owner.Value, other.Value], sent.Mentions);
    }

    [Fact]
    public async Task AMessageWithNoMentions_HasNone()
    {
        var sent = await Poster().HandleAsync(new PostTeamMessageCommand(_teacher, _space, "привіт"), default);

        Assert.Empty(sent.Mentions!);
    }

    private sealed class FakeTeamMembers : ISpaceTeamMembers
    {
        private readonly HashSet<(Guid Space, Guid Person)> _set = [];
        public void Add(TenantId space, PlatformActorId person) => _set.Add((space.Value, person.Value));
        public void Remove(TenantId space, PlatformActorId person) => _set.Remove((space.Value, person.Value));

        public Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
            => Task.FromResult(_set.Contains((space.Value, person.Value)));

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TenantId>>([.. _set.Where(s => s.Person == person.Value).Select(s => new TenantId(s.Space))]);

        public Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>([.. _set.Where(s => s.Space == space.Value).Select(s => new PlatformActorId(s.Person))]);
    }

    private sealed class FakeTeamRepository : ITeamConversationRepository
    {
        private readonly List<TeamConversation> _chats = [];
        private readonly List<TeamMessage> _messages = [];
        private readonly List<TeamReadMark> _marks = [];
        private readonly List<object> _pending = [];
        private (TenantId Space, DateTimeOffset At)? _raceFor;
        private (PlatformActorId Reader, DateTimeOffset At)? _markRaceFor;

        public int ChatCount(TenantId space) => _chats.Count(c => c.TenantId == space);
        public int MessageCount(TenantId space) => _messages.Count(m => m.TenantId == space);

        // The next save of a NEW chat for this space finds the chat already opened by someone else, as the unique index would.
        // The next save of a NEW mark of this reader finds one stored by a concurrent request, as the primary key would.
        public void LoseTheNextMarkRace(PlatformActorId reader, DateTimeOffset at) => _markRaceFor = (reader, at);

        public void LoseTheNextOpenRace(TenantId space, DateTimeOffset at) => _raceFor = (space, at);

        public Task<TeamConversation?> FindBySpaceAsync(TenantId space, CancellationToken cancellationToken)
            => Task.FromResult(_chats.FirstOrDefault(c => c.TenantId == space));

        public Task<TeamConversation?> FindByIdAsync(TeamConversationId id, CancellationToken cancellationToken)
            => Task.FromResult(_chats.FirstOrDefault(c => c.Id == id));

        public Task AddAsync(TeamConversation conversation, CancellationToken cancellationToken) { _pending.Add(conversation); return Task.CompletedTask; }
        public Task AddMessageAsync(TeamMessage message, CancellationToken cancellationToken) { _pending.Add(message); return Task.CompletedTask; }
        public Task AddReadMarkAsync(TeamReadMark mark, CancellationToken cancellationToken) { _pending.Add(mark); return Task.CompletedTask; }

        public Task<IReadOnlyList<TeamMessage>> GetMessagesAsync(TenantId space, TeamConversationId conversation, MessageCursor? before, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TeamMessage>>([.. _messages
                .Where(m => m.TenantId == space && m.ConversationId == conversation)
                .Where(m => before is not { } c || m.SentAt < c.SentAt)
                .OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id.Value).Take(take)]);

        public Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(TenantId space, TeamConversationId conversation, string text, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<MessageCursor>>([.. _messages
                .Where(m => m.TenantId == space && m.ConversationId == conversation && !m.IsRedacted && m.Text.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id.Value).Take(take)
                .Select(m => new MessageCursor(m.SentAt, m.Id))]);

        public Task<int> CountUnreadAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, DateTimeOffset? after, CancellationToken cancellationToken)
            => Task.FromResult(_messages.Count(m => m.TenantId == space && m.ConversationId == conversation && m.Author != reader && (after is null || m.SentAt > after)));

        public Task<DateTimeOffset?> GetLatestOtherReadUpToAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken)
            => Task.FromResult(_marks.Where(r => r.TenantId == space && r.ConversationId == conversation && r.Reader != reader).Select(r => (DateTimeOffset?)r.ReadUpTo).Max());

        public Task<TeamReadMark?> FindReadMarkAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken)
            => Task.FromResult(_marks.FirstOrDefault(r => r.TenantId == space && r.ConversationId == conversation && r.Reader == reader));

        public Task<int> RedactMessagesByAuthorAsync(PlatformActorId author, CancellationToken cancellationToken)
        {
            var mine = _messages.Where(m => m.Author == author && !m.IsRedacted).ToList();
            foreach (var message in mine)
                message.Redact();

            return Task.FromResult(mine.Count);
        }

        public Task<int> RemoveReadMarksOfAsync(PlatformActorId reader, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<int> ClearMentionsOfAsync(PlatformActorId person, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<TeamMessage>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (_raceFor is { } race && _pending.OfType<TeamConversation>().Any(c => c.TenantId == race.Space))
            {
                _raceFor = null;
                _pending.Clear();
                _chats.Add(TeamConversation.Open(race.Space, race.At));
                throw new TeamConversationAlreadyExistsException();
            }

            if (_markRaceFor is { } markRace && _pending.OfType<TeamReadMark>().FirstOrDefault(r => r.Reader == markRace.Reader) is { } lost)
            {
                _markRaceFor = null;
                _pending.Clear();
                _marks.Add(TeamReadMark.Start(lost.ConversationId, lost.TenantId, lost.Reader, markRace.At));
                throw new TeamReadMarkAlreadyExistsException();
            }

            foreach (var entity in _pending)
            {
                switch (entity)
                {
                    case TeamConversation c: _chats.Add(c); break;
                    case TeamMessage m: _messages.Add(m); break;
                    case TeamReadMark r: _marks.Add(r); break;
                }
            }

            _pending.Clear();
            return Task.CompletedTask;
        }
    }
}
