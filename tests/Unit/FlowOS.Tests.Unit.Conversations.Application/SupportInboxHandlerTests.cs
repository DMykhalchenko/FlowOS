using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// D52-X41 (#11550 layer 4) — the operator's queue: «new» (the operator has not written), «waiting» (the counterpart wrote last), «answered» (the operator wrote last),
// «closed» (set by an operator, cleared by the counterpart's next message); the chips; the counters; and a thread with no message is not a row.
public sealed class SupportInboxHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly TestTimeProvider _time = new(T0);
    private readonly PlatformActorId _operator = PlatformActorId.New();

    private SendAsPlatformHandler Operator() => new(_store, new WriteBasisPolicy(new FakePlatformWriteBasis(), new FakeTenantWriteBasis()), _time);

    private SupportInboxHandler Inbox() => new(_store);

    private async Task<ConversationId> AsPersonAsync(PlatformActorId person, string text)
    {
        var party = ConversationParty.Person(person);
        var existing = await _store.FindByPairAsync(party, ConversationParty.Platform, default);
        var thread = existing ?? FlowOS.Modules.Conversations.Domain.Aggregates.Conversation.Start(party, ConversationParty.Platform, _time.Now);
        if (existing is null)
            await _store.AddAsync(thread, default);
        await _store.AddMessageAsync(thread.Send(person, party, text, WriteBasis.Support, _time.Now), default);
        await _store.SaveChangesAsync(default);
        return thread.Id;
    }

    private async Task AsOperatorAsync(ConversationParty counterpart, string text) =>
        await Operator().HandleAsync(new SendAsPlatformCommand(_operator, counterpart, text), default);

    private async Task<SupportInboxResult> ReadAsync(SupportInboxFilter filter = SupportInboxFilter.Open) =>
        await Inbox().HandleAsync(new SupportInboxQuery(filter), default);

    [Fact]
    public async Task AThreadTheOperatorHasNotWrittenIn_IsNew_WithItsLastMessage()
    {
        var person = PlatformActorId.New();
        var id = await AsPersonAsync(person, "Гроші списались, а запису немає");

        var row = Assert.Single((await ReadAsync()).Rows);

        Assert.Equal(id, row.Id);
        Assert.Equal(SupportThreadState.New, row.State);
        Assert.Equal(ConversationPartyKind.Person, row.CounterpartKind);
        Assert.Equal(person.Value, row.CounterpartId);
        Assert.Equal("Гроші списались, а запису немає", row.LastText);
        Assert.False(row.LastFromPlatform);
    }

    [Fact]
    public async Task AfterTheOperatorAnswers_TheThreadIsAnswered_AndAfterTheCounterpartWritesAgain_ItIsWaiting()
    {
        var person = PlatformActorId.New();
        await AsPersonAsync(person, "Питання");
        _time.Now = T0.AddMinutes(5);
        await AsOperatorAsync(ConversationParty.Person(person), "Відповідь");
        Assert.Equal(SupportThreadState.Answered, Assert.Single((await ReadAsync()).Rows).State);

        _time.Now = T0.AddMinutes(10);
        await AsPersonAsync(person, "Ще питання");

        var page = await ReadAsync();
        Assert.Equal(SupportThreadState.Waiting, Assert.Single(page.Rows).State);
        Assert.Equal(0, page.NewCount);
        Assert.Equal(1, page.WaitingCount);
    }

    [Fact]
    public async Task AClosedThread_LeavesTheOpenChips_ShowsUnderClosed_AndIsOpenAgainWhenTheCounterpartWrites()
    {
        var person = PlatformActorId.New();
        var id = await AsPersonAsync(person, "Питання");
        _time.Now = T0.AddMinutes(5);
        await AsOperatorAsync(ConversationParty.Person(person), "Виправили");
        await new CloseSupportThreadHandler(_store, _time).HandleAsync(new CloseSupportThreadCommand(id), default);

        Assert.Empty((await ReadAsync()).Rows);
        Assert.Equal(SupportThreadState.Closed, Assert.Single((await ReadAsync(SupportInboxFilter.Closed)).Rows).State);

        _time.Now = T0.AddMinutes(30);
        await AsPersonAsync(person, "Знову не працює");

        Assert.Empty((await ReadAsync(SupportInboxFilter.Closed)).Rows);
        Assert.Equal(SupportThreadState.Waiting, Assert.Single((await ReadAsync()).Rows).State);
    }

    [Fact]
    public async Task ThePeopleAndSpacesChips_SplitTheQueueByCounterpart_AndTheNewChipKeepsOnlyTheNew()
    {
        var person = PlatformActorId.New();
        var space = TenantId.New();
        await AsPersonAsync(person, "Від людини");
        _time.Now = T0.AddMinutes(1);
        await AsOperatorAsync(ConversationParty.Space(space), "Власнику простору");

        Assert.Equal(ConversationPartyKind.Person, Assert.Single((await ReadAsync(SupportInboxFilter.People)).Rows).CounterpartKind);
        var spaceRow = Assert.Single((await ReadAsync(SupportInboxFilter.Spaces)).Rows);
        Assert.Equal(space.Value, spaceRow.CounterpartId);
        Assert.Equal(SupportThreadState.Answered, spaceRow.State);
        var page = await ReadAsync();
        Assert.Equal(2, page.Rows.Count);
        Assert.Equal(1, page.NewCount);
        Assert.Equal(PlatformIdOf(person), Assert.Single((await ReadAsync(SupportInboxFilter.New)).Rows).CounterpartId);
    }

    private static Guid PlatformIdOf(PlatformActorId person) => person.Value;

    [Fact]
    public async Task TheNewestThreadComesFirst()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        await AsPersonAsync(first, "Раніше");
        _time.Now = T0.AddHours(1);
        await AsPersonAsync(second, "Пізніше");

        var rows = (await ReadAsync()).Rows;

        Assert.Equal([second.Value, first.Value], rows.Select(r => r.CounterpartId));
    }

    [Fact]
    public async Task AThreadWithNoMessage_IsNotARow()
    {
        var thread = FlowOS.Modules.Conversations.Domain.Aggregates.Conversation.Start(ConversationParty.Person(PlatformActorId.New()), ConversationParty.Platform, T0);
        await _store.AddAsync(thread, default);
        await _store.SaveChangesAsync(default);

        Assert.Empty((await ReadAsync()).Rows);
    }

    [Fact]
    public async Task ALongLastMessage_IsCutToThePreviewLength()
    {
        await AsPersonAsync(PlatformActorId.New(), new string('я', SupportInboxHandler.PreviewLength + 60));

        Assert.Equal(SupportInboxHandler.PreviewLength, Assert.Single((await ReadAsync()).Rows).LastText.Length);
    }

    [Fact]
    public async Task TheThread_IsReadWithItsMessagesOldestFirst_AndAConversationBetweenPeopleIsNotFound()
    {
        var person = PlatformActorId.New();
        var id = await AsPersonAsync(person, "Питання");
        _time.Now = T0.AddMinutes(2);
        await AsOperatorAsync(ConversationParty.Person(person), "Відповідь");

        var view = await new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(id), default);

        Assert.Equal(["Питання", "Відповідь"], view.Messages.Select(m => m.Text));
        Assert.Equal(SupportThreadState.Answered, view.State);
        Assert.Equal(person.Value, view.CounterpartId);

        var people = FlowOS.Modules.Conversations.Domain.Aggregates.Conversation.Start(
            ConversationParty.Person(PlatformActorId.New()), ConversationParty.Person(PlatformActorId.New()), T0);
        await _store.AddAsync(people, default);
        await _store.SaveChangesAsync(default);
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(people.Id), default));
        Assert.Equal("conversations.not_a_participant", thrown.Message);
    }

    private async Task WelcomeAsync(PlatformActorId person, WelcomeKind kind, string text) =>
        Assert.Equal(WelcomeOutcome.Posted, await new PostWelcomeHandler(_store, _time).HandleAsync(new PostWelcomeCommand(person, _operator, kind, text), default));

    // D52-X60: the founder's welcome is no appeal — a thread holding only it is not in the queue; the person's first message makes it one, «new»
    // (the operator has not written: the welcome is not an answer), and its last line is the person's.
    [Fact]
    public async Task AThreadWithOnlyTheFoundersWelcome_IsNotARow_AndThePersonsFirstMessageMakesItNew()
    {
        var person = PlatformActorId.New();
        await WelcomeAsync(person, WelcomeKind.Student, "Вітаю у FlowOS");

        var before = await ReadAsync();
        Assert.Empty(before.Rows);
        Assert.Equal(0, before.NewCount);

        _time.Now = T0.AddMinutes(3);
        await AsPersonAsync(person, "Дякую! А як записатися?");

        var row = Assert.Single((await ReadAsync()).Rows);
        Assert.Equal(SupportThreadState.New, row.State);
        Assert.Equal("Дякую! А як записатися?", row.LastText);
        Assert.False(row.LastFromPlatform);
    }

    // A welcome that arrives after the person wrote (the teaching one, later) neither answers them nor becomes the row's last line.
    [Fact]
    public async Task AWelcomeAfterThePersonWrote_LeavesTheThreadNew_WithThePersonsLastLine()
    {
        var person = PlatformActorId.New();
        await AsPersonAsync(person, "Питання");
        _time.Now = T0.AddMinutes(5);
        await WelcomeAsync(person, WelcomeKind.Teaching, "Вітаю з початком викладання");

        var row = Assert.Single((await ReadAsync()).Rows);
        Assert.Equal(SupportThreadState.New, row.State);
        Assert.Equal("Питання", row.LastText);
        Assert.False(row.LastFromPlatform);

        var view = await new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(row.Id), default);
        Assert.Equal(SupportThreadState.New, view.State);
        Assert.Equal(
            [("Питання", MessageKind.Regular), ("Вітаю з початком викладання", MessageKind.WelcomeTeaching)],
            view.Messages.Select(m => (m.Text, m.Kind)));
    }

    [Fact]
    public async Task LinkingATask_KeepsItsNumberOnTheRow()
    {
        var id = await AsPersonAsync(PlatformActorId.New(), "Баг");

        await new LinkSupportTaskHandler(_store).HandleAsync(new LinkSupportTaskCommand(id, 11999), default);

        Assert.Equal(11999, Assert.Single((await ReadAsync()).Rows).TaskNumber);
    }
}
