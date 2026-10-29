// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #9065 — what is left of the tenant's payment policy after the seat-policy setter went: its creation and the timing setter.
public sealed class TenantPaymentPolicyTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_KeepsTheTenantTheTimingPolicyAndTheMoment_AndReleasesTheSeatOnExpiry()
    {
        var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Required, Now);

        Assert.Equal(Tenant, policy.TenantId);
        Assert.Equal(PaymentTimingPolicy.Required, policy.TimingPolicy);
        Assert.Equal(PaymentExpirySeatPolicy.ReleaseOnExpiry, policy.ExpirySeatPolicy);
        Assert.Equal(Now, policy.UpdatedAt);
    }

    [Fact]
    public void SetTimingPolicy_ReplacesThePolicy_AndMovesUpdatedAt()
    {
        var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Off, Now);
        var later = Now.AddHours(3);

        policy.SetTimingPolicy(PaymentTimingPolicy.Required, later);

        Assert.Equal(PaymentTimingPolicy.Required, policy.TimingPolicy);
        Assert.Equal(later, policy.UpdatedAt);
        Assert.Equal(PaymentExpirySeatPolicy.ReleaseOnExpiry, policy.ExpirySeatPolicy);
    }
}
