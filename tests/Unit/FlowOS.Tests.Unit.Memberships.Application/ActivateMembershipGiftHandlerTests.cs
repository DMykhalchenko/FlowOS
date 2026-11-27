// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39c (#11551) — activation: the recipient gets an ordinary membership with the terms that were paid for, counted from the activation day, once per gift.
public sealed class ActivateMembershipGiftHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Pressed = Paid.AddDays(40);
    private static readonly DateOnly Today = new(2027, 1, 6);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Pressed;
    }

    private (MembershipGift Gift, MembershipPlan Plan, PlatformActorId Buyer) Sold(int? firstVisitWithin = null)
    {
        var buyer = PlatformActorId.New();
        var plan = MembershipPlan.Create(_space, "8 занять", 8, false, 60, 160_000, pauseDaysAllowed: 7, firstVisitStartWithinDays: firstVisitWithin, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), buyer, "Марія", null, Paid);
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindByCodeAsync(gift.Code, Arg.Any<CancellationToken>()).Returns(gift);
        _purchases.FindAsync(purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(purchase);
        return (gift, plan, buyer);
    }

    private Task<MembershipId> Activate(string code, PlatformActorId recipient, MembershipClientId? client = null, TenantId? space = null) =>
        new ActivateMembershipGiftHandler(_gifts, _purchases, _memberships, new Clock()).HandleAsync(
            new ActivateMembershipGiftCommand(code, space ?? _space, recipient, client ?? MembershipClientId.New(), Today), CancellationToken.None);

    private Membership Added() => (Membership)_memberships.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IMembershipRepository.AddAsync)).GetArguments()[0]!;

    private async Task<string> Refusal(Func<Task> action) => (await Assert.ThrowsAsync<InvalidOperationException>(action)).Message;

    [Fact]
    public async Task TheRecipientGetsTheBoughtTerms_FromTheActivationDay_EvenIfThePlanChanged()
    {
        var (gift, plan, _) = Sold();
        plan.UpdateDetails("Інше", 2, false, 10, 999_999, plan.Scope);
        var recipient = PlatformActorId.New();
        var client = MembershipClientId.New();

        var id = await Activate(gift.Code.Value, recipient, client);

        var membership = Added();
        Assert.Equal(id, membership.Id);
        Assert.Equal(client, membership.ClientId);
        Assert.Equal(_space, membership.TenantId);
        Assert.Equal("8 занять", membership.PlanName);
        Assert.Equal(8, membership.RemainingVisits);
        Assert.Equal(7, membership.PauseDaysAllowed);
        Assert.Equal(Today, membership.ValidFromDate);
        Assert.Equal(Today.AddDays(59), membership.ValidUntilDate);
        Assert.Equal(Pressed, membership.PurchasedAt);
        Assert.Equal(GiftState.Activated, gift.State);
        Assert.Equal(recipient, gift.ActivatedBy);
        Assert.Equal(id, gift.ActivatedMembershipId);
        await _memberships.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFirstVisitPlan_CountsItsLatestStartFromTheActivationDay()
    {
        var (gift, _, _) = Sold(firstVisitWithin: 14);

        await Activate(gift.Code.Value, PlatformActorId.New());

        Assert.Equal(Today.AddDays(14), Added().TermStartLatestOn);
    }

    [Fact]
    public async Task TheBuyerMayActivateTheirOwnGift()
    {
        var (gift, _, buyer) = Sold();

        await Activate(gift.Code.Value, buyer);

        Assert.Equal(buyer, gift.ActivatedBy);
    }

    [Fact]
    public async Task ASecondPressOfTheSamePerson_AnswersWithTheSameMembership_AndAnyoneElseIsRefused()
    {
        var (gift, _, _) = Sold();
        var recipient = PlatformActorId.New();
        var first = await Activate(gift.Code.Value, recipient);

        var again = await Activate(gift.Code.Value, recipient);
        var refused = await Refusal(() => Activate(gift.Code.Value, PlatformActorId.New()));

        Assert.Equal(first, again);
        Assert.Equal("gift.already_activated", refused);
        await _memberships.Received(1).AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnknownCode_AMalformedOne_AndAnotherSpacesGift_AreAllNotFound()
    {
        var (gift, _, _) = Sold();

        Assert.Equal("gift.not_found", await Refusal(() => Activate("not a code", PlatformActorId.New())));
        Assert.Equal("gift.not_found", await Refusal(() => Activate(GiftCode.New().Value, PlatformActorId.New())));
        Assert.Equal("gift.not_found", await Refusal(() => Activate(gift.Code.Value, PlatformActorId.New(), space: TenantId.New())));
        await _memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APastOrRefundedGift_MakesNoMembership()
    {
        var (late, _, _) = Sold();
        late.Expire(late.ValidUntil.AddDays(1));
        Assert.Equal("gift.expired", await Refusal(() => Activate(late.Code.Value, PlatformActorId.New())));

        var (returned, _, _) = Sold();
        returned.Refund(Paid.AddDays(1));
        Assert.Equal("gift.refunded", await Refusal(() => Activate(returned.Code.Value, PlatformActorId.New())));

        await _memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        await _memberships.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
