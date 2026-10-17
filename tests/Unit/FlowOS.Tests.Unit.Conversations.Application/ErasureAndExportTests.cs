using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// #7845 (D24-Q7, D38-D1) — a person's account is deleted: their words go and the thread locks; and what they may take with them.
public sealed class ErasureAndExportTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakeUserMessageTemplateRepository _templates = new();
    private readonly FakePlatformWriteBasis _platform = new() { State = ChannelState.Open };
    private readonly FakeTenantWriteBasis _tenant = new() { Linked = true };
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _admin = PlatformActorId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty Studio => ConversationParty.Space(_studio);

    public ErasureAndExportTests() => _authority.Allow(_admin, _studio);

    private SendMessageHandler Sender() =>
        new(_store, new PartyAccess(_authority), new WriteBasisPolicy(_platform, _tenant), _time);

    private async Task SendAsync(PlatformActorId author, ConversationParty as_, ConversationParty to, string text)
    {
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(author, as_, to, text), default);
    }

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task ErasingAPerson_RedactsTheirTexts_AndKeepsTheCounterpartsMessages()
    {
        await SendAsync(_teacher, Teacher, Student, "Teacher words");
        await SendAsync(_student, Student, Teacher, "Student words");

        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_student), default);

        var student = Assert.Single(_store.StoredMessages, m => m.Author == _student);
        var teacher = Assert.Single(_store.StoredMessages, m => m.Author == _teacher);
        Assert.True(student.IsRedacted);
        Assert.Equal(string.Empty, student.Text);
        Assert.False(teacher.IsRedacted);
        Assert.Equal("Teacher words", teacher.Text);
    }

    [Fact]
    public async Task ErasingAPerson_LocksEveryThreadTheyWereIn_ForTheRemainingParticipant()
    {
        var other = PlatformActorId.New();
        _tenant.Linked = true;
        await SendAsync(_teacher, Teacher, Student, "One");
        await SendAsync(other, ConversationParty.Person(other), Student, "Two");
        await SendAsync(_admin, Studio, Student, "From the studio");

        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_student), default);

        Assert.Equal(3, _store.StoredConversations.Count);
        Assert.All(_store.StoredConversations, c => Assert.True(c.IsReadOnly && c.IsErased(Student)));
        // and the remaining participant is told why, before anything about the basis (D24-Q7)
        Assert.Equal("conversations.participant_deleted",
            await KeyOfAsync(() => Sender().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Still there?"), default)));
    }

    [Fact]
    public async Task ErasingAPerson_ThreadsOfOthersAreUntouched()
    {
        var a = PlatformActorId.New();
        var b = PlatformActorId.New();
        await SendAsync(a, ConversationParty.Person(a), ConversationParty.Person(b), "Between others");
        await SendAsync(_teacher, Teacher, Student, "Mine");

        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_student), default);

        var others = _store.StoredConversations.Single(c => c.Includes(ConversationParty.Person(a)));
        Assert.False(others.IsReadOnly);
        Assert.False(_store.StoredMessages.Single(m => m.Author == a).IsRedacted);
    }

    // The decision recorded in the PR: an administrator's deletion does not blank the STUDIO's words — the text written on behalf of a
    // space is the space's, and the counterpart's thread must keep making sense. The author reference is what outlives the account.
    [Fact]
    public async Task ErasingAnAdministrator_DoesNotRedactWhatTheyWroteForTheSpace()
    {
        await SendAsync(_admin, Studio, Student, "The studio's words");

        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_admin), default);

        Assert.False(_store.StoredMessages.Single().IsRedacted);
        Assert.False(_store.StoredConversations.Single().IsReadOnly);
    }

    // The outbox delivers at least once, and a crash can land between the two steps.
    [Fact]
    public async Task ErasingTwice_ChangesNothingTheSecondTime()
    {
        await SendAsync(_student, Student, Teacher, "Words");
        var handler = new ErasePersonHandler(_store, _templates);

        await handler.HandleAsync(new ErasePersonCommand(_student), default);
        await handler.HandleAsync(new ErasePersonCommand(_student), default);

        Assert.True(Assert.Single(_store.StoredMessages).IsRedacted);
        Assert.True(Assert.Single(_store.StoredConversations).IsReadOnly);
    }

    [Fact]
    public async Task ErasingAPersonWithNothing_IsANoOp()
    {
        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(PlatformActorId.New()), default);

        Assert.Empty(_store.StoredConversations);
    }

    // #7865 / D24-C1 — the reference a message carried goes into the copy of their data too.
    [Fact]
    public async Task TheExport_CarriesTheContextOfTheirOwnMessage()
    {
        var context = new MessageContext("class", Guid.NewGuid());
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, Teacher, "About the class", context), default);

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_student), default);

        Assert.Equal(context, Assert.Single(export.Messages).Context);
    }

    // DEC-363 (owner, 2026-10-17): templates are part of «Забрати копію даних» — the person's OWN; a space's are the space's.
    [Fact]
    public async Task TheExport_CarriesThePersonsOwnTemplates_AndNotASpacesTheyMayActFor()
    {
        var creator = new CreateUserTemplateHandler(_templates, new PartyAccess(_authority), _time);
        await creator.HandleAsync(new CreateUserTemplateCommand(_admin, ConversationParty.Person(_admin), "Моє", "Привіт, {{name}}!"), default);
        await creator.HandleAsync(new CreateUserTemplateCommand(_admin, Studio, "Графік", "Чекаємо на {{class}}"), default);
        await creator.HandleAsync(new CreateUserTemplateCommand(_teacher, Teacher, "Чуже", "Не моє"), default);

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_admin), default);

        var mine = Assert.Single(export.Templates);
        Assert.Equal(("Моє", "Привіт, {{name}}!"), (mine.Title, mine.Body));
        Assert.False(export.IsEmpty);
    }

    [Fact]
    public async Task ThePersonsWithTemplatesAndNothingElse_HasAnExportThatIsNotEmpty()
    {
        await new CreateUserTemplateHandler(_templates, new PartyAccess(_authority), _time)
            .HandleAsync(new CreateUserTemplateCommand(_teacher, Teacher, "Моє", "Текст"), default);

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_teacher), default);

        Assert.Empty(export.Conversations);
        Assert.Empty(export.Messages);
        Assert.False(export.IsEmpty);
    }

    [Fact]
    public async Task APersonWithNoTemplates_ExportsNone()
    {
        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_student), default);

        Assert.Empty(export.Templates);
    }

    [Fact]
    public async Task ErasingAPerson_TakesTheContextOfTheirMessagesWithTheText()
    {
        var context = new MessageContext("class", Guid.NewGuid());
        _time.Now = _time.Now.AddMinutes(1);
        await Sender().HandleAsync(new SendMessageCommand(_student, Student, Teacher, "About the class", context), default);

        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_student), default);

        var message = Assert.Single(_store.StoredMessages);
        Assert.True(message.IsRedacted);
        Assert.Null(message.Context);
    }

    [Fact]
    public async Task TheExport_HoldsTheirOwnMessagesOnly_AndNamesTheCounterpartByPartyAlone()
    {
        await SendAsync(_teacher, Teacher, Student, "The counterpart's words");
        await SendAsync(_student, Student, Teacher, "My words");

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_student), default);

        var thread = Assert.Single(export.Conversations);
        Assert.Equal(Teacher, thread.Counterpart);
        var mine = Assert.Single(export.Messages);
        Assert.Equal("My words", mine.Text);
        Assert.DoesNotContain(export.Messages, m => m.Text.Contains("counterpart", StringComparison.Ordinal));
    }

    // What they wrote for a space is also theirs: the author is the person.
    [Fact]
    public async Task TheExport_IncludesWhatTheyWroteOnBehalfOfASpace()
    {
        await SendAsync(_admin, Studio, Student, "For the space");

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_admin), default);

        Assert.Equal("For the space", Assert.Single(export.Messages).Text);
        Assert.Equal(Studio, Assert.Single(export.Messages).OnBehalfOf);
    }

    [Fact]
    public async Task TheExport_OfAnErasedPerson_HasNoTextsLeftToHandOver()
    {
        await SendAsync(_student, Student, Teacher, "Words");
        await new CreateUserTemplateHandler(_templates, new PartyAccess(_authority), _time)
            .HandleAsync(new CreateUserTemplateCommand(_student, Student, "Моє", "Текст"), default);
        await new ErasePersonHandler(_store, _templates).HandleAsync(new ErasePersonCommand(_student), default);

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(_student), default);

        Assert.Empty(export.Messages);
        Assert.Empty(export.Templates);
    }

    [Fact]
    public async Task TheExport_OfAStranger_IsEmpty()
    {
        await SendAsync(_teacher, Teacher, Student, "Hi");

        var export = await new ExportConversationsHandler(_store, _templates).HandleAsync(new ExportConversationsQuery(PlatformActorId.New()), default);

        Assert.True(export.IsEmpty);
    }
}
