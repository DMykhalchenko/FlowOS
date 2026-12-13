// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// D52-X39 / DEC-426 (#11551) — a plan of a space or of a teacher is put on gift sale with the number of months a gift of it can be activated for; null = it is not sold as a gift.
public sealed class MembershipPlanGiftOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private static MembershipPlan NewPlan(int? giftValidMonths = null) =>
        MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, giftValidMonths: giftValidMonths);

    [Fact]
    public void Plan_IsNotSoldAsAGiftUnlessAsked()
    {
        Assert.Null(NewPlan().GiftValidMonths);
        Assert.Equal(6, MembershipGift.DefaultValidMonths);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(36)]
    public void Plan_CarriesTheMonthsAndRaisesThemInTheEvent(int months)
    {
        var plan = NewPlan(months);

        Assert.Equal(months, plan.GiftValidMonths);
        Assert.Equal(months, Assert.Single(plan.DomainEvents.OfType<MembershipPlanCreated>()).GiftValidMonths);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(37)]
    public void Plan_RefusesMonthsOutOfRange_OnCreateAndOnChange(int months)
    {
        Assert.Equal("membership.plan_gift_months_invalid", Assert.Throws<InvalidOperationException>(() => NewPlan(months)).Message);

        var plan = NewPlan(6);
        Assert.Equal("membership.plan_gift_months_invalid", Assert.Throws<InvalidOperationException>(() => plan.SetGiftOffer(months, Now)).Message);
        Assert.Equal(6, plan.GiftValidMonths);
    }

    [Fact]
    public void SetGiftOffer_ChangesItOnceAndNotWhenUnchanged()
    {
        var plan = NewPlan();
        plan.ClearDomainEvents();

        plan.SetGiftOffer(6, Now);
        plan.SetGiftOffer(6, Now);

        Assert.Equal(6, plan.GiftValidMonths);
        Assert.Equal(6, Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>()).GiftValidMonths);
    }

    [Fact]
    public void SetGiftOffer_Null_TakesThePlanOffGiftSale()
    {
        var plan = NewPlan(6);
        plan.ClearDomainEvents();

        plan.SetGiftOffer(null, Now);

        Assert.Null(plan.GiftValidMonths);
        Assert.Null(Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>()).GiftValidMonths);
    }

    [Fact]
    public void AnEditOfOtherTerms_KeepsTheGiftOffer_AndItsEventSaysSo()
    {
        var plan = NewPlan(12);
        plan.ClearDomainEvents();

        plan.UpdateDetails("Базовий", 4, false, 30, 200000, plan.Scope);

        Assert.Equal(12, plan.GiftValidMonths);
        Assert.Equal(12, Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>()).GiftValidMonths);
    }

    [Fact]
    public void TeacherPlan_CarriesTheSameOffer_AndRefusesTheSameRange()
    {
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 190000, Now, giftValidMonths: 6);

        Assert.Equal(6, plan.GiftValidMonths);
        Assert.Equal(6, Assert.Single(plan.DomainEvents.OfType<TeacherMembershipPlanCreated>()).GiftValidMonths);
        Assert.Null(TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 190000, Now).GiftValidMonths);
        var ex = Assert.Throws<InvalidOperationException>(() => TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 190000, Now, giftValidMonths: 37));
        Assert.Equal("membership.plan_gift_months_invalid", ex.Message);
    }

    [Fact]
    public void TeacherPlan_ChangesItsGiftOfferOnce_AndRefusesMonthsOutOfRange()
    {
        var plan = TeacherMembershipPlan.Create(PlatformActorId.New(), "Базовий", 4, false, 30, 80000, Now);
        plan.ClearDomainEvents();

        plan.SetGiftOffer(6, Now);
        plan.SetGiftOffer(6, Now);

        Assert.Equal(6, plan.GiftValidMonths);
        Assert.Equal(6, Assert.Single(plan.DomainEvents.OfType<TeacherMembershipPlanUpdated>()).GiftValidMonths);
        Assert.Equal("membership.plan_gift_months_invalid", Assert.Throws<InvalidOperationException>(() => plan.SetGiftOffer(37, Now)).Message);
    }
}
