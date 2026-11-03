// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// #9410 — where step 4 of the new-class wizard STARTS on «Перше заняття»: from the studio's own first-class policy (TenantTrialPolicy: on or off, free or discounted, the
// discounted price), never from a fixed default. A policy that is off starts from «Повна» as before. The wizard used to receive one bool («is the policy on») and always
// said «безкоштовне»; the mode and the price were never read.
public static class StudioTrialStart
{
    public static bool IsOn(TrialClassPolicyResult? policy) => policy is { Enabled: true };

    // The price a discounted first class is actually offered at: never above the class's own price (#9042). Null when the policy is not a priced discount.
    public static long? EffectiveDiscountedKopecks(TrialClassPolicyResult? policy, decimal classPriceUah)
    {
        if (policy is not { Enabled: true, Mode: TrialPricingMode.Discounted, DiscountedPriceKopecks: { } discounted } || classPriceUah <= 0)
            return null;

        return Math.Min(discounted, (long)Math.Round(classPriceUah * 100m, MidpointRounding.AwayFromZero));
    }

    // The percent that makes the class price come to the policy's discounted price, for the «Своя» segment (1–99). Null when the discount is not below the class price
    // (nothing to take off) or the class has no price yet.
    public static int? CustomPercent(TrialClassPolicyResult? policy, decimal classPriceUah)
    {
        if (EffectiveDiscountedKopecks(policy, classPriceUah) is not { } discounted)
            return null;

        var priceKopecks = classPriceUah * 100m;
        if (discounted >= priceKopecks)
            return null;

        return (int)Math.Clamp(Math.Round(100m * (1m - discounted / priceKopecks), MidpointRounding.AwayFromZero), 1m, 99m);
    }

    // Sets the starting «Перше заняття» of a model nobody has touched. Called when a new wizard opens and again whenever the price changes, until the person picks a value themselves.
    public static void Apply(EventWizardModel model, TrialClassPolicyResult? policy)
    {
        if (model.TrialTouched)
            return;

        switch (policy)
        {
            case { Enabled: true, Mode: TrialPricingMode.Free }:
                model.Trial = EventTrial.Free;
                model.CustomTrialPercent = null;
                break;
            case { Enabled: true, Mode: TrialPricingMode.Discounted } when CustomPercent(policy, model.Price) is { } percent:
                model.Trial = EventTrial.Custom;
                model.CustomTrialPercent = percent;
                break;
            default:
                model.Trial = EventTrial.Full;
                model.CustomTrialPercent = null;
                break;
        }
    }
}
