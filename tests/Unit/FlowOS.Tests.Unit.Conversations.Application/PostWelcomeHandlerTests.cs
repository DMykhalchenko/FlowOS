using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// D52-X60 (#12102 layer 1) — the founder's welcome is stored once per thread and kind, because its callers are outbox consumers delivered at least once.
public sealed class PostWelcomeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly TestTimeProvider _time = new(Now);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _founder = PlatformActorId.New();

    private PostWelcomeHandler Handler() => new(_store, _time);

    private PostWelcomeCommand Welcome(WelcomeKind kind = WelcomeKind.Student) => new(_person, _founder, kind, $"Вітаємо ({kind})");

    [Fact]
    public async Task TheFirstWelcome_MakesThePersonsSupportThread_AndIsTheFoundersOnBehalfOfThePlatform()
    {
        var outcome = await Handler().HandleAsync(Welcome(), default);

        Assert.Equal(WelcomeOutcome.Posted, outcome);
        var thread = Assert.Single(_store.StoredConversations);
        Assert.True(thread.IsSupport);
        Assert.Equal(ConversationParty.Person(_person), thread.PartyA);
        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal(MessageKind.WelcomeStudent, message.Kind);
        Assert.Equal(_founder, message.Author);
        Assert.Equal(ConversationParty.Platform, message.OnBehalfOf);
    }

    [Fact]
    public async Task ARepeatedDelivery_ChangesNothing()
    {
        await Handler().HandleAsync(Welcome(), default);

        var again = await Handler().HandleAsync(Welcome(), default);

        Assert.Equal(WelcomeOutcome.AlreadyPosted, again);
        Assert.Single(_store.StoredConversations);
        Assert.Single(_store.StoredMessages);
    }

    [Fact]
    public async Task TheTeachingWelcome_GoesIntoTheSameThread_AsASecondMessage()
    {
        await Handler().HandleAsync(Welcome(WelcomeKind.Student), default);

        var outcome = await Handler().HandleAsync(Welcome(WelcomeKind.Teaching), default);

        Assert.Equal(WelcomeOutcome.Posted, outcome);
        Assert.Single(_store.StoredConversations);
        Assert.Equal([MessageKind.WelcomeStudent, MessageKind.WelcomeTeaching], _store.StoredMessages.Select(m => m.Kind));
    }

    [Fact]
    public async Task AWelcomeIntoAThreadThePersonAlreadyWroteIn_JoinsIt()
    {
        var thread = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now.AddDays(-1));
        await _store.AddAsync(thread, default);
        await _store.AddMessageAsync(thread.Send(_person, ConversationParty.Person(_person), "Питання", WriteBasis.Support, Now.AddHours(-1)), default);
        await _store.SaveChangesAsync(default);

        var outcome = await Handler().HandleAsync(Welcome(WelcomeKind.Teaching), default);

        Assert.Equal(WelcomeOutcome.Posted, outcome);
        Assert.Single(_store.StoredConversations);
        Assert.Equal([MessageKind.Regular, MessageKind.WelcomeTeaching], _store.StoredMessages.Select(m => m.Kind));
    }

    [Fact]
    public async Task TwoDeliveriesThatRace_StoreOneWelcome_AndTheLoserAnswersAlreadyPosted()
    {
        await Handler().HandleAsync(Welcome(WelcomeKind.Student), default);
        var thread = Assert.Single(_store.StoredConversations);
        _store.WelcomeWinnerOfTheNextSave = thread.Welcome(_founder, WelcomeKind.Teaching, "Перша доставка", Now);

        var outcome = await Handler().HandleAsync(Welcome(WelcomeKind.Teaching), default);

        Assert.Equal(WelcomeOutcome.AlreadyPosted, outcome);
        Assert.Equal("Перша доставка", Assert.Single(_store.StoredMessages, m => m.Kind == MessageKind.WelcomeTeaching).Text);
    }

    [Fact]
    public async Task AWelcomeThatLosesTheFirstSendOfThePair_GoesIntoTheWinnersThread()
    {
        var winner = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);
        _store.WinnerOfTheNextRace = winner;

        var outcome = await Handler().HandleAsync(Welcome(), default);

        Assert.Equal(WelcomeOutcome.Posted, outcome);
        Assert.Same(winner, Assert.Single(_store.StoredConversations));
        Assert.Equal(winner.Id, Assert.Single(_store.StoredMessages).ConversationId);
    }

    [Fact]
    public async Task APersonWhoDeletedTheirAccount_IsNotWelcomed()
    {
        var thread = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now.AddDays(-1));
        thread.MarkParticipantErased(ConversationParty.Person(_person));
        await _store.AddAsync(thread, default);
        await _store.SaveChangesAsync(default);

        var outcome = await Handler().HandleAsync(Welcome(), default);

        Assert.Equal(WelcomeOutcome.ThreadClosed, outcome);
        Assert.Empty(_store.StoredMessages);
    }
}
