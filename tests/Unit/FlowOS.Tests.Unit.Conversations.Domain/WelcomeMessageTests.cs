using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// D52-X60 (#12102) — the founder's welcome in «Підтримка FlowOS»: a kind of message, written on behalf of the platform, that is not an exchange.
public sealed class WelcomeMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _founder = PlatformActorId.New();

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private Conversation Support() => Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now.AddDays(-1));

    [Fact]
    public void TheKinds_AreAppended_AndTheirNumbersAreWrittenOut()
    {
        Assert.Equal(0, (int)MessageKind.Regular);
        Assert.Equal(1, (int)MessageKind.WelcomeStudent);
        Assert.Equal(2, (int)MessageKind.WelcomeTeaching);
        Assert.False(MessageKind.Regular.IsWelcome());
        Assert.True(MessageKind.WelcomeStudent.IsWelcome());
        Assert.True(MessageKind.WelcomeTeaching.IsWelcome());
    }

    [Theory]
    [InlineData(WelcomeKind.Student, MessageKind.WelcomeStudent)]
    [InlineData(WelcomeKind.Teaching, MessageKind.WelcomeTeaching)]
    public void Welcome_IsTheFoundersMessage_OnBehalfOfThePlatform_ToThePerson(WelcomeKind kind, MessageKind expected)
    {
        var thread = Support();

        var message = thread.Welcome(_founder, kind, "Вітаємо у FlowOS!", Now);

        Assert.Equal(expected, message.Kind);
        Assert.Equal(_founder, message.Author);
        Assert.Equal(ConversationParty.Platform, message.OnBehalfOf);
        Assert.Equal("Вітаємо у FlowOS!", message.Text);
        var sent = Assert.Single(message.DomainEvents.OfType<MessageSent>());
        Assert.Equal(expected, sent.Kind);
        Assert.Equal(ConversationParty.Person(_person), sent.Recipient);
        Assert.Equal(ConversationParty.Platform, sent.OnBehalfOf);
    }

    [Fact]
    public void Welcome_IsNotAnExchange_TheLastMessageTimeAndTheClosureStayAsTheyWere()
    {
        var thread = Support();
        thread.Send(_person, ConversationParty.Person(_person), "Питання", WriteBasis.Support, Now.AddHours(-2));
        thread.CloseSupport(Now.AddHours(-1));

        thread.Welcome(_founder, WelcomeKind.Teaching, "Тепер у вас тут розклад", Now);

        Assert.Equal(Now.AddHours(-2), thread.LastMessageAt);
        Assert.Equal(Now.AddHours(-1), thread.SupportClosedAt);
    }

    [Fact]
    public void Welcome_IntoANewThread_LeavesItWithNoLastMessage()
    {
        var thread = Support();

        thread.Welcome(_founder, WelcomeKind.Student, "Вітаємо у FlowOS!", Now);

        Assert.Null(thread.LastMessageAt);
    }

    [Fact]
    public void Send_StaysARegularMessage()
    {
        var thread = Support();

        var message = thread.Send(_person, ConversationParty.Person(_person), "Питання", WriteBasis.Support, Now);

        Assert.Equal(MessageKind.Regular, message.Kind);
        Assert.Equal(MessageKind.Regular, Assert.Single(message.DomainEvents.OfType<MessageSent>()).Kind);
    }

    [Fact]
    public void Welcome_OutsideASupportThread_IsRefused()
    {
        var people = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Person(PlatformActorId.New()), Now);

        Assert.Equal("conversations.not_a_support_thread", KeyOf(() => people.Welcome(_founder, WelcomeKind.Student, "Вітаємо", Now)));
    }

    [Fact]
    public void Welcome_IntoASpacesSupportThread_IsRefused_AWelcomeIsToAPerson()
    {
        var space = Conversation.Start(ConversationParty.Space(TenantId.New()), ConversationParty.Platform, Now);

        Assert.Equal("conversations.invalid_parties", KeyOf(() => space.Welcome(_founder, WelcomeKind.Teaching, "Вітаємо", Now)));
    }

    [Fact]
    public void Welcome_ToAPersonWhoDeletedTheirAccount_IsRefused()
    {
        var thread = Support();
        thread.MarkParticipantErased(ConversationParty.Person(_person));

        Assert.Equal("conversations.participant_deleted", KeyOf(() => thread.Welcome(_founder, WelcomeKind.Student, "Вітаємо", Now)));
    }

    [Fact]
    public void Welcome_OfAnUnknownKind_OrWithNoText_IsRefused()
    {
        var thread = Support();

        Assert.Equal("conversations.welcome_kind_unknown", KeyOf(() => thread.Welcome(_founder, (WelcomeKind)7, "Вітаємо", Now)));
        Assert.Equal("conversations.message_empty", KeyOf(() => thread.Welcome(_founder, WelcomeKind.Student, "  ", Now)));
    }
}
