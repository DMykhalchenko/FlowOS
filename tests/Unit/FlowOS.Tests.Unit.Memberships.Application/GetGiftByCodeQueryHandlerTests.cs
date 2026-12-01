// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39c (#11551) — what the holder of a gift's link reads: the words and the bought terms, and the state as it really is.
public sealed class GetGiftByCodeQueryHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private DateTimeOffset _now = Paid.AddDays(1);

    private sealed class Clock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private (MembershipGift Gift, MembershipPlan Plan) Sold()
    {
        var plan = MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, firstVisitStartWithinDays: 14, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), PlatformActorId.New(), "Марія", "Більше руху", Paid);
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindByCodeAsync(gift.Code, Arg.Any<CancellationToken>()).Returns(gift);
        _purchases.FindAsync(purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(purchase);
        return (gift, plan);
    }

    private Task<GiftByCodeDto?> Read(string code, PlatformActorId? viewer = null) =>
        new GetGiftByCodeQueryHandler(_gifts, _purchases, new Clock(() => _now)).HandleAsync(new GetGiftByCodeQuery(code, viewer), CancellationToken.None);

    [Fact]
    public async Task TheTermsAreTheBoughtOnes_EvenAfterThePlanChanged()
    {
        var (gift, plan) = Sold();
        plan.UpdateDetails("Інше", 2, false, 10, 999_999, plan.Scope);

        var read = await Read(gift.Code.Value);

        Assert.Equal((_space, GiftState.Issued, "Марія", "Більше руху"), (read!.TenantId, read.State, read.RecipientName, read.Wish));
        Assert.Equal(("8 занять", 8, false, 30, 14, PlanScope.Group),
            (read.PlanName, read.VisitCount, read.IsUnlimited, read.ValidityDays, read.FirstVisitStartWithinDays!.Value, read.Scope));
        Assert.Equal((gift.Buyer, gift.ValidUntil, false), (read.Buyer, read.ValidUntil, read.ActivatedByViewer));
    }

    [Fact]
    public async Task AGiftPastItsDate_ReadsExpired_BeforeTheSweepStoresIt()
    {
        var (gift, _) = Sold();
        _now = gift.ValidUntil.AddSeconds(1);

        Assert.Equal(GiftState.Expired, (await Read(gift.Code.Value))!.State);
        Assert.Equal(GiftState.Issued, gift.State);
    }

    [Fact]
    public async Task OnlyTheOneWhoActivatedIt_ReadsItAsTheirs()
    {
        var (gift, _) = Sold();
        var recipient = PlatformActorId.New();
        gift.Activate(recipient, MembershipId.New(), _now);

        Assert.True((await Read(gift.Code.Value, recipient))!.ActivatedByViewer);
        Assert.False((await Read(gift.Code.Value, PlatformActorId.New()))!.ActivatedByViewer);
        Assert.False((await Read(gift.Code.Value))!.ActivatedByViewer);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("abcdefghij0123456789AB")]
    public async Task ATextNoGiftHas_ReadsNothing(string code)
    {
        Sold();

        Assert.Null(await Read(code));
    }
}
