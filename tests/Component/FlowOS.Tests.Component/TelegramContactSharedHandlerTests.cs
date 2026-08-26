// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #4513 — the requestContact half of #4501 ("link a Telegram account without leaving Telegram").
// WebApp.requestContact() never returns the phone number to the Mini App's own JS, so the match has to
// happen here, off the webhook. These tests prove the three ambiguous shapes never guess, that a
// self-share is required, and that a redelivered webhook cannot throw on an already-Active binding.
public sealed class TelegramContactSharedHandlerTests
{
    private static readonly TenantId TenantId = TenantId.New();
    private const long FromUserId = 552210001L;
    private const long ChatId = 552210001L;
    private const string RawPhone = "+380 50 123 45 67";
    private const string NormalizedPhone = "+380501234567";

    private static (TelegramContactSharedHandler Handler, ITelegramIdentityBindingRepository Bindings, INotificationSender Sender)
        Build(IReadOnlyList<Client> clientMatches)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindByPhoneAsync(TenantId, NormalizedPhone, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(clientMatches));

        var bindings = Substitute.For<ITelegramIdentityBindingRepository>();
        bindings.FindAsync(TenantId, FromUserId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<TelegramIdentityBinding?>(null));

        var sender = Substitute.For<INotificationSender>();
        sender.SendAsync(TenantId, ChatId, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>())
            .Returns(Task.FromResult(new TelegramSendResult(true, null)));

        var handler = new TelegramContactSharedHandler(
            clients,
            new GetTelegramIdentityBindingHandler(bindings),
            new BindTelegramIdentityHandler(bindings),
            sender,
            NullLogger<TelegramContactSharedHandler>.Instance);

        return (handler, bindings, sender);
    }

    private static TelegramUpdate AContactShare(long? contactUserId = FromUserId, string? phone = RawPhone) =>
        new(UpdateId: 1, UpdateType: "Message", MessageText: null, FromUserId: FromUserId, ChatId: ChatId,
            CallbackQueryId: null, CallbackData: null, ContactPhoneNumber: phone, ContactUserId: contactUserId);

    private static Client ALinkedClientWithPhone(PlatformActorId actorId)
    {
        var client = Client.Create(TenantId, "Danylo", "Client", "danylo@example.test", RawPhone, gdprConsentGiven: true);
        client.Link(actorId);
        client.ClearDomainEvents();
        return client;
    }

    [Fact]
    public void CanHandle_SelfSharedContact_ReturnsTrue()
    {
        var (handler, _, _) = Build([]);
        Assert.True(handler.CanHandle(AContactShare()));
    }

    [Fact]
    public void CanHandle_ForwardedSomeoneElsesContact_ReturnsFalse()
    {
        // ContactUserId names who the card is ABOUT, not who sent it — a forwarded card must not be
        // trusted as the sender's own phone.
        var (handler, _, _) = Build([]);
        Assert.False(handler.CanHandle(AContactShare(contactUserId: 999L)));
    }

    [Fact]
    public void CanHandle_OrdinaryTextMessage_ReturnsFalse()
    {
        var (handler, _, _) = Build([]);
        var update = new TelegramUpdate(1, "Message", "/start", FromUserId, ChatId, null, null);
        Assert.False(handler.CanHandle(update));
    }

    [Fact]
    public async Task HandleAsync_ExactlyOneMatchWithLinkedActor_BindsAndConfirms()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var (handler, bindings, sender) = Build([ALinkedClientWithPhone(actorId)]);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await bindings.Received(1).AddAsync(
            Arg.Is<TelegramIdentityBinding>(b => b.ActorId == actorId && b.Status == TelegramBindingStatus.Active),
            Arg.Any<CancellationToken>());
        await sender.Received(1).SendAsync(
            TenantId, ChatId, TelegramTemplateKeys.StartLinked, null, Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
    }

    [Fact]
    public async Task HandleAsync_NoMatch_DoesNotBind()
    {
        var (handler, bindings, sender) = Build([]);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default!, default, default, default);
    }

    [Fact]
    public async Task HandleAsync_AmbiguousMatch_DoesNotBind()
    {
        var clientA = ALinkedClientWithPhone(new PlatformActorId(Guid.NewGuid()));
        var clientB = ALinkedClientWithPhone(new PlatformActorId(Guid.NewGuid()));
        var (handler, bindings, _) = Build([clientA, clientB]);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task HandleAsync_MatchedClientNotLinkedToAnyActor_DoesNotBind()
    {
        // Known to the studio, but never registered/logged in — there is no platform actor to bind
        // Telegram to.
        var unlinked = Client.Create(TenantId, "Danylo", "Client", "danylo@example.test", RawPhone, gdprConsentGiven: true);
        var (handler, bindings, _) = Build([unlinked]);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task HandleAsync_AlreadyActiveBinding_IsIdempotent_AndDoesNotRebind()
    {
        // Telegram redelivers webhooks — a second delivery of the same share must not throw on an
        // already-Active binding (BindTelegramIdentityHandler throws telegram.binding.already_active).
        var actorId = new PlatformActorId(Guid.NewGuid());
        var (handler, bindings, sender) = Build([ALinkedClientWithPhone(actorId)]);

        var existing = TelegramIdentityBinding.CreatePending(TenantId, FromUserId, ChatId, null, null);
        existing.Activate(actorId);
        bindings.FindAsync(TenantId, FromUserId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<TelegramIdentityBinding?>(existing));

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await sender.DidNotReceiveWithAnyArgs().SendAsync(default, default, default!, default, default, default);
    }

    [Fact]
    public async Task HandleAsync_UnparseablePhone_DoesNotThrow_AndDoesNotBind()
    {
        var (handler, bindings, _) = Build([]);

        await handler.HandleAsync(TenantId, AContactShare(phone: "not-a-phone"), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
