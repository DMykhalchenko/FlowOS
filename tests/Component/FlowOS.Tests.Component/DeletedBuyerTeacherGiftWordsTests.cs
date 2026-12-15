// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using FlowOS.Web.Platform;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12603 (DEC-431) — the teacher gift's consumers read the real events, as the outbox delivers them.
public sealed class DeletedBuyerTeacherGiftWordsTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly ITeacherMembershipRepository _repository = Substitute.For<ITeacherMembershipRepository>();
    private readonly IActorAddressResolver _accounts = Substitute.For<IActorAddressResolver>();
    private readonly TeacherGiftOrder _order;

    public DeletedBuyerTeacherGiftWordsTests()
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "Пакет", 4, false, 30, 80000, Now);
        plan.SetGiftOffer(6, Now);
        _order = plan.OrderGift(_buyer, "Марія", "Вітаю", Now);
    }

    private static OutboxMessage Message(object domainEvent) =>
        OutboxMessage.For(null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Now);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActivatedGift_LosesItsWordsOnlyWhenTheBuyerDeletedTheirAccount(bool deleted)
    {
        var gift = _order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);
        var activated = new TeacherMembershipGiftActivated(_teacher, gift.Id, PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));
        gift.Activate(activated.Recipient, activated.MembershipId, activated.OccurredAt);
        _repository.FindGiftOfTeacherAsync(gift.Id, _teacher, Arg.Any<CancellationToken>()).Returns(gift);
        _repository.GetGiftOrdersByIdsAsync(Arg.Any<IReadOnlyList<TeacherGiftOrderId>>(), Arg.Any<CancellationToken>()).Returns([_order]);
        _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns(deleted ? null : new ActorAccount("b@example.test"));
        var consumer = new DeletedBuyerWordsOnTeacherGiftActivated(_repository, _accounts, new EraseSettledTeacherGiftWordsHandler(_repository));

        await consumer.HandleAsync(Message(activated), CancellationToken.None);

        var expected = deleted ? MembershipGift.ErasedRecipientName : "Марія";
        Assert.Equal((expected, expected), (gift.RecipientName, _order.RecipientName));
    }

    [Fact]
    public async Task CancelledOrderOfADeletedBuyer_LosesItsWords()
    {
        _order.Cancel(Now);
        var closed = new TeacherGiftOrderClosed(_teacher, _buyer, _order.Id, false, Now);
        _repository.FindGiftOrderAsync(_order.Id, _buyer, Arg.Any<CancellationToken>()).Returns(_order);
        _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns((ActorAccount?)null);
        var consumer = new DeletedBuyerWordsOnTeacherGiftOrderClosed(_accounts, new EraseClosedTeacherGiftOrderWordsHandler(_repository));

        await consumer.HandleAsync(Message(closed), CancellationToken.None);

        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (_order.RecipientName, _order.Wish));
    }
}
