using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// DEC-425 (D52-X28) — «Підтримка FlowOS»: the platform is the other side of a conversation with a person or a space. Through real aggregates, synchronously.
public sealed class SupportConversationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _operator = PlatformActorId.New();
    private readonly TenantId _space = TenantId.New();

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void ThePlatformKind_IsAppended_AndItsNumberIsWrittenOut()
    {
        Assert.Equal(0, (int)ConversationPartyKind.Person);
        Assert.Equal(1, (int)ConversationPartyKind.Space);
        Assert.Equal(2, (int)ConversationPartyKind.Platform);
        Assert.Equal(4, (int)WriteBasis.Support);
        Assert.Equal(5, (int)WriteBasis.RespondedToRequest);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Start_APersonOrASpaceWithThePlatform_IsASupportConversation_WithThePlatformAsPartyB_InEitherOrder(bool personFirst)
    {
        var counterpart = personFirst ? ConversationParty.Person(_person) : ConversationParty.Space(_space);

        var forward = Conversation.Start(counterpart, ConversationParty.Platform, Now);
        var backward = Conversation.Start(ConversationParty.Platform, counterpart, Now);

        Assert.True(forward.IsSupport);
        Assert.Equal(counterpart, forward.PartyA);
        Assert.Equal(ConversationParty.Platform, forward.PartyB);
        Assert.Equal(forward.PartyA, backward.PartyA);
        Assert.Equal(forward.PartyB, backward.PartyB);
    }

    [Fact]
    public void Start_AConversationBetweenPeople_IsNotASupportConversation()
    {
        Assert.False(Conversation.Start(ConversationParty.Person(_person), ConversationParty.Person(_operator), Now).IsSupport);
        Assert.False(Conversation.Start(ConversationParty.Person(_person), ConversationParty.Space(_space), Now).IsSupport);
    }

    [Fact]
    public void Start_ThePlatformWithItself_OrWithAnIdThatIsNotTheirs_IsRefused()
    {
        Assert.Equal("conversations.invalid_parties", KeyOf(() => Conversation.Start(ConversationParty.Platform, ConversationParty.Platform, Now)));
        var madeUp = new ConversationParty(ConversationPartyKind.Platform, Guid.NewGuid());
        Assert.Equal("conversations.invalid_parties", KeyOf(() => Conversation.Start(ConversationParty.Person(_person), madeUp, Now)));
    }

    [Fact]
    public void Send_AnOperatorWritingOnBehalfOfThePlatform_StoresTheOperatorAsAuthor_AndThePersonAsRecipient()
    {
        var conversation = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);

        var message = conversation.Send(_operator, ConversationParty.Platform, "Дякуємо, ми вже дивимось.", WriteBasis.Support, Now);

        Assert.Equal(_operator, message.Author);
        Assert.Equal(ConversationParty.Platform, message.OnBehalfOf);
        Assert.Equal(Now, conversation.LastMessageAt);
    }

    [Fact]
    public void Send_ThePersonWritingToThePlatform_IsStoredAsThemselves()
    {
        var conversation = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);

        var message = conversation.Send(_person, ConversationParty.Person(_person), "Що сталося: не вдалося оплатити", WriteBasis.Support, Now);

        Assert.Equal(_person, message.Author);
        Assert.Equal(ConversationParty.Person(_person), message.OnBehalfOf);
    }

    [Fact]
    public void Send_TheSupportBasis_BelongsToASupportConversationAndToNothingElse()
    {
        var people = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Person(_operator), Now);
        var support = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);

        Assert.Equal("conversations.basis_mismatch", KeyOf(() => people.Send(_person, ConversationParty.Person(_person), "x", WriteBasis.Support, Now)));
        Assert.Equal("conversations.basis_mismatch", KeyOf(() => support.Send(_person, ConversationParty.Person(_person), "x", WriteBasis.Platform, Now)));
        Assert.Equal("conversations.basis_mismatch", KeyOf(() => support.Send(_person, ConversationParty.Person(_person), "x", WriteBasis.Tenant, Now)));
    }

    [Fact]
    public void Send_WithNoBasis_IsStillRefusedAsNoBasis_BeforeAnyOtherAnswer()
    {
        var support = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);

        Assert.Equal("conversations.no_basis", KeyOf(() => support.Send(_person, ConversationParty.Person(_person), "x", WriteBasis.None, Now)));
    }

    [Fact]
    public void ASupportConversation_OfAPersonWhoDeletedTheirAccount_IsReadOnlyForGood()
    {
        var conversation = Conversation.Start(ConversationParty.Person(_person), ConversationParty.Platform, Now);
        conversation.MarkParticipantErased(ConversationParty.Person(_person));

        Assert.Equal("conversations.participant_deleted", KeyOf(() => conversation.Send(_operator, ConversationParty.Platform, "x", WriteBasis.Support, Now)));
    }

    [Fact]
    public void ThePlatformsReadMark_IsItsOwn_AndMovesOnlyForward()
    {
        var conversation = Conversation.Start(ConversationParty.Space(_space), ConversationParty.Platform, Now);

        conversation.MarkRead(ConversationParty.Platform, Now, Now);
        conversation.MarkRead(ConversationParty.Platform, Now.AddMinutes(-5), Now);

        Assert.Equal(Now, conversation.ReadUpTo(ConversationParty.Platform));
        Assert.Null(conversation.ReadUpTo(ConversationParty.Space(_space)));
    }
}
