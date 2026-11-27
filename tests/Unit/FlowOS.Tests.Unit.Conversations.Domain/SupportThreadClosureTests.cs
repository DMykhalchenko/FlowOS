using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// D52-X41 (#11550 layer 4) — an operator closes a support thread and links the issue made from it; the counterpart writing again reopens it. Real aggregates, synchronously.
public sealed class SupportThreadClosureTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(3);

    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _operator = PlatformActorId.New();

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private Conversation Support() => Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);

    [Fact]
    public void ANewThread_IsOpenAndHasNoTask()
    {
        var thread = Support();

        Assert.Null(thread.SupportClosedAt);
        Assert.Null(thread.SupportTaskNumber);
    }

    [Fact]
    public void CloseSupport_KeepsTheTimeOfTheFirstClose_WhenCalledAgain()
    {
        var thread = Support();

        thread.CloseSupport(Now);
        thread.CloseSupport(Later);

        Assert.Equal(Now, thread.SupportClosedAt);
    }

    [Fact]
    public void CloseSupport_OnAThreadBetweenPeople_IsRefused()
    {
        var people = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Person(_operator), Now);

        Assert.Equal("conversations.not_a_support_thread", KeyOf(() => people.CloseSupport(Now)));
        Assert.Null(people.SupportClosedAt);
    }

    [Fact]
    public void TheCounterpartWritingAgain_ReopensAClosedThread()
    {
        var thread = Support();
        thread.CloseSupport(Now);

        thread.Send(_person, ConversationParty.Person(_person), "Ще питання", WriteBasis.Support, Later);

        Assert.Null(thread.SupportClosedAt);
    }

    [Fact]
    public void TheOperatorWritingIntoAClosedThread_DoesNotReopenIt()
    {
        var thread = Support();
        thread.CloseSupport(Now);

        thread.Send(_operator, ConversationParty.Platform, "Додали пояснення", WriteBasis.Support, Later);

        Assert.Equal(Now, thread.SupportClosedAt);
    }

    [Fact]
    public void ASpaceWritingAgain_ReopensItsThread()
    {
        var space = TenantId.New();
        var thread = Conversation.Start(ConversationParty.Space(space), ConversationParty.Platform, Now);
        thread.CloseSupport(Now);

        thread.Send(_person, ConversationParty.Space(space), "Не працює", WriteBasis.Support, Later);

        Assert.Null(thread.SupportClosedAt);
    }

    [Fact]
    public void LinkSupportTask_SetsAndClearsTheNumber()
    {
        var thread = Support();

        thread.LinkSupportTask(11550);
        Assert.Equal(11550, thread.SupportTaskNumber);

        thread.LinkSupportTask(null);
        Assert.Null(thread.SupportTaskNumber);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void LinkSupportTask_WithANumberThatIsNotPositive_IsRefused(int number)
    {
        var thread = Support();

        Assert.Equal("conversations.invalid_task_number", KeyOf(() => thread.LinkSupportTask(number)));
        Assert.Null(thread.SupportTaskNumber);
    }

    [Fact]
    public void LinkSupportTask_OnAThreadBetweenPeople_IsRefused()
    {
        var people = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Person(_operator), Now);

        Assert.Equal("conversations.not_a_support_thread", KeyOf(() => people.LinkSupportTask(5)));
    }
}
