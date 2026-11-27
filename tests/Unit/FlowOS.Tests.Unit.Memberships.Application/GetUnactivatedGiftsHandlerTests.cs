// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39 (#11551) — the seller's «Подарунки · не активовані»: the terms of the purchase and the buyer's client record, in the repository's order, and never the code.
public sealed class GetUnactivatedGiftsHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Paid.AddDays(1);
    }

    private (MembershipPurchase Purchase, MembershipGift Gift) Sold(string plan, int visits, bool unlimited, string recipient)
    {
        var sold = MembershipPlan.Create(_space, plan, visits, unlimited, 60, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(sold, MembershipClientId.New(), PlatformActorId.New(), recipient, null, Paid);
        return (purchase, purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid));
    }

    private Task<IReadOnlyList<UnactivatedGiftDto>> Read() =>
        new GetUnactivatedGiftsQueryHandler(_gifts, _purchases, new Clock()).HandleAsync(new GetUnactivatedGiftsQuery(_space), CancellationToken.None);

    [Fact]
    public async Task EachGift_CarriesItsPurchasesTermsAndBuyer_InTheListsOrder()
    {
        var counted = Sold("8 занять", 8, false, "Марія");
        var unlimited = Sold("Безліміт на місяць", 0, true, "Іван");
        _gifts.GetUnactivatedAsync(_space, Paid.AddDays(1), Arg.Any<CancellationToken>()).Returns([counted.Gift, unlimited.Gift]);
        // The purchases come back in any order: the gifts' order stands.
        _purchases.GetByIdsAsync(_space, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([unlimited.Purchase, counted.Purchase]);

        var gifts = await Read();

        Assert.Equal(
            [
                new UnactivatedGiftDto(counted.Gift.Id.Value, counted.Purchase.ClientId.Value, "Марія", "8 занять", 8, false, counted.Gift.ValidUntil),
                new UnactivatedGiftDto(unlimited.Gift.Id.Value, unlimited.Purchase.ClientId.Value, "Іван", "Безліміт на місяць", 0, true, unlimited.Gift.ValidUntil),
            ],
            gifts);
        Assert.DoesNotContain(typeof(UnactivatedGiftDto).GetProperties(), p => p.PropertyType == typeof(GiftCode) || p.Name.Contains("Code", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASpaceWithNoOpenGift_ReadsNoPurchases()
    {
        _gifts.GetUnactivatedAsync(_space, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);

        Assert.Empty(await Read());
        await _purchases.DidNotReceive().GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>());
    }
}
