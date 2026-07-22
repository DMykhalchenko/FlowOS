using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #3239 (Epic #3237) — the trial-class policy singleton. Guards the mode/price mutual-exclusion invariants
// so an invalid policy can never be persisted: Discounted needs a positive price, Free must carry none.
public sealed class TenantTrialPolicyTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 7, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_FreeMode_WithNoPrice_Succeeds()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, discountedPriceKopecks: null, Now);

        Assert.True(policy.Enabled);
        Assert.Equal(TrialPricingMode.Free, policy.Mode);
        Assert.Null(policy.DiscountedPriceKopecks);
    }

    [Fact]
    public void Create_DiscountedMode_WithPositivePrice_Succeeds()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000, Now);

        Assert.Equal(TrialPricingMode.Discounted, policy.Mode);
        Assert.Equal(15000, policy.DiscountedPriceKopecks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-100L)]
    public void Create_DiscountedMode_WithoutPositivePrice_Throws(long? price)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, price, Now));

        Assert.Equal("trial.discounted_price_required", ex.Message);
    }

    [Fact]
    public void Create_FreeMode_WithAPrice_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, discountedPriceKopecks: 15000, Now));

        Assert.Equal("trial.free_mode_forbids_price", ex.Message);
    }

    [Fact]
    public void Set_RevalidatesInvariants_AndUpdatesTimestamp()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: false, TrialPricingMode.Free, null, Now);
        var later = Now.AddHours(1);

        policy.Set(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 20000, later);

        Assert.True(policy.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, policy.Mode);
        Assert.Equal(20000, policy.DiscountedPriceKopecks);
        Assert.Equal(later, policy.UpdatedAt);

        Assert.Throws<InvalidOperationException>(
            () => policy.Set(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: null, later));
    }

    // #3250 — Create raises TrialClassPolicySet carrying the new state and null Previous* (nothing before it).
    [Fact]
    public void Create_RaisesTrialClassPolicySet_WithNoPreviousState()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000, Now);

        var raised = Assert.Single(policy.DomainEvents);
        var evt = Assert.IsType<TrialClassPolicySet>(raised);
        Assert.Equal(Tenant, evt.TenantId);
        Assert.True(evt.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, evt.Mode);
        Assert.Equal(15000, evt.DiscountedPriceKopecks);
        Assert.Null(evt.PreviousEnabled);
        Assert.Null(evt.PreviousMode);
        Assert.Null(evt.PreviousDiscountedPriceKopecks);
        Assert.Equal(Now, evt.OccurredAt);
    }

    // #3250 — Set raises TrialClassPolicySet with a true before→after: Previous* is the state it replaced.
    [Fact]
    public void Set_RaisesTrialClassPolicySet_WithPreviousState()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: false, TrialPricingMode.Free, null, Now);
        policy.ClearDomainEvents();
        var later = Now.AddHours(1);

        policy.Set(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 20000, later);

        var raised = Assert.Single(policy.DomainEvents);
        var evt = Assert.IsType<TrialClassPolicySet>(raised);
        Assert.True(evt.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, evt.Mode);
        Assert.Equal(20000, evt.DiscountedPriceKopecks);
        Assert.False(evt.PreviousEnabled);
        Assert.Equal(TrialPricingMode.Free, evt.PreviousMode);
        Assert.Null(evt.PreviousDiscountedPriceKopecks);
        Assert.Equal(later, evt.OccurredAt);
    }

    // A rejected Set must not raise the event — the change never happened.
    [Fact]
    public void Set_WhenInvalid_RaisesNoEvent()
    {
        var policy = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, Now);
        policy.ClearDomainEvents();

        Assert.Throws<InvalidOperationException>(
            () => policy.Set(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: null, Now));

        Assert.Empty(policy.DomainEvents);
    }
}
