using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// DEC-425 (D52-X28, #11550 layer 2) — a person, or the owner or administrator of a space, writes to the platform: the first message makes the thread,
// the right to write is the support basis whatever the other channels say, and nobody acts as the platform through a person's or a space's door.
public sealed class SupportSendTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakePlatformWriteBasis _platform = new();
    private readonly FakeTenantWriteBasis _tenant = new();
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _administrator = PlatformActorId.New();
    private readonly TenantId _space = TenantId.New();

    private SendMessageHandler Handler() => new(_store, new PartyAccess(_authority), new WriteBasisPolicy(_platform, _tenant), _time);

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task APersonsFirstMessage_MakesTheSupportThread_AndTheNextGoesIntoIt()
    {
        var person = ConversationParty.Person(_person);

        var first = await Handler().HandleAsync(new SendMessageCommand(_person, person, ConversationParty.Platform, "Не вдалося оплатити"), default);
        var second = await Handler().HandleAsync(new SendMessageCommand(_person, person, ConversationParty.Platform, "Ось знімок"), default);

        var conversation = Assert.Single(_store.StoredConversations);
        Assert.True(conversation.IsSupport);
        Assert.Equal(first.ConversationId, second.ConversationId);
        Assert.Equal(2, _store.StoredMessages.Count);
    }

    [Fact]
    public async Task ASpacesAdministrator_WritesToThePlatformAsTheSpace_AndItIsTheSpacesOwnThread()
    {
        _authority.Allow(_administrator, _space);
        var space = ConversationParty.Space(_space);

        var sent = await Handler().HandleAsync(new SendMessageCommand(_administrator, space, ConversationParty.Platform, "Підписка не оновилась"), default);

        var conversation = Assert.Single(_store.StoredConversations);
        Assert.Equal(space, conversation.PartyA);
        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal(sent.MessageId, message.Id);
        Assert.Equal(space, message.OnBehalfOf);
        Assert.Equal(_administrator, message.Author);
    }

    [Fact]
    public async Task APersonWhoIsNotAnAdministrator_CannotWriteToThePlatformForASpace()
    {
        var space = ConversationParty.Space(_space);

        Assert.Equal("conversations.author_not_authorised_for_space",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_person, space, ConversationParty.Platform, "x"), default)));
        Assert.Empty(_store.StoredConversations);
    }

    [Fact]
    public async Task NobodyActsAsThePlatformThroughAPersonsDoor_AndNothingIsStored()
    {
        _authority.Allow(_administrator, _space);

        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_administrator, ConversationParty.Platform, ConversationParty.Person(_person), "x"), default)));
        Assert.Equal("conversations.not_a_participant",
            await KeyOfAsync(() => Handler().HandleAsync(new SendMessageCommand(_administrator, ConversationParty.Platform, ConversationParty.Space(_space), "x"), default)));
        Assert.Empty(_store.StoredConversations);
        Assert.Empty(_store.StoredMessages);
    }

    [Fact]
    public async Task ThePersonsSupportThread_IsNotThePersonsThreadWithTheSpace()
    {
        _authority.Allow(_administrator, _space);
        var person = ConversationParty.Person(_administrator);

        await Handler().HandleAsync(new SendMessageCommand(_administrator, person, ConversationParty.Platform, "як особа"), default);
        await Handler().HandleAsync(new SendMessageCommand(_administrator, ConversationParty.Space(_space), ConversationParty.Platform, "як простір"), default);

        Assert.Equal(2, _store.StoredConversations.Count);
        Assert.All(_store.StoredConversations, c => Assert.True(c.IsSupport));
    }
}
