// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39d (#11551) — the seller's «Подарунки · повернені»: the day it was paid, the day the money went back, 90 days back, and never the code.
public sealed class GetReturnedGiftsHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Today = Paid.AddDays(200);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Today;
    }

    private (MembershipPurchase Purchase, MembershipGift Gift) Returned(string plan, int visits, bool unlimited, string recipient, DateTimeOffset returnedAt)
    {
        var sold = MembershipPlan.Create(_space, plan, visits, unlimited, 60, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(sold, MembershipClientId.New(), PlatformActorId.New(), recipient, null, Paid);
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        gift.Refund(returnedAt);
        return (purchase, gift);
    }

    private Task<IReadOnlyList<ReturnedGiftDto>> Read() =>
        new GetReturnedGiftsQueryHandler(_gifts, _purchases, new Clock()).HandleAsync(new GetReturnedGiftsQuery(_space), CancellationToken.None);

    [Fact]
    public async Task EachGift_CarriesItsTermsBuyerAndBothDays_FromNinetyDaysBack_InTheListsOrder()
    {
        var later = Returned("8 занять", 8, false, "Марія", Today.AddDays(-1));
        var earlier = Returned("Безліміт на місяць", 0, true, "Іван", Today.AddDays(-30));
        _gifts.GetReturnedSinceAsync(_space, Today.AddDays(-90), Arg.Any<CancellationToken>()).Returns([later.Gift, earlier.Gift]);
        _purchases.GetByIdsAsync(_space, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([earlier.Purchase, later.Purchase]);

        var gifts = await Read();

        Assert.Equal(
            [
                new ReturnedGiftDto(later.Gift.Id.Value, later.Purchase.ClientId.Value, "Марія", "8 занять", 8, false, Paid, Today.AddDays(-1)),
                new ReturnedGiftDto(earlier.Gift.Id.Value, earlier.Purchase.ClientId.Value, "Іван", "Безліміт на місяць", 0, true, Paid, Today.AddDays(-30)),
            ],
            gifts);
        Assert.DoesNotContain(typeof(ReturnedGiftDto).GetProperties(), p => p.PropertyType == typeof(GiftCode) || p.Name.Contains("Code", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASpaceWithNoReturnedGift_ReadsNoPurchases()
    {
        _gifts.GetReturnedSinceAsync(_space, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);

        Assert.Empty(await Read());
        await _purchases.DidNotReceive().GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>());
    }
}
