using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// #14135 — one side stops the messages of the other, for itself and without the other side being told.
public sealed class ConversationBlockTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private Conversation Started() => Conversation.Start(Teacher, Student, Now);

    [Fact]
    public void TheBlockedSide_IsToldTheMessageIsNotDelivered_AndNothingIsStored()
    {
        var conversation = Started();
        conversation.Block(Student, Now);

        Assert.Equal("conversations.not_delivered", KeyOf(() => conversation.Send(_teacher, Teacher, "Hi", WriteBasis.Platform, Now)));
        Assert.Null(conversation.LastMessageAt);
    }

    [Fact]
    public void TheSideThatBlocked_WritesOnlyAfterTakingTheBlockOff()
    {
        var conversation = Started();
        conversation.Block(Student, Now);

        Assert.Equal("conversations.blocked_by_you", KeyOf(() => conversation.Send(_student, Student, "Hi", WriteBasis.Platform, Now)));

        conversation.Unblock(Student);
        conversation.Send(_student, Student, "Hi", WriteBasis.Platform, Now);
        conversation.Send(_teacher, Teacher, "Hi", WriteBasis.Platform, Now);
    }

    // Each side blocks for itself: one taking theirs off must not let messages through the other's.
    [Fact]
    public void UnblockingOneSide_LeavesTheBlockOfTheOther()
    {
        var conversation = Started();
        conversation.Block(Student, Now);
        conversation.Block(Teacher, Now);

        conversation.Unblock(Student);

        Assert.False(conversation.IsBlockedBy(Student));
        Assert.True(conversation.IsBlockedBy(Teacher));
        Assert.Equal("conversations.not_delivered", KeyOf(() => conversation.Send(_student, Student, "Hi", WriteBasis.Platform, Now)));
    }

    [Fact]
    public void Block_IsIdempotent_AndKeepsItsFirstTime_WhicheverSideOfThePairBlocks()
    {
        foreach (var party in new[] { Teacher, Student })
        {
            var conversation = Started();
            conversation.Block(party, Now);
            conversation.Block(party, Now.AddHours(1));

            Assert.Equal(Now, party == conversation.PartyA ? conversation.BlockedAtA : conversation.BlockedAtB);
            Assert.Null(party == conversation.PartyA ? conversation.BlockedAtB : conversation.BlockedAtA);
        }
    }

    [Fact]
    public void AStranger_NeitherBlocksNorUnblocks()
    {
        var conversation = Started();
        var stranger = ConversationParty.Space(TenantId.New());

        Assert.Equal("conversations.not_a_participant", KeyOf(() => conversation.Block(stranger, Now)));
        Assert.Equal("conversations.not_a_participant", KeyOf(() => conversation.Unblock(stranger)));
        Assert.False(conversation.IsBlockedBy(stranger));
    }

    [Fact]
    public void Support_IsNobodysToBlock()
    {
        var support = Conversation.Start(Student, ConversationParty.Platform, Now);

        Assert.Equal("conversations.support_cannot_be_blocked", KeyOf(() => support.Block(Student, Now)));
        Assert.Equal("conversations.support_cannot_be_blocked", KeyOf(() => support.Block(ConversationParty.Platform, Now)));
    }
}
