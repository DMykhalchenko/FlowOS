using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// DEC-425 (#11550 layer 5) — an operator writes as the platform into a space's thread «Підтримка FlowOS»: the operator is the stored author, the first message
// makes the thread and later ones go into it, and a refusal stores nothing. Who may write as the platform is the CALLER's to check, not this handler's.
public sealed class SendAsPlatformHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 20, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly TestTimeProvider _time = new(Now);
    private readonly PlatformActorId _operator = PlatformActorId.New();
    private readonly TenantId _space = TenantId.New();

    private SendAsPlatformHandler Handler() => new(_store, new WriteBasisPolicy(new FakePlatformWriteBasis(), new FakeTenantWriteBasis()), _time);

    [Fact]
    public async Task TheFirstMessage_MakesTheSpacesSupportThread_WithTheOperatorAsAuthorAndThePlatformAsTheSide()
    {
        var sent = await Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Space(_space), "  Добрий день!  "), default);

        var conversation = Assert.Single(_store.StoredConversations);
        Assert.True(conversation.IsSupport);
        Assert.Equal(ConversationParty.Space(_space), conversation.PartyA);
        Assert.Equal(sent.ConversationId, conversation.Id);
        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal("Добрий день!", message.Text);
        Assert.Equal(_operator, message.Author);
        Assert.Equal(ConversationParty.Platform, message.OnBehalfOf);
    }

    [Fact]
    public async Task ALaterMessage_GoesIntoTheSameThread_WhateverTheOperator()
    {
        var first = await Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Space(_space), "Перше"), default);
        var second = await Handler().HandleAsync(new SendAsPlatformCommand(PlatformActorId.New(), ConversationParty.Space(_space), "Друге"), default);

        Assert.Equal(first.ConversationId, second.ConversationId);
        Assert.Single(_store.StoredConversations);
        Assert.Equal(2, _store.StoredMessages.Count);
    }

    [Fact]
    public async Task AnEmptyText_OrThePlatformAsTheCounterpart_StoresNothing()
    {
        Assert.Equal("conversations.message_empty",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Space(_space), "   "), default))).Message);
        Assert.Equal("conversations.invalid_parties",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Platform, "x"), default))).Message);

        Assert.Empty(_store.StoredConversations);
        Assert.Empty(_store.StoredMessages);
    }

    [Fact]
    public async Task ASpaceThatIsNotTheOperatorsBusiness_IsStillOnlyTheCallersToDecide_TheSupportBasisRefusesNobody()
    {
        var other = TenantId.New();

        await Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Space(_space), "a"), default);
        await Handler().HandleAsync(new SendAsPlatformCommand(_operator, ConversationParty.Space(other), "b"), default);

        Assert.Equal(2, _store.StoredConversations.Count);
    }
}
