// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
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
        => Build(clientMatches, SucceedingPhoneVerification());

    // An unconfigured NSubstitute returns false for a Task<bool>, which is the FAILURE path — every test
    // that does not care about verification would otherwise silently exercise it.
    private static IActorPhoneVerification SucceedingPhoneVerification()
    {
        var phones = Substitute.For<IActorPhoneVerification>();
        phones.ConfirmAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        return phones;
    }

    private static (TelegramContactSharedHandler Handler, ITelegramIdentityBindingRepository Bindings, INotificationSender Sender)
        Build(IReadOnlyList<Client> clientMatches, IActorPhoneVerification phoneVerification)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindByConfirmedPhoneAsync(TenantId, NormalizedPhone, Arg.Any<CancellationToken>())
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
            phoneVerification,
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

    private static Client AClientWithPhoneButNoActor()
    {
        var client = Client.Create(TenantId, "Danylo", "Client", "danylo@example.test", RawPhone, gdprConsentGiven: true);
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
        // #4788 narrowed this from "sends nothing at all": the redelivery now answers with the phone
        // verification result, deliberately. What must NOT repeat is the LINKED greeting — that is the
        // message whose second delivery would read as "you have just connected" to someone who connected
        // months ago, and it is the one this test was really about.
        await sender.DidNotReceive().SendAsync(TenantId, ChatId, TelegramTemplateKeys.StartLinked,
            Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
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
        // #4788 narrowed this from "sends nothing at all": the redelivery now answers with the phone
        // verification result, deliberately. What must NOT repeat is the LINKED greeting — the message
        // whose second delivery would read as "you have just connected" to someone who connected months
        // ago, and the one this test was really about.
        await sender.DidNotReceive().SendAsync(TenantId, ChatId, TelegramTemplateKeys.StartLinked,
            Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
    }

    // #4788 — the SAME share is now also the evidence that this phone belongs to this account. Both
    // branches must confirm, or whether a person ends up verified would depend on whether they linked
    // Telegram before sharing or by sharing.
    [Fact]
    public async Task HandleAsync_WhenBindingIsCreatedByTheShare_ConfirmsTheActorsPhone()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var phones = Substitute.For<IActorPhoneVerification>();
        var (handler, _, _) = Build([ALinkedClientWithPhone(actorId)], phones);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await phones.Received(1).ConfirmAsync(actorId.Value, NormalizedPhone, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenAlreadyBound_ConfirmsTheActorsPhone()
    {
        // Before #4788 this delivery was a pure no-op — the handler returned the moment it saw an Active
        // binding. It is now the ordinary path: someone who linked Telegram long ago shares their contact
        // precisely in order to verify their number.
        var actorId = new PlatformActorId(Guid.NewGuid());
        var phones = Substitute.For<IActorPhoneVerification>();
        var (handler, bindings, _) = Build([], phones);

        var existing = TelegramIdentityBinding.CreatePending(TenantId, FromUserId, ChatId, null, null);
        existing.Activate(actorId);
        bindings.FindAsync(TenantId, FromUserId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<TelegramIdentityBinding?>(existing));

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await phones.Received(1).ConfirmAsync(actorId.Value, NormalizedPhone, Arg.Any<CancellationToken>());
        // Still does not re-bind — the idempotency #4513 relies on is unchanged.
        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // Silence on a share someone made ON PURPOSE, in order to verify, is indistinguishable from a broken
    // feature — they retry into the same nothing. Both outcomes say which way it went.
    [Fact]
    public async Task HandleAsync_WhenAlreadyBound_TellsThePersonItWorked()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var phones = Substitute.For<IActorPhoneVerification>();
        phones.ConfirmAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        var (handler, bindings, sender) = Build([], phones);
        ABoundBinding(bindings, actorId);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await sender.Received(1).SendAsync(TenantId, ChatId, TelegramTemplateKeys.PhoneVerified,
            Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
    }

    [Fact]
    public async Task HandleAsync_WhenConfirmationFails_SaysSo_RatherThanNothing()
    {
        // A failed UpdateAsync (concurrency stamp, validation) used to leave the number unverified with
        // only a server-side log — the person had no way to tell success from failure.
        var actorId = new PlatformActorId(Guid.NewGuid());
        var phones = Substitute.For<IActorPhoneVerification>();
        phones.ConfirmAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));
        var (handler, bindings, sender) = Build([], phones);
        ABoundBinding(bindings, actorId);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await sender.Received(1).SendAsync(TenantId, ChatId, TelegramTemplateKeys.PhoneVerificationFailed,
            Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
        await sender.DidNotReceive().SendAsync(TenantId, ChatId, TelegramTemplateKeys.PhoneVerified,
            Arg.Any<string?>(), Arg.Any<CancellationToken>(), Arg.Any<IReadOnlyDictionary<string, string>?>());
    }

    private static void ABoundBinding(ITelegramIdentityBindingRepository bindings, PlatformActorId actorId)
    {
        var existing = TelegramIdentityBinding.CreatePending(TenantId, FromUserId, ChatId, null, null);
        existing.Activate(actorId);
        bindings.FindAsync(TenantId, FromUserId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<TelegramIdentityBinding?>(existing));
    }

    // The negative half: a card someone FORWARDED is not evidence about the sender, and an unparseable
    // number is not evidence about anyone. Neither may confirm a phone. Without these two, the assertions
    // above pass for a handler that simply confirms every update it is handed.
    [Fact]
    public async Task HandleAsync_UnparseablePhone_ConfirmsNothing()
    {
        var phones = Substitute.For<IActorPhoneVerification>();
        var (handler, _, _) = Build([], phones);

        await handler.HandleAsync(TenantId, AContactShare(phone: "not-a-phone"), CancellationToken.None);

        await phones.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default!, default);
    }

    [Fact]
    public async Task HandleAsync_MatchedClientWithNoLinkedActor_ConfirmsNothing()
    {
        // Known to the studio, never registered — there is no account whose phone could be confirmed.
        var phones = Substitute.For<IActorPhoneVerification>();
        var (handler, _, _) = Build([AClientWithPhoneButNoActor()], phones);

        await handler.HandleAsync(TenantId, AContactShare(), CancellationToken.None);

        await phones.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default!, default);
    }

    [Fact]
    public async Task HandleAsync_UnparseablePhone_DoesNotThrow_AndDoesNotBind()
    {
        var (handler, bindings, _) = Build([]);

        await handler.HandleAsync(TenantId, AContactShare(phone: "not-a-phone"), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
