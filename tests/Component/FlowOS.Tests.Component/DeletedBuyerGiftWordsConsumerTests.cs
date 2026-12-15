// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Memberships;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12080 (owner, 04.12) — a gift of a deleted buyer keeps its words while Issued and loses them when it settles; a live buyer's gift keeps them. Read from the real events, as the outbox delivers them.
public sealed class DeletedBuyerGiftWordsConsumerTests
{
    private static readonly DateTimeOffset Paid = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IActorAddressResolver _accounts = Substitute.For<IActorAddressResolver>();
    private readonly MembershipPurchase _purchase;
    private readonly MembershipGift _gift;

    public DeletedBuyerGiftWordsConsumerTests()
    {
        _purchase = MembershipPurchase.RequestGift(
            MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), MembershipClientId.New(), _buyer, "Марія", "Більше руху", Paid);
        _gift = _purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindAsync(_space, _gift.Id, Arg.Any<CancellationToken>()).Returns(_gift);
        _purchases.FindAsync(_purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(_purchase);
    }

    private static ITeacherMembershipRepository TeacherStore()
    {
        var teacher = Substitute.For<ITeacherMembershipRepository>();
        teacher.GetGiftsInvolvingAsync(default, default).ReturnsForAnyArgs([]);
        teacher.GetGiftOrdersByIdsAsync([], default).ReturnsForAnyArgs([]);
        teacher.GetGiftOrdersInvolvingAsync(default, default).ReturnsForAnyArgs([]);
        return teacher;
    }

    private EraseSettledGiftWordsHandler Erase() => new(_gifts, _purchases);

    private static OutboxMessage Message(object domainEvent) =>
        OutboxMessage.For(null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Paid);

    private void TheBuyerDeletedTheirAccount() =>
        _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns((ActorAccount?)null);

    [Fact]
    public async Task ActivatedByTheRecipient_TheDeletedBuyersGiftLosesItsWords()
    {
        TheBuyerDeletedTheirAccount();
        var activated = new MembershipGiftActivated(_space, _gift.Id, PlatformActorId.New(), MembershipId.New(), Paid.AddDays(1));
        _gift.Activate(activated.Recipient, activated.MembershipId, activated.OccurredAt);
        var consumer = new DeletedBuyerGiftWordsOnActivated(_gifts, _accounts, Erase());

        await consumer.HandleAsync(Message(activated), CancellationToken.None);

        Assert.Equal(typeof(MembershipGiftActivated).FullName, consumer.EventType);
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (_gift.RecipientName, _gift.Wish));
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (_purchase.GiftRecipientName, _purchase.GiftWish));
    }

    [Fact]
    public async Task Expired_TheDeletedBuyersGiftLosesItsWords()
    {
        TheBuyerDeletedTheirAccount();
        _gift.Expire(_gift.ValidUntil.AddSeconds(1));

        await new DeletedBuyerGiftWordsOnExpired(_gifts, _accounts, Erase())
            .HandleAsync(Message(new MembershipGiftExpired(_space, _gift.Id, _gift.ValidUntil.AddSeconds(1))), CancellationToken.None);

        Assert.Equal(MembershipGift.ErasedRecipientName, _gift.RecipientName);
    }

    [Fact]
    public async Task Refunded_ALiveBuyersGiftKeepsItsWords()
    {
        _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns(new ActorAccount("buyer@example.com"));
        _gift.Refund(Paid.AddDays(1));

        await new DeletedBuyerGiftWordsOnRefunded(_gifts, _accounts, Erase())
            .HandleAsync(Message(new MembershipGiftRefunded(_space, _gift.Id, _buyer, Paid.AddDays(1))), CancellationToken.None);

        Assert.Equal(("Марія", "Більше руху"), (_gift.RecipientName, _gift.Wish));
        Assert.Equal("Марія", _purchase.GiftRecipientName);
    }

    // Review of #12131 — a purchase still waiting for its money at the deletion, cancelled afterwards, delivers nothing: its words go. A live buyer's keeps them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGiftPurchaseCancelledAfterTheDeletion_LosesItsWords_OnlyForADeletedBuyer(bool deleted)
    {
        var waiting = MembershipPurchase.RequestGift(
            MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), MembershipClientId.New(), _buyer, "Марія", "Більше руху", Paid);
        waiting.Cancel("payment.expired", Paid.AddHours(1));
        _purchases.FindAsync(waiting.Id, _space, Arg.Any<CancellationToken>()).Returns(waiting);
        if (deleted)
            TheBuyerDeletedTheirAccount();
        else
            _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns(new ActorAccount(null));
        var consumer = new DeletedBuyerWordsOnGiftPurchaseCancelled(_purchases, _accounts, new EraseCancelledGiftPurchaseWordsHandler(_purchases));

        await consumer.HandleAsync(Message(new MembershipPurchaseCancelled(_space, waiting.Id, waiting.ClientId, "payment.expired", Paid.AddHours(1))), CancellationToken.None);

        Assert.Equal(typeof(MembershipPurchaseCancelled).FullName, consumer.EventType);
        Assert.Equal(deleted ? (MembershipGift.ErasedRecipientName, (string?)null) : ("Марія", "Більше руху"), (waiting.GiftRecipientName, waiting.GiftWish));
    }

    [Fact]
    public async Task TheAccountDeletion_ErasesTheSettledGiftsOfThePerson()
    {
        _gift.Refund(Paid.AddDays(1));
        _gifts.GetInvolvingActorAsync(_buyer, Arg.Any<CancellationToken>()).Returns([_gift]);
        _purchases.GetByGiftBuyerAsync(_buyer, Arg.Any<CancellationToken>()).Returns([_purchase]);
        var handler = new MembershipsAccountErasureHandler(
            new ServiceCollection().AddSingleton(_gifts).AddSingleton(_purchases).AddSingleton(TeacherStore()).AddScoped<EraseAccountGiftWordsHandler>().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MembershipsAccountErasureHandler>.Instance);

        await handler.HandleAsync(Message(new PrivacyRequestCompleted(_buyer, PrivacyRequestId.New(), PrivacyRequestType.DataExport, "operator", Paid)), CancellationToken.None);
        Assert.Equal("Марія", _gift.RecipientName);

        await handler.HandleAsync(Message(new PrivacyRequestCompleted(_buyer, PrivacyRequestId.New(), PrivacyRequestType.AccountDeletion, "operator", Paid)), CancellationToken.None);
        Assert.Equal((MembershipGift.ErasedRecipientName, MembershipGift.ErasedRecipientName), (_gift.RecipientName, _purchase.GiftRecipientName));
    }
}
