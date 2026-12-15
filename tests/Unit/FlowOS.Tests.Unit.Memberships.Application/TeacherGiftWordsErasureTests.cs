// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// #12603 (DEC-431) — a deleted account's words leave the teacher gifts and orders that wait for nothing; an open gift and an order waiting for money keep them.
public sealed class TeacherGiftWordsErasureTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _deleted = PlatformActorId.New();
    private readonly ITeacherMembershipRepository _repository = Substitute.For<ITeacherMembershipRepository>();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();

    private TeacherGiftOrder Ordered(PlatformActorId buyer)
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "Пакет", 4, false, 30, 80000, Now);
        plan.SetGiftOffer(6, Now);
        return plan.OrderGift(buyer, "Марія", "Вітаю", Now);
    }

    private static TeacherMembershipGift Confirmed(TeacherGiftOrder order) =>
        order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);

    [Fact]
    public async Task TheAccountDeletion_ErasesSettledGiftsTheirOrdersAndCancelledOrders_AndKeepsTheOpenOnes()
    {
        var spentOrder = Ordered(_deleted);
        var spent = Confirmed(spentOrder);
        spent.Activate(PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));
        var openOrder = Ordered(_deleted);
        var open = Confirmed(openOrder);
        var cancelled = Ordered(_deleted);
        cancelled.Cancel(Now);
        var waiting = Ordered(_deleted);
        _gifts.GetInvolvingActorAsync(_deleted, Arg.Any<CancellationToken>()).Returns([]);
        _purchases.GetByGiftBuyerAsync(_deleted, Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetGiftsInvolvingAsync(_deleted, Arg.Any<CancellationToken>()).Returns([spent, open]);
        _repository.GetGiftOrdersByIdsAsync(Arg.Is<IReadOnlyList<TeacherGiftOrderId>>(ids => ids.Single() == spentOrder.Id), Arg.Any<CancellationToken>()).Returns([spentOrder]);
        _repository.GetGiftOrdersInvolvingAsync(_deleted, Arg.Any<CancellationToken>()).Returns([spentOrder, openOrder, cancelled, waiting]);

        var erased = await new EraseAccountGiftWordsHandler(_gifts, _purchases, _repository)
            .HandleAsync(new EraseAccountGiftWordsCommand(_deleted), CancellationToken.None);

        Assert.Equal(1, erased);
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (spent.RecipientName, spent.Wish));
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (spentOrder.RecipientName, spentOrder.Wish));
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (cancelled.RecipientName, cancelled.Wish));
        Assert.Equal(("Марія", "Марія", "Марія"), (open.RecipientName, openOrder.RecipientName, waiting.RecipientName));
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSellersDeletion_LeavesTheBuyersWords()
    {
        var order = Ordered(PlatformActorId.New());
        var gift = Confirmed(order);
        gift.Refund(Now.AddDays(1));
        _gifts.GetInvolvingActorAsync(_teacher, Arg.Any<CancellationToken>()).Returns([]);
        _purchases.GetByGiftBuyerAsync(_teacher, Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetGiftsInvolvingAsync(_teacher, Arg.Any<CancellationToken>()).Returns([gift]);
        _repository.GetGiftOrdersByIdsAsync(Arg.Any<IReadOnlyList<TeacherGiftOrderId>>(), Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetGiftOrdersInvolvingAsync(_teacher, Arg.Any<CancellationToken>()).Returns([order]);

        await new EraseAccountGiftWordsHandler(_gifts, _purchases, _repository)
            .HandleAsync(new EraseAccountGiftWordsCommand(_teacher), CancellationToken.None);

        Assert.Equal(("Марія", "Марія"), (gift.RecipientName, order.RecipientName));
    }

    [Fact]
    public async Task TheLapseSweep_DoesNotCountAnOrderSomebodyElseChanged()
    {
        var order = Ordered(PlatformActorId.New());
        var due = Now.AddDays(TeacherGiftOrder.ConfirmationDays);
        _repository.GetDueGiftOrdersAsync(due, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([order]);
        _repository.TrySaveConcurrentlyAsync(order, Arg.Any<CancellationToken>()).Returns(false);

        var lapsed = await new LapseTeacherGiftOrdersHandler(_repository).HandleAsync(new LapseTeacherGiftOrdersCommand(due), CancellationToken.None);

        Assert.Equal(0, lapsed);
    }
}
