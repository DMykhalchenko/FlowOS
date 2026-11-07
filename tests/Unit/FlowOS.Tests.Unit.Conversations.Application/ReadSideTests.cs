using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// A2 slice 2 — reading is BY PARTICIPANT (ADR-0025 consequences, INV-PRIV-003): a space reads only its own conversations, a person
// only theirs, and «not found» and «not yours» read the same.
public sealed class ReadSideTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakePlatformWriteBasis _platform = new() { State = ChannelState.Open };
    private readonly FakeTenantWriteBasis _tenant = new() { Linked = true };
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studioA = TenantId.New();
    private readonly TenantId _studioB = TenantId.New();
    private readonly PlatformActorId _adminA = PlatformActorId.New();
    private readonly PlatformActorId _adminB = PlatformActorId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty StudioA => ConversationParty.Space(_studioA);
    private ConversationParty StudioB => ConversationParty.Space(_studioB);

    private PartyAccess Access() => new(_authority);

    private SendMessageHandler Sender() => new(_store, Access(), new WriteBasisPolicy(_platform, _tenant), _time);

    public ReadSideTests()
    {
        _authority.Allow(_adminA, _studioA);
        _authority.Allow(_adminB, _studioB);
    }

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    // The list's «last message» line (A6): the newest message, who wrote it and as whom, and a preview cut to what a row draws.
    [Fact]
    public async Task TheListCarriesTheNewestMessage_WithItsAuthorAndTheSideItWasWrittenAs()
    {
        await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "First"), default);
        _time.Now = _time.Now.AddMinutes(5);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, StudioA, "Newest, from the student"), default);

        var row = Assert.Single(await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_adminA, StudioA), default));

        Assert.NotNull(row.Last);
        Assert.Equal("Newest, from the student", row.Last.Text);
        Assert.Equal(_student, row.Last.Author);
        Assert.Equal(Student, row.Last.OnBehalfOf);
        Assert.False(row.Last.IsRedacted);
    }

    [Fact]
    public async Task AMessageWrittenForASpace_NamesTheAdministratorWhoWroteIt()
    {
        await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Nagadayu pro oplatu"), default);

        var row = Assert.Single(await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_student, Student), default));

        Assert.Equal(_adminA, row.Last!.Author);
        Assert.Equal(StudioA, row.Last.OnBehalfOf);
    }

    [Fact]
    public async Task TheLastMessageIsCutToThePreviewLength_ByTextElements_NotInTheMiddleOfOne()
    {
        var text = string.Concat(Enumerable.Repeat("a", LastMessage.PreviewLength - 1)) + "\u0301" + new string('b', 50);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, text), default);

        var row = Assert.Single(await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_teacher, Teacher), default));

        Assert.Equal(LastMessage.PreviewLength, new System.Globalization.StringInfo(row.Last!.Text).LengthInTextElements);
        Assert.EndsWith("\u0301b", row.Last.Text);
        Assert.StartsWith("aaa", row.Last.Text);
    }

    [Fact]
    public async Task AConversationsLastMessageIsTheNewestOne_PerConversation()
    {
        var other = PlatformActorId.New();
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Teacher to student, one"), default);
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Teacher to student, two"), default);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, ConversationParty.Person(other), "To someone else"), default);

        var rows = await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_student, Student), default);

        Assert.Equal(2, rows.Count);
        Assert.Equal("Teacher to student, two", rows.Single(r => r.Counterpart == Teacher).Last!.Text);
        Assert.Equal("To someone else", rows.Single(r => r.Counterpart != Teacher).Last!.Text);
    }

    // Tenant isolation: studio B reads nothing of studio A, and studio A reads only what is its own.
    [Fact]
    public async Task ASpaceReadsOnlyItsOwnConversations()
    {
        await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "From A"), default);
        await Sender().HandleAsync(new SendMessageCommand(_adminB, StudioB, Student, "From B"), default);

        var forA = await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_adminA, StudioA), default);
        var forB = await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_adminB, StudioB), default);

        Assert.Equal(Student, Assert.Single(forA).Counterpart);
        Assert.Equal(Student, Assert.Single(forB).Counterpart);
        Assert.NotEqual(forA[0].Id, forB[0].Id);
    }

    [Fact]
    public async Task ASpaceCannotReadAnotherSpacesConversation_AndLearnsNothingOfItsExistence()
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Private to A"), default);

        // Studio B asks for A's conversation as itself, and as A (which its administrator may not).
        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => new GetMessagesHandler(_store, Access())
                .HandleAsync(new GetMessagesQuery(_adminB, StudioB, sent.ConversationId), default)));
        Assert.Equal("conversations.author_not_authorised_for_space",
            await KeyOfAsync(() => new GetMessagesHandler(_store, Access())
                .HandleAsync(new GetMessagesQuery(_adminB, StudioA, sent.ConversationId), default)));
    }

    // D52-H1 (#9746): the search runs over the WHOLE thread, finds the text whatever its case, newest first, and never a redacted message.
    [Fact]
    public async Task TheSearch_FindsEveryOccurrenceInTheWholeThread_IgnoringCase_NewestFirst_AndNeverARedactedMessage()
    {
        var first = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Світлий зал завтра"), default);
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, StudioA, "Дякую"), default);
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "ЗАЛ Камерний вільний"), default);

        var hits = await new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(_adminA, StudioA, first.ConversationId, "зал"), default);

        Assert.Equal(2, hits.Count);
        Assert.True(hits[0].SentAt > hits[1].SentAt);

        await _store.RedactMessagesOnBehalfOfAsync(StudioA, default);

        Assert.Empty(await new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(_adminA, StudioA, first.ConversationId, "зал"), default));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ASearchOfNothing_FindsNothing(string? blank)
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Hello"), default);

        Assert.Empty(await new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(_adminA, StudioA, sent.ConversationId, blank), default));
    }

    [Fact]
    public async Task TheSearch_IsByParticipant_ASpaceAndAStrangerAndAnUnknownIdAllReadTheSame()
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Private to A"), default);
        var stranger = PlatformActorId.New();

        var forOtherSpace = await KeyOfAsync(() => new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(_adminB, StudioB, sent.ConversationId, "Private"), default));
        var forStranger = await KeyOfAsync(() => new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(stranger, ConversationParty.Person(stranger), sent.ConversationId, "Private"), default));
        var forUnknown = await KeyOfAsync(() => new SearchMessagesHandler(_store, Access())
            .HandleAsync(new SearchMessagesQuery(stranger, ConversationParty.Person(stranger), ConversationId.New(), "Private"), default));

        Assert.Equal("conversations.not_a_participant", forOtherSpace);
        Assert.Equal(forOtherSpace, forStranger);
        Assert.Equal(forOtherSpace, forUnknown);
    }

    [Fact]
    public void ASearchText_IsTrimmed_AndCutAtTheCeiling()
    {
        Assert.Equal("зал", ChatSearchText.Normalize("  зал "));
        Assert.Null(ChatSearchText.Normalize(" \t "));
        Assert.Equal(ChatSearchText.MaxLength, ChatSearchText.Normalize(new string('а', ChatSearchText.MaxLength + 50))!.Length);
    }

    [Fact]
    public async Task APersonCannotReadAConversationTheyAreNotIn_AndAnUnknownIdReadsTheSame()
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hi"), default);
        var stranger = PlatformActorId.New();

        var forStranger = await KeyOfAsync(() => new GetMessagesHandler(_store, Access())
            .HandleAsync(new GetMessagesQuery(stranger, ConversationParty.Person(stranger), sent.ConversationId), default));
        var forUnknown = await KeyOfAsync(() => new GetMessagesHandler(_store, Access())
            .HandleAsync(new GetMessagesQuery(stranger, ConversationParty.Person(stranger), ConversationId.New()), default));

        Assert.Equal("conversations.not_a_participant", forStranger);
        Assert.Equal(forStranger, forUnknown);
    }

    [Fact]
    public async Task APersonCannotListAsAnotherPerson()
    {
        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => new ListConversationsHandler(_store, Access())
                .HandleAsync(new ListConversationsQuery(PlatformActorId.New(), Student), default)));
    }

    // D24-I4 — the messages of a space's conversation show who wrote them.
    // #7865 / D24-C1 — GetMessages returns the context the sender attached, and null for a message that has none.
    [Fact]
    public async Task TheMessages_CarryTheirContext_WhenTheSenderAttachedOne()
    {
        var context = new MessageContext("class", Guid.NewGuid());
        var sent = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "About the class", context), default);
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "No context"), default);

        var page = await new GetMessagesHandler(_store, Access())
            .HandleAsync(new GetMessagesQuery(_student, Student, sent.ConversationId), default);

        Assert.Equal(context, page.Single(m => m.Text == "About the class").Context);
        Assert.Null(page.Single(m => m.Text == "No context").Context);
    }

    [Fact]
    public async Task TheMessages_ShowTheirAuthor_AndOnBehalfOfWhom()
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_adminA, StudioA, Student, "Welcome"), default);

        var page = await new GetMessagesHandler(_store, Access())
            .HandleAsync(new GetMessagesQuery(_student, Student, sent.ConversationId), default);

        var view = Assert.Single(page);
        Assert.Equal(_adminA, view.Author);
        Assert.Equal(StudioA, view.OnBehalfOf);
        Assert.Equal("Welcome", view.Text);
    }

    [Fact]
    public async Task Unread_IsComputedFromTheReadMark_AndOwnMessagesNeverCount()
    {
        _time.Now = Now;
        var first = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);
        _time.Now = Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default);
        _time.Now = Now.AddMinutes(2);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, Teacher, "Reply"), default);

        var lister = new ListConversationsHandler(_store, Access());
        var forStudent = Assert.Single(await lister.HandleAsync(new ListConversationsQuery(_student, Student), default));
        var forTeacher = Assert.Single(await lister.HandleAsync(new ListConversationsQuery(_teacher, Teacher), default));

        Assert.Equal(2, forStudent.UnreadCount);   // the teacher's two; the student's own reply is not unread for the student
        Assert.Equal(1, forTeacher.UnreadCount);

        await new MarkConversationReadHandler(_store, Access(), _time)
            .HandleAsync(new MarkConversationReadCommand(_student, Student, first.ConversationId, Now.AddMinutes(1)), default);

        forStudent = Assert.Single(await lister.HandleAsync(new ListConversationsQuery(_student, Student), default));
        Assert.Equal(0, forStudent.UnreadCount);
        Assert.Equal(1, Assert.Single(await lister.HandleAsync(new ListConversationsQuery(_teacher, Teacher), default)).UnreadCount);
    }

    // Q2 — a space has ONE read mark: what one administrator reads is read for the others.
    [Fact]
    public async Task ASpacesReadMark_IsSharedByItsAdministrators()
    {
        var secondAdmin = PlatformActorId.New();
        _authority.Allow(secondAdmin, _studioA);
        _time.Now = Now;
        var sent = await Sender().HandleAsync(new SendMessageCommand(_student, Student, StudioA, "Question"), default);

        await new MarkConversationReadHandler(_store, Access(), _time)
            .HandleAsync(new MarkConversationReadCommand(_adminA, StudioA, sent.ConversationId, Now), default);

        var seenBySecond = Assert.Single(await new ListConversationsHandler(_store, Access())
            .HandleAsync(new ListConversationsQuery(secondAdmin, StudioA), default));
        Assert.Equal(0, seenBySecond.UnreadCount);
    }

    [Fact]
    public async Task MarkRead_ByAStranger_IsRefused_AndAnUnknownConversationReadsTheSame()
    {
        var sent = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hi"), default);
        var stranger = PlatformActorId.New();

        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => new MarkConversationReadHandler(_store, Access(), _time)
                .HandleAsync(new MarkConversationReadCommand(stranger, ConversationParty.Person(stranger), sent.ConversationId, Now), default)));
        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => new MarkConversationReadHandler(_store, Access(), _time)
                .HandleAsync(new MarkConversationReadCommand(_student, Student, ConversationId.New(), Now), default)));
    }

    [Fact]
    public async Task ListAndPage_ClampTheirTake()
    {
        _time.Now = Now;
        var sent = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);

        Assert.Single(await new ListConversationsHandler(_store, Access())
            .HandleAsync(new ListConversationsQuery(_student, Student, Skip: -5, Take: 100000), default));
        Assert.Single(await new GetMessagesHandler(_store, Access())
            .HandleAsync(new GetMessagesQuery(_student, Student, sent.ConversationId, Take: 0), default));
    }

    // A reader may not mark a conversation read in the future: the mark only moves forward, so a future instant would
    // silence every later message for that party for good — and for a space, for every administrator.
    [Fact]
    public async Task AFutureReadMark_IsClampedToNow_AndDoesNotSilenceLaterMessages()
    {
        _time.Now = Now;
        var sent = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);

        await new MarkConversationReadHandler(_store, Access(), _time)
            .HandleAsync(new MarkConversationReadCommand(_student, Student, sent.ConversationId, Now.AddYears(5)), default);

        Assert.Equal(Now, _store.StoredConversations[0].ReadUpTo(Student));

        _time.Now = Now.AddMinutes(5);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default);

        var summary = Assert.Single(await new ListConversationsHandler(_store, Access())
            .HandleAsync(new ListConversationsQuery(_student, Student), default));
        Assert.Equal(1, summary.UnreadCount);
    }

    // Two messages sent at the SAME instant that straddle a page boundary: a cursor of the instant alone would drop one.
    [Fact]
    public async Task APage_BoundaryInTheMiddleOfOneInstant_LosesNoMessage()
    {
        _time.Now = Now;
        var sent = await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "A"), default);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "B"), default);
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "C"), default);

        var reader = new GetMessagesHandler(_store, Access());
        var first = await reader.HandleAsync(new GetMessagesQuery(_student, Student, sent.ConversationId, Take: 2), default);
        var second = await reader.HandleAsync(new GetMessagesQuery(_student, Student, sent.ConversationId, first[^1].Cursor, Take: 2), default);

        var all = first.Concat(second).Select(m => m.Text).OrderBy(t => t).ToList();
        Assert.Equal(["A", "B", "C"], all);
        Assert.Equal(3, first.Concat(second).Select(m => m.Id).Distinct().Count());
    }

    [Fact]
    public async Task TheUnreadCounts_ComeBackForEveryConversationInOneCall()
    {
        var other = PlatformActorId.New();
        _time.Now = Now;
        await Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);
        await Sender().HandleAsync(new SendMessageCommand(other, ConversationParty.Person(other), Student, "Two"), default);

        var rows = await new ListConversationsHandler(_store, Access()).HandleAsync(new ListConversationsQuery(_student, Student), default);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(1, r.UnreadCount));
    }
}
