// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

file sealed class InMemoryPolicies : ITenantPaymentPolicyRepository
{
    public Dictionary<TenantId, TenantPaymentPolicy> Rows { get; } = [];

    public Task<TenantPaymentPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(Rows.GetValueOrDefault(tenantId));

    public Task AddAsync(TenantPaymentPolicy policy, CancellationToken cancellationToken)
    {
        Rows[policy.TenantId] = policy;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class TenantPaymentSettingsTests
{
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
    private static readonly DateTimeOffset Now = Clock.GetUtcNow();
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task NoRow_ReadsAsCashAcceptedAndTheSameWay()
    {
        var settings = await new GetTenantPaymentSettingsQueryHandler(new InMemoryPolicies())
            .HandleAsync(new GetTenantPaymentSettingsQuery(Tenant), CancellationToken.None);

        Assert.True(settings.CashAccepted);
        Assert.Equal(RefundDestination.SameWay, settings.RefundDestination);
    }

    [Fact]
    public async Task SetCashAccepted_CreatesTheRowAndLeavesTheTimingPolicyOff()
    {
        var policies = new InMemoryPolicies();

        await new SetCashAcceptedHandler(policies, Clock).HandleAsync(new SetCashAcceptedCommand(Tenant, false), CancellationToken.None);

        var row = policies.Rows[Tenant];
        Assert.False(row.CashAccepted);
        Assert.Equal(PaymentTimingPolicy.Off, row.TimingPolicy);
        Assert.Equal(RefundDestination.SameWay, row.RefundDestination);
    }

    [Fact]
    public async Task SetCashAccepted_IsIdempotentAndDoesNotTouchTheRefundWay()
    {
        var policies = new InMemoryPolicies();
        await new SetRefundDestinationHandler(policies, Clock).HandleAsync(new SetRefundDestinationCommand(Tenant, RefundDestination.Cash), CancellationToken.None);
        var handler = new SetCashAcceptedHandler(policies, Clock);

        await handler.HandleAsync(new SetCashAcceptedCommand(Tenant, false), CancellationToken.None);
        await handler.HandleAsync(new SetCashAcceptedCommand(Tenant, false), CancellationToken.None);

        Assert.False(policies.Rows[Tenant].CashAccepted);
        Assert.Equal(RefundDestination.Cash, policies.Rows[Tenant].RefundDestination);
    }

    [Fact]
    public async Task SetRefundDestination_IsAcceptedWhileCashIsOff_AndStoredAsGiven()
    {
        var policies = new InMemoryPolicies();
        await new SetCashAcceptedHandler(policies, Clock).HandleAsync(new SetCashAcceptedCommand(Tenant, false), CancellationToken.None);

        await new SetRefundDestinationHandler(policies, Clock).HandleAsync(new SetRefundDestinationCommand(Tenant, RefundDestination.Cash), CancellationToken.None);

        var settings = await new GetTenantPaymentSettingsQueryHandler(policies)
            .HandleAsync(new GetTenantPaymentSettingsQuery(Tenant), CancellationToken.None);
        Assert.False(settings.CashAccepted);
        Assert.Equal(RefundDestination.Cash, settings.RefundDestination);
    }

    [Fact]
    public void SetRefundDestination_RejectsAnUnknownWay()
    {
        var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Off, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => policy.SetRefundDestination((RefundDestination)99, Now));
        Assert.Equal("payment.refund_destination_invalid", error.Message);
    }

    [Fact]
    public async Task SettingsAreScopedToTheTenant()
    {
        var policies = new InMemoryPolicies();
        var other = TenantId.New();
        await new SetCashAcceptedHandler(policies, Clock).HandleAsync(new SetCashAcceptedCommand(Tenant, false), CancellationToken.None);

        var settings = await new GetTenantPaymentSettingsQueryHandler(policies)
            .HandleAsync(new GetTenantPaymentSettingsQuery(other), CancellationToken.None);

        Assert.True(settings.CashAccepted);
    }

    [Fact]
    public void TheOrdinalsArePinned()
    {
        Assert.Equal(0, (int)RefundDestination.SameWay);
        Assert.Equal(1, (int)RefundDestination.Cash);
    }
}
