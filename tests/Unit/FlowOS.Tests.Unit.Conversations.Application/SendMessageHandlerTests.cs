using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// A2 slice 2 — sending: who may act as a party, the basis on EVERY send, one conversation per pair, nothing stored on a refusal.
public sealed class SendMessageHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakePlatformWriteBasis _platform = new();
    private readonly FakeTenantWriteBasis _tenant = new();
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty Studio => ConversationParty.Space(_studio);

    private SendMessageHandler Handler() =>
        new(_store, new PartyAccess(_authority), new WriteBasisPolicy(_platform, _tenant), _time);

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    // #7865 / D24-C1 — the context the sender attaches is stored with the message, unresolved; a send without one is unchanged.
    [Fact]
    public async Task ASendWithAContext_StoresItOnTheMessage_AndAnotherWithoutOneStoresNone()
    {
        _platform.State = ChannelState.Open;
        var context = new MessageContext("class", Guid.NewGuid());

        var withContext = await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "See the class", context), default);
        var without = await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "No class"), default);

        Assert.Equal(context, _store.StoredMessages.Single(m => m.Id == withContext.MessageId).Context);
        Assert.Null(_store.StoredMessages.Single(m => m.Id == without.MessageId).Context);
    }

    [Fact]
    public async Task FirstSend_CreatesTheConversation_AndStoresTheMessage()
    {
        _platform.State = ChannelState.Open;

        var result = await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hello"), default);

        var conversation = Assert.Single(_store.StoredConversations);
        Assert.Equal(conversation.Id, result.ConversationId);
        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal(result.MessageId, message.Id);
        Assert.Equal("Hello", message.Text);
        Assert.Single(conversation.DomainEvents.OfType<ConversationStarted>());
    }

    // Q3 — one conversation per UNORDERED pair, and D24-Q12 — either side may write while a basis exists.
    [Fact]
    public async Task TheReply_GoesIntoTheSameConversation_WhicheverSideWrites()
    {
        _platform.State = ChannelState.Open;
        await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Question?"), default);

        await Handler().HandleAsync(new SendMessageCommand(_student, Student, Teacher, "Answer"), default);

        Assert.Single(_store.StoredConversations);
        Assert.Equal(2, _store.StoredMessages.Count);
    }

    // The basis is asked on EVERY send, nothing cached: a channel that closes between two messages stops the second.
    [Fact]
    public async Task TheBasisIsAskedOnEverySend_ARevokedChannelStopsTheNextMessage()
    {
        _platform.State = ChannelState.Open;
        await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);

        _platform.State = ChannelState.Revoked;

        Assert.Equal("conversations.no_basis",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default)));
        Assert.Single(_store.StoredMessages);
        Assert.Equal(2, _platform.Calls);
    }

    // A refused first message stores NOTHING — not even an empty conversation.
    [Fact]
    public async Task ARefusedFirstSend_StoresNothing()
    {
        _platform.State = ChannelState.None;

        Assert.Equal("conversations.no_basis",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hi"), default)));

        Assert.Empty(_store.StoredConversations);
        Assert.Empty(_store.StoredMessages);
        Assert.Equal(0, _store.SaveCalls);
    }

    [Fact]
    public async Task AnInvalidTextOnAFirstSend_StoresNothing()
    {
        _platform.State = ChannelState.Open;

        Assert.Equal("conversations.message_empty",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "  \u200B "), default)));

        Assert.Empty(_store.StoredConversations);
    }

    [Fact]
    public async Task ASpaceWritesToItsLinkedClient_ByTheTenantBasis_AndTheAuthorIsStored()
    {
        var administrator = PlatformActorId.New();
        _authority.Allow(administrator, _studio);
        _tenant.Linked = true;

        await Handler().HandleAsync(new SendMessageCommand(administrator, Studio, Student, "Welcome"), default);

        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal(administrator, message.Author);
        Assert.Equal(Studio, message.OnBehalfOf);
        Assert.Equal(0, _platform.Calls);
    }

    // DEC-257 / D24-I4 — only the owner and the administrators write for a space; checked BEFORE the pair is looked up.
    [Fact]
    public async Task APersonWhoIsNotAnAdministrator_CannotWriteForASpace()
    {
        _tenant.Linked = true;

        Assert.Equal("conversations.author_not_authorised_for_space",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(PlatformActorId.New(), Studio, Student, "Hi"), default)));

        Assert.Equal(0, _tenant.Calls);
        Assert.Empty(_store.StoredConversations);
    }

    [Fact]
    public async Task AnAdministratorOfAnotherSpace_CannotWriteForThisOne()
    {
        var other = PlatformActorId.New();
        _authority.Allow(other, TenantId.New());
        _tenant.Linked = true;

        Assert.Equal("conversations.author_not_authorised_for_space",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(other, Studio, Student, "Hi"), default)));
    }

    // A person writes only as themselves.
    [Fact]
    public async Task APersonCannotWriteAsAnotherPerson()
    {
        _platform.State = ChannelState.Open;

        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(PlatformActorId.New(), Teacher, Student, "Hi"), default)));
    }

    [Fact]
    public async Task ASpaceCannotWriteToASpace()
    {
        var administrator = PlatformActorId.New();
        _authority.Allow(administrator, _studio);

        Assert.Equal("conversations.invalid_parties",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(administrator, Studio, ConversationParty.Space(TenantId.New()), "Hi"), default)));
    }

    // D24-Q7 through the handler: an erased participant is answered BEFORE the basis, even when the basis is gone too.
    [Fact]
    public async Task AnErasedParticipant_IsAnsweredBeforeTheBasis()
    {
        _platform.State = ChannelState.Open;
        await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "One"), default);
        _store.StoredConversations[0].MarkParticipantErased(Student);
        _platform.State = ChannelState.None;

        Assert.Equal("conversations.participant_deleted",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Two"), default)));
    }

    // A0 note 4.1 — two first sends of one pair race: the loser sends into the winner, and the pair keeps ONE conversation.
    [Fact]
    public async Task ALostRaceOnTheFirstSend_SendsIntoTheWinner()
    {
        _platform.State = ChannelState.Open;
        var winner = Conversation.Start(Student, Teacher, Now);
        _store.WinnerOfTheNextRace = winner;

        var result = await Handler().HandleAsync(new SendMessageCommand(_teacher, Teacher, Student, "Hello"), default);

        var conversation = Assert.Single(_store.StoredConversations);
        Assert.Equal(winner.Id, conversation.Id);
        Assert.Equal(winner.Id, result.ConversationId);
        Assert.Single(_store.StoredMessages);
        Assert.Equal(2, _store.SaveCalls);
        // ConversationStarted belongs to the insert that won, not to this send.
        Assert.Empty(_store.StoredMessages[0].DomainEvents.OfType<ConversationStarted>());
    }
}
