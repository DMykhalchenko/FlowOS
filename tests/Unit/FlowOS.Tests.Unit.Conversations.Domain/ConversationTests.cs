using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// DEC-262 item 9, ADR-0025, D24 §5a/§5b — the aggregate rules, through real aggregates, synchronously.
public sealed class ConversationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty Studio => ConversationParty.Space(_studio);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void Start_RaisesConversationStartedOnce_WithBothParties()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        var started = Assert.Single(conversation.DomainEvents.OfType<ConversationStarted>());
        Assert.Equal(conversation.Id, started.ConversationId);
        Assert.Single(conversation.DomainEvents);
    }

    // Q3 — one conversation per UNORDERED pair: «A with B» and «B with A» are the same pair.
    [Fact]
    public void Start_StoresThePairInTheCanonicalOrder_WhicheverSideIsGivenFirst()
    {
        var forward = Conversation.Start(Teacher, Student, Now);
        var backward = Conversation.Start(Student, Teacher, Now);

        Assert.Equal(forward.PartyA, backward.PartyA);
        Assert.Equal(forward.PartyB, backward.PartyB);
    }

    [Fact]
    public void Start_AStudioWithAPerson_IsAllowed_InEitherOrder()
    {
        var conversation = Conversation.Start(Student, Studio, Now);

        Assert.True(conversation.Includes(Studio));
        Assert.True(conversation.Includes(Student));
        Assert.Equal(Student, Conversation.Start(Studio, Student, Now).PartyA);
    }

    [Fact]
    public void Start_TwoSpaces_IsRefused()
    {
        Assert.Equal("conversations.invalid_parties",
            KeyOf(() => Conversation.Start(Studio, ConversationParty.Space(TenantId.New()), Now)));
    }

    [Fact]
    public void Start_APartyWithItself_IsRefused()
    {
        Assert.Equal("conversations.invalid_parties", KeyOf(() => Conversation.Start(Teacher, Teacher, Now)));
    }

    [Fact]
    public void Send_StoresTheMessage_AndRaisesMessageSent_WithoutTheBody()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        var message = conversation.Send(_teacher, Teacher, "  Hello  ", WriteBasis.Platform, Now);

        Assert.Equal("Hello", message.Text);
        Assert.Equal(_teacher, message.Author);
        Assert.Equal(Teacher, message.OnBehalfOf);
        Assert.Equal(conversation.Id, message.ConversationId);
        var sent = Assert.Single(message.DomainEvents.OfType<MessageSent>());
        Assert.Equal(Student, sent.Recipient);
        Assert.DoesNotContain(typeof(MessageSent).GetProperties(), p => p.PropertyType == typeof(string));
        Assert.Equal(Now, conversation.LastMessageAt);
    }

    // DEC-257 / D24-I4 — on behalf of a space the author is a person and is always stored and returned.
    [Fact]
    public void Send_OnBehalfOfASpace_StoresAndReturnsItsAuthor()
    {
        var administrator = PlatformActorId.New();
        var conversation = Conversation.Start(Student, Studio, Now);

        var message = conversation.Send(administrator, Studio, "Welcome", WriteBasis.Tenant, Now);

        Assert.Equal(administrator, message.Author);
        Assert.Equal(Studio, message.OnBehalfOf);
        var sent = Assert.Single(message.DomainEvents.OfType<MessageSent>());
        Assert.Equal(administrator, sent.Author);
        Assert.Equal(Student, sent.Recipient);
    }

    // D24-Q12 — either side may write while a basis exists: a student answers, and also starts.
    [Fact]
    public void Send_TheStudentMayWrite_WhileABasisExists()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        var message = conversation.Send(_student, Student, "Question", WriteBasis.Platform, Now);

        Assert.Equal(Teacher, Assert.Single(message.DomainEvents.OfType<MessageSent>()).Recipient);
    }

    [Fact]
    public void Send_ASpaceThatIsNotAParty_IsRefused()
    {
        var conversation = Conversation.Start(Student, Studio, Now);

        Assert.Equal("conversations.not_a_participant",
            KeyOf(() => conversation.Send(PlatformActorId.New(), ConversationParty.Space(TenantId.New()), "Hi", WriteBasis.Tenant, Now)));
    }

    // A person writes as themselves: nobody writes on behalf of another person.
    [Fact]
    public void Send_OnBehalfOfAnotherPerson_IsRefused()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        Assert.Equal("conversations.not_a_participant",
            KeyOf(() => conversation.Send(PlatformActorId.New(), Student, "Hi", WriteBasis.Platform, Now)));
    }

    [Fact]
    public void Send_WithNoBasis_IsRefused_AndStoresNothing()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        Assert.Equal("conversations.no_basis",
            KeyOf(() => conversation.Send(_teacher, Teacher, "Hi", WriteBasis.None, Now)));
        Assert.Null(conversation.LastMessageAt);
    }

    // D24-Q7 — an erased participant closes the thread, and that is checked BEFORE the basis.
    [Fact]
    public void Send_AfterAParticipantIsErased_SaysParticipantDeleted_BeforeNoBasis()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        conversation.MarkParticipantErased(Student);

        Assert.True(conversation.IsReadOnly);
        Assert.Equal("conversations.participant_deleted",
            KeyOf(() => conversation.Send(_teacher, Teacher, "Hi", WriteBasis.None, Now)));
        Assert.Equal("conversations.participant_deleted",
            KeyOf(() => conversation.Send(_teacher, Teacher, "Hi", WriteBasis.Platform, Now)));
    }

    // Both parties may delete their accounts; the aggregate must remember BOTH, not only the first.
    [Fact]
    public void MarkParticipantErased_RemembersBothParties_WhenBothAreErased()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        conversation.MarkParticipantErased(Teacher);
        conversation.MarkParticipantErased(Student);

        Assert.True(conversation.IsErased(Teacher));
        Assert.True(conversation.IsErased(Student));
        Assert.True(conversation.IsReadOnly);
    }

    [Fact]
    public void MarkParticipantErased_IsIdempotent_AndMarksOnlyThatParty()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        conversation.MarkParticipantErased(Student);
        conversation.MarkParticipantErased(Student);

        Assert.True(conversation.IsErased(Student));
        Assert.False(conversation.IsErased(Teacher));
    }

    [Fact]
    public void MarkParticipantErased_ByAStranger_IsRefused()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        Assert.Equal("conversations.not_a_participant",
            KeyOf(() => conversation.MarkParticipantErased(ConversationParty.Person(PlatformActorId.New()))));
    }

    [Fact]
    public void MarkRead_KeepsAMarkPerParty()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        conversation.MarkRead(Student, Now.AddMinutes(5), Now.AddMinutes(5));

        Assert.Equal(Now.AddMinutes(5), conversation.ReadUpTo(Student));
        Assert.Null(conversation.ReadUpTo(Teacher));
    }

    // Q2 — a space has ONE mark, shared by everyone who writes for it.
    [Fact]
    public void MarkRead_ForASpace_IsOneMarkForTheSpace()
    {
        var conversation = Conversation.Start(Student, Studio, Now);

        conversation.MarkRead(Studio, Now.AddMinutes(3), Now.AddMinutes(3));

        Assert.Equal(Now.AddMinutes(3), conversation.ReadUpTo(Studio));
    }

    [Fact]
    public void MarkRead_OnlyMovesForward_AndRaisesOnlyWhenItMoves()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        conversation.ClearDomainEvents();

        conversation.MarkRead(Student, Now.AddMinutes(10), Now);
        conversation.MarkRead(Student, Now.AddMinutes(4), Now);
        conversation.MarkRead(Student, Now.AddMinutes(10), Now);

        Assert.Equal(Now.AddMinutes(10), conversation.ReadUpTo(Student));
        Assert.Single(conversation.DomainEvents.OfType<ConversationRead>());
    }

    [Fact]
    public void MarkRead_ByAStranger_IsRefused()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        Assert.Equal("conversations.not_a_participant",
            KeyOf(() => conversation.MarkRead(Studio, Now, Now)));
    }

    // The read state is allowed even when the thread is read-only: reading is what a read-only thread is for.
    [Fact]
    public void MarkRead_IsAllowed_OnAReadOnlyConversation()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        conversation.MarkParticipantErased(Teacher);

        conversation.MarkRead(Student, Now.AddMinutes(1), Now);

        Assert.Equal(Now.AddMinutes(1), conversation.ReadUpTo(Student));
    }

    // D24-Q7 — erasing a person removes the TEXT of what they wrote; the record stays so the other side's thread still makes sense.
    [Fact]
    public void Redact_RemovesTheText_KeepsTheRecord_AndIsIdempotent()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var message = conversation.Send(_student, Student, "Private words", WriteBasis.Platform, Now);

        message.Redact();
        message.Redact();

        Assert.True(message.IsRedacted);
        Assert.Equal(string.Empty, message.Text);
        Assert.Equal(_student, message.Author);
        Assert.Equal(Student, message.OnBehalfOf);
        Assert.Equal(Now, message.SentAt);
    }

    [Fact]
    public void AMessage_IsNotRedactedWhenItIsWritten()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        Assert.False(conversation.Send(_teacher, Teacher, "Hi", WriteBasis.Platform, Now).IsRedacted);
    }
}
