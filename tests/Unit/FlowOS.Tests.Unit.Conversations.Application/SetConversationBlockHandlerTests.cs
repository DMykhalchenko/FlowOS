using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// #14135 — who may block, what a blocked space can no longer send, and that the block is one conversation's and one side's.
public sealed class SetConversationBlockHandlerTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakePlatformWriteBasis _platform = new() { State = ChannelState.Open };
    private readonly FakeTenantWriteBasis _tenant = new() { Linked = true };
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _adminA = PlatformActorId.New();
    private readonly PlatformActorId _adminB = PlatformActorId.New();
    private readonly TenantId _studioA = TenantId.New();
    private readonly TenantId _studioB = TenantId.New();

    public SetConversationBlockHandlerTests()
    {
        _authority.Allow(_adminA, _studioA);
        _authority.Allow(_adminB, _studioB);
    }

    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty StudioA => ConversationParty.Space(_studioA);
    private ConversationParty StudioB => ConversationParty.Space(_studioB);

    private Task<SendMessageResult> SendAsync(PlatformActorId author, ConversationParty from, ConversationParty to, MessageContext? context = null) =>
        new SendMessageHandler(_store, new PartyAccess(_authority), new WriteBasisPolicy(_platform, _tenant), _time)
            .HandleAsync(new SendMessageCommand(author, from, to, "Hi", context), default);

    private Task SetAsync(PlatformActorId actor, ConversationParty as_, ConversationId id, bool blocked) =>
        new SetConversationBlockHandler(_store, new PartyAccess(_authority), _time)
            .HandleAsync(new SetConversationBlockCommand(actor, as_, id, blocked), default);

    private async Task<ConversationSummary> RowAsync(PlatformActorId reader, ConversationParty as_) =>
        Assert.Single(await new ListConversationsHandler(_store, new PartyAccess(_authority)).HandleAsync(new ListConversationsQuery(reader, as_), default));

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    // A message to everyone booked on a class goes through the same send, with the class attached: the owner's decision stops it too.
    [Fact]
    public async Task ABlockedSpace_CannotWrite_NotEvenAboutAClass_AndNothingIsStored()
    {
        var first = await SendAsync(_adminA, StudioA, Student);
        await SetAsync(_student, Student, first.ConversationId, true);

        Assert.Equal("conversations.not_delivered", await KeyOfAsync(() => SendAsync(_adminA, StudioA, Student)));
        Assert.Equal("conversations.not_delivered",
            await KeyOfAsync(() => SendAsync(_adminA, StudioA, Student, new MessageContext("class", Guid.NewGuid()))));
        Assert.Single(_store.StoredMessages);

        await SetAsync(_student, Student, first.ConversationId, false);
        await SendAsync(_adminA, StudioA, Student);
        Assert.Equal(2, _store.StoredMessages.Count);
    }

    [Fact]
    public async Task ABlock_IsOneConversations_TheOtherSpaceStillWrites()
    {
        var first = await SendAsync(_adminA, StudioA, Student);
        await SendAsync(_adminB, StudioB, Student);

        await SetAsync(_student, Student, first.ConversationId, true);

        await SendAsync(_adminB, StudioB, Student);
        Assert.Equal(3, _store.StoredMessages.Count);
    }

    // The row stays, says it is blocked and asks for nothing; the other side's row says nothing about it.
    [Fact]
    public async Task TheList_MarksTheRowOfTheSideThatBlocked_WithNoCount_AndTellsTheOtherSideNothing()
    {
        var sent = await SendAsync(_adminA, StudioA, Student);
        Assert.Equal((1, false), (await RowAsync(_student, Student) is var before ? (before.UnreadCount, before.IsBlockedByReader) : default));

        await SetAsync(_student, Student, sent.ConversationId, true);

        Assert.Equal((0, true), (await RowAsync(_student, Student) is var after ? (after.UnreadCount, after.IsBlockedByReader) : default));
        Assert.False((await RowAsync(_adminA, StudioA)).IsBlockedByReader);
    }

    // Tenant isolation: another space's administrator, and the space itself, cannot touch the student's side or a conversation they are not in.
    [Fact]
    public async Task OnlyAPartyBlocks_AndOnlyForTheSideItMayActAs()
    {
        var sent = await SendAsync(_adminA, StudioA, Student);

        Assert.Equal("conversations.not_a_participant", await KeyOfAsync(() => SetAsync(_adminB, StudioB, sent.ConversationId, true)));
        Assert.Equal("conversations.author_not_authorised_for_space", await KeyOfAsync(() => SetAsync(_adminB, StudioA, sent.ConversationId, true)));
        Assert.Equal("conversations.not_a_participant", await KeyOfAsync(() => SetAsync(_adminA, Student, sent.ConversationId, false)));
        Assert.False((await RowAsync(_student, Student)).IsBlockedByReader);
    }

    [Fact]
    public async Task ASpace_BlocksForAllWhoWriteForIt()
    {
        var sent = await SendAsync(_adminA, StudioA, Student);

        await SetAsync(_adminA, StudioA, sent.ConversationId, true);

        Assert.Equal("conversations.not_delivered", await KeyOfAsync(() => SendAsync(_student, Student, StudioA)));
        Assert.Equal("conversations.blocked_by_you", await KeyOfAsync(() => SendAsync(_adminA, StudioA, Student)));
    }
}
