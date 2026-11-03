// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #9410 — step 4 of the new-class wizard starts «Перше заняття» from the studio's own policy (TenantTrialPolicy), not from a fixed default.
public sealed class StudioTrialStartTests
{
    private static readonly DateTime Now = new(2026, 11, 3, 12, 0, 0);

    private static EventWizardModel Model(decimal price)
    {
        var model = EventWizardModel.CreateDefault(Now);
        model.Price = price;
        return model;
    }

    private static TrialClassPolicyResult Policy(bool enabled, TrialPricingMode mode, long? discounted = null) => new(enabled, mode, discounted);

    // The three states of the policy → three starting values.
    [Fact]
    public void ThePolicyOff_StartsFromFull_AsBefore()
    {
        var model = Model(350);

        StudioTrialStart.Apply(model, Policy(false, TrialPricingMode.Free));

        Assert.Equal(EventTrial.Full, model.Trial);
    }

    [Fact]
    public void AFreePolicy_StartsFromFree()
    {
        var model = Model(350);

        StudioTrialStart.Apply(model, Policy(true, TrialPricingMode.Free));

        Assert.Equal(EventTrial.Free, model.Trial);
    }

    [Fact]
    public void ADiscountedPolicy_StartsFromTheDiscount_AsThePercentThatMakesThePrice()
    {
        var model = Model(350);

        StudioTrialStart.Apply(model, Policy(true, TrialPricingMode.Discounted, 25_000));

        Assert.Equal(EventTrial.Custom, model.Trial);
        Assert.Equal(29, model.CustomTrialPercent);   // 350 → 250 is 28.6 % off
    }

    [Fact]
    public void ADiscountedPolicy_WaitsForAPrice_ThenFollowsIt()
    {
        var model = Model(0);
        var policy = Policy(true, TrialPricingMode.Discounted, 25_000);

        StudioTrialStart.Apply(model, policy);
        Assert.Equal(EventTrial.Full, model.Trial);   // no price yet, nothing to discount

        model.Price = 500;
        StudioTrialStart.Apply(model, policy);
        Assert.Equal(EventTrial.Custom, model.Trial);
        Assert.Equal(50, model.CustomTrialPercent);
    }

    // #9042 — a discount is never above the class's own price; a class cheaper than the discounted price has nothing to discount.
    [Fact]
    public void ADiscountedPrice_IsNeverAboveTheClassPrice()
    {
        Assert.Equal(20_000, StudioTrialStart.EffectiveDiscountedKopecks(Policy(true, TrialPricingMode.Discounted, 25_000), 200));
        Assert.Equal(25_000, StudioTrialStart.EffectiveDiscountedKopecks(Policy(true, TrialPricingMode.Discounted, 25_000), 350));

        var model = Model(200);
        StudioTrialStart.Apply(model, Policy(true, TrialPricingMode.Discounted, 25_000));
        Assert.Equal(EventTrial.Full, model.Trial);
        Assert.Null(StudioTrialStart.CustomPercent(Policy(true, TrialPricingMode.Discounted, 25_000), 200));
    }

    [Fact]
    public void WhatThePersonPicked_IsNeverOverwrittenByThePolicy()
    {
        var model = Model(350);
        model.Trial = EventTrial.Half;
        model.TrialTouched = true;

        StudioTrialStart.Apply(model, Policy(true, TrialPricingMode.Free));

        Assert.Equal(EventTrial.Half, model.Trial);
    }
}
